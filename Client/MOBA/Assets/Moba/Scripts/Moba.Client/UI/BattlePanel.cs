using Assets.Scripts.DE.Client.Asset;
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
            _icon?.Release();
            _icon = null;
            base.OnHide();
        }
    }
}
