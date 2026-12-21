using Assets.Scripts.DE.Client.Framework;

namespace Moba.Client
{
    internal static class RoomActions
    {
        internal static MobaGameInstance Game => (MobaGameInstance)GameInstance.Instance;
        internal static ClientMOBAPlayerAvatar Player => (ClientMOBAPlayerAvatar)Game.PlayerAvatar;

        internal static bool ShowResult(this PanelLayout layout, bool sent)
        {
            Player.RoomError = string.Empty;
            layout.Status.text = sent ? string.Empty : "Could not send the request. Check your connection.";
            return sent;
        }
    }
}
