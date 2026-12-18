using Assets.Scripts.DE.Client.Asset;
using Assets.Scripts.DE.Client.Network;
using Assets.Scripts.DE.Client.UI;
using DE.Share.DataFramework;
using Moba.Battle;
using Moba.Share.Data;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Moba.Client
{
    [PanelMeta("Moba/Asb/UI/BattlePanel.prefab")]
    public sealed class BattlePanel : MobaPanel
    {
        private AssetLoadHandle _icon;

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private BattleNetworkPanel _networkPanel;

        internal void SetNetworkPanel(bool visible)
        {
            if (visible && _networkPanel == null)
            {
                var node = new GameObject("BattleNetworkPanel", typeof(RectTransform), typeof(CanvasRenderer), typeof(CanvasGroup));
                // 调试层负责排序，BattlePanel 仍在 OnHide 释放面板。性能读数和 GM 控制台绘制在曲线上方。
                node.transform.SetParent(UIModule.Instance.DebugInfoLayerNode.transform, false);
                node.transform.SetAsFirstSibling();
                var group = node.GetComponent<CanvasGroup>();
                group.ignoreParentGroups = true; // 沿用网络面板自身的透明度，避免叠加调试层的淡化。
                group.blocksRaycasts = false;
                _networkPanel = node.AddComponent<BattleNetworkPanel>();
                _networkPanel.Init(Game.CurrentBattle, Game.GetGameSystem<NetworkTimeSync>().Clock, Status.font);
            }
            else if (!visible && _networkPanel != null)
            {
                _networkPanel.gameObject.SetActive(false);
                Destroy(_networkPanel.gameObject);
                _networkPanel = null;
            }
        }
#endif

        protected override void Bind()
        {
            base.Bind();
            Find<Button>("Leave").onClick.AddListener(() => Send("LeaveRoom", Game.CurrentSpaceEntity.Guid));
        }

        protected override void OnShow(object arg)
        {
            base.OnShow(arg);
            var seat = (BattleSeat)arg;
            var row = DataRuntime.GetTable<HeroDataTable>().GetRow(DataTableKey.FromInt32(seat.HeroId));
            _icon = AssetModule.Instance.LoadAssetAsync<Sprite>(row.IconPath);
            Find<Image>("Player/Icon").sprite = _icon.WaitForCompletion<Sprite>();
            Find<TMP_Text>("Player/Name").text = row.Name;
            var team = Find<TMP_Text>("Player/Team");
            team.text = (seat.TeamId == 1 ? "Blue" : "Red") + "   /   Slot " + seat.SeatId;
            team.color = seat.TeamId == 1 ? new Color(.36f, .87f, 1) : new Color(1, .52f, .41f);
        }

        protected override void OnHide()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            SetNetworkPanel(false);
#endif
            _icon?.Release();
            _icon = null;
            base.OnHide();
        }
    }
}
