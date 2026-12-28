using System;
using System.Linq;
using Moba.Battle;
using UnityEditor;
using UnityEngine;

namespace Moba.Editor
{
    /// <summary>仅在 Scene 视图绘制。轮廓和导航面始终来自同一份已发布地图或预览。</summary>
    internal sealed class LaneSurfacePreview
    {
        private static readonly Color Wall = new(1f, .31f, .16f);
        private static readonly Color Navigation = new(.12f, .80f, 1f);
        private static readonly Color Clearance = new(.82f, 1f, .2f);
        private Vector3[] _wallFill;
        private readonly Vector3[] _triangle = new Vector3[3];
        private BattleNavigationMap _map;
        private string[] _labels;
        private int _index;
        private NavMeshData _mesh;
        private Vector3 _start = new(16, 0, 0), _target = new(26, 0, 0);
        private NavMeshPathfinder _pathfinder;
        private bool _walls, _edges, _cells, _numbers, _route;
        internal bool IsPreview { get; private set; }

        internal void SetMap(BattleNavigationMap map, bool preview)
        {
            _map = map;
            IsPreview = preview;
            _wallFill = null;
            _labels = map.Surfaces.Select(m => $"{m.RadiusTicks / (decimal)NavPoint.Scale} 米").ToArray();
            if (preview && !(_walls || _edges || _cells || _numbers || _route))
            {
                _cells = _edges = true;
            }
            SelectRadius(Math.Min(_index, _labels.Length - 1));
        }

        private void SelectRadius(int index)
        {
            _index = index;
            _mesh = _map.Surfaces[index];
            _pathfinder = new NavMeshPathfinder(_mesh);
            SceneView.RepaintAll();
        }

