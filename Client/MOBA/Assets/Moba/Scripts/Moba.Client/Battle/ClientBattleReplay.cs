using System;
using System.IO;
using Moba.Battle;

namespace Moba.Client
{
    /// <summary>回放只消费录像快照。顺播复用相邻两个解码缓冲，跳转从最近的全量帧恢复。</summary>
    internal sealed class ClientBattleReplay : IDisposable
    {
        private readonly BattleReplayFile _file;
        private BattleFrameStateCodec _codec;
        private BattleFrameState _current = new();
        private BattleFrameState _next = new();
        private double _position = 1;
        private bool _seeking = true;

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
            _codec = new BattleFrameStateCodec(client.Battle);
            // 初始镜头跟随一号位，不为观察者创建玩家或预测实体。
            client.Presentation.Init(init.Heroes, init.Heroes[0].EntityId, client.Battle.GetSystem<BattleNavigationSystem>());
        }

        internal void Toggle()
        {
            if (Step == Count) Seek(1);
            Playing = !Playing;
        }

        internal void Seek(int step)
        {
            _position = Math.Clamp(step, 1, Count);
            _seeking = true;
            Playing = false;
        }

        internal void Update(ClientBattle client, double elapsed)
        {
            if (!_seeking && Playing)
                _position = Math.Min(Count, _position + elapsed * BattleInstance.FrameRate * Speed);
            bool atEnd = Step == Count && Playing;
            if (atEnd) Playing = false;

            int advance = Step - (int)_current.FrameID;
            bool jump = _seeking || atEnd || advance > BattleInstance.FrameRate;
            if (advance != 0)
            {
                if (_current.FrameID == 0 || advance < 0 || (jump && advance > 1))
                {
                    _current = _file.Seek(Step);
                    ReadNext();
                }
                else
                {
                    while (_current.FrameID < (ulong)Step)
                    {
                        (_current, _next) = (_next, _current);
                        ReadNext();
                    }
                }
                client.Battle.ApplyProxyState(_current);
            }

            var next = Step == Count ? _current : _next;
            var sample = new BattlePresentationFrame(_current.Heroes, next.Heroes, Alpha, -1, default, default, Alpha);
            float? seekTime = jump ? (float)(_position / BattleInstance.FrameRate) : null;
            client.Presentation.Render(sample, null, null, Playing ? Speed : 0, seekTime);
            _seeking = false;
        }

        private void ReadNext()
        {
            if (_current.FrameID == (ulong)Count) return;
            int step = (int)_current.FrameID + 1;
            if (!_codec.TryDecode(_file.Read(step).Snapshot, _current, _next))
                throw new InvalidDataException($"Invalid replay snapshot at step {step}.");
        }

        public void Dispose() => _file.Dispose();
    }
}
