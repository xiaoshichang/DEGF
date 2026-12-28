using System.Collections.Generic;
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

        internal void Submit()
        {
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
            int i = _vertices.Count;
            Vertex(end, color);
            Vertex(back + side, color);
            Vertex(back - side, color);
            Triangle(i, i + 1, i + 2);
        }

        private void Arrow(Vector3 a, Vector3 b, Color color)
        {
            var d = (b - a).normalized;
            float size = Mathf.Min(.65f, (b - a).magnitude * .4f);
            Line(a, b - d * size, .13f, color);
            Tip(b, d, size, color);
        }

        // 从扇形左边缘开始，复用相邻的两点。实心区域共用一个圆心。
        private void Arc(Vector3 center, Vector3 forward, float angle, float inner, float outer, Color color, bool dashed = false)
        {
            int steps = Mathf.Clamp(Mathf.CeilToInt(outer * angle * Mathf.Deg2Rad / .38f), 32, 128);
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

        private void Ring(Vector3 p, float radius, Color color, float width = .085f, bool dashed = false) =>
            Arc(p, Vector3.forward, 360, radius - width, radius, color, dashed);

        private void Cross(Vector3 p, Color color, bool invalid = false)
        {
            var d = invalid ? new Vector3(.27f, 0, .27f) : Vector3.forward * .28f;
            Line(p - d, p + d, .09f, color);
            Line(p - Right(d), p + Right(d), .09f, color);
        }
    }
}
