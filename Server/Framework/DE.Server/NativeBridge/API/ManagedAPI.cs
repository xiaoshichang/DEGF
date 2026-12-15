using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using DE.Server.Auth;

namespace DE.Server.NativeBridge
{
    [StructLayout(LayoutKind.Sequential)]
    internal struct ManagedRuntimeInitInfoNative
    {
        public IntPtr ServerId;
        public IntPtr ConfigPath;
        public IntPtr FrameworkDllPath;
        public IntPtr GameplayDllPath;
        public NativeApiTable NativeApi;
    }

    public struct ManagedRuntimeInitInfo
    {
        public string ServerId;
        public string ConfigPath;
        public string FrameworkDllPath;
        public string GameplayDllPath;
        public NativeApiTable NativeApi;
    }

    /// <summary>
    /// Managed API called from native code
    /// </summary>
    public static class ManagedAPI
    {
        private static readonly JsonSerializerOptions s_jsonSerializerOptions = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            PropertyNameCaseInsensitive = true,
        };

        private static void _LogManagedEntryException(string operation, Exception exception)
        {
            Console.Error.WriteLine(exception);
            DELogger.Error("ManagedAPI", $"{operation} failed: {exception}");
        }

        private static byte[] _CopyPayloadFromNative(IntPtr payload, int sizeBytes)
        {
            if (sizeBytes < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(sizeBytes));
            }

            if (sizeBytes == 0)
            {
                return Array.Empty<byte>();
            }

            if (payload == IntPtr.Zero)
            {
                throw new ArgumentNullException(nameof(payload));
            }

