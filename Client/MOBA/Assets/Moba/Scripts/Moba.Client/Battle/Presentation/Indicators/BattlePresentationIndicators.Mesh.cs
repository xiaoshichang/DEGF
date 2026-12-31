using System.Collections.Generic;
using Moba.Battle;
using UnityEngine;

namespace Moba.Client
{
    internal sealed partial class BattlePresentationIndicators
    {
        private readonly Mesh _mesh;
        private readonly MeshRenderer _renderer;
        private readonly List<Vector3> _vertices = new(2048);
        private readonly List<Color32> _colors = new(2048);
        private readonly List<int> _indices = new(6144);

        internal void Submit(in BattleWorldState world)
        {
            // Cue 已经处理本帧隐身与显形，观战和回放也遵循同一套可见性。
            for (int i = 0; i < _entities.HeroCount; i++)
            {
                MarkUnit(_entities.HeroAt(i));
            }
            for (int i = 0; i < _entities.Summons.Count; i++)
            {
                MarkUnit(_entities.Summons[i]);
            }
            for (int i = 0; i < world.LinkCount; ++i)
            {
                var link = world.LinkAt(i);
                if (!_entities.TryView(new BattleEntityId(link.First), out var first) ||
                    !_entities.TryView(new BattleEntityId(link.Second), out var second) ||
                    !first.Root.gameObject.activeSelf || !second.Root.gameObject.activeSelf) continue;
                var a = first.Pose.Position;
                var b = second.Pose.Position;
                var glow = new Color(1f, .14f, .66f, .45f);
                Line(a, b, .20f, glow);
                Line(a, b, .065f, new Color(1f, .72f, .96f));
                Ring(a, .88f, glow, .08f);
                Ring(b, .88f, glow, .08f);
            }
            _renderer.enabled = _vertices.Count != 0;
            if (!_renderer.enabled)
            {
                return;
            }
            _mesh.Clear();
            _mesh.SetVertices(_vertices);
            _mesh.SetColors(_colors);
            _mesh.SetTriangles(_indices, 0);
            _vertices.Clear();
            _colors.Clear();
            _indices.Clear();
        }

        private void MarkUnit(BattlePresentationUnitView unit)
        {
            if (!unit.Root.gameObject.activeSelf) return;
            var p = unit.Pose.Position;
            float scale = unit.Pose.Scale;
            Ring(p, .63f * scale, unit.TeamId == 1 ? Aim : Enemy, .09f * scale);
            if (unit == _entities.LocalHero)
            {
                Ring(p, .77f * scale, Highlight, .085f * scale);
            }
        }

        private void Vertex(Vector3 p, Color color)
        {
            _vertices.Add(new Vector3(p.x, 0, p.z));
            _colors.Add(color);
        }

        private void Triangle(int a, int b, int c)
        {
            _indices.Add(a);
            _indices.Add(b);
            _indices.Add(c);
        }

        private void AddQuad()
        {
            int i = _vertices.Count - 4;
            Triangle(i, i + 1, i + 2);
            Triangle(i + 1, i + 3, i + 2);
        }

        private static Vector3 Right(Vector3 d) => new(d.z, 0, -d.x);
        private static Color Fade(Color c, float alpha) => new(c.r, c.g, c.b, c.a * alpha);

        private void Line(Vector3 a, Vector3 b, float width, Color color)
        {
            var side = Right((b - a).normalized) * (width * .5f);
            Vertex(a - side, color);
            Vertex(a + side, color);
            Vertex(b - side, color);
            Vertex(b + side, color);
            AddQuad();
        }

        private void Dashes(Vector3 a, Vector3 b, Color color)
        {
            var delta = b - a;
            int count = Mathf.Clamp(Mathf.CeilToInt(delta.magnitude / .65f), 1, 64);
            var step = delta / count;
            for (int i = 0; i < count; i++)
            {
                Line(a + step * i, a + step * (i + .6f), .075f, color);
            }
        }

        private void Tip(Vector3 end, Vector3 direction, float size, Color color)
        {
            var side = Right(direction) * (size * .68f);
            var back = end - direction * size;
            var ridge = Vector3.Lerp(back, end, .22f);
            var light = Color.Lerp(color, Color.white, .38f);
            light.a = color.a;
            int i = _vertices.Count;
            Vertex(end, color);
            Vertex(back + side, color);
            Vertex(ridge, color);
            Triangle(i, i + 1, i + 2);
            Vertex(end, light);
            Vertex(ridge, light);
            Vertex(back - side, light);
            Triangle(i + 3, i + 4, i + 5);
        }

        private void Arrow(Vector3 a, Vector3 b, Color color)
        {
            var d = (b - a).normalized;
            float size = Mathf.Min(.65f, (b - a).magnitude * .4f);
            Line(a, b - d * (size * .78f), .13f, color);
            Tip(b, d, size, color);
        }

        // 从扇形左边缘开始，复用相邻的两点。实心区域共用一个圆心。
        private void Arc(Vector3 center, Vector3 forward, float angle, float inner, float outer, Color color, bool dashed = false)
        {
            // 小标记保留折角，长射程外沿按长度细分。虚线在闭合处对齐。
            int steps = Mathf.Clamp(Mathf.CeilToInt(outer * angle * Mathf.Deg2Rad / 2.6f) * 4, 16, 128);
            float radians = angle * Mathf.Deg2Rad;
            float sin = Mathf.Sin(radians / steps), cos = Mathf.Cos(radians / steps);
            var d = forward * Mathf.Cos(radians * .5f) - Right(forward) * Mathf.Sin(radians * .5f);
            int start = _vertices.Count;
            if (inner <= 0)
            {
                Vertex(center, color);
            }
            for (int i = 0; i <= steps; i++)
            {
                if (inner > 0)
                {
                    Vertex(center + d * inner, color);
                }
                Vertex(center + d * outer, color);
                if (i > 0 && (!dashed || (i - 1) % 4 < 2))
                {
                    if (inner > 0)
                    {
                        AddQuad();
                    }
                    else
                    {
                        Triangle(start, start + i, start + i + 1);
                    }
                }
                d = d * cos + Right(d) * sin;
            }
        }

        private void Ring(Vector3 p, float radius, Color color, float width = .095f, bool dashed = false)
        {
            // 暗边向内收，外沿仍落在原半径上。
            var shade = new Color(color.r * .23f, color.g * .23f, color.b * .3f, color.a);
            Arc(p, Vector3.forward, 360, radius - width, radius, shade, dashed);
            Arc(p, Vector3.forward, 360, radius - width * .68f, radius, color, dashed);
        }

        private void Cross(Vector3 p, Color color, bool invalid = false)
        {
            var d = invalid ? new Vector3(.27f, 0, .27f) : Vector3.forward * .28f;
            Line(p - d, p + d, .09f, color);
            Line(p - Right(d), p + Right(d), .09f, color);
        }
    }
}
