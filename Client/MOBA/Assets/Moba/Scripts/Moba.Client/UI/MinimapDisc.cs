using UnityEngine;
using UnityEngine.Sprites;
using UnityEngine.UI;

namespace Moba.Client
{
    /// <summary>小地图的阵营底色和头像共用圆形网格，只采样头像内切圆内的区域。</summary>
    internal sealed class MinimapDisc : Image
    {
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            const int segments = 32;
            mesh.Clear();
            var rect = rectTransform.rect;
            float radius = rect.width * .5f;
            var uv = sprite != null ? DataUtility.GetOuterUV(sprite) : Vector4.zero;
            var uvCenter = new Vector2(uv.x + uv.z, uv.y + uv.w) * .5f;
            var uvRadius = new Vector2(uv.z - uv.x, uv.w - uv.y) * .5f;
            mesh.AddVert(rect.center, color, uvCenter);
            for (int i = 0; i < segments; ++i)
            {
                float angle = i * (2 * Mathf.PI / segments);
                var direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                mesh.AddVert(rect.center + direction * radius, color, uvCenter + direction * uvRadius);
            }
            for (int i = 0; i < segments; ++i)
            {
                mesh.AddTriangle(0, (i + 1) % segments + 1, i + 1);
            }
        }
    }
}
