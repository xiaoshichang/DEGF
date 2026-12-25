using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Moba.Editor
{
    /// <summary>用游戏默认相机参数离线留存各段视图，便于比较布景和通行轮廓。</summary>
    internal static class LaneCapture
    {
        public static void CaptureFromDisk()
        {
            EditorSceneManager.OpenScene("Assets/Moba/Lane.unity");
            Capture();
        }

        [MenuItem("MOBA/Lane/Capture Battlefield")]
        private static void Capture()
        {
            if (EditorSceneManager.GetActiveScene().path != "Assets/Moba/Lane.unity") throw new InvalidOperationException("Open Lane first.");
            string dir = "Library/Moba/LaneViews/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss");
            Directory.CreateDirectory(dir);
            var camera = new GameObject("Lane capture").AddComponent<Camera>();
            camera.enabled = false;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.12f, 0.17f, 0.18f);
            camera.fieldOfView = 38;
            try
            {
                var rotation = Quaternion.Euler(55, 45, 0);
                foreach (int x in new[] { -65, -21, 0, 21, 65 })
                {
                    camera.transform.SetPositionAndRotation(Vector3.right * x - rotation * Vector3.forward * 21, rotation);
                    Render(camera, dir + $"/lane_{x}.png", 1280, 720);
                }
                camera.orthographic = true;
                camera.orthographicSize = 22;
                camera.farClipPlane = 200;
                camera.transform.SetPositionAndRotation(Vector3.up * 80, Quaternion.Euler(90, 0, 0));
                Render(camera, dir + "/overview.png", 2816, 704);
                Debug.Log("Lane views: " + dir);
            }
            finally
            {
                Object.DestroyImmediate(camera.gameObject);
            }
        }

        private static void Render(Camera camera, string path, int width, int height)
        {
            var old = RenderTexture.active;
            var target = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32);
            var pixels = new Texture2D(width, height, TextureFormat.RGB24, false);
            try
            {
                camera.targetTexture = target;
                camera.aspect = width / (float)height;
                camera.Render();
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                pixels.Apply();
                File.WriteAllBytes(path, pixels.EncodeToPNG());
            }
            finally
            {
                camera.targetTexture = null;
                RenderTexture.active = old;
                RenderTexture.ReleaseTemporary(target);
                Object.DestroyImmediate(pixels);
            }
        }
    }
}
