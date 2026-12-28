using UnityEngine;
using UnityEngine.UI;

namespace Moba.Client
{
    /// <summary>摇杆和能力键共用的圆形底盘。按控件尺寸生成网格，移动摇杆头无需重建。</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    internal sealed class BattleControlGraphic : MaskableGraphic
    {
        internal enum Kind { Stick, Knob, Attack, Skill }
        internal Kind Control;
        private int _cooldownSteps;
        internal void SetCooldown(float fraction)
        {
            int steps = Mathf.CeilToInt(Mathf.Clamp01(fraction) * 64);
            if (_cooldownSteps == steps)
            {
                return;
            }
            _cooldownSteps = steps;
            SetVerticesDirty();
        }

        private bool _highlight;
        internal bool Highlight
        {
            set
            {
                if (_highlight == value)
                {
                    return;
                }
                _highlight = value;
                SetVerticesDirty();
            }
        }

        public override bool Raycast(Vector2 point, Camera camera)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(rectTransform, point, camera, out var local);
            float radius = rectTransform.rect.width * .5f;
            return local.sqrMagnitude <= radius * radius && base.Raycast(point, camera);
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            float r = rectTransform.rect.width * .5f;
            bool stick = Control == Kind.Stick;
            bool knob = Control == Kind.Knob;
            Color32 rim = Control == Kind.Attack ? new Color32(225, 187, 120, 205)
                : new Color32(154, 222, 244, stick ? (byte)145 : (byte)204);
            if (_highlight)
            {
                rim = new Color32(255, 218, 127, 255);
            }
            Ring(mesh, 0, r, _highlight ? new Color32(25, 116, 154, 241) : new Color32(9, 24, 46, stick ? (byte)95 : (byte)186));
            Ring(mesh, r - (_highlight ? 6 : 3), r, rim);
            Ring(mesh, r - 9, r - 8, new Color32(190, 227, 255, 105));
            if (_cooldownSteps > 0)
            {
                Ring(mesh, 0, r - 6, new Color32(2, 8, 24, 205), _cooldownSteps);
            }
            if (knob)
            {
                Ring(mesh, 0, r - 8, new Color32(111, 206, 238, 215));
            }
            if (stick)
            {
                for (int i = 0; i < 4; ++i)
                {
                    var axis = i == 0 ? Vector2.up : i == 1 ? Vector2.left : i == 2 ? Vector2.down : Vector2.right;
                    var side = Vector2.Perpendicular(axis) * 9;
                    int index = mesh.currentVertCount;
                    mesh.AddVert(axis * (r - 12), rim, Vector2.zero);
                    mesh.AddVert(axis * (r - 24) + side, rim, Vector2.zero);
                    mesh.AddVert(axis * (r - 24) - side, rim, Vector2.zero);
                    mesh.AddTriangle(index, index + 1, index + 2);
                }
            }
        }

        private static void Ring(VertexHelper mesh, float inner, float outer, Color32 color, int end = 64)
        {
            const int steps = 64;
            for (int i = 0; i <= end; ++i)
            {
                float angle = Mathf.PI * .5f + i * (2 * Mathf.PI / steps);
                var direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                int index = mesh.currentVertCount;
                mesh.AddVert(direction * inner, color, Vector2.zero);
                mesh.AddVert(direction * outer, color, Vector2.zero);
                if (i > 0)
                {
                    mesh.AddTriangle(index - 2, index - 1, index + 1);
                    if (inner > 0)
                    {
                        mesh.AddTriangle(index - 2, index + 1, index);
                    }
                }
            }
        }
    }
}
