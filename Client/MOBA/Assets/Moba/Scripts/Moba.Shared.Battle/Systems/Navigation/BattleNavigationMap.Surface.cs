using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using FixedNumerics;

namespace Moba.Battle
{
    /// <summary>保留原始边界。墙体的多个环按奇偶规则组合，主路和基地允许重叠。</summary>
    public sealed class TerrainContour
    {
        public BattleTerrain Kind { get; }
        public IReadOnlyList<NavPoint> Points { get; }
        private readonly int _left, _right, _bottom, _top;

        public TerrainContour(BattleTerrain kind, NavPoint[] points)
        {
            if (kind != BattleTerrain.Ground && kind != BattleTerrain.Wall && kind != BattleTerrain.Lane && kind != BattleTerrain.Base)
            {
                throw new InvalidDataException("Unknown terrain contour.");
            }
            if (points.Length < 3)
            {
                throw new InvalidDataException("Invalid terrain ring.");
            }
            Kind = kind;
            Points = Array.AsReadOnly((NavPoint[])points.Clone());
            _left = points.Min(p => p.X);
            _right = points.Max(p => p.X);
            _bottom = points.Min(p => p.Y);
            _top = points.Max(p => p.Y);
        }

        // -1 外部，0 边界，1 内部。水平射线只计半开 Y 区间，顶点不会重复翻转。
        public int Classify(NavPoint p)
        {
            if (p.X < _left || p.X > _right || p.Y < _bottom || p.Y > _top)
            {
                return -1;
            }
            bool inside = false;
            var a = Points[Points.Count - 1];
            for (int i = 0; i < Points.Count; ++i)
            {
                var b = Points[i];
                long cross = NavPoint.Orient(a, b, p);
                if (cross == 0 && NavPoint.Dot(p, a, b) <= 0)
                {
                    return 0;
                }
                if ((a.Y > p.Y) != (b.Y > p.Y) && (cross > 0) == (b.Y > a.Y))
                {
                    inside = !inside;
                }
                a = b;
            }
            return inside ? 1 : -1;
        }
    }

    public sealed partial class BattleNavigationMap
    {
        public const int AlgorithmVersion = 1;
        private const int SurfaceVersion = 2;
        private const int MaxFileBytes = 32 * 1024 * 1024;
        public ulong ContentHash { get; private set; }
        public IReadOnlyList<TerrainContour> Contours { get; }
        public IReadOnlyList<NavMeshData> Surfaces { get; }

        public BattleNavigationMap(TerrainContour[] contours, NavMeshData[] surfaces)
        {
            if (contours.Length == 0 || contours[0].Kind != BattleTerrain.Ground || surfaces.Length == 0)
            {
                throw new InvalidDataException("Missing map boundary or navigation surface.");
            }
            for (int i = 1; i < contours.Length; ++i)
            {
                if (contours[i].Kind == BattleTerrain.Ground)
                {
                    throw new InvalidDataException("Multiple map boundaries.");
                }
            }
            for (int i = 0; i < surfaces.Length; ++i)
            {
                if (surfaces[i].RadiusTicks <= 0 || (i > 0 && surfaces[i - 1].RadiusTicks >= surfaces[i].RadiusTicks))
                {
                    throw new InvalidDataException("Navigation radii must be positive and strictly increasing.");
                }
            }
            Contours = Array.AsReadOnly((TerrainContour[])contours.Clone());
            Surfaces = Array.AsReadOnly((NavMeshData[])surfaces.Clone());
            Radius = FixedPoint.FromRaw(surfaces[0].RadiusTicks);
        }

        public NavMeshData Surface(FixedPoint radius)
        {
            for (int i = 0; i < Surfaces.Count; ++i)
            {
                if (Surfaces[i].RadiusTicks == radius.Raw)
                {
                    return Surfaces[i];
                }
            }
            throw new InvalidDataException($"Lane has no baked navigation for radius {radius}.");
        }

        public BattleTerrain TerrainAt(NavPoint p)
        {
            bool wall = false, boundary = false;
            var terrain = BattleTerrain.Ground;
            for (int i = 0; i < Contours.Count; ++i)
            {
                var ring = Contours[i];
                int side = ring.Classify(p);
                if (i == 0)
                {
                    if (side <= 0)
                    {
                        return BattleTerrain.Wall;
                    }
                }
                else if (side >= 0)
                {
                    if (ring.Kind != BattleTerrain.Wall)
                    {
                        terrain |= ring.Kind;
                    }
                    else if (side == 0)
                    {
                        boundary = true;
                    }
                    else
                    {
                        wall = !wall;
                    }
                }
            }
            return wall || boundary ? terrain | BattleTerrain.Wall : terrain;
        }

