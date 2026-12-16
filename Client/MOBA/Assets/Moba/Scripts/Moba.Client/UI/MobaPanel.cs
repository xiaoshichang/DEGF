using Assets.Scripts.DE.Client.Framework;
using Assets.Scripts.DE.Client.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Moba.Client
{
    public abstract class MobaPanel : PanelBase
    {
        protected MobaGameInstance Game => (MobaGameInstance)GameInstance.Instance;
        protected ClientMOBAPlayerAvatar Player => (ClientMOBAPlayerAvatar)Game.PlayerAvatar;
        protected RectTransform Body { get; private set; }
        protected TMP_Text Status { get; private set; }

        protected override void Bind()
        {
            Body = (RectTransform)transform.Find("Body");
            Status = Find<TMP_Text>("Status");
            if (Game.TextFont != null)
            {
                foreach (var text in GetComponentsInChildren<TMP_Text>(true))
                {
                    text.font = Game.TextFont;
                }
                foreach (var field in GetComponentsInChildren<TMP_InputField>(true))
                {
                    field.fontAsset = Game.TextFont;
                }
            }
        }

        protected T Find<T>(string path) where T : Component => Body.Find(path).GetComponent<T>();

        protected void BindLogout()
        {
            Find<Button>("Logout").onClick.AddListener(() => AuthModule.Instance.Logout());
        }

        protected bool Send(string method, params object[] args)
        {
            Player.RoomError = string.Empty;
            bool sent = Player.CallServer(method, args);
            Status.text = sent ? string.Empty : "请求发送失败，请检查连接";
            return sent;
        }

        // 框架 Canvas 使用宽高折中缩放，窄屏或超宽屏下保证两个队伍都能完整显示。
        private void OnRectTransformDimensionsChange()
        {
            if (Body != null)
            {
                var size = ((RectTransform)transform).rect.size;
                Body.localScale = Vector3.one * Mathf.Min(1f, size.x / Body.sizeDelta.x, size.y / Body.sizeDelta.y);
            }
        }

        protected override void OnShow(object arg) => OnRectTransformDimensionsChange();
        protected override void OnHide() { }
    }
}
