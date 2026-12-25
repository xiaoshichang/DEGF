using System;
using System.Collections.Generic;
using System.IO;
using FixedNumerics;
using Moba.Battle.Serialization;

namespace Moba.Battle
{
    [Flags]
    public enum BattleTerrain : byte
    {
        Ground = 0,
        Lane = 1,
        Base = 2,
        Wall = 4,
        Blocked = 8
    }

    /// <summary>半开网格矩形。地图编辑器和局内碰撞共用这些原始边界。</summary>
    public readonly struct TerrainRect
    {
        public readonly BattleTerrain Terrain;
        public readonly int Left, Bottom, Right, Top;

        public TerrainRect(BattleTerrain terrain, int left, int bottom, int right, int top)
        {
            if ((terrain != BattleTerrain.Wall && terrain != BattleTerrain.Lane && terrain != BattleTerrain.Base)
                || left < 0 || bottom < 0 || right > BattleNavigationMap.Size || top > BattleNavigationMap.Size || left >= right || bottom >= top)
            {
                throw new InvalidDataException("Invalid navigation rectangle.");
            }
            Terrain = terrain;
            Left = left;
            Bottom = bottom;
            Right = right;
            Top = top;
        }
    }

    /// <summary>地图中心为原点。只读地图可跨局复用，寻路工作区归每局的导航系统。</summary>
    public sealed partial class BattleNavigationMap
    {
        public const int Size = 800;
        public const int HalfExtent = 100;
        public const int Precision = 10000;
        public const int Step = 2500;
        public static readonly FixedPoint CellSize = FixedPoint.FromRatio(Step, Precision);

        private const uint Magic = 0x56414E4D; // MNAV
        private const int Version = 1;
        private const int MaxRegions = 512;
        private readonly byte[] _cells;

        public IReadOnlyList<TerrainRect> Regions { get; }
        public FixedPoint Radius { get; }

        private BattleNavigationMap(TerrainRect[] regions, FixedPoint radius, byte[] cells)
        {
            Regions = Array.AsReadOnly(regions);
            Radius = radius;
            _cells = cells;
        }

        public static int Cell(FixedPoint coordinate) => (int)FixedMath.FloorRatio(coordinate + HalfExtent, CellSize);
        public static FixedPoint Edge(int cell) => cell * CellSize - HalfExtent;
        public static FixedVector2 Center(int x, int y) => new FixedVector2(Edge(x) + CellSize / 2, Edge(y) + CellSize / 2);
        public BattleTerrain TerrainAt(int x, int y) => (BattleTerrain)_cells[y * Size + x];

        public bool CanStand(int x, int y) => x >= 0 && y >= 0 && x < Size && y < Size && (TerrainAt(x, y) & BattleTerrain.Blocked) == 0;

