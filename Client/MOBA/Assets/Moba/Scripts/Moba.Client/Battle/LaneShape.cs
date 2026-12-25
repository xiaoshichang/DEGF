#if UNITY_EDITOR
using UnityEngine;

namespace Moba.Client
{
    /// <summary>仅用于 Lane 编辑场景。顶点在局部 XZ 平面定义，随完整世界变换投影。</summary>
    [DisallowMultipleComponent]
    public sealed class LaneShape : MonoBehaviour
    {
        public enum Usage { Wall, Lane, Base, Boundary }
        public enum Form { Rectangle, Circle, Polygon, Polyline }

        public enum Dressing { Rubble, Fortification, Signal, Camp, Rim }

        public Usage Kind;
        public Dressing Style;
        public Form Shape;
        public Vector2 Size = new(4, 2);
        public float Radius = 1;
        public float Width = 1;
        public Vector2[] Points = { new(-2, -1), new(2, -1), new(2, 1), new(-2, 1) };
    }
}
#endif
