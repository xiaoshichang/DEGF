using System;
using System.Collections.Generic;
using Moba.Share.Data;
using Assets.Scripts.DE.Client.Core;
using Assets.Scripts.DE.Client.Framework;
using Assets.Scripts.DE.Client.Network;
using DE.Client.Entities;
using Moba.Battle;
using Assets.Scripts.DE.Client.UI;
using FixedTick;

namespace Moba.Client
{
    public sealed class MobaGameInstance : GameInstance
    {
        /// <summary>当前房间内正在运行的战斗。开局前和结束后为空。</summary>
        public ClientBattle CurrentBattle { get; private set; }
        internal MobaInputSystem Input { get; private set; }
        internal BattleConfig Config { get; private set; }
        internal IReadOnlyDictionary<int, HeroConfig> Heroes => Config.Heroes;

        /// <summary>入房快照恢复完成后，才允许当前玩家开局和收发战斗消息。</summary>
        internal ClientMOBAPlayerAvatar RoomPlayer =>
            PlayerAvatar is ClientMOBAPlayerAvatar { IsSpaceEntryComplete: true } player
            && CurrentSpaceEntity is ClientMOBASpace { IsInitialized: true } room
            && ReferenceEquals(player.SpaceCmpt.Space, room) ? player : null;

        /// <summary>建立局外环境并监听房间变化，进房不自动开局。</summary>
        public override void Init()
        {
            base.Init();
            Config = new BattleConfig();
            Input = AddGameSystem(new MobaInputSystem());
            AddGameSystem(new NetworkTimeSync());
            UIModule.Instance.PushPanel<LoginPanel>();
            CurrentSpaceChanged += OnRoomChanged;
            SpaceEntered += OnRoomEntered;
        }

        /// <summary>仅用于独立的本地对局。联机开局应传入服务端分配的对局标识。</summary>
        public ClientBattle StartBattle(Action<FixedFrameContext> onFixedTick = null) => StartBattle(Guid.NewGuid(), onFixedTick);

        /// <summary>使用指定标识启动本地空局。联机入口必须使用服务器的完整开局数据。</summary>
        public ClientBattle StartBattle(Guid battleId, Action<FixedFrameContext> onFixedTick = null)
            => StartBattle(new BattleInitData(battleId), Array.Empty<string>(), onFixedTick);

        internal ClientBattle StartBattle(BattleInitData initData, string[] names, Action<FixedFrameContext> onFixedTick = null)
        {
            var player = RoomPlayer;
            if (player == null)
            {
                throw new InvalidOperationException("A battle requires a fully joined room.");
            }
            if (CurrentBattle != null)
            {
                throw new InvalidOperationException("A battle is already running.");
            }
            var battle = new ClientBattle();
            battle.Init(initData, player.Guid, GetGameSystem<NetworkTimeSync>().Clock, Input, onFixedTick);
            return ShowBattle(battle, names);
        }

        internal void StartReplay(string path)
        {
            if (CurrentBattle != null || PlayerAvatar != null || AuthModule.Instance.IsBusy)
            {
                throw new InvalidOperationException("Open a replay from the sign-in screen.");
            }
            var battle = new ClientBattle();
            battle.InitReplay(path, Config);
            ShowBattle(battle, null);
        }

        private ClientBattle ShowBattle(ClientBattle battle, string[] names)
        {
            CurrentBattle = battle;
            try
            {
                if (battle.IsReplay || battle.Players.TryGetLocalEntityId(out _))
                {
                    if (UIModule.Instance.PushPanel<BattlePanel>(names) == null)
                    {
                        throw new InvalidOperationException("Cannot open the battle panel.");
                    }
                }
                return battle;
            }
            catch
            {
                EndBattle();
                throw;
            }
        }

        /// <summary>结束当前战斗，保留房间和成员，允许在同一房间重新开局。</summary>
        public void EndBattle()
        {
            var battle = CurrentBattle;
            CurrentBattle = null;
            battle?.UnInit();
            if (battle != null && UIModule.Instance.PeekPanel() is BattlePanel)
            {
                UIModule.Instance.PopPanel();
            }
        }

        /// <summary>局外系统更新后驱动当前战斗，更新异常时结束战斗。</summary>
        public override void Update()
        {
            base.Update();
            var battle = CurrentBattle;
            if (battle == null)
            {
                return;
            }
            // 快照恢复中断时可能已切换空间引用，但尚未发出入房完成通知。
            if (!battle.IsReplay && RoomPlayer == null)
            {
                EndBattle();
                return;
            }
            try
            {
                battle.Update();
            }
            catch (Exception exception)
            {
                var frame = battle.CurrentFrameID;
                bool replay = battle.IsReplay;
                EndBattle();
                if (replay && UIModule.Instance.PeekPanel() is LoginPanel login)
                {
                    login.ShowReplayError(exception.Message);
                }
                DELogger.Error(nameof(MobaGameInstance), $"Battle update failed at frame {frame}. {exception}");
            }
        }

        private void OnRoomChanged(ClientSpace room)
        {
            // 换房时此通知晚于 SpaceEntered，后续订阅者可能已经在新房间开局。
            var ui = UIModule.Instance;
            if (room == null)
            {
                EndBattle();
                if (ui.PeekPanel() is RoomPanel)
                {
                    ui.PopPanel();
                }
            }
            else
            {
                if (ui.PeekPanel() is RoomPanel)
                {
                    ui.PopPanel();
                }
                ui.PushPanel<RoomPanel>();
            }
        }

        /// <summary>先结束战斗并移除房间订阅，再由基类清理局外系统和实体。</summary>
        public override void UnInit()
        {
            EndBattle();
            UIModule.Instance.ClearPanels();
            SpaceEntered -= OnRoomEntered;
            CurrentSpaceChanged -= OnRoomChanged;
            base.UnInit();
            Input = null;
            Config = null;
        }

        private void OnRoomEntered(ClientSpaceTransition transition)
        {
            EndBattle();
            foreach (var previous in transition.PreviousSpaces)
            {
                transition.PlayerAvatar.DestroyRetiredSpace(previous.Space);
            }
            if (CurrentSpaceEntity is ClientMOBASpace room && room.BattleId != Guid.Empty)
            {
                RoomPlayer.CallServer("RequestBattleLineup", room.Guid, room.BattleId);
            }
        }
    }
}
