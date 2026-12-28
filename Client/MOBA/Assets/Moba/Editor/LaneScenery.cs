using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Moba.Battle;
using Moba.Client;
using Moba.Share.Data;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Moba.Editor
{
    /// <summary>按原始轮廓铺设低矮工事。布景单独使用固定随机流，不参与战斗判定。</summary>
    internal sealed class LaneScenery
    {
        private const string Art = LaneBaker.Folder + "Battlefield/";
        private const string Common = "Assets/Moba/Asb/Character/Common/";
        private readonly Transform _root;
        private readonly System.Random _random = new(71);
        private readonly Dictionary<string, GameObject> _models = new();
        private readonly Material _atlas = Asset<Material>(Common + "Kingdom_01_A.mat");
        private readonly Material _ash = Asset<Material>(Art + "Ash.mat");
        private readonly List<(Vector3 center, float size)> _scars = new();
        private readonly Material _brick = Asset<Material>(Art + "Masonry.mat");
        private readonly Material _blue = Asset<Material>(LaneBaker.Folder + "Dawn.mat");
        private readonly Material _red = Asset<Material>(LaneBaker.Folder + "Dusk.mat");
        private const string Pile = "SM_Bld_Castle_DestroyedWall_RubblePile_01";
        private const string Block = "SM_Bld_Castle_DestroyedWall_RubbleBlock_01";
        private const string Stakes = "SM_Prop_Spike_Fortification_01";
        private const string Banner = "SM_Prop_Battle_Banner_01";
        private const string Arrows = "SM_Prop_Arrow_Group_01";
        private const string Crater = "SM_Env_Ground_Crater_01";
        private const string Brazier = "SM_Prop_Camp_Brazier_01";

        internal LaneScenery(Transform root) => _root = root;
        internal Mesh FoundationMesh { get; private set; }

        private static T Asset<T>(string path) where T : Object
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            return asset ? asset : throw new FileNotFoundException($"Missing Lane asset {path}.");
        }

        private float Roll(float min, float max) => min + (float)_random.NextDouble() * (max - min);
        private static Vector3 Ground(Vector2 p, float height = 0) => new(p.x, height, p.y);
        private static Vector3 Point(NavPoint p) => new((float)p.X / NavPoint.Scale, 0, (float)p.Y / NavPoint.Scale);

        private GameObject Prop(string name, Vector3 position, float yaw, Vector3 scale, Material mat = null)
        {
            if (!_models.TryGetValue(name, out var source))
            {
                _models[name] = source = Asset<GameObject>(Art + name + ".fbx");
            }
            var item = Object.Instantiate(source, _root);
            item.name = name;
            item.transform.SetPositionAndRotation(position, Quaternion.Euler(0, yaw, 0));
            item.transform.localScale = scale;
            foreach (var renderer in item.GetComponentsInChildren<Renderer>())
            {
                renderer.sharedMaterial = mat ? mat : name == Block || name == Pile ? _brick : _atlas;
            }
            return item;
        }

        private void Piece(PrimitiveType type, Material mat, Vector3 position, Vector3 scale)
        {
            var go = GameObject.CreatePrimitive(type);
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.GetComponent<Renderer>().sharedMaterial = mat;
            go.name = mat.name;
            go.transform.SetParent(_root, false);
            go.transform.localPosition = position;
            go.transform.localScale = scale;
        }

        public void Build(List<LaneContour> contours, LanePolygons polygons, LaneBakeReport report)
        {
            Piece(PrimitiveType.Plane, Asset<Material>(LaneBaker.Folder + "Riverstone.mat"), Vector3.zero, Vector3.one * 20);

            foreach (var contour in contours)
            {
                if (contour.usage != LaneShape.Usage.Wall)
                {
                    continue;
                }
                var points = contour.vertices;
                var center = points.Aggregate(Vector2.zero, (sum, p) => sum + p) / points.Length;
                switch (contour.style)
                {
                    case LaneShape.Dressing.Rim:
                        Rim(points);
                        break;
                    case LaneShape.Dressing.Camp:
                        Camp(Ground(center));
                        break;
                    case LaneShape.Dressing.Signal:
                        Beacon(Ground(center));
                        break;
                    default:
                        Barricade(points, contour.style == LaneShape.Dressing.Fortification);
                        break;
                }
            }
            foreach (int side in new[] { -1, 1 })
            {
                foreach (var pos in new[] { new Vector2(2.7f, -4.2f), new Vector2(9, 3), new Vector2(17, -2.3f),
                    new Vector2(25.6f, 1.7f), new Vector2(41, 3.2f), new Vector2(53, -3) })
                {
                    var p = Ground(pos * side);
                    float size = Roll(.68f, 1.15f);
                    _scars.Add((p, size));
                    Prop(Crater, p - Vector3.up * .047f, Roll(0, 360), new Vector3(size, .39f, .83f * size), _ash);
                    Prop(Arrows, p + new Vector3(.34f, 0, .2f), Roll(0, 360), Vector3.one * .7f);
                    Prop(Block, p - new Vector3(.55f, 0, .17f), Roll(0, 360), Vector3.one * .48f);
                }
            }
            FoundationMesh = Foundation(polygons.Walls);
            var renderers = _root.GetComponentsInChildren<Renderer>(true);
            foreach (var renderer in renderers)
            {
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                if (renderer.sharedMaterials.Any(m => !m || !m.shader) || !renderer.GetComponent<MeshFilter>()?.sharedMesh)
                {
                    throw new InvalidDataException($"Missing material or geometry for {renderer.name}.");
                }
            }
            report.Detail("scenery.txt", renderers.Select((r, i) =>
                $"{i} {r.name} {r.bounds} {AssetDatabase.GetAssetPath(r.sharedMaterial)} {AssetDatabase.GetAssetPath(r.GetComponent<MeshFilter>().sharedMesh)}"));
            CheckHeights(renderers, report);
        }

        // 压暗合并后的实体范围，保留原有石板、草地纹理和边缘阴影。
        private Mesh Foundation(NavPoint[][] walls)
        {
            var mesh = new Mesh { name = "Lane foundations" };
            if (walls.Length == 0)
            {
                return mesh;
            }
            var top = LaneTriangulation.Triangulate(walls, out var points, out _);
            var vertices = points.Select(p => Point(p) + Vector3.up * .009f).ToList();
            var colors = Enumerable.Repeat(new Color(.048f, .027f, .014f, .58f), vertices.Count).ToList();
            var dust = top.Reverse().ToList();
            // 边界和弹坑的接触阴影烘进同一个网格，不需要静态实时投影。
            void Patch(Vector3 center, float radius, Color tint, bool ragged)
            {
                center.y = .013f;
                int first = vertices.Count;
                vertices.Add(center);
                colors.Add(tint);
                for (int j = 0; j < 12; ++j)
                {
                    float a = 2 * Mathf.PI * j / 12;
                    float r = radius * (ragged ? Roll(.75f, 1.23f) : 1);
                    vertices.Add(center + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * r);
                    colors.Add(new Color(tint.r, tint.g, tint.b, 0));
                    dust.AddRange(new[] { first, first + 1 + j, first + 1 + (j + 1) % 12 });
                }
            }
            foreach (var wall in walls)
            {
                for (int i = 0; i < wall.Length; ++i)
                {
                    var a = Point(wall[i]);
                    var b = Point(wall[(i + 1) % wall.Length]);
                    int n = Mathf.Max(1, Mathf.RoundToInt(Vector3.Distance(a, b) / .55f));
                    for (int j = 0; j < n; ++j)
                    {
                        Patch(Vector3.Lerp(a, b, j / (float)n), .82f, new Color(.105f, .06f, .035f, .34f), false);
                    }
                }
            }
            foreach (var scar in _scars)
            {
                Patch(scar.center, 1.85f * scar.size, new Color(.105f, .042f, .014f, .87f), true);
                Patch(scar.center, .87f * scar.size, new Color(.025f, .012f, .008f, .8f), true);
                for (int j = 0; j < 15; ++j)
                {
                    var p = scar.center + new Vector3(Roll(-1.35f, 1.35f), 0, Roll(-1.35f, 1.35f));
                    Patch(p, Roll(.09f, .45f), new Color(.13f, .049f, .021f, .67f), true);
                }
            }
            mesh.indexFormat = vertices.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.SetVertices(vertices);
            mesh.SetColors(colors);
            mesh.SetTriangles(dust, 0);
            var go = new GameObject("Fortification footprint", typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(_root, false);
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            go.GetComponent<MeshRenderer>().sharedMaterial = Asset<Material>(Art + "Dust.mat");
            return mesh;
        }

        private void Barricade(Vector2[] points, bool timber)
        {
            float area = 0;
            for (int i = 0; i < points.Length; ++i)
            {
                Vector2 p = points[i], q = points[(i + 1) % points.Length];
                area += p.x * q.y - p.y * q.x;
            }
            float carry = 0;
            for (int i = 0; i < points.Length; ++i)
            {
                Vector2 a = points[i], b = points[(i + 1) % points.Length];
                Vector2 unit = (b - a).normalized;
                Vector2 inside = Vector2.Perpendicular(unit) * Mathf.Sign(area);
                float length = (b - a).magnitude;
                float yaw = -Mathf.Atan2(unit.y, unit.x) * Mathf.Rad2Deg;
                bool shortEdge = length < 1;
                int count = Mathf.Max(1, Mathf.RoundToInt(length / (timber ? 1.6f : 1.08f)));
                for (int j = 0; j < count; ++j)
                {
                    if (shortEdge && carry > 0)
                    {
                        break;
                    }
                    Vector2 p = a + (b - a) * ((j + .5f) / count);
                    if (timber)
                    {
                        Prop(Stakes, Ground(p + inside * .65f, .44f), yaw + 90, new Vector3(1, .8f, 1));
                    }
                    else
                    {
                        float h = Roll(.65f, 1.3f);
                        Prop(Block, Ground(p + inside * .27f, h * .28f), yaw + Roll(-6, 6),
                            new Vector3(shortEdge ? 1 : length / count * 1.25f, h, 1.35f), (j + i) % 3 == 0 ? _ash : _brick);
                        if (_random.Next(3) == 0)
                        {
                            Prop(Block, Ground(p + inside * .31f, h * .51f + .17f),
                                yaw + Roll(-10, 10), new Vector3(1.04f, .55f, 1.1f));
                        }
                    }
                    if (j % 3 == 0)
                    {
                        Prop("SM_Env_Rock_03", Ground(p + inside * .62f, .23f), Roll(0, 360), new Vector3(2, 1.35f, 2.2f));
                    }
                    if (!shortEdge && j % 4 == 1)
                    {
                        var rotation = Quaternion.Euler(0, yaw, 0);
                        var center = Ground(p + inside * 1.25f, .06f);
                        Prop(Pile, center + rotation * Vector3.forward * .87f, yaw, new Vector3(.64f, .49f, .56f), _ash);
                        Prop(Arrows, center + Vector3.up * .29f, Roll(0, 360), Vector3.one * .75f);
                    }
                }
                carry = shortEdge ? (carry > 0 ? carry - length : .55f) : 0;
            }
        }

        private void Beacon(Vector3 center)
        {
            var accent = center.x < 0 ? _blue : _red;
            for (int i = 0; i < 7; ++i)
            {
                var rot = Quaternion.Euler(0, i * (360f / 7), 0);
                Prop(Block, center + rot * Vector3.forward * .75f + Vector3.up * .18f,
                    rot.eulerAngles.y, new Vector3(.82f, .58f, .82f));
            }
            Prop(Brazier, center + Vector3.up * .01f, 45, Vector3.one * 1.35f);
            Piece(PrimitiveType.Sphere, accent, center + Vector3.up * .84f, new Vector3(.56f, .28f, .56f));
        }

        private void Camp(Vector3 center)
        {
            int side = center.x < 0 ? -1 : 1;
            var accent = side < 0 ? _blue : _red;
            for (int z = -1; z <= 1; z += 2)
            {
                var p = center + new Vector3(0, 0, z * 1.2f);
                Prop(Banner, p, -side * 70, Vector3.one * 1.48f, accent);
                Prop(Brazier, p - Vector3.right * side, 45, Vector3.one * 1.26f);
                Piece(PrimitiveType.Sphere, accent, p - Vector3.right * side + Vector3.up * .74f, new Vector3(.52f, .28f, .52f));
            }
            Prop("SM_Prop_Camp_Weapon_Rack_01", center, -side * 90, Vector3.one * .95f);
            Prop("SM_Wep_Catapult_01", center + new Vector3(4.7f * side, 0, -side * 5), -side * 94, Vector3.one * 1.2f);
        }

        private void Rim(Vector2[] points)
        {
            // 只在靠近战场的一侧铺低矮岩石，避免遮挡俯视镜头。
            for (int i = 0; i < points.Length; ++i)
            {
                var a = points[i];
                var b = points[(i + 1) % points.Length];
                var center = (a + b) / 2;
                if (Mathf.Abs(center.x) > 82 || Mathf.Abs(center.y) > 18)
                {
                    continue;
                }
                float length = Vector2.Distance(a, b);
                for (float d = 2; d < length; d += 4.2f)
                {
                    var p = Ground(Vector2.Lerp(a, b, d / length) + Vector2.Perpendicular((b - a).normalized) * 1.4f);
                    // 保留原先树木旋转和缩放占用的随机序列，避免重排其余布景。
                    _random.NextDouble();
                    _random.NextDouble();
                    Prop("SM_Env_Rock_03", p + Vector3.up * .1f, Roll(0, 360), new Vector3(11, 5, 10));
                }
            }
        }

        private static void CheckHeights(Renderer[] scenery, LaneBakeReport report)
        {
            var catalog = Asset<PresentationCueCatalog>("Assets/" + PresentationCueCatalog.AssetPath);
            var flights = AbilityConfigLoader.LoadAll(HeroEditorWindow.DataRoot).Values
                .Where(skill => skill.Graph != null)
                .SelectMany(skill => skill.Graph.Nodes)
                .Where(node => node.Type == nameof(AbilityNodeKind.CreateProjectile) && node.ProjectileType == nameof(ProjectileType.Tracking))
                .Select(node => node.Presentation?.Active).Where(id => !string.IsNullOrEmpty(id)).Distinct();
            float bottom = float.PositiveInfinity;
            foreach (var id in flights)
            {
                foreach (var part in catalog.Cues.Single(cue => cue.Id == id).WhileActive)
                {
                    if (part.Type != CueActionType.PlayEffect || part.Anchor != CueAnchor.Origin)
                    {
                        continue;
                    }
                    Measure(part.Prefab, part);
                    if (part.EnemyPrefab != null)
                    {
                        Measure(part.EnemyPrefab, part);
                    }
                }
            }
            if (float.IsPositiveInfinity(bottom))
            {
                return;
            }

            void Measure(GameObject prefab, CueAction part)
            {
                var model = Object.Instantiate(prefab);
                try
                {
                    model.transform.SetPositionAndRotation(part.Offset, Quaternion.Euler(part.Rotation));
                    model.transform.localScale = Vector3.Scale(model.transform.localScale, part.Scale);
                    foreach (var renderer in model.GetComponentsInChildren<MeshRenderer>())
                    {
                        bottom = Mathf.Min(bottom, renderer.bounds.min.y);
                    }
                }
                finally { Object.DestroyImmediate(model); }
            }

            const float margin = .04f;
            report.parameters += FormattableString.Invariant($", arrowBottom={bottom}, clearanceMargin={margin}");
            var rows = new List<string>();
            for (int i = 0; i < scenery.Length; ++i)
            {
                var r = scenery[i];
                var bounds = r.bounds;
                bool rear = Mathf.Abs(bounds.center.z) >= 18 || Mathf.Abs(bounds.center.x) >= 70;
                float over = bounds.max.y - bottom + margin;
                string line = FormattableString.Invariant(
                    $"{i} {r.name} center={bounds.center} top={bounds.max.y:F4} allowed={bottom - margin:F4} excess={Math.Max(0, over):F4} rear={rear}");
                rows.Add(line);
                if (!rear && over > 0)
                {
                    report.Warn(line);
                }
            }
            report.Detail("heights.txt", rows);
        }
    }
}
