using System.Linq;
using Moba.Battle;
using UnityEditor;
using UnityEngine;

namespace Moba.Editor
{
    /// <summary>显示本次编辑几何的离线计算结果，不覆盖正式地图。</summary>
    internal sealed class LaneSurfacePreview : EditorWindow
    {
        private LanePolygons _terrain;
        private NavMeshData[] _meshes;
        private string[] _labels;
        private int _index;
        private NavMeshData _mesh;
        private Vector3 _start = new(16, 0, 0), _target = new(26, 0, 0);
        private bool _route;
        private NavMeshPathfinder _pathfinder;
        private bool _walls = true, _edges = true, _cells = true, _numbers;

        [MenuItem("MOBA/Lane/Preview Contours and Mesh")]
        private static void Preview() => LaneBaker.Execute(true);

        internal static void Display(LanePolygons terrain, NavMeshData[] meshes)
        {
            var window = GetWindow<LaneSurfacePreview>("Lane geometry");
            window._terrain = terrain;
            window._meshes = meshes;
            window._labels = meshes.Select(m => $"{m.RadiusTicks / (decimal)NavPoint.Scale} m").ToArray();
            window.SelectRadius(0);
        }

        private void SelectRadius(int index)
        {
            _index = index;
            _mesh = _meshes[index];
            _pathfinder = new NavMeshPathfinder(_mesh);
            SceneView.RepaintAll();
        }

        private void OnEnable() => SceneView.duringSceneGui += Draw;
        private void OnDisable()
        {
            SceneView.duringSceneGui -= Draw;
            SceneView.RepaintAll();
        }

        private void OnGUI()
        {
            if (GUILayout.Button("Refresh from active Lane")) Preview();
            if (_mesh == null) return;
            int index = EditorGUILayout.Popup("Radius", _index, _labels);
            if (index != _index) SelectRadius(index);
            GUILayout.Label($"{_mesh.TriangleCount} triangles / {_mesh.BoundaryCount} boundary edges");
            EditorGUI.BeginChangeCheck();
            _walls = EditorGUILayout.Toggle("Terrain", _walls);
            _edges = EditorGUILayout.Toggle("Clearance", _edges);
            _cells = EditorGUILayout.Toggle("Regions / triangles", _cells);
            _numbers = EditorGUILayout.Toggle("Triangle IDs", _numbers);
            _route = EditorGUILayout.Toggle("Route / portals", _route);
            if (_route)
                EditorGUILayout.HelpBox("Drag S and E in Scene. Red is the first hit, yellow shows portals and white the route.", MessageType.Info);
            if (EditorGUI.EndChangeCheck()) SceneView.RepaintAll();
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
            if (Event.current.type != EventType.Repaint) return;
            var start = Point(_start);
            var target = Point(_target);
            if (!_pathfinder.Query.CanStand(start))
            {
                Handles.Label(_start, "Blocked");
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
                Handles.DrawLine(World(_mesh.Vertex(edge)), World(_mesh.Vertex(NavMeshData.Next(edge))), 2);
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

        private void Draw(SceneView view)
        {
            if (_mesh == null) return;
            if (_route) DrawRoute();
            if (Event.current.type != EventType.Repaint) return;
            using var scope = new Handles.DrawingScope(Color.white);
            if (_cells || _numbers)
            {
                for (int i = 0; i < _mesh.TriangleCount; ++i)
                {
                    var a = World(_mesh.Vertex(3 * i));
                    var b = World(_mesh.Vertex(3 * i + 1));
                    var c = World(_mesh.Vertex(3 * i + 2));
                    if (_cells)
                    {
                        Handles.color = Color.HSVToRGB((0.52f + _mesh.Region(i) * 0.618f) % 1, 0.72f, 1);
                        Handles.DrawLine(a, b);
                        Handles.DrawLine(b, c);
                        Handles.DrawLine(c, a);
                    }
                    if (_numbers) Handles.Label((a + b + c) / 3, i.ToString());
                }
            }
            if (_walls)
            {
                Handles.color = Color.yellow;
                foreach (var ring in _terrain.Walls)
                    for (int i = 0; i < ring.Length; ++i)
                        Handles.DrawLine(World(ring[i]), World(ring[(i + 1) % ring.Length]), 3);
            }
            if (_edges)
            {
                Handles.color = Color.green;
                for (int i = 0; i < _mesh.BoundaryCount; ++i)
                {
                    int e = _mesh.Boundary(i);
                    Handles.DrawLine(World(_mesh.Vertex(e)), World(_mesh.Vertex(NavMeshData.Next(e))), 3);
                }
            }
        }
    }
}
