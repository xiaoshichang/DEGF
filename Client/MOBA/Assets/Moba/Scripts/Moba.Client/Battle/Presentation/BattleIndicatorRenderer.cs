using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Moba.Client
{
    /// <summary>地面图形与技能光带共用动态网格和顶点缓冲。地面图形沿 XZ 平面，空中光带保留高度。</summary>
    internal sealed class BattleIndicatorRenderer
    {
        private readonly Mesh _mesh;
        private readonly MeshRenderer _renderer;
        private readonly List<Vector3> _vertices = new(2048);
        private readonly List<Color32> _colors = new(2048);
        private readonly List<int> _indices = new(6144);

        internal BattleIndicatorRenderer(BattleSceneView scene)
        {
            var material = scene.Load<Material>(BattleSceneView.MapFolder + "BattleIndicator.mat");
            _mesh = new Mesh { name = "Ability indicators" };
            var go = new GameObject("Ability indicators");
            go.transform.SetParent(scene.Root, true);
            go.transform.position = Vector3.up * .065f;
            _mesh.MarkDynamic();
            go.AddComponent<MeshFilter>().sharedMesh = _mesh;
            _renderer = go.AddComponent<MeshRenderer>();
            _renderer.sharedMaterial = material;
            _renderer.shadowCastingMode = ShadowCastingMode.Off;
            _renderer.receiveShadows = false;
            _renderer.enabled = false;
        }

        internal void Submit()
        {
            _renderer.enabled = _vertices.Count != 0;
            if (!_renderer.enabled) return;
            _mesh.Clear();
            _mesh.SetVertices(_vertices);
            _mesh.SetColors(_colors);
            _mesh.SetTriangles(_indices, 0);
            _vertices.Clear();
            _colors.Clear();
            _indices.Clear();
        }

        internal void UnInit() => Object.Destroy(_mesh);

        private void Vertex(Vector3 p, Color color)
        {
            _vertices.Add(p);
            _colors.Add(color);
        }

        private void Triangle(int a, int b, int c)
        {
            _indices.Add(a);
            _indices.Add(b);
            _indices.Add(c);
        }

        private void Strip()
        {
            int i = _vertices.Count - 4;
            Triangle(i, i + 1, i + 2);
            Triangle(i + 1, i + 3, i + 2);
        }

        internal static Vector3 Right(Vector3 d) => new(d.z, 0, -d.x);
        internal static Color Fade(Color c, float alpha) => new(c.r, c.g, c.b, c.a * alpha);

        internal void Line(Vector3 a, Vector3 b, float width, Color color)
        {
            var side = Right((b - a).normalized) * (width * .5f);
            Vertex(a - side, color);
            Vertex(a + side, color);
            Vertex(b - side, color);
            Vertex(b + side, color);
            Strip();
        }

        // 尾部收尖并淡出，内层亮芯与外层色带在同一次提交中绘制。
        internal void Streak(Vector3 tail, Vector3 head, float width, Color color)
        {
            var side = Right(head - tail).normalized * (width * .5f);
            Ribbon(tail, head, side * 1.65f, Fade(color, .32f));
            Ribbon(tail, head, side, color);
            Ribbon(tail, head, side * .36f, Color.Lerp(color, new Color(1, 1, 1, color.a), .85f));
        }

        private void Ribbon(Vector3 tail, Vector3 head, Vector3 side, Color color)
        {
            Vertex(tail - side * .16f, Fade(color, 0));
            Vertex(tail + side * .16f, Fade(color, 0));
            Vertex(head - side, color);
            Vertex(head + side, color);
            Strip();
        }

        internal void Dashes(Vector3 a, Vector3 b, Color color)
        {
            var delta = b - a;
            int count = Mathf.Clamp(Mathf.CeilToInt(delta.magnitude / .65f), 1, 64);
            var step = delta / count;
            for (int i = 0; i < count; i++) Line(a + step * i, a + step * (i + .6f), .075f, color);
        }

        internal void Tip(Vector3 end, Vector3 direction, float size, Color color)
        {
            var side = Right(direction) * (size * .68f);
            var back = end - direction * size;
            int i = _vertices.Count;
            Vertex(end, color);
            Vertex(back + side, color);
            Vertex(back - side, color);
            Triangle(i, i + 1, i + 2);
        }

        internal void Arrow(Vector3 a, Vector3 b, Color color)
        {
            var d = (b - a).normalized;
            float size = Mathf.Min(.65f, (b - a).magnitude * .4f);
            Line(a, b - d * size, .13f, color);
            Tip(b, d, size, color);
        }

        // 从扇形左边缘开始，复用相邻的两点。实心区域共用一个圆心。
        internal void Arc(Vector3 center, Vector3 forward, float angle, float inner, float outer, Color color, bool dashed = false)
        {
            int steps = Mathf.Clamp(Mathf.CeilToInt(outer * angle * Mathf.Deg2Rad / .38f), 32, 128);
            float radians = angle * Mathf.Deg2Rad;
            float sin = Mathf.Sin(radians / steps), cos = Mathf.Cos(radians / steps);
            var d = forward * Mathf.Cos(radians * .5f) - Right(forward) * Mathf.Sin(radians * .5f);
            int start = _vertices.Count;
            if (inner <= 0) Vertex(center, color);
            for (int i = 0; i <= steps; i++)
            {
                if (inner > 0) Vertex(center + d * inner, color);
                Vertex(center + d * outer, color);
                if (i > 0 && (!dashed || (i - 1) % 4 < 2))
                {
                    if (inner > 0) Strip();
                    else Triangle(start, start + i, start + i + 1);
                }
                d = d * cos + Right(d) * sin;
            }
        }

        internal void Ring(Vector3 p, float radius, Color color, float width = .085f, bool dashed = false) =>
            Arc(p, Vector3.forward, 360, radius - width, radius, color, dashed);

        internal void Cross(Vector3 p, Color color, bool invalid = false)
        {
            var d = invalid ? new Vector3(.27f, 0, .27f) : Vector3.forward * .28f;
            Line(p - d, p + d, .09f, color);
            Line(p - Right(d), p + Right(d), .09f, color);
        }
    }
}