        private static ulong Fingerprint(ReadOnlySpan<byte> data)
        {
            ulong hash = 14695981039346656037UL;
            foreach (byte b in data)
            {
                hash = unchecked((hash ^ b) * 1099511628211UL);
            }
            return hash;
        }

        public void Write(Stream output)
        {
            using var bytes = new MemoryStream();
            using var writer = new BinaryWriter(bytes, Encoding.UTF8, true);
            writer.Write(Magic);
            writer.Write(SurfaceVersion);
            writer.Write(AlgorithmVersion);
            writer.Write(Precision);
            writer.Write(HalfExtent);
            writer.Write(Contours.Count);
            foreach (var ring in Contours)
            {
                writer.Write((byte)ring.Kind);
                WritePoints(writer, ring.Points);
            }
            writer.Write(Surfaces.Count);
            foreach (var mesh in Surfaces)
            {
                writer.Write(mesh.RadiusTicks);
                WritePoints(writer, mesh.Points);
                foreach (int[] values in new[] { mesh.Indices, mesh.Opposite, mesh.Regions, mesh.Edges, mesh.Offsets, mesh.Candidates })
                {
                    writer.Write(values.Length);
                    foreach (int value in values)
                    {
                        writer.Write(value);
                    }
                }
            }
            ContentHash = Fingerprint(bytes.GetBuffer().AsSpan(0, (int)bytes.Length));
            writer.Write(ContentHash);
            bytes.WriteTo(output);
        }

        private static void WritePoints(BinaryWriter writer, IReadOnlyList<NavPoint> points)
        {
            writer.Write(points.Count);
            foreach (var p in points)
            {
                writer.Write(p.X);
                writer.Write(p.Y);
            }
        }

        public static BattleNavigationMap Read(Stream stream)
        {
            using var input = new BinaryReader(stream, Encoding.UTF8, true);
            long length = stream.Length - stream.Position;
            if (length < 32 || length > MaxFileBytes)
            {
                throw new InvalidDataException("Invalid MNAV size.");
            }
            var bytes = input.ReadBytes((int)length - 8);
            ulong hash = input.ReadUInt64();
            if (hash != Fingerprint(bytes))
            {
                throw new InvalidDataException("MNAV content hash mismatch.");
            }
            using var reader = new BinaryReader(new MemoryStream(bytes, false));
            if (reader.ReadUInt32() != Magic || reader.ReadInt32() != SurfaceVersion || reader.ReadInt32() != AlgorithmVersion
                || reader.ReadInt32() != Precision || reader.ReadInt32() != HalfExtent)
            {
                throw new InvalidDataException("Incompatible MNAV format, navigation algorithm or dimensions.");
            }

            int Count(int limit)
            {
                int n = reader.ReadInt32();
                if (n < 0 || n > limit || n > (reader.BaseStream.Length - reader.BaseStream.Position) / 4)
                {
                    throw new InvalidDataException($"Invalid MNAV count {n}.");
                }
                return n;
            }
            NavPoint[] Points()
            {
                var points = new NavPoint[Count(1000000)];
                for (int i = 0; i < points.Length; ++i)
                {
                    var p = new NavPoint(reader.ReadInt32(), reader.ReadInt32());
                    if (!p.InBounds)
                    {
                        throw new InvalidDataException($"Vertex {p} outside map.");
                    }
                    points[i] = p;
                }
                return points;
            }
            int[] Values()
            {
                var values = new int[Count(MaxFileBytes / 4)];
                for (int i = 0; i < values.Length; ++i)
                {
                    values[i] = reader.ReadInt32();
                }
                return values;
            }

            var contours = new TerrainContour[Count(65536)];
            for (int i = 0; i < contours.Length; ++i)
            {
                contours[i] = new TerrainContour((BattleTerrain)reader.ReadByte(), Points());
            }
            var surfaces = new NavMeshData[Count(64)];
            for (int i = 0; i < surfaces.Length; ++i)
            {
                surfaces[i] = NavMeshData.Load(reader.ReadInt32(), Points(), Values(), Values(), Values(), Values(), Values(), Values());
            }
            if (reader.BaseStream.Position != bytes.Length)
            {
                throw new InvalidDataException("Trailing MNAV payload.");
            }
            return new BattleNavigationMap(contours, surfaces) { ContentHash = hash };
        }
    }
}