        /// <summary>从原始矩形烘焙一次。以整个格子到障碍的最近距离计算，保证格内任意落点都有足够净空。</summary>
        public static BattleNavigationMap Bake(IReadOnlyList<TerrainRect> regions, FixedPoint radius)
        {
            if (regions.Count == 0 || regions.Count > MaxRegions || radius <= 0 || radius >= 1)
            {
                throw new InvalidDataException("Invalid map region count or hero radius.");
            }
            int r = BattleQuantization.Quantize(radius, Precision);
            int padding = r / Step + 1;
            var cells = new byte[Size * Size];
            var copy = new TerrainRect[regions.Count];
            for (int i = 0; i < regions.Count; ++i)
            {
                var rect = copy[i] = regions[i];
                int pad = rect.Terrain == BattleTerrain.Wall ? padding : 0;
                for (int y = Math.Max(0, rect.Bottom - pad); y < Math.Min(Size, rect.Top + pad); ++y)
                {
                    for (int x = Math.Max(0, rect.Left - pad); x < Math.Min(Size, rect.Right + pad); ++x)
                    {
                        int index = y * Size + x;
                        if (x >= rect.Left && x < rect.Right && y >= rect.Bottom && y < rect.Top)
                        {
                            cells[index] |= (byte)rect.Terrain;
                        }
                        if (pad == 0)
                        {
                            continue;
                        }
                        int dx = Math.Max(0, Math.Max(rect.Left - x - 1, x - rect.Right)) * Step;
                        int dy = Math.Max(0, Math.Max(rect.Bottom - y - 1, y - rect.Top)) * Step;
                        if (dx * dx + dy * dy <= r * r)
                        {
                            cells[index] |= (byte)BattleTerrain.Blocked;
                        }
                    }
                }
            }

            // 本图只有一个可达区域。禁止切角时，四邻域和八邻域的连通性相同。
            int origin = Size / 2 * Size + Size / 2;
            var open = new Queue<int>();
            var reachable = new bool[cells.Length];
            void Visit(int index)
            {
                if (!reachable[index] && (cells[index] & (byte)BattleTerrain.Blocked) == 0)
                {
                    reachable[index] = true;
                    open.Enqueue(index);
                }
            }
            Visit(origin);
            if (open.Count == 0)
            {
                throw new InvalidDataException("The center of the lane must be open.");
            }
            while (open.Count != 0)
            {
                int current = open.Dequeue();
                int x = current % Size;
                int y = current / Size;
                if (x > padding) Visit(current - 1);
                if (x < Size - padding - 1) Visit(current + 1);
                if (y > padding) Visit(current - Size);
                if (y < Size - padding - 1) Visit(current + Size);
            }
            for (int i = 0; i < cells.Length; ++i)
            {
                if (!reachable[i])
                {
                    cells[i] |= (byte)BattleTerrain.Blocked;
                }
            }
            return new BattleNavigationMap(copy, radius, cells);
        }

        /// <summary>小端 MNAV v1，固定头、原始矩形和行优先地形字节。独立于网络协议。</summary>
        public void Write(Stream stream)
        {
            using var writer = new BinaryWriter(stream, System.Text.Encoding.UTF8, true);
            writer.Write(Magic);
            writer.Write(Version);
            writer.Write(Size);
            writer.Write(Step);
            writer.Write(BattleQuantization.Quantize(Radius, Precision));
            writer.Write(Regions.Count);
            foreach (var rect in Regions)
            {
                writer.Write((byte)rect.Terrain);
                writer.Write((ushort)rect.Left);
                writer.Write((ushort)rect.Bottom);
                writer.Write((ushort)rect.Right);
                writer.Write((ushort)rect.Top);
            }
            writer.Write(_cells);
        }

        public static BattleNavigationMap Read(Stream stream)
        {
            using var reader = new BinaryReader(stream, System.Text.Encoding.UTF8, true);
            if (reader.ReadUInt32() != Magic || reader.ReadInt32() != Version || reader.ReadInt32() != Size || reader.ReadInt32() != Step)
            {
                throw new InvalidDataException("Unsupported navigation map.");
            }
            int radius = reader.ReadInt32();
            int count = reader.ReadInt32();
            if (count <= 0 || count > MaxRegions || radius <= 0 || radius >= Precision)
            {
                throw new InvalidDataException("Invalid navigation map header.");
            }
            var rects = new TerrainRect[count];
            for (int i = 0; i < count; ++i)
            {
                rects[i] = new TerrainRect((BattleTerrain)reader.ReadByte(),
                    reader.ReadUInt16(), reader.ReadUInt16(), reader.ReadUInt16(), reader.ReadUInt16());
            }
            byte[] cells = reader.ReadBytes(Size * Size);
            if (cells.Length != Size * Size || stream.ReadByte() != -1)
            {
                throw new InvalidDataException("Invalid navigation grid length.");
            }
            return new BattleNavigationMap(rects, FixedPoint.FromRatio(radius, Precision), cells);
        }
    }
}
