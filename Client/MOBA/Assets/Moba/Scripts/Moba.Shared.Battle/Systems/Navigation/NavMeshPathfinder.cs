using System;
using System.Collections.Generic;
using System.IO;
using FixedNumerics;
using static Moba.Battle.NavMeshData;

namespace Moba.Battle
{
    /// <summary>每局复用的搜索工作区。状态号是目标三角形的进入边号，代价以双倍整数刻度计。</summary>
    public sealed class NavMeshPathfinder
    {
        private readonly NavMeshData _mesh;
        private readonly NavMeshQuery _query;
        private readonly long[] _cost;
        private readonly int[] _parent, _visits;
        private readonly List<(long f, long h, int id)> _heap = new();
        private readonly List<int> _entries = new();
        private readonly List<NavPoint> _corners = new();
        private int _search;

        public IReadOnlyList<int> EntryEdges => _entries;
        public NavMeshQuery Query => _query;

        public NavMeshPathfinder(NavMeshData mesh)
        {
            _mesh = mesh;
            _query = new NavMeshQuery(mesh);
            _cost = new long[mesh.TriangleCount * 3];
            _parent = new int[_cost.Length];
            _visits = new int[_cost.Length];
        }

        public FixedVector2[] FindPath(NavPoint start, NavPoint target)
        {
            _entries.Clear();
            int origin = _mesh.FindTriangle(start);
            if (origin < 0)
            {
                return Array.Empty<FixedVector2>();
            }
            int region = _mesh.Region(origin);
            var end = _query.ProjectPoint(target, region);
            if (_query.CanMove(start, end))
            {
                return new[] { end.Position };
            }
            int goal = _mesh.FindTriangle(end, region);
            if (!Search(origin, goal, start, end))
            {
                return Array.Empty<FixedVector2>();
            }
            Funnel(start, end);

            var path = new FixedVector2[_corners.Count];
            var previous = start;
            for (int i = 0; i < path.Length; i++)
            {
                var point = _corners[i];
                if (!_query.CanMove(previous, point))
                {
                    throw new InvalidDataException($"Invalid funnel segment {previous} to {point}.");
                }
                path[i] = point.Position;
                previous = point;
            }
            return path;
        }

        private NavPoint Mid(int edge)
        {
            var a = _mesh.Vertex(edge);
            var b = _mesh.Vertex(Next(edge));
            return new NavPoint(a.X + b.X, a.Y + b.Y);
        }

        private static long Distance(NavPoint a, NavPoint b, bool roundUp)
        {
            long square = NavPoint.Dot(a, b, b);
            long value = FixedArithmetic.IntegerSqrt(square);
            return roundUp && value * value < square ? value + 1 : value;
        }

        private bool Search(int origin, int goal, NavPoint start, NavPoint end)
        {
            if (_search == int.MaxValue)
            {
                Array.Clear(_visits, 0, _visits.Length);
                _search = 0;
            }
            ++_search;
            _heap.Clear();
            var destination = new NavPoint(2 * end.X, 2 * end.Y);
            Expand(origin, -1, new NavPoint(2 * start.X, 2 * start.Y), 0);
            while (_heap.Count != 0)
            {
                var (f, h, id) = Pop();
                if (_cost[id] != f - h)
                {
                    continue;
                }
                if (id / 3 == goal)
                {
                    for (int i = id; i >= 0; i = _parent[i])
                    {
                        _entries.Add(i);
                    }
                    _entries.Reverse();
                    return true;
                }
                Expand(id / 3, id, Mid(id), _cost[id]);
            }
            return false;

            void Expand(int triangle, int entry, NavPoint from, long cost)
            {
                for (int e = triangle * 3; e < triangle * 3 + 3; ++e)
                {
                    int next = _mesh.Across(e);
                    if (e == entry || next < 0)
                    {
                        continue;
                    }
                    var mid = Mid(next);
                    long g = cost + Distance(from, mid, true);
                    if (_visits[next] == _search && _cost[next] <= g)
                    {
                        continue;
                    }
                    _visits[next] = _search;
                    _cost[next] = g;
                    _parent[next] = entry;
                    long h = Distance(mid, destination, next / 3 == goal);
                    Push((g + h, h, next));
                }
            }
        }

        // 二元堆按 F、H、稳定边号排序。更新时保留旧项，出队时用当前代价丢弃。
        private void Push((long f, long h, int id) item)
        {
            int i = _heap.Count;
            _heap.Add(item);
            while (i > 0)
            {
                int parent = (i - 1) / 2;
                if (_heap[parent].CompareTo(item) <= 0)
                {
                    break;
                }
                _heap[i] = _heap[parent];
                i = parent;
            }
            _heap[i] = item;
        }

        private (long f, long h, int id) Pop()
        {
            var first = _heap[0];
            var last = _heap[_heap.Count - 1];
            _heap.RemoveAt(_heap.Count - 1);
            if (_heap.Count == 0)
            {
                return first;
            }
            int i = 0;
            while (i * 2 + 1 < _heap.Count)
            {
                int child = i * 2 + 1;
                if (child + 1 < _heap.Count && _heap[child + 1].CompareTo(_heap[child]) < 0)
                {
                    ++child;
                }
                if (last.CompareTo(_heap[child]) <= 0)
                {
                    break;
                }
                _heap[i] = _heap[child];
                i = child;
            }
            _heap[i] = last;
            return first;
        }

        // 从逆时针目标面观察，进入边起点在行进方向左侧，终点在右侧。
        private void Funnel(NavPoint start, NavPoint end)
        {
            _corners.Clear();
            var apex = start;
            var left = apex;
            var right = apex;
            int leftIndex = -1, rightIndex = -1;
            for (int i = 0; i <= _entries.Count; ++i)
            {
                var l = i == _entries.Count ? end : _mesh.Vertex(_entries[i]);
                var r = i == _entries.Count ? end : _mesh.Vertex(Next(_entries[i]));
                if (NavPoint.Orient(apex, right, r) >= 0)
                {
                    if (apex.Equals(right) || NavPoint.Orient(apex, left, r) < 0)
                    {
                        right = r;
                        rightIndex = i;
                    }
                    else
                    {
                        Add(left);
                        apex = right = left;
                        i = rightIndex = leftIndex;
                        continue;
                    }
                }
                if (NavPoint.Orient(apex, left, l) <= 0)
                {
                    if (apex.Equals(left) || NavPoint.Orient(apex, right, l) > 0)
                    {
                        left = l;
                        leftIndex = i;
                    }
                    else
                    {
                        Add(right);
                        apex = left = right;
                        i = leftIndex = rightIndex;
                    }
                }
            }
            Add(end);

            void Add(NavPoint p)
            {
                var last = _corners.Count == 0 ? start : _corners[^1];
                if (last.Equals(p))
                {
                    return;
                }
                var previous = _corners.Count < 2 ? start : _corners[^2];
                if (_corners.Count > 0 && NavPoint.Orient(previous, last, p) == 0 && NavPoint.Dot(last, previous, p) <= 0)
                {
                    _corners.RemoveAt(_corners.Count - 1);
                }
                _corners.Add(p);
            }
        }
    }
}
