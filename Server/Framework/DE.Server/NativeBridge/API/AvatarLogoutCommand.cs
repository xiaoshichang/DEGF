using System;
using System.Text.Json;

namespace DE.Server.NativeBridge
{
    /// <summary>Gate/Game 退出控制消息；身份来自 Gate 的实际连接，不接受客户端指定目标。</summary>
    internal sealed class AvatarLogoutCommand
    {
        public int Version { get; set; } = 1;
        public Guid LogoutId { get; set; }
        public ulong ClientSessionId { get; set; }
        public int StatusCode { get; set; }

        internal static bool TryRead(SystemCommandPayload envelope, out AvatarLogoutCommand command)
        {
            command = null;
            if (envelope.EntityId == Guid.Empty || envelope.CommandId != 0 || envelope.Data == null || envelope.Data.Length > 1024)
            {
                return false;
            }
            try
            {
                command = JsonSerializer.Deserialize<AvatarLogoutCommand>(envelope.Data);
                return command != null && command.Version == 1 && command.LogoutId != Guid.Empty && command.ClientSessionId != 0;
            }
            catch (JsonException exception)
            {
                DELogger.Error(nameof(AvatarLogoutCommand), $"Invalid Avatar logout command: {exception}");
                return false;
            }
        }
    }
}
