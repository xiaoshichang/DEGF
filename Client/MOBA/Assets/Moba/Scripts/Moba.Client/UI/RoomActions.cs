using Assets.Scripts.DE.Client.Framework;
using TMPro;

namespace Moba.Client
{
    internal static class RoomActions
    {
        internal static MobaGameInstance Game => (MobaGameInstance)GameInstance.Instance;
        internal static ClientMOBAPlayerAvatar Player => (ClientMOBAPlayerAvatar)Game.PlayerAvatar;

        internal static bool Send(TMP_Text status, string method, params object[] args)
        {
            Player.RoomError = string.Empty;
            bool sent = Player.CallServer(method, args);
            status.text = sent ? string.Empty : "Could not send the request. Check your connection.";
            return sent;
        }
    }
}
