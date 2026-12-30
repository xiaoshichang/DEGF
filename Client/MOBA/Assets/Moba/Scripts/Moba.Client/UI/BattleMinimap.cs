using Moba.Battle;
using UnityEngine;
using UnityEngine.UI;

namespace Moba.Client
{
    /// <summary>底图随战斗镜头朝向旋转，英雄、视口和观察输入共用底图局部坐标。</summary>
    internal sealed class BattleMinimap
    {
        // 两端围墙在 X = ±82 米处，留出窄边使英雄贴墙时仍能看到标记。
        private const int Width = 168;
        private const int Height = 40;
        private static readonly Plane Ground = new(Vector3.up, Vector3.zero);
        private readonly RawImage _terrain;
        private readonly float _scale;
        private readonly RectTransform[] _edges = new RectTransform[4];
        private readonly RectTransform[] _heroes = new RectTransform[BattleSeat.Capacity];

        internal BattleMinimap(RectTransform root, BattleNavigationMap map, BattlePresentationEntityViews views)
        {
            // 45° 旋转后，长边与短边在方形视图上各投影原长的 1/√2。
            _scale = root.rect.width * Mathf.Sqrt(2f) / (Width + Height);
            _terrain = new GameObject("Terrain", typeof(RectTransform)).AddComponent<RawImage>();
            _terrain.rectTransform.SetParent(root, false);
            _terrain.rectTransform.sizeDelta = new Vector2(Width, Height) * _scale;
            _terrain.rectTransform.localRotation = Quaternion.Euler(0, 0, BattlePresentationCamera.CameraYaw);
            _terrain.raycastTarget = false;
            _terrain.texture = DrawTerrain(map);
            for (int i = 0; i < _edges.Length; ++i)
            {
                _edges[i] = CreateImage<Image>(_terrain.transform, "Viewport", new Color32(255, 248, 221, 245));
            }
            // 抵消底图旋转。按实际位置允许重叠，本人始终画在最上层。
            for (int slot = 0; slot < _heroes.Length; ++slot)
            {
                var frame = CreateImage<MinimapDisc>(_terrain.transform, $"Hero {slot + 1}", Color.white);
                frame.localRotation = Quaternion.Inverse(_terrain.rectTransform.localRotation);
                frame.sizeDelta = Vector2.one * 14;
                CreateImage<MinimapDisc>(frame, "Icon", Color.white, views.HeroAt(slot).Icon).sizeDelta = Vector2.one * 11;
                _heroes[slot] = frame;
            }
        }

        internal void Highlight(int selected)
        {
            for (int slot = 0; slot < _heroes.Length; ++slot)
            {
                _heroes[slot].GetComponent<MinimapDisc>().color = slot == selected ? new Color32(255, 208, 90, 255)
                    : slot < BattleSeat.TeamSize ? new Color32(82, 201, 255, 255) : new Color32(255, 96, 87, 255);
            }
            _heroes[selected].SetAsLastSibling();
        }

        private static RectTransform CreateImage<T>(Transform parent, string name, Color32 color, Sprite sprite = null) where T : Image
        {
            var image = new GameObject(name, typeof(RectTransform)).AddComponent<T>();
            image.rectTransform.SetParent(parent, false);
            image.color = color;
            image.sprite = sprite;
            image.raycastTarget = false;
            return image.rectTransform;
        }

        private static Texture2D DrawTerrain(BattleNavigationMap map)
        {
            const int pixelsPerMeter = 4;
            const int width = Width * pixelsPerMeter, height = Height * pixelsPerMeter;
            int Coordinate(int pixel, int size) => (2 * pixel + 1 - size) * NavPoint.Scale / (2 * pixelsPerMeter);
            var mesh = map.Surface(map.Radius);
            var pixels = new Color32[width * height];
            for (int y = 0; y < height; ++y)
            {
                for (int x = 0; x < width; ++x)
                {
                    var point = new NavPoint(Coordinate(x, width), Coordinate(y, height));
                    var cell = map.TerrainAt(point);
                    pixels[y * width + x] = (cell & BattleTerrain.Wall) != 0 ? new Color32(11, 24, 39, 255)
                        : mesh.FindTriangle(point) < 0 ? new Color32(22, 49, 62, 255)
                        : (cell & BattleTerrain.Base) != 0 ? (x < width / 2 ? new Color32(35, 135, 191, 255) : new Color32(187, 71, 77, 255))
                        : (cell & BattleTerrain.Lane) != 0 ? new Color32(70, 132, 137, 255)
                        : new Color32(32, 80, 88, 255);
                }
            }
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return texture;
        }

        internal Vector3 WorldPoint(Vector2 screen)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(_terrain.rectTransform, screen, null, out var local);
            return new Vector3(local.x / _scale, 0, local.y / _scale);
        }

        private Vector2 LocalPoint(Vector3 world) => new(world.x * _scale, world.z * _scale);

        internal void Refresh(Camera camera, BattlePresentationEntityViews views)
        {
            for (int slot = 0; slot < _heroes.Length; ++slot)
            {
                var hero = views.HeroAt(slot);
                _heroes[slot].gameObject.SetActive(!hero.Hidden);
                _heroes[slot].anchoredPosition = LocalPoint(hero.Pose.Position);
            }
            // 透视镜头的四角投影为梯形。交给 RectMask2D 裁边，避免逐点限幅改变边线斜率。
            var bottomLeft = Corner(0, 0);
            var bottomRight = Corner(1, 0);
            var topRight = Corner(1, 1);
            var topLeft = Corner(0, 1);
            PlaceEdge(_edges[0], bottomLeft, bottomRight);
            PlaceEdge(_edges[1], bottomRight, topRight);
            PlaceEdge(_edges[2], topRight, topLeft);
            PlaceEdge(_edges[3], topLeft, bottomLeft);

            Vector2 Corner(float x, float y)
            {
                var ray = camera.ViewportPointToRay(new Vector3(x, y, 0));
                Ground.Raycast(ray, out float distance);
                return LocalPoint(ray.GetPoint(distance));
            }
        }

        private static void PlaceEdge(RectTransform edge, Vector2 start, Vector2 end)
        {
            var delta = end - start;
            edge.anchoredPosition = (start + end) * .5f;
            edge.sizeDelta = new Vector2(delta.magnitude + 1, 2);
            edge.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg);
        }

        /// <summary>底图纹理由本局创建，随标记一并释放，触摸区域由面板管理。</summary>
        internal void Dispose()
        {
            _terrain.gameObject.SetActive(false);
            Object.Destroy(_terrain.texture);
            Object.Destroy(_terrain.gameObject);
        }
    }
}
