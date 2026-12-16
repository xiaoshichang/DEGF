using System;

namespace FixedTick
{
    /// <summary>单线程连续帧历史。写满后覆盖最早一帧，调用方负责保证记录内容在保存期间不变。</summary>
    public sealed class FrameHistory<T>
    {
        private readonly (ulong FrameID, T Value)[] _frames;

        public FrameHistory(int capacity)
        {
            if (capacity <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(capacity));
            }
            _frames = new (ulong FrameID, T Value)[capacity];
        }

        public int Capacity => _frames.Length;
        public int Count { get; private set; }
        public ulong OldestFrameID => Count == 0 ? 0 : LatestFrameID - (ulong)(Count - 1);
        public ulong LatestFrameID { get; private set; }

        /// <summary>第一帧可从任意非零帧号开始，后续帧号必须逐帧递增。</summary>
        public void Add(ulong frameID, T value)
        {
            if (frameID == 0)
            {
                throw new ArgumentOutOfRangeException(nameof(frameID));
            }
            if (Count != 0 && frameID - 1 != LatestFrameID)
            {
                throw new InvalidOperationException($"Cannot append frame {frameID} after frame {LatestFrameID}.");
            }

            _frames[(int)(frameID % (ulong)Capacity)] = (frameID, value);
            LatestFrameID = frameID;
            if (Count < Capacity)
            {
                ++Count;
            }
        }

        /// <summary>核对槽位中的完整帧号，避免环绕后读到其他帧。</summary>
        public bool TryGet(ulong frameID, out T value)
        {
            ref readonly var entry = ref _frames[(int)(frameID % (ulong)Capacity)];
            if (frameID == 0 || entry.FrameID != frameID)
            {
                value = default;
                return false;
            }
            value = entry.Value;
            return true;
        }

        public void Clear()
        {
            Array.Clear(_frames, 0, Capacity);
            Count = 0;
            LatestFrameID = 0;
        }
    }
}
