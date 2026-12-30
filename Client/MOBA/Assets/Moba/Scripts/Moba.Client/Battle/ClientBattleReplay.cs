using System;
using Moba.Battle;

namespace Moba.Client
{
    /// <summary>回放只消费开局时预计算的状态。播放与跳转都直接读取预计算的相邻状态。</summary>
    internal sealed class ClientBattleReplay : IDisposable
    {
        private readonly BattleReplayFile _file;
        private BattleFrameState _current;
        private double _position;
        private int? _eventBaseline = 0;

        internal int Count => _file.Count;
        internal int Step => (int)_position;
        internal float Alpha => (float)(_position - Step);
        internal bool Playing { get; private set; } = true;
        internal float Speed { get; set; } = 1;

        internal ClientBattleReplay(BattleReplayFile file) => _file = file;

        internal void Init(ClientBattle client)
        {
            var init = _file.Init;
            client.Battle.Init(init, _file.Map, BattleEntitySimulationMode.Proxy, client.Input);
            // 初始镜头跟随一号位，不为观察者创建玩家或预测实体。
            client.Presentation.Init(init.Heroes, init.Heroes[0].EntityId, client.Battle.GetSystem<BattleNavigationSystem>());
        }

        internal void Toggle()
        {
            if (Step == Count)
            {
                Seek(0);
            }
            Playing = !Playing;
        }

        internal BattleFrameState ReadState(ulong frame) => _file.Seek((int)frame);

        internal void StepForward()
        {
            Playing = false;
            _position = Math.Min(Step + 1, Count);
        }

        internal void Seek(int step)
        {
            _position = Math.Clamp(step, 0, Count);
            _eventBaseline = Step;
            Playing = false;
        }

        internal void Update(ClientBattle client, double elapsed)
        {
            if (!_eventBaseline.HasValue && Playing)
            {
                _position = Math.Min(Count, _position + elapsed * BattleInstance.FrameRate * Speed);
            }
            if (Step == Count)
            {
                Playing = false;
            }

            var current = _file.Seek(Step);
            if (_current != current)
            {
                _current = current;
                client.Battle.ApplyProxyState(current, allowInitial: true);
            }

            var next = Step == Count ? current : _file.Seek(Step + 1);
            var args = new BattlePresentationRenderParams
            {
                FrameID = current.FrameID,
                World = current.World,
                NextWorld = next.World,
                Heroes = current.Heroes,
                NextHeroes = next.Heroes,
                RenderAlpha = Alpha,
                LocalAlpha = Alpha,
                PredictedSlot = -1,
                IsReplay = true,
                PlaybackRate = Playing ? Speed : 0
            };
            if (_eventBaseline.HasValue)
            {
                client.ResetEvents((ulong)_eventBaseline.Value);
                client.Presentation.Cues.Restore(this, _eventBaseline.Value);
                _eventBaseline = null;
            }
            client.AdvanceEvents((ulong)Step, Alpha);
            client.Presentation.Render(args);
        }

        public void Dispose() => _file.Dispose();
    }
}
