using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using DE.Server.Database;
using DE.Server.Entities;

namespace DE.Server.NativeBridge
{
    public sealed partial class GameServerRuntimeState
    {
        private readonly Dictionary<Guid, GameLogoutContext> _avatarLogouts = new();
        private bool _stopping;

        private bool HandleAvatarLogout(string sourceServerId, SystemCommandPayload envelope)
        {
            if (!AvatarLogoutCommand.TryRead(envelope, out var request) || request.StatusCode != 0)
            {
                return false;
            }
            if (_avatarLogouts.TryGetValue(envelope.EntityId, out var existing))
            {
                if (existing.Gate != sourceServerId || existing.Command.LogoutId != request.LogoutId
                    || existing.Command.ClientSessionId != request.ClientSessionId)
                {
                    return false;
                }
                if (existing.Completed)
                {
                    PublishLogoutComplete(existing);
                    return true;
                }
                if (!existing.Saving && !existing.Completing)
                {
                    StartLogoutSave(existing);
                }
                return true;
            }
            if (!Avatars.TryGetValue(envelope.EntityId, out var avatar) || avatar.Proxy.BindingGate != sourceServerId
                || avatar.SessionCmpt.LastAcceptedClientSessionId != request.ClientSessionId
                || avatar.SessionCmpt.ClientSessionId != request.ClientSessionId)
            {
                return false;
            }
            if (avatar.ImmigateCmpt.ImmigrationState != AvatarImmigrationState.Real
                || _sourceAvatarMigrations.Values.Any(context => ReferenceEquals(context.Avatar, avatar))
                || _targetAvatarMigrations.Values.Any(context => ReferenceEquals(context.Avatar, avatar)))
            {
                // Source Start can still be in flight to Gate. Its ordered receipt precedes this reply.
                return SendLogoutResult(sourceServerId, envelope.EntityId, request, 202);
            }
            var context = new GameLogoutContext
            {
                Avatar = avatar, AvatarId = avatar.Guid, Gate = sourceServerId, Command = request, PreviousPersistenceToken = avatar.PersistenceToken,
            };
            _avatarLogouts.Add(avatar.Guid, context);
            avatar.PrepareLogout(request.LogoutId);
            context.Snapshot = EntitySerializer.SerializeSnapshot(avatar, EntitySerializationProfile.Persistent);
            StartLogoutSave(context);
            return true;
        }

        private void StartLogoutSave(GameLogoutContext context)
        {
            if (_stopping || context.Saving || context.Completing)
            {
                return;
            }
            if (context.RetryTimer != 0)
            {
                DETimer.CancelTimer(context.RetryTimer);
                context.RetryTimer = 0;
            }
            if (!_managedRuntimeState.ClusterConfig.Database.Enabled)
            {
                CompleteAvatarLogout(context);
                return;
            }
            context.Saving = true;
            _ = SaveLogoutAsync(context);
        }

        private async Task SaveLogoutAsync(GameLogoutContext context)
        {
            Exception failure = null;
            try
            {
                var database = _managedRuntimeState.DatabaseService;
                using (var cancellation = database.CreateOperationCancellation())
                {
                    await AvatarPersistence.SaveAsync(database, context.AvatarId, context.Snapshot,
                        context.PreviousPersistenceToken, context.Command.LogoutId, cancellation.Token).ConfigureAwait(false);
                }
            }
            catch (Exception exception)
            {
                failure = exception;
            }
            if (!DEThreadDispatcher.Post(() => OnLogoutSaved(context, failure)))
            {
                DELogger.Error(nameof(GameServerRuntimeState), $"Cannot dispatch logout save completion, avatarId={context.AvatarId}.");
            }
        }

        private void OnLogoutSaved(GameLogoutContext context, Exception failure)
        {
            if (_stopping || !_avatarLogouts.TryGetValue(context.AvatarId, out var current) || !ReferenceEquals(current, context)
                || !Avatars.TryGetValue(context.AvatarId, out var avatar) || !ReferenceEquals(avatar, context.Avatar))
            {
                return;
            }
            context.Saving = false;
            if (failure != null)
            {
                DELogger.Error(nameof(GameServerRuntimeState), $"Avatar logout save failed, avatarId={context.AvatarId}: {failure}");
                SendLogoutResult(context.Gate, context.AvatarId, context.Command, 503);
                // Continue even if the original client has disconnected. Retries never overlap and use the same snapshot.
                context.RetryTimer = DETimer.AddTimer(5000, () =>
                {
                    context.RetryTimer = 0;
                    StartLogoutSave(context);
                });
                return;
            }
            CompleteAvatarLogout(context);
        }

        private void CompleteAvatarLogout(GameLogoutContext context)
        {
            context.Completing = true;
            try
            {
                var avatar = context.Avatar;
                var space = avatar.SpaceCmpt.CurrentSpace;
                if (space != null && !space.AvatarManageCmpt.Leave(avatar))
                {
                    DELogger.Error(nameof(GameServerRuntimeState), $"Cannot leave Space during logout, avatarId={context.AvatarId}.");
                    return;
                }
                if (!UnregisterLocalEntity(avatar, notifyGate: false))
                {
                    DELogger.Error(nameof(GameServerRuntimeState), $"Cannot unregister Avatar during logout, avatarId={context.AvatarId}.");
                    return;
                }
            }
            catch (Exception exception)
            {
                DELogger.Error(nameof(GameServerRuntimeState), $"Avatar logout cleanup failed, avatarId={context.AvatarId}: {exception}");
                return;
            }
            // Capture identities before lifecycle cleanup clears properties/components; failures never publish success.
            context.Completed = true;
            PublishLogoutComplete(context);
        }

        private void PublishLogoutComplete(GameLogoutContext context)
        {
            if (_stopping)
            {
                return;
            }
            if (context.RetryTimer != 0)
            {
                DETimer.CancelTimer(context.RetryTimer);
                context.RetryTimer = 0;
            }
            if (SendLogoutResult(context.Gate, context.AvatarId, context.Command, 200))
            {
                _avatarLogouts.Remove(context.AvatarId);
            }
            else
            {
                DELogger.Error(nameof(GameServerRuntimeState), $"Failed to publish completed logout, avatarId={context.AvatarId}.");
                context.RetryTimer = DETimer.AddTimer(5000, () =>
                {
                    context.RetryTimer = 0;
                    PublishLogoutComplete(context);
                });
            }
        }

        private static bool SendLogoutResult(string gate, Guid avatarId, AvatarLogoutCommand request, int status)
        {
            return SystemCommandCaller.Send(new SystemCommandPayload
            {
                Version = SystemCommandPayload.CurrentVersion,
                Kind = SystemCommandKind.AvatarLogoutResult,
                EntityId = avatarId,
                TargetServerId = gate,
                Data = JsonSerializer.SerializeToUtf8Bytes(new AvatarLogoutCommand
                {
                    LogoutId = request.LogoutId,
                    ClientSessionId = request.ClientSessionId,
                    StatusCode = status,
                }),
            });
        }

        private sealed class GameLogoutContext
        {
            internal ServerAvatarEntity Avatar;
            internal Guid AvatarId;
            internal string Gate;
            internal AvatarLogoutCommand Command;
            internal byte[] Snapshot;
            internal Guid PreviousPersistenceToken;
            internal bool Saving;
            internal bool Completing;
            internal bool Completed;
            internal ulong RetryTimer;
        }
    }
}
