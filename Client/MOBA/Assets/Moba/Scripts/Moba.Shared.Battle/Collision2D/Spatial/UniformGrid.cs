using System;
using System.Collections.Generic;
using FixedNumerics;

namespace Collision2D
{
    /// <summary>稀疏均匀网格。闭包围盒的两个端点都参与分格，网格边界上的相切不会漏检。</summary>
    internal sealed class UniformGrid
    {
        private readonly FixedPoint _cellSize;
        private readonly Dictionary<(long X, long Y), List<ColliderId>> _cells = new Dictionary<(long, long), List<ColliderId>>();
        private readonly Stack<List<ColliderId>> _emptyCells = new Stack<List<ColliderId>>();
        private readonly List<ColliderId> _large = new List<ColliderId>();
        private readonly HashSet<ColliderId> _candidates = new HashSet<ColliderId>();

        public UniformGrid(FixedPoint cellSize)
        {
            if (cellSize <= FixedPoint.Zero)
            {
                throw new ArgumentOutOfRangeException(nameof(cellSize));
            }
            _cellSize = cellSize;
        }

        // 限制单个形状的索引开销。超大物体单独保存，超大查询改为检查已有格子。
        internal readonly struct Range
        {
            private const int MaxCells = 1024;
            private readonly long _x;
            private readonly long _y;
            private readonly int _width;
            public int Count { get; }

            public Range(in AABB2D bounds, FixedPoint cellSize)
            {
                _x = FixedMath.FloorRatio(bounds.Min.X, cellSize);
                _y = FixedMath.FloorRatio(bounds.Min.Y, cellSize);
                // 有序的 Int64 端点差可以覆盖整个 UInt64 范围。
                ulong dx = unchecked((ulong)(FixedMath.FloorRatio(bounds.Max.X, cellSize) - _x));
                ulong dy = unchecked((ulong)(FixedMath.FloorRatio(bounds.Max.Y, cellSize) - _y));
                _width = 0;
                Count = 0;
                if (dx < MaxCells && dy < MaxCells && (dx + 1) * (dy + 1) <= MaxCells)
                {
                    _width = (int)dx + 1;
                    Count = _width * ((int)dy + 1);
                }
            }

            public (long X, long Y) this[int i] => (_x + i % _width, _y + i / _width);

            public bool SameCells(in Range other) =>
                Count == other.Count && _width == other._width && _x == other._x && _y == other._y;
        }

        public Range GetRange(in AABB2D bounds) => new Range(bounds, _cellSize);

        public void Add(ColliderId id, in Range range)
        {
            if (range.Count == 0)
            {
                _large.Add(id);
                return;
            }
            for (int i = 0; i < range.Count; i++)
            {
                var key = range[i];
                if (!_cells.TryGetValue(key, out var cell))
                {
                    cell = _emptyCells.Count > 0 ? _emptyCells.Pop() : new List<ColliderId>();
                    _cells.Add(key, cell);
                }
                cell.Add(id);
            }
        }

        public void Remove(ColliderId id, in Range range)
        {
            if (range.Count == 0)
            {
                _large.Remove(id);
                return;
            }
            for (int i = 0; i < range.Count; i++)
            {
                var key = range[i];
                var cell = _cells[key];
                cell.Remove(id);
                if (cell.Count == 0)
                {
                    _cells.Remove(key);
                    _emptyCells.Push(cell);
                }
            }
        }

        // 查询串行执行，集合只在下一次查询之前有效。
        public HashSet<ColliderId> Query(in AABB2D bounds)
        {
            _candidates.Clear();
            Collect(_large);
            var range = GetRange(bounds);
            if (range.Count == 0)
            {
                foreach (var cell in _cells.Values)
                {
                    Collect(cell);
                }
            }
            else
            {
                for (int i = 0; i < range.Count; i++)
                {
                    if (_cells.TryGetValue(range[i], out var cell))
                    {
                        Collect(cell);
                    }
                }
            }
            return _candidates;
        }

        private void Collect(List<ColliderId> cell)
        {
            foreach (var id in cell)
            {
                _candidates.Add(id);
            }
        }

        public void Clear()
        {
            _cells.Clear();
            _emptyCells.Clear();
            _large.Clear();
            _candidates.Clear();
        }
    }
}
