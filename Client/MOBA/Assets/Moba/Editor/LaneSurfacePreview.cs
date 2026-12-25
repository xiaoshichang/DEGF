using Moba.Battle;
using UnityEditor;
using UnityEngine;

namespace Moba.Editor
{
    /// <summary>显示本次编辑几何的离线计算结果，不覆盖正式地图。</summary>
    internal sealed class LaneSurfacePreview : EditorWindow
    {
        private LanePolygons _terrain;
        private NavMeshData _mesh;
        private bool _walls = true, _edges = true, _cells = true, _numbers;

        [MenuItem("MOBA/Lane/Preview Contours and Mesh")]
        private static void Preview() => LaneBaker.Execute(true);

        internal static void Display(LanePolygons terrain, NavMeshData mesh)
        {
            var window = GetWindow<LaneSurfacePreview>("Lane geometry");
            window._terrain = terrain;
            window._mesh = mesh;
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
            GUILayout.Label($"{_mesh.TriangleCount} triangles / {_mesh.BoundaryCount} boundary edges");
            EditorGUI.BeginChangeCheck();
            _walls = EditorGUILayout.Toggle("Terrain", _walls);
            _edges = EditorGUILayout.Toggle("Clearance", _edges);
            _cells = EditorGUILayout.Toggle("Regions / triangles", _cells);
            _numbers = EditorGUILayout.Toggle("Triangle IDs", _numbers);
            if (EditorGUI.EndChangeCheck()) SceneView.RepaintAll();
        }

        private static Vector3 World(NavPoint p) => new((float)p.X / NavPoint.Scale, 0.06f, (float)p.Y / NavPoint.Scale);

        private void Draw(SceneView view)
        {
            if (_mesh == null || Event.current.type != EventType.Repaint) return;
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