        internal void DrawControls()
        {
            EditorGUI.BeginChangeCheck();
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label(IsPreview ? "场景高亮 · 本次预览" : "场景高亮 · 已发布", EditorStyles.boldLabel);
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("清除高亮", EditorStyles.miniButton))
                {
                    _walls = _cells = _edges = _numbers = _route = false;
                    SceneView.RepaintAll();
                }
            }
            Row("墙体", Wall, ref _walls, "可通行边界", Clearance, ref _edges);
            Row("导航网格", Navigation, ref _cells, "三角形编号", Color.white, ref _numbers);
            _route = Toggle(EditorGUILayout.GetControlRect(), "路径与公共边", Color.yellow, _route);
            if (_cells || _edges || _numbers || _route)
            {
                if (_labels.Length > 1)
                {
                    int index = EditorGUILayout.Popup("寻路半径", _index, _labels);
                    if (index != _index)
                    {
                        SelectRadius(index);
                    }
                }
                GUILayout.Label($"半径 {_labels[_index]}    {_mesh.TriangleCount} 个三角形    {_mesh.BoundaryCount} 条边界");
            }
            if (_edges)
            {
                EditorGUILayout.LabelField("黄绿线表示英雄中心能到达的边界，已为寻路半径留出空间。", EditorStyles.wordWrappedMiniLabel);
            }
            if (_route)
            {
                EditorGUILayout.HelpBox("在场景中拖动起点 S 和终点 E。红色表示首次阻挡，黄色为公共边，白色为路径。", MessageType.Info);
            }
            if (EditorGUI.EndChangeCheck())
            {
                SceneView.RepaintAll();
            }
        }

        private static void Row(string left, Color a, ref bool first, string right, Color b, ref bool second)
        {
            var rect = EditorGUILayout.GetControlRect();
            rect.width *= .5f;
            first = Toggle(rect, left, a, first);
            rect.x += rect.width;
            second = Toggle(rect, right, b, second);
        }

        private static bool Toggle(Rect rect, string label, Color color, bool value)
        {
            EditorGUI.DrawRect(new Rect(rect.x, rect.center.y - 5, 10, 10), color);
            rect.xMin += 16;
            return EditorGUI.ToggleLeft(rect, label, value);
        }

        private Vector3[] BuildWallFill()
        {
            var rings = _map.Contours.Where(c => c.Kind == BattleTerrain.Wall).Select(c => c.Points.ToArray()).ToArray();
            if (rings.Length == 0)
            {
                return Array.Empty<Vector3>();
            }
            var triangles = LaneTriangulation.Triangulate(rings, out var points, out _);
            return triangles.Select(i => World(points[i])).ToArray();
        }

        private void DrawWalls()
        {
            var points = _wallFill ??= BuildWallFill();
            Handles.color = new Color(Wall.r, Wall.g, Wall.b, .54f);
            for (int i = 0; i < points.Length; i += 3)
            {
                Array.Copy(points, i, _triangle, 0, 3);
                Handles.DrawAAConvexPolygon(_triangle);
            }
            Handles.color = Wall;
            foreach (var ring in _map.Contours)
            {
                if (ring.Kind != BattleTerrain.Wall)
                {
                    continue;
                }
                var p = ring.Points;
                for (int i = 0; i < p.Count; i++)
                {
                    Handles.DrawLine(World(p[i]), World(p[(i + 1) % p.Count]), 2);
                }
            }
        }

        private static Vector3 World(NavPoint p) => new((float)p.X / NavPoint.Scale, 0.06f, (float)p.Y / NavPoint.Scale);

        private void DrawRoute()
        {
            using var scope = new Handles.DrawingScope(Color.white);
            Vector3 Drag(Vector3 p, string label)
            {
                Handles.Label(p + Vector3.forward * 0.6f, label);
                return Handles.Slider2D(p, Vector3.up, Vector3.right, Vector3.forward,
                    HandleUtility.GetHandleSize(p) * .12f, Handles.DotHandleCap, Vector2.zero);
            }
            NavPoint Point(Vector3 p) => new(Mathf.RoundToInt(p.x * NavPoint.Scale), Mathf.RoundToInt(p.z * NavPoint.Scale));
            _start = Drag(_start, "S");
            _target = Drag(_target, "E");
            if (Event.current.type != EventType.Repaint)
            {
                return;
            }
            var start = Point(_start);
            var target = Point(_target);
            if (!_pathfinder.Query.CanStand(start))
            {
                Handles.Label(_start, "起点不可通行");
                return;
            }
            if (!_pathfinder.Query.TraceSegment(start, target, out var hit))
            {
                Handles.color = Color.red;
                Handles.DrawLine(World(start), World(hit.Position), 3);
                Handles.DrawWireDisc(World(hit.Position), Vector3.up, .2f);
            }
            var path = _pathfinder.FindPath(start, target);
            Handles.color = Color.yellow;
            foreach (int edge in _pathfinder.EntryEdges)
            {
                Handles.DrawLine(World(_mesh.Vertex(edge)), World(_mesh.Vertex(NavMeshData.Next(edge))), 2);
            }
            Handles.color = Color.white;
            var previous = World(start);
            foreach (var corner in path)
            {
                var next = World(new NavPoint(corner));
                Handles.DrawLine(previous, next, 4);
                Handles.DrawWireDisc(next, Vector3.up, .1f);
                previous = next;
            }
        }

        internal void Draw()
        {
            using var scope = new Handles.DrawingScope(Color.white);
            if (Event.current.type == EventType.Repaint)
            {
                if (_walls)
                {
                    DrawWalls();
                }
                if (_cells || _numbers)
                {
                    DrawMesh();
                }
                if (_edges)
                {
                    Handles.color = Clearance;
                    for (int i = 0; i < _mesh.BoundaryCount; ++i)
                    {
                        int e = _mesh.Boundary(i);
                        Handles.DrawLine(World(_mesh.Vertex(e)), World(_mesh.Vertex(NavMeshData.Next(e))), 3);
                    }
                }
            }
            if (_route)
            {
                DrawRoute();
            }
        }

        private void DrawMesh()
        {
            for (int i = 0; i < _mesh.TriangleCount; ++i)
            {
                int edge = 3 * i;
                for (int j = 0; j < 3; ++j)
                {
                    _triangle[j] = World(_mesh.Vertex(edge + j));
                }
                if (_cells)
                {
                    int region = _mesh.Region(i);
                    Color color = region == 0 ? Navigation : Color.HSVToRGB((.52f + region * .618f) % 1, .72f, 1);
                    Handles.color = new Color(color.r, color.g, color.b, .23f);
                    Handles.DrawAAConvexPolygon(_triangle);
                    Handles.color = color;
                    for (int j = 0; j < 3; ++j)
                    {
                        if (_mesh.Across(edge + j) < edge)
                        {
                            Handles.DrawLine(_triangle[j], _triangle[(j + 1) % 3]);
                        }
                    }
                }
                if (_numbers)
                {
                    Handles.color = Color.white;
                    Handles.Label((_triangle[0] + _triangle[1] + _triangle[2]) / 3, i.ToString());
                }
            }
        }
    }
}
