using Assets.Scripts.DE.Client.Framework;
using Assets.Scripts.DE.Client.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Moba.Client
{
    public abstract class MobaPanel : PanelBase
    {
        private Vector2 _designSize;
        private Rect _safeArea;

        protected MobaGameInstance Game => (MobaGameInstance)GameInstance.Instance;
        protected ClientMOBAPlayerAvatar Player => (ClientMOBAPlayerAvatar)Game.PlayerAvatar;
        protected RectTransform Body { get; private set; }
        protected TMP_Text Status { get; private set; }
        protected virtual bool StretchBody => false;

        protected override void Bind()
        {
            Body = (RectTransform)transform.Find("Body");
            _designSize = Body.sizeDelta;
            Status = Find<TMP_Text>("Status");

            // 在复制房间行和席位前扩展按钮热区，最紧的席位行距为 72。
            if (!StretchBody)
            {
                foreach (var button in Body.GetComponentsInChildren<Button>(true))
                {
                    var graphic = button.targetGraphic;
                    float padding = Mathf.Min(0, (graphic.rectTransform.rect.height - 70) * .5f);
                    graphic.raycastPadding = new Vector4(0, padding, 0, padding);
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
            Status.text = sent ? string.Empty : "Could not send the request. Check your connection.";
            return sent;
        }

        protected virtual void LateUpdate() => UpdateLayout();

        private void OnRectTransformDimensionsChange()
        {
            if (Body != null)
            {
                UpdateLayout();
            }
        }

        private void UpdateLayout()
        {
            // 全屏面板随框架 Canvas 缩放，将屏幕像素转换为面板坐标。
            var panel = ((RectTransform)transform).rect;
            var safe = Screen.safeArea;
            if (panel.width <= 0 || panel.height <= 0 || safe.width <= 0 || safe.height <= 0)
            {
                return;
            }
            var units = new Vector2(panel.width / Screen.width, panel.height / Screen.height);
            var area = new Rect(panel.min + safe.position * units, safe.size * units);
            if (area == _safeArea)
            {
                return;
            }
            _safeArea = area;
            float scale = Mathf.Min(area.width / _designSize.x, area.height / _designSize.y);
            Body.anchoredPosition = area.center;
            Body.localScale = Vector3.one * scale;
            if (StretchBody)
            {
                Body.sizeDelta = new Vector2(Mathf.Max(_designSize.x, area.width / scale), _designSize.y);
            }
        }

        protected override void OnShow(object arg) => UpdateLayout();
        protected override void OnHide() { }
    }
}
