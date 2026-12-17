using System;

namespace FixedTick
{
    /// <summary>单线程连续帧历史。写满后覆盖最早一帧，可按值写入或复用预分配的对象。</summary>
    public sealed class FrameHistory<T>
    {
        private readonly (ulong FrameID, T Value)[] _frames;
        private readonly bool _reuseSlots;

        public FrameHistory(int capacity)
        {
            if (capacity <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(capacity));
            }
            _frames = new (ulong FrameID, T Value)[capacity];
        }

        /// <summary>每个槽位调用一次工厂，工厂应返回独立的可写对象。Clear 后保留这些对象。</summary>
        public FrameHistory(int capacity, Func<T> createSlot) : this(capacity)
        {
            if (createSlot == null)
            {
                throw new ArgumentNullException(nameof(createSlot));
            }
            if (typeof(T).IsValueType)
            {
                throw new InvalidOperationException("Reusable slots require a reference type.");
            }

            _reuseSlots = true;
            for (int i = 0; i < capacity; i++)
            {
                var slot = createSlot();
                if (slot is null)
                {
                    throw new InvalidOperationException("The slot factory returned null.");
                }
                _frames[i].Value = slot;
            }
        }

        public int Capacity => _frames.Length;
        public int Count { get; private set; }
        public ulong OldestFrameID => Count == 0 ? 0 : LatestFrameID - (ulong)(Count - 1);
        public ulong LatestFrameID { get; private set; }

        /// <summary>按值写入。引用类型由调用方保证在记录有效期间内容不变。</summary>
        public void Add(ulong frameID, T value)
        {
            if (_reuseSlots)
            {
                throw new InvalidOperationException("Use Add(frameID) to reuse a preallocated slot.");
            }
            _frames[Append(frameID)].Value = value;
        }

        /// <summary>追加帧并返回预分配对象。调用方须立即完整覆写，槽位被覆盖或清空后不再持有该引用。</summary>
        public T Add(ulong frameID)
        {
            if (!_reuseSlots)
            {
                throw new InvalidOperationException("A slot factory is required for Add(frameID).");
            }
            return _frames[Append(frameID)].Value;
        }

        // 第一帧可从任意非零帧号开始，后续帧号必须逐帧递增。
        private int Append(ulong frameID)
        {
            if (frameID == 0)
            {
                throw new ArgumentOutOfRangeException(nameof(frameID));
            }
            if (Count != 0 && frameID - 1 != LatestFrameID)
            {
                throw new InvalidOperationException($"Cannot append frame {frameID} after frame {LatestFrameID}.");
            }

            int index = (int)(frameID % (ulong)Capacity);
            _frames[index].FrameID = frameID;
            LatestFrameID = frameID;
            if (Count < Capacity)
            {
                ++Count;
            }
            return index;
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
            if (_reuseSlots)
            {
                for (int i = 0; i < Capacity; i++)
                {
                    _frames[i].FrameID = 0;
                }
            }
            else
            {
                Array.Clear(_frames, 0, Capacity);
            }
            Count = 0;
            LatestFrameID = 0;
        }
    }
}