            var managedPayload = new byte[sizeBytes];
            Marshal.Copy(payload, managedPayload, 0, sizeBytes);
            return managedPayload;
        }

        private static List<string> _ParseGameServerIds(byte[] payload)
        {
            if (payload == null || payload.Length == 0)
            {
                return new List<string>();
            }

            return Encoding.UTF8
                .GetString(payload)
                .Split('\n', StringSplitOptions.RemoveEmptyEntries)
                .Select(serverId => serverId.Trim())
                .Where(serverId => !string.IsNullOrWhiteSpace(serverId))
                .ToList();
        }

        private static Guid _ReadGuidFromNative(IntPtr value)
        {
            if (value == IntPtr.Zero)
            {
                return Guid.Empty;
            }

            var bytes = new byte[16];
            Marshal.Copy(value, bytes, 0, bytes.Length);
            return new Guid(bytes);
        }

        private static int _WritePayloadToNative(byte[] payload, IntPtr outputBuffer, int outputBufferSizeBytes)
        {
            if (payload == null)
            {
                throw new ArgumentNullException(nameof(payload));
            }

            if (outputBuffer == IntPtr.Zero || outputBufferSizeBytes == 0)
            {
                return payload.Length;
            }

            if (outputBufferSizeBytes < payload.Length)
            {
                return -3;
            }

            if (payload.Length > 0)
            {
                Marshal.Copy(payload, 0, outputBuffer, payload.Length);
            }

            return payload.Length;
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        public static int InitializeNative(IntPtr initInfo, int sizeBytes)
        {
            try
            {
                if (initInfo == IntPtr.Zero || sizeBytes != Marshal.SizeOf<ManagedRuntimeInitInfoNative>())
                {
                    return -1;
                }

                var nativeInfo = Marshal.PtrToStructure<ManagedRuntimeInitInfoNative>(initInfo);
                var info = new ManagedRuntimeInitInfo
                {
                    ServerId = Marshal.PtrToStringUTF8(nativeInfo.ServerId) ?? string.Empty,
                    ConfigPath = Marshal.PtrToStringUTF8(nativeInfo.ConfigPath) ?? string.Empty,
                    FrameworkDllPath = Marshal.PtrToStringUTF8(nativeInfo.FrameworkDllPath) ?? string.Empty,
                    GameplayDllPath = Marshal.PtrToStringUTF8(nativeInfo.GameplayDllPath) ?? string.Empty,
                    NativeApi = nativeInfo.NativeApi,
                };

                NativeAPI.Initialize(info.NativeApi);
                
                if (!ManagedRuntimeState.Initialize(info))
                {
                    return -2;
                }
                DELogger.Info("ManagedAPI", $"Managed runtime initialized for {ManagedRuntimeState.RequireCurrent().ServerId}");
                return 0;
            }
            catch (Exception exception)
            {
                _LogManagedEntryException(nameof(InitializeNative), exception);
                return -2;
            }
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        public static int BuildStubDistributePayloadNative(IntPtr inputPayload, int inputSizeBytes, IntPtr outputBuffer, int outputBufferSizeBytes)
        {
            try
            {
                if (!ManagedRuntimeState.IsInitialized)
                {
                    return -1;
                }

                var runtimeState = ManagedRuntimeState.RequireCurrent();
                var allGameNode = _ParseGameServerIds(_CopyPayloadFromNative(inputPayload, inputSizeBytes));
                var table = ServerStubDistributeTable.BuildTable(runtimeState.StubTypes, allGameNode);
                var payload = ServerStubDistributeTable.ConvertServerStubDistributeTableToPayload(table);

                if (outputBuffer == IntPtr.Zero || outputBufferSizeBytes == 0)
                {
                    return payload.Length;
                }

                if (outputBufferSizeBytes < payload.Length)
                {
                    return -3;
                }

                if (payload.Length > 0)
                {
                    Marshal.Copy(payload, 0, outputBuffer, payload.Length);
                }

                DELogger.Info(
                    "ManagedAPI",
                    $"Built stub distribute payload for {allGameNode.Count} game node(s), payload={payload.Length} byte(s)."
                );
                return payload.Length;
            }
            catch (Exception exception)
            {
                _LogManagedEntryException(nameof(BuildStubDistributePayloadNative), exception);
                return -2;
            }
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        public static int HandleStubDistributeNative(IntPtr payload, int sizeBytes)
        {
            try
            {
                if (!ManagedRuntimeState.IsInitialized)
                {
                    return -1;
                }

                var managedPayload = _CopyPayloadFromNative(payload, sizeBytes);
                var table = ServerStubDistributeTable.ConvertServerStubDistributeTableFromPayload(managedPayload);
                ManagedRuntimeState.RequireCurrent().HandleStubDistribute(table);
                return 0;
            }
            catch (Exception exception)
            {
                _LogManagedEntryException(nameof(HandleStubDistributeNative), exception);
                return -2;
            }
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        public static int HandleAllNodeReadyNative(IntPtr payload, int sizeBytes)
        {
            _ = payload;
            _ = sizeBytes;

            try
            {
                if (!ManagedRuntimeState.IsInitialized)
                {
                    return -1;
                }

                ManagedRuntimeState.RequireCurrentGameServerRuntimeState().HandleAllNodeReady();
                return 0;
            }
            catch (Exception exception)
            {
                _LogManagedEntryException(nameof(HandleAllNodeReadyNative), exception);
                return -2;
            }
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        public static int BeginValidateLoginAuthNative(ulong requestId, IntPtr inputPayload, int inputSizeBytes)
        {
            try
            {
                if (!ManagedRuntimeState.IsInitialized || requestId == 0)
                {
                    return -1;
                }

                var requestPayload = _CopyPayloadFromNative(inputPayload, inputSizeBytes);
                var request = JsonSerializer.Deserialize<LoginAuthValidationRequest>(requestPayload, s_jsonSerializerOptions);
                if (request == null)
                {
                    return -3;
                }

                _ = CompleteLoginAuthValidationAsync(requestId, request);
                return 0;
            }
            catch (Exception exception)
            {
                _LogManagedEntryException(nameof(BeginValidateLoginAuthNative), exception);
                return -2;
            }
        }

        private static async Task CompleteLoginAuthValidationAsync(ulong requestId, LoginAuthValidationRequest request)
        {
            LoginAuthValidationResult result;
            try
            {
                result = await ManagedRuntimeState.RequireCurrentLoginServerRuntimeState().ValidateAuthAsync(request);
            }
            catch (Exception exception)
            {
                DELogger.Error(nameof(ManagedAPI), $"Async login auth validation failed: {exception}");
                result = new LoginAuthValidationResult
                {
                    StatusCode = 503,
                    Error = "auth validator unavailable",
                };
            }

            var posted = DEThreadDispatcher.Post(
                () =>
                {
                    var responsePayload = JsonSerializer.SerializeToUtf8Bytes(result, s_jsonSerializerOptions);
                    if (!NativeAPI.CompleteLoginAuthValidation(requestId, responsePayload))
                    {
                        DELogger.Warn(nameof(ManagedAPI), $"Failed to complete login auth validation request {requestId}.");
                    }
                }
            );
            if (!posted)
            {
                DELogger.Warn(nameof(ManagedAPI), $"Failed to post login auth validation completion {requestId} to io_context.");
            }
        }

        /// <summary>
        /// Selects the permanent route on the native I/O thread using Gate availability refreshed after authentication.
        /// </summary>
        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        public static int SelectLoginGateNative(IntPtr inputPayload, int inputSizeBytes, IntPtr outputBuffer, int outputBufferSizeBytes)
        {
            try
            {
                if (!ManagedRuntimeState.IsInitialized)
                {
                    return -1;
                }

                var requestPayload = _CopyPayloadFromNative(inputPayload, inputSizeBytes);
                var request = JsonSerializer.Deserialize<LoginAuthValidationRequest>(requestPayload, s_jsonSerializerOptions);
                if (request == null)
                {
                    return -3;
                }

                var result = ManagedRuntimeState.RequireCurrentLoginServerRuntimeState().SelectGate(request.Account, request.GateServerIds);
                var responsePayload = JsonSerializer.SerializeToUtf8Bytes(result, s_jsonSerializerOptions);
                return _WritePayloadToNative(responsePayload, outputBuffer, outputBufferSizeBytes);
            }
            catch (Exception exception)
            {
                _LogManagedEntryException(nameof(SelectLoginGateNative), exception);
                return -2;
            }
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        public static int CheckClientLoginAllowedNative(IntPtr account)
        {
            try
            {
                if (!ManagedRuntimeState.IsInitialized || account == IntPtr.Zero)
                {
                    return -1;
                }

                string accountText = Marshal.PtrToStringUTF8(account) ?? string.Empty;
                if (string.IsNullOrWhiteSpace(accountText))
                {
                    return -1;
                }

                return ManagedRuntimeState.RequireCurrentGateServerRuntimeState().IsAccountLoggingOut(accountText) ? 1 : 0;
            }
            catch (Exception exception)
            {
                _LogManagedEntryException(nameof(CheckClientLoginAllowedNative), exception);
                return -1;
            }
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        public static int HandleClientLogoutNative(ulong clientSessionId, IntPtr payload, int payloadSizeBytes)
        {
            try
            {
                if (!ManagedRuntimeState.IsInitialized || clientSessionId == 0)
                {
                    return -1;
                }

                byte[] managedPayload = _CopyPayloadFromNative(payload, payloadSizeBytes);
                return ManagedRuntimeState.RequireCurrentGateServerRuntimeState().HandleClientLogout(clientSessionId, managedPayload) ? 0 : -3;
            }
            catch (Exception exception)
            {
                _LogManagedEntryException(nameof(HandleClientLogoutNative), exception);
                return -2;
            }
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        public static int HandleAvatarLoginReqNative(
            ulong clientSessionId,
            IntPtr account
        )
        {
            try
            {
                if (!ManagedRuntimeState.IsInitialized)
                {
                    return -1;
                }

                var accountText = account == IntPtr.Zero
                    ? string.Empty
                    : Marshal.PtrToStringUTF8(account) ?? string.Empty;
                return ManagedRuntimeState
                    .RequireCurrentGateServerRuntimeState()
                    .HandleAvatarLoginReq(clientSessionId, accountText) ? 0 : -3;
            }
            catch (Exception exception)
            {
                _LogManagedEntryException(nameof(HandleAvatarLoginReqNative), exception);
                return -2;
            }
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        public static int HandleCreateAvatarReqNative(
            IntPtr sourceServerId,
            IntPtr avatarId,
            ulong clientSessionId
        )
        {
            try
            {
                if (!ManagedRuntimeState.IsInitialized)
                {
                    return -1;
                }

                var sourceServerIdText = sourceServerId == IntPtr.Zero
                    ? string.Empty
                    : Marshal.PtrToStringUTF8(sourceServerId) ?? string.Empty;
                var avatarGuid = _ReadGuidFromNative(avatarId);
                return ManagedRuntimeState
                    .RequireCurrentGameServerRuntimeState()
                    .HandleCreateAvatarReq(sourceServerIdText, avatarGuid, clientSessionId) ? 0 : -3;
            }
            catch (Exception exception)
            {
                _LogManagedEntryException(nameof(HandleCreateAvatarReqNative), exception);
                return -2;
            }
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        public static int HandleCreateAvatarRspNative(
            IntPtr sourceServerId,
            IntPtr avatarId,
            ulong clientSessionId,
            int isSuccess,
            int statusCode,
            IntPtr error,
            IntPtr avatarData,
            int avatarDataSizeBytes
        )
        {
            try
            {
                if (!ManagedRuntimeState.IsInitialized)
                {
                    return -1;
                }

                var sourceServerIdText = sourceServerId == IntPtr.Zero
                    ? string.Empty
                    : Marshal.PtrToStringUTF8(sourceServerId) ?? string.Empty;
                var avatarGuid = _ReadGuidFromNative(avatarId);
                var errorText = error == IntPtr.Zero
                    ? string.Empty
                    : Marshal.PtrToStringUTF8(error) ?? string.Empty;
                var managedAvatarData = _CopyPayloadFromNative(avatarData, avatarDataSizeBytes);
                return ManagedRuntimeState
                    .RequireCurrentGateServerRuntimeState()
                    .HandleCreateAvatarRsp(sourceServerIdText, avatarGuid, clientSessionId, isSuccess != 0, statusCode, errorText, managedAvatarData) ? 0 : -3;
            }
            catch (Exception exception)
            {
                _LogManagedEntryException(nameof(HandleCreateAvatarRspNative), exception);
                return -2;
            }
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        public static int HandleClientAvatarRpcNative(
            ulong clientSessionId,
            IntPtr payload,
            int payloadSizeBytes
        )
        {
            try
            {
                if (!ManagedRuntimeState.IsInitialized)
                {
                    return -1;
                }

                var managedPayload = _CopyPayloadFromNative(payload, payloadSizeBytes);
                return ManagedRuntimeState
                    .RequireCurrentGateServerRuntimeState()
                    .HandleClientAvatarRpc(clientSessionId, managedPayload) ? 0 : -3;
            }
            catch (Exception exception)
            {
                _LogManagedEntryException(nameof(HandleClientAvatarRpcNative), exception);
                return -2;
            }
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        public static int HandleClientAvatarMovementNative(
            ulong clientSessionId,
            IntPtr payload,
            int payloadSizeBytes
        )
        {
            try
            {
                if (!ManagedRuntimeState.IsInitialized)
                {
                    return -1;
                }

                var managedPayload = _CopyPayloadFromNative(payload, payloadSizeBytes);
                return ManagedRuntimeState
                    .RequireCurrentGateServerRuntimeState()
                    .HandleClientAvatarMovement(clientSessionId, managedPayload) ? 0 : -3;
            }
            catch (Exception exception)
            {
                _LogManagedEntryException(nameof(HandleClientAvatarMovementNative), exception);
                return -2;
            }
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        public static int HandleClientDisconnectNative(ulong clientSessionId)
        {
            try
            {
                if (!ManagedRuntimeState.IsInitialized)
                {
                    return -1;
                }

                return ManagedRuntimeState
                    .RequireCurrentGateServerRuntimeState()
                    .HandleClientDisconnect(clientSessionId) ? 0 : -3;
            }
            catch (Exception exception)
            {
                _LogManagedEntryException(nameof(HandleClientDisconnectNative), exception);
                return -2;
            }
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        public static int HandleServerAvatarRpcNative(
            IntPtr sourceServerId,
            IntPtr payload,
            int payloadSizeBytes
        )
        {
            try
            {
                if (!ManagedRuntimeState.IsInitialized)
                {
                    return -1;
                }

                var sourceServerIdText = sourceServerId == IntPtr.Zero
                    ? string.Empty
                    : Marshal.PtrToStringUTF8(sourceServerId) ?? string.Empty;
                var managedPayload = _CopyPayloadFromNative(payload, payloadSizeBytes);
                var runtimeState = ManagedRuntimeState.RequireCurrent();
                if (runtimeState.ServerType == ManagedRuntimeServerType.Gate)
                {
                    return runtimeState.GateServerRuntimeState.HandleServerAvatarRpc(sourceServerIdText, managedPayload) ? 0 : -3;
                }

                if (runtimeState.ServerType == ManagedRuntimeServerType.Game)
                {
                    return runtimeState.GameServerRuntimeState.HandleAvatarRpc(sourceServerIdText, managedPayload) ? 0 : -3;
                }

                return -3;
            }
            catch (Exception exception)
            {
                _LogManagedEntryException(nameof(HandleServerAvatarRpcNative), exception);
                return -2;
            }
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        public static int HandleServerAvatarMovementNative(
            IntPtr sourceServerId,
            IntPtr payload,
            int payloadSizeBytes
        )
        {
            try
            {
                if (!ManagedRuntimeState.IsInitialized)
                {
                    return -1;
                }

                var sourceServerIdText = sourceServerId == IntPtr.Zero
                    ? string.Empty
                    : Marshal.PtrToStringUTF8(sourceServerId) ?? string.Empty;
                var managedPayload = _CopyPayloadFromNative(payload, payloadSizeBytes);
                var runtimeState = ManagedRuntimeState.RequireCurrent();
                if (runtimeState.ServerType == ManagedRuntimeServerType.Gate)
                {
                    return runtimeState.GateServerRuntimeState.HandleServerAvatarMovement(sourceServerIdText, managedPayload) ? 0 : -3;
                }

                if (runtimeState.ServerType == ManagedRuntimeServerType.Game)
                {
                    return runtimeState.GameServerRuntimeState.HandleServerAvatarMovement(sourceServerIdText, managedPayload) ? 0 : -3;
                }

                return -3;
            }
            catch (Exception exception)
            {
                _LogManagedEntryException(nameof(HandleServerAvatarMovementNative), exception);
                return -2;
            }
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        public static int HandleServerRpcNative(
            IntPtr sourceServerId,
            IntPtr payload,
            int payloadSizeBytes
        )
        {
            try
            {
                if (!ManagedRuntimeState.IsInitialized)
                {
                    return -1;
                }

                var sourceServerIdText = sourceServerId == IntPtr.Zero
                    ? string.Empty
                    : Marshal.PtrToStringUTF8(sourceServerId) ?? string.Empty;
                var managedPayload = _CopyPayloadFromNative(payload, payloadSizeBytes);
                var runtimeState = ManagedRuntimeState.RequireCurrent();
                if (runtimeState.ServerType == ManagedRuntimeServerType.Gate)
                {
                    return runtimeState.GateServerRuntimeState.HandleServerRpc(sourceServerIdText, managedPayload) ? 0 : -3;
                }

                if (runtimeState.ServerType == ManagedRuntimeServerType.Game)
                {
                    return runtimeState.GameServerRuntimeState.HandleServerRpc(sourceServerIdText, managedPayload) ? 0 : -3;
                }

                return -3;
            }
            catch (Exception exception)
            {
                _LogManagedEntryException(nameof(HandleServerRpcNative), exception);
                return -2;
            }
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        public static int HandleSystemCommandNative(
            IntPtr sourceServerId,
            IntPtr payload,
            int payloadSizeBytes
        )
        {
            try
            {
                if (!ManagedRuntimeState.IsInitialized)
                {
                    return -1;
                }

                var sourceServerIdText = sourceServerId == IntPtr.Zero
                    ? string.Empty
                    : Marshal.PtrToStringUTF8(sourceServerId) ?? string.Empty;
                var managedPayload = _CopyPayloadFromNative(payload, payloadSizeBytes);
                var runtimeState = ManagedRuntimeState.RequireCurrent();
                if (runtimeState.ServerType == ManagedRuntimeServerType.Gate)
                {
                    return runtimeState.GateServerRuntimeState.HandleSystemCommand(sourceServerIdText, managedPayload) ? 0 : -3;
                }

                if (runtimeState.ServerType == ManagedRuntimeServerType.Game)
                {
                    return runtimeState.GameServerRuntimeState.HandleSystemCommand(sourceServerIdText, managedPayload) ? 0 : -3;
                }

                return -3;
            }
            catch (Exception exception)
            {
                _LogManagedEntryException(nameof(HandleSystemCommandNative), exception);
                return -2;
            }
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        public static int BeginGmTotalEntityCountCommandNative(ulong requestId, IntPtr gameServerIdsPayload, int gameServerIdsPayloadSizeBytes)
        {
            try
            {
                if (!ManagedRuntimeState.IsInitialized)
                {
                    return -1;
                }

                var gameServerIds = _ParseGameServerIds(_CopyPayloadFromNative(gameServerIdsPayload, gameServerIdsPayloadSizeBytes));
                ManagedRuntimeState.RequireCurrentGmCommandRuntimeState().BeginTotalEntityCountCommand(requestId, gameServerIds);
                return 0;
            }
            catch (Exception exception)
            {
                _LogManagedEntryException(nameof(BeginGmTotalEntityCountCommandNative), exception);
                return -2;
            }
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        public static int CancelGmCommandNative(ulong requestId)
        {
            try
            {
                if (!ManagedRuntimeState.IsInitialized)
                {
                    return -1;
                }

                ManagedRuntimeState.RequireCurrentGmCommandRuntimeState().CancelCommand(requestId);
                return 0;
            }
            catch (Exception exception)
            {
                _LogManagedEntryException(nameof(CancelGmCommandNative), exception);
                return -2;
            }
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        public static int GetGateOnlineCountNative()
        {
            try
            {
                return ManagedRuntimeState.RequireCurrentGateServerRuntimeState().GetOnlineCount();
            }
            catch (Exception exception)
            {
                _LogManagedEntryException(nameof(GetGateOnlineCountNative), exception);
                return -2;
            }
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        public static int GetGamePerformanceCountsNative(IntPtr counts, int sizeBytes)
        {
            try
            {
                if (!ManagedRuntimeState.IsInitialized || counts == IntPtr.Zero || sizeBytes != 3 * sizeof(int))
                {
                    return -1;
                }

                var game = ManagedRuntimeState.RequireCurrentGameServerRuntimeState();
                Marshal.WriteInt32(counts, 0, game.Entities.Count);
                Marshal.WriteInt32(counts, sizeof(int), game.Avatars.Count);
                Marshal.WriteInt32(counts, 2 * sizeof(int), game.SpaceCount);
                return 0;
            }
            catch (Exception exception)
            {
                _LogManagedEntryException(nameof(GetGamePerformanceCountsNative), exception);
                return -2;
            }
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        public static int BuildGmTotalEntityCountRspNative(ulong requestId, IntPtr outputBuffer, int outputBufferSizeBytes)
        {
            try
            {
                if (!ManagedRuntimeState.IsInitialized)
                {
                    return -1;
                }

                var response = ManagedRuntimeState.RequireCurrentGameServerRuntimeState().BuildTotalEntityCountRsp(requestId);
                var payload = JsonSerializer.SerializeToUtf8Bytes(response, s_jsonSerializerOptions);
                return _WritePayloadToNative(payload, outputBuffer, outputBufferSizeBytes);
            }
            catch (Exception exception)
            {
                _LogManagedEntryException(nameof(BuildGmTotalEntityCountRspNative), exception);
                return -2;
            }
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        public static int HandleGmTotalEntityCountRspNative(
            IntPtr sourceServerId,
            IntPtr payload,
            int sizeBytes,
            IntPtr outputBuffer,
            int outputBufferSizeBytes)
        {
            try
            {
                if (!ManagedRuntimeState.IsInitialized)
                {
                    return -1;
                }

                var sourceServerIdText = sourceServerId == IntPtr.Zero
                    ? string.Empty
                    : Marshal.PtrToStringUTF8(sourceServerId) ?? string.Empty;
                var managedPayload = _CopyPayloadFromNative(payload, sizeBytes);
                var result = ManagedRuntimeState
                    .RequireCurrentGmCommandRuntimeState()
                    .HandleTotalEntityCountRsp(sourceServerIdText, managedPayload);
                if (result == null || string.IsNullOrEmpty(result.Response))
                {
                    return 0;
                }

                return _WritePayloadToNative(JsonSerializer.SerializeToUtf8Bytes(result, s_jsonSerializerOptions), outputBuffer, outputBufferSizeBytes);
            }
            catch (Exception exception)
            {
                _LogManagedEntryException(nameof(HandleGmTotalEntityCountRspNative), exception);
                return -2;
            }
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        public static int ExecuteTelnetCSharpNative(IntPtr code, IntPtr outputBuffer, int outputBufferSizeBytes)
        {
            try
            {
                if (!ManagedRuntimeState.IsInitialized)
                {
                    return -1;
                }

                var codeText = code == IntPtr.Zero
                    ? string.Empty
                    : Marshal.PtrToStringUTF8(code) ?? string.Empty;
                var response = TelnetCSharpExecutor.Execute(codeText);
                return _WritePayloadToNative(Encoding.UTF8.GetBytes(response), outputBuffer, outputBufferSizeBytes);
            }
            catch (Exception exception)
            {
                _LogManagedEntryException(nameof(ExecuteTelnetCSharpNative), exception);
                return -2;
            }
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        public static int UninitializeNative(IntPtr arg, int sizeBytes)
        {
            _ = arg;
            _ = sizeBytes;

            try
            {
                if (ManagedRuntimeState.IsInitialized)
                {
                    DELogger.Info("ManagedAPI", $"Managed runtime uninitializing for {ManagedRuntimeState.RequireCurrent().ServerId}");
                }

                ManagedRuntimeState.Uninitialize();
                return 0;
            }
            catch (Exception exception)
            {
                _LogManagedEntryException(nameof(UninitializeNative), exception);
                return -1;
            }
            finally
            {
                NativeAPI.Reset();
            }
        }
    }
}
