using System;
using System.IO;
using Moba.Client;
using UnityEditor;
using UnityEngine;

namespace Moba.Editor
{
    [CustomEditor(typeof(LaneShape))]
    internal sealed class LaneShapeEditor : UnityEditor.Editor
    {
        internal static void Create()
        {
            var root = GameObject.Find("/Regions");
            if (!root)
            {
                throw new InvalidOperationException("Open Lane first.");
            }
            var go = new GameObject("Wall");
            go.transform.SetParent(root.transform, false);
            go.AddComponent<LaneShape>();
            Undo.RegisterCreatedObjectUndo(go, "Add terrain");
            Selection.activeGameObject = go;
        }

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            void Field(string key) => EditorGUILayout.PropertyField(serializedObject.FindProperty(key), true);
            Field("Kind");
            if (serializedObject.FindProperty("Kind").enumValueIndex == (int)LaneShape.Usage.Wall)
            {
                Field("Style");
            }
            Field("Shape");
            var form = (LaneShape.Form)serializedObject.FindProperty("Shape").enumValueIndex;
            if (form == LaneShape.Form.Rectangle)
            {
                Field("Size");
            }
            else if (form == LaneShape.Form.Circle)
            {
                Field("Radius");
            }
            else
            {
                if (form == LaneShape.Form.Polyline)
                {
                    Field("Width");
                }
                Field("Points");
                EditorGUILayout.HelpBox("拖动顶点移动，点击边中点插入，按住 Shift 点击顶点删除。", MessageType.Info);
            }
            serializedObject.ApplyModifiedProperties();
            try
            {
                foreach (var ring in LaneContour.Extract((LaneShape)target))
                {
                    ring.Quantize();
                }
            }
            catch (InvalidDataException ex)
            {
                EditorGUILayout.HelpBox(ex.Message, MessageType.Error);
            }
        }

        [DrawGizmo(GizmoType.Selected)]
        private static void Draw(LaneShape shape, GizmoType type)
        {
            Gizmos.color = shape.Kind == LaneShape.Usage.Wall ? Color.yellow : Color.cyan;
            try
            {
                foreach (var ring in LaneContour.Extract(shape))
                {
                    var p = ring.vertices;
                    for (int i = 0; i < p.Length; ++i)
                    {
                        Gizmos.DrawLine(World(p[i]), World(p[(i + 1) % p.Length]));
                    }
                }
            }
            catch (InvalidDataException)
            {
                // Inspector reports incomplete contours while the user edits the vertex list.
                Handles.Label(shape.transform.position, "Invalid terrain contour");
            }
        }

        private static Vector3 World(Vector2 p) => new(p.x, 0, p.y);

        private void OnSceneGUI()
        {
            var shape = (LaneShape)target;
            if (shape.Shape != LaneShape.Form.Polygon && shape.Shape != LaneShape.Form.Polyline)
            {
                return;
            }
            var p = shape.Points;
            var t = shape.transform;
            for (int i = 0; i < p.Length; ++i)
            {
                var v = t.TransformPoint(World(p[i]));
                float size = HandleUtility.GetHandleSize(v) * 0.08f;
                if (Event.current.shift)
                {
                    if (!Handles.Button(v, Quaternion.identity, size, size, Handles.DotHandleCap))
                    {
                        continue;
                    }
                    Undo.RecordObject(shape, "Delete terrain point");
                    Array.Copy(p, i + 1, p, i, p.Length - i - 1);
                    Array.Resize(ref shape.Points, p.Length - 1);
                    break;
                }
                EditorGUI.BeginChangeCheck();
                var moved = Handles.Slider2D(v, t.up, t.right, t.forward, size, Handles.DotHandleCap, Vector2.zero);
                if (EditorGUI.EndChangeCheck())
                {
                    Undo.RecordObject(shape, "Move terrain point");
                    var local = t.InverseTransformPoint(moved);
                    p[i] = new Vector2(local.x, local.z);
                    break;
                }
                if (shape.Shape == LaneShape.Form.Polyline && i == p.Length - 1)
                {
                    continue;
                }
                var mid = (p[i] + p[(i + 1) % p.Length]) / 2;
                if (!Handles.Button(t.TransformPoint(World(mid)), Quaternion.identity, size / 2, size, Handles.RectangleHandleCap))
                {
                    continue;
                }
                Undo.RecordObject(shape, "Insert terrain point");
                Array.Resize(ref shape.Points, p.Length + 1);
                Array.Copy(p, i + 1, shape.Points, i + 2, p.Length - i - 1);
                shape.Points[i + 1] = mid;
                break;
            }
        }
    }
}
