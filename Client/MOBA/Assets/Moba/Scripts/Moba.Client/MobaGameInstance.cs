using System;
using Assets.Scripts.DE.Client.Core;
using Assets.Scripts.DE.Client.Framework;
using Assets.Scripts.DE.Client.Network;
using DE.Client.Entities;
using FixedTick;

namespace Moba.Client
{
    public sealed class MobaGameInstance : GameInstance
    {
        /// <summary>当前房间内正在运行的战斗。开局前和结束后为空。</summary>
        public ClientBattle CurrentBattle { get; private set; }

        private bool IsRoomReady => PlayerAvatar?.IsSpaceEntryComplete == true && CurrentSpaceEntity?.IsInitialized == true;

        /// <summary>建立局外环境并监听房间变化，进房不自动开局。</summary>
        public override void Init()
        {
            base.Init();
            AddGameSystem(new NetworkTimeSync());
            CurrentSpaceChanged += OnRoomChanged;
            SpaceEntered += OnRoomEntered;
        }

        /// <summary>房间就绪后显式开局，可在每次共享模拟完成后接收帧末通知。</summary>
        public ClientBattle StartBattle(Action<FixedTickContext> onFixedTick = null)
        {
            if (!IsRoomReady)
            {
                throw new InvalidOperationException("A battle requires a fully joined room.");
            }
            if (CurrentBattle != null)
            {
                throw new InvalidOperationException("A battle is already running.");
            }
            CurrentBattle = new ClientBattle(onFixedTick);
            return CurrentBattle;
        }

        /// <summary>结束当前战斗，保留房间和成员，允许在同一房间重新开局。</summary>
        public void EndBattle()
        {
            var battle = CurrentBattle;
            CurrentBattle = null;
            battle?.End();
        }

        /// <summary>局外系统更新后驱动当前战斗，异常只终止发生错误的那一局。</summary>
        public override void Update()
        {
            base.Update();
            var battle = CurrentBattle;
            if (battle == null)
            {
                return;
            }
            // 快照恢复中断时可能已切换空间引用，但尚未发出入房完成通知。
            if (!IsRoomReady)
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
                if (ReferenceEquals(CurrentBattle, battle))
                {
                    EndBattle();
                }
                DELogger.Error(nameof(MobaGameInstance), $"Battle update failed at local tick {battle.CurrentTick}. {exception}");
            }
        }

        private void OnRoomChanged(ClientSpaceEntity room)
        {
            // 换房时此通知晚于 SpaceEntered，后续订阅者可能已经在新房间开局。
            if (room == null)
            {
                EndBattle();
            }
        }

        /// <summary>先结束战斗并移除房间订阅，再由基类清理局外系统和实体。</summary>
        public override void UnInit()
        {
            EndBattle();
            SpaceEntered -= OnRoomEntered;
            CurrentSpaceChanged -= OnRoomChanged;
            base.UnInit();
        }

        private void OnRoomEntered(ClientSpaceTransition transition)
        {
            EndBattle();
            foreach (var previous in transition.PreviousSpaces)
            {
                transition.PlayerAvatar.DestroyRetiredSpace(previous.Space);
            }
        }
    }
}
