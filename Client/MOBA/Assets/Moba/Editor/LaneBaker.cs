using System;
using System.Collections.Generic;
using System.IO;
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
        public static void Bake()
        {
            Scene scene = SceneManager.GetActiveScene();
            if (scene.path != ScenePath)
            {
                throw new InvalidOperationException("Open the MOBA Lane authoring scene first.");
            }

            Physics.SyncTransforms();
            var regions = new List<TerrainRect>();
            var boxes = GameObject.Find("/Regions").GetComponentsInChildren<BoxCollider>();
            foreach (var box in boxes)
            {
                if (box.transform.rotation != Quaternion.identity || !box.enabled)
                {
                    throw new InvalidDataException($"Use enabled axis-aligned boxes for {box.name}.");
                }
                var bounds = box.bounds;
                var kind = Enum.Parse<BattleTerrain>(box.name.Split(' ')[0]);
                regions.Add(new TerrainRect(kind, Grid(bounds.min.x), Grid(bounds.min.z), Grid(bounds.max.x), Grid(bounds.max.z)));
            }

            var map = BattleNavigationMap.Bake(regions, FixedPoint.FromRatio(1, 2));
            var preview = GameObject.Find("/Lane");
            if (preview != null && PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(preview) == Folder + "Lane.prefab")
            {
                Object.DestroyImmediate(preview);
            }
            var root = new GameObject("Lane");
            try
            {
                new LaneScenery(root.transform).Build(boxes);
                var prefab = PrefabUtility.SaveAsPrefabAsset(root, Folder + "Lane.prefab");
                if (prefab == null)
                {
                    throw new IOException("Failed to export the lane prefab.");
                }
                PrefabUtility.InstantiatePrefab(prefab, scene);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
            using (var stream = File.Create(Folder + "Lane.bytes"))
            {
                map.Write(stream);
            }
            AssetDatabase.ImportAsset(Folder + "Lane.bytes");
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            Debug.Log($"Exported Lane with {regions.Count} regions and {BattleNavigationMap.Size} cells per side.");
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
