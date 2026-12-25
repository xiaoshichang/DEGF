using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FixedNumerics;
using Moba.Battle;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Moba.Editor
{
    /// <summary>编辑 Lane 场景里的地形盒，烘焙时同步导出地图数据和表现预制体。</summary>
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
            try
            {
                List<LaneContour> contours = null;
                BoxCollider[] boxes = null;
                report.Run(1, () =>
                {
                    if (scene.path != ScenePath) throw new InvalidOperationException("Open the MOBA Lane authoring scene first.");
                    var regions = GameObject.Find("/Regions");
                    if (!regions) throw new InvalidDataException("Missing /Regions in Lane.");
                    Physics.SyncTransforms();
                    boxes = regions.GetComponentsInChildren<BoxCollider>();
                    contours = LaneContour.Collect(regions.transform);
                    report.Detail("scene.jsonl", contours.Select(c => JsonUtility.ToJson(c)));
                }, scene.path);
                var polygons = new LanePolygons();
                report.Run(2, () => polygons.Quantize(contours, report), "scene.jsonl");
                polygons.Build(report);
                var mesh = LaneTriangulation.Build(polygons.Walkable, report);
                BattleNavigationMap surface = null;
                report.Run(9, () =>
                {
                    surface = LaneSurfaceCheck.Create(polygons, mesh, report);
                }, "walls.txt", "boundary.txt", "topology.txt", "edges.txt", "index.txt");
                BattleNavigationMap map = null;
                if (!previewOnly)
                {
                    if (boxes.Length != contours.Count) throw new InvalidDataException("Free contours require MNAV v2.");
                    var regions = new List<TerrainRect>();
                    foreach (var box in boxes)
                    {
                        if (box.transform.rotation != Quaternion.identity) throw new InvalidDataException("Rotated boxes require MNAV v2.");
                        var b = box.bounds;
                        var kind = Enum.Parse<BattleTerrain>(box.name.Split(' ')[0]);
                        regions.Add(new TerrainRect(kind, Grid(b.min.x), Grid(b.min.z), Grid(b.max.x), Grid(b.max.z)));
                    }
                    map = BattleNavigationMap.Bake(regions, FixedPoint.FromRatio(1, 2));
                }

                report.Run(10, () =>
                {
                    root = new GameObject("Lane");
                    new LaneScenery(root.transform).Build(boxes);
                    report.Detail("scenery.txt", root.GetComponentsInChildren<Renderer>().Select(r => $"{r.name} {r.bounds}"));
                }, "scene.jsonl");

                string candidate = report.directory + "/Lane.bytes";
                report.Run(11, () =>
                {
                    string path = report.directory + "/Surface.bytes";
                    using (var stream = File.Create(path)) surface.WriteSurface(stream);
                    using (var stream = File.OpenRead(path))
                    {
                        var decoded = BattleNavigationMap.ReadSurface(stream);
                        var check = decoded.Surface(surface.Radius);
                        if (check.TriangleCount != mesh.TriangleCount || surface.ContentHash != decoded.ContentHash
                            || !LaneSurfaceCheck.CheckSpawns(check).SequenceEqual(LaneSurfaceCheck.CheckSpawns(mesh)))
                            throw new InvalidDataException("MNAV readback differs from source.");
                    }
                    report.Record(path);
                    if (previewOnly) return;
                    using (var stream = File.Create(candidate)) map.Write(stream);
                    using (var stream = File.OpenRead(candidate)) BattleNavigationMap.Read(stream);
                    report.Record(candidate);
                }, "rings.txt", "walls.txt", "vertices.txt", "triangles.txt", "topology.txt", "index.txt", "clearance.txt", "spawn.txt");
                if (previewOnly)
                {
                    if (!Application.isBatchMode) LaneSurfacePreview.Display(polygons, mesh);
                    Debug.Log($"Lane geometry: {mesh.TriangleCount} triangles, {mesh.BoundaryCount} boundary edges.");
                    report.publication = "Preview";
                    return;
                }
                report.Run(12, () => Publish(scene, root, candidate, report), "Lane.bytes", "scenery.txt");
            }
            finally
            {
                if (root != null) Object.DestroyImmediate(root);
                report.Finish();
            }
        }

        private static void Publish(Scene scene, GameObject root, string candidate, LaneBakeReport report)
        {
            const string prefabPath = Folder + "Lane.prefab";
            const string bytesPath = Folder + "Lane.bytes";
            string[] paths = { prefabPath, bytesPath, ScenePath };
            var backups = paths.Select(File.ReadAllBytes).ToArray();
            GameObject instance = null;
            Undo.IncrementCurrentGroup();
            int undo = Undo.GetCurrentGroup();
            try
            {
                var preview = GameObject.Find("/Lane");
                if (preview && PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(preview) == prefabPath)
                    Undo.DestroyObjectImmediate(preview);
                var prefab = PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
                if (!prefab) throw new IOException("Failed to export Lane.prefab.");
                Object.DestroyImmediate(root);
                File.Copy(candidate, bytesPath, true);
                AssetDatabase.ImportAsset(bytesPath, ImportAssetOptions.ForceSynchronousImport);
                instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
                if (!instance || !EditorSceneManager.SaveScene(scene)) throw new IOException("Failed to save Lane preview.");
                foreach (var path in paths) report.Record(path);
                report.publication = "Published";
            }
            catch
            {
                report.publication = "RestoreFailed";
                if (instance) Object.DestroyImmediate(instance);
                for (int i = 0; i < paths.Length; ++i) File.WriteAllBytes(paths[i], backups[i]);
                AssetDatabase.ImportAsset(prefabPath, ImportAssetOptions.ForceSynchronousImport);
                AssetDatabase.ImportAsset(bytesPath, ImportAssetOptions.ForceSynchronousImport);
                Undo.RevertAllDownToGroup(undo);
                report.publication = "Restored";
                throw;
            }
        }

        private static int Grid(float value)
        {
            float cell = (value + BattleNavigationMap.HalfExtent) / BattleNavigationMap.CellSize.ToFloat();
            if (Mathf.Abs(cell - Mathf.Round(cell)) > .001f)
            {
                throw new InvalidDataException($"Align terrain edges to the quarter-meter grid. Invalid coordinate {value}.");
            }
            return Mathf.RoundToInt(cell);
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
            const int size = BattleNavigationMap.Size;
            var texture = new Texture2D(size, size, TextureFormat.RGB24, false) { filterMode = FilterMode.Point };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; ++y)
            {
                for (int x = 0; x < size; ++x)
                {
                    var terrain = map.TerrainAt(x, y);
                    pixels[y * size + x] = (terrain & BattleTerrain.Wall) != 0 ? new Color32(26, 32, 44, 255)
                        : !map.CanStand(x, y) ? new Color32(224, 114, 70, 255)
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
