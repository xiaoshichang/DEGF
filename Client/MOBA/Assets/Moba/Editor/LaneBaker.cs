using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Moba.Battle;
using Moba.Share.Data;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Moba.Editor
{
    /// <summary>编辑 Lane 场景里的地形轮廓，烘焙时同步导出地图数据和表现预制体。</summary>
    public static class LaneBaker
    {
        internal const string Folder = "Assets/Moba/Asb/Map/";
        private const string ScenePath = "Assets/Moba/Lane.unity";

        [MenuItem("MOBA/Lane/Open Authoring Scene")]
        public static void Open()
        {
            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                EditorSceneManager.OpenScene(ScenePath);
            }
        }

        [MenuItem("MOBA/Lane/Bake Active Scene")]
        public static void Bake() => Execute(false);

        public static void BakeFromDisk()
        {
            EditorSceneManager.OpenScene(ScenePath);
            Bake();
        }

        public static void CheckGeometryFromDisk()
        {
            EditorSceneManager.OpenScene(ScenePath);
            Execute(true);
        }

        internal static void Execute(bool previewOnly)
        {
            Scene scene = SceneManager.GetActiveScene();
            var report = LaneBakeReport.Start(scene.path);
            GameObject root = null;
            LaneScenery scenery = null;
            try
            {
                List<LaneContour> contours = null;
                int[] radii = null;
                report.Run(1, () =>
                {
                    if (scene.path != ScenePath) throw new InvalidOperationException("Open the MOBA Lane authoring scene first.");
                    var regions = GameObject.Find("/Regions");
                    if (!regions) throw new InvalidDataException("Missing /Regions in Lane.");
                    Physics.SyncTransforms();
                    contours = LaneContour.Collect(regions.transform);
                    report.Detail("scene.jsonl", contours.Select(c => JsonUtility.ToJson(c)));
                    var heroes = new BattleConfig(HeroEditorWindow.DataRoot).Definitions.OrderBy(pair => pair.Key)
                        .Select(h => (h.Key, Radius: (int)(h.Value.Attributes.CollisionRadius.ToDecimal() * NavPoint.Scale))).ToArray();
                    radii = heroes.Select(h => h.Radius).Distinct().OrderBy(r => r).ToArray();
                    report.SetRadii(radii);
                    report.Detail("heroes.txt", heroes.Select(h => $"hero={h.Key} radiusTicks={h.Radius}"));
                    report.Detail("seats.txt", Enumerable.Range(1, BattleSeat.Capacity)
                        .Select(seat => $"seat={seat} position={new NavPoint(HeroInitData.SpawnAt(seat))}"));
                }, scene.path, "Data/MOBA/Json/Hero", "HeroInitData.SpawnAt");
                var polygons = new LanePolygons();
                report.Run(2, () => polygons.Quantize(contours, report), "scene.jsonl");
                polygons.Merge(report);
                var meshes = new List<NavMeshData>();
                BattleNavigationMap surface = null;
                foreach (int radius in radii)
                {
                    polygons.Offset(radius, report);
                    meshes.Add(LaneTriangulation.Build(radius, polygons.Walkable, report));
                    report.Run(9, () =>
                    {
                        surface = LaneSurfaceCheck.Create(polygons, meshes, report);
                    }, "walls.txt", "boundary.txt", "topology.txt", "edges.txt", "index.txt", "seats.txt");
                }
                report.Run(10, () =>
                {
                    root = new GameObject("Lane candidate");
                    scenery = new LaneScenery(root.transform);
                    scenery.Build(contours, polygons, report);
                    var texture = LanePreview.CreateTexture(surface);
                    try
                    {
                        string overlay = report.directory + "/navigation.png";
                        File.WriteAllBytes(overlay, texture.EncodeToPNG());
                        report.Record(overlay);
                    }
                    finally
                    {
                        Object.DestroyImmediate(texture);
                    }
                }, "scene.jsonl", "walls.txt", "topology.txt", "Assets/Moba/Asb/Map/Battlefield",
                    "Assets/Moba/Asb/SkillArt/Props/SM_Prop_Arrow_01.prefab");

                string candidate = report.directory + "/Lane.bytes";
                report.Run(11, () =>
                {
                    string path = candidate;
                    using (var stream = File.Create(path)) surface.Write(stream);
                    using (var stream = File.OpenRead(path))
                    {
                        var decoded = BattleNavigationMap.Read(stream);
                        if (decoded.Surfaces.Count != meshes.Count || surface.ContentHash != decoded.ContentHash)
                            throw new InvalidDataException("MNAV readback differs from source.");
                        for (int i = 0; i < meshes.Count; ++i)
                        {
                            var check = decoded.Surfaces[i];
                            if (check.RadiusTicks != meshes[i].RadiusTicks || check.TriangleCount != meshes[i].TriangleCount ||
                                !LaneSurfaceCheck.CheckSpawns(check).SequenceEqual(LaneSurfaceCheck.CheckSpawns(meshes[i])))
                                throw new InvalidDataException($"MNAV readback differs for radius {meshes[i].RadiusTicks}.");
                        }
                    }
                    report.Record(path);

                }, "rings.txt", "walls.txt", "vertices.txt", "triangles.txt", "topology.txt", "index.txt", "clearance.txt", "spawn.txt");
                if (previewOnly)
                {
                    if (!Application.isBatchMode) LaneSurfacePreview.Display(polygons, meshes.ToArray());
                    foreach (var mesh in meshes)
                        Debug.Log($"Lane R={mesh.RadiusTicks}: {mesh.TriangleCount} triangles, {mesh.BoundaryCount} boundary edges.");
                    report.publication = "Preview";
                    return;
                }
                report.Run(12, () => Publish(scene, root, scenery.FoundationMesh, candidate, report), "Lane.bytes", "scenery.txt");
            }
            finally
            {
                if (root != null) Object.DestroyImmediate(root);
                if (scenery?.FoundationMesh && !AssetDatabase.Contains(scenery.FoundationMesh)) Object.DestroyImmediate(scenery.FoundationMesh);
                report.Finish();
            }
        }

        private static void Publish(Scene scene, GameObject root, Mesh mesh, string candidate, LaneBakeReport report)
        {
            const string prefabPath = Folder + "Lane.prefab";
            const string bytesPath = Folder + "Lane.bytes";
            const string meshPath = Folder + "LaneCover.asset";
            string[] paths = { prefabPath, bytesPath, ScenePath, meshPath };
            var backups = paths.Select(File.ReadAllBytes).ToArray();
            GameObject instance = null;
            Undo.IncrementCurrentGroup();
            int undo = Undo.GetCurrentGroup();
            try
            {
                var cover = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
                if (!cover) throw new InvalidDataException("Missing LaneCover.asset.");
                EditorUtility.CopySerialized(mesh, cover);
                AssetDatabase.SaveAssetIfDirty(cover);
                AssetDatabase.ImportAsset(meshPath, ImportAssetOptions.ForceSynchronousImport);
                cover = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
                foreach (var filter in root.GetComponentsInChildren<MeshFilter>())
                    if (filter.sharedMesh == mesh) filter.sharedMesh = cover;
                // Unity 覆盖预制体时按名称匹配旧对象。重复的碎石和子网格也要有唯一名称。
                int ordinal = 0;
                foreach (var child in root.GetComponentsInChildren<Transform>(true))
                    if (child != root.transform) child.name += $"_{++ordinal}";
                var preview = GameObject.Find("/Lane");
                if (preview && PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(preview) != prefabPath)
                    throw new InvalidDataException("Unexpected /Lane object in authoring scene.");
                root.name = "Lane";
                var prefab = PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
                if (!prefab) throw new IOException("Failed to export Lane.prefab.");
                Object.DestroyImmediate(root);
                File.Copy(candidate, bytesPath, true);
                AssetDatabase.ImportAsset(bytesPath, ImportAssetOptions.ForceSynchronousImport);
                if (!preview) instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
                if ((!preview && !instance) || !EditorSceneManager.SaveScene(scene)) throw new IOException("Failed to save Lane preview.");
                foreach (var path in paths) report.Record(path);
                report.publication = "Published";
            }
            catch
            {
                report.publication = "RestoreFailed";
                if (instance) Object.DestroyImmediate(instance);
                for (int i = 0; i < paths.Length; ++i) File.WriteAllBytes(paths[i], backups[i]);
                AssetDatabase.ImportAsset(meshPath, ImportAssetOptions.ForceSynchronousImport);
                AssetDatabase.ImportAsset(prefabPath, ImportAssetOptions.ForceSynchronousImport);
                AssetDatabase.ImportAsset(bytesPath, ImportAssetOptions.ForceSynchronousImport);
                Undo.RevertAllDownToGroup(undo);
                report.publication = "Restored";
                throw;
            }
        }

    }

    public sealed class LanePreview : EditorWindow
    {
        private Texture2D _texture;

        [MenuItem("MOBA/Lane/Show Navigation")]
        public static void ShowNavigation()
        {
            var window = GetWindow<LanePreview>("Lane navigation");
            window.Reload();
        }

        private void Reload()
        {
            if (_texture != null)
            {
                DestroyImmediate(_texture);
            }
            using var file = File.OpenRead(LaneBaker.Folder + "Lane.bytes");
            _texture = CreateTexture(BattleNavigationMap.Read(file));
        }

        internal static Texture2D CreateTexture(BattleNavigationMap map)
        {
            const int size = 800;
            var mesh = map.Surface(map.Radius);
            var texture = new Texture2D(size, size, TextureFormat.RGB24, false) { filterMode = FilterMode.Point };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; ++y)
            {
                for (int x = 0; x < size; ++x)
                {
                    var point = new NavPoint((2 * x + 1 - size) * NavPoint.Limit / size, (2 * y + 1 - size) * NavPoint.Limit / size);
                    var terrain = map.TerrainAt(point);
                    pixels[y * size + x] = (terrain & BattleTerrain.Wall) != 0 ? new Color32(26, 32, 44, 255)
                        : mesh.FindTriangle(point) < 0 ? new Color32(224, 114, 70, 255)
                        : (terrain & BattleTerrain.Base) != 0 ? new Color32(102, 183, 222, 255)
                        : (terrain & BattleTerrain.Lane) != 0 ? new Color32(238, 207, 146, 255)
                        : new Color32(82, 146, 112, 255);
                }
            }
            texture.SetPixels32(pixels);
            texture.Apply();
            return texture;
        }

        private void OnGUI()
        {
            if (_texture == null || GUILayout.Button("Reload baked map"))
            {
                Reload();
            }
            GUILayout.Label("Dark: walls    Orange: blocked    Gold: lane    Blue: bases    Green: ground");
            GUI.DrawTexture(new Rect(0, 50, position.width, position.height - 50), _texture, ScaleMode.ScaleToFit);
        }

        private void OnDisable()
        {
            if (_texture != null)
            {
                DestroyImmediate(_texture);
            }
        }
    }
}
