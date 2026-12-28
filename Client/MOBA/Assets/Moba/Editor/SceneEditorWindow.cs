using System;
using System.IO;
using Moba.Battle;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Moba.Editor
{
    /// <summary>单路场景的编辑入口。窗口关闭时回到游戏启动场景。</summary>
    public sealed class SceneEditorWindow : EditorWindow
    {
        private const string Runtime = "Assets/Scenes/Runtime.unity";
        private static readonly string[] Tabs = { "场景", "导航图", "烘焙报告" };
        private int _tab;
        private LaneSurfacePreview _preview;
        private BattleNavigationMap _published;
        private Texture2D _map;
        private LaneBakeReportView _report;
        private string _error;
        private string _loadError;

        private static bool InLane => EditorSceneManager.GetActiveScene().path == LaneBaker.ScenePath;

        [MenuItem("MOBA/场景编辑器", true)]
        private static bool CanEdit() => !EditorApplication.isPlayingOrWillChangePlaymode;

        [MenuItem("MOBA/场景编辑器")]
        private static void Open()
        {
            if (InLane || SwitchScene(LaneBaker.ScenePath))
            {
                GetWindow<SceneEditorWindow>("场景编辑器").Focus();
            }
        }

        private static bool SwitchScene(string path)
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                return false;
            }
            return EditorSceneManager.OpenScene(path, OpenSceneMode.Single).isLoaded;
        }

        private void OnEnable()
        {
            minSize = new Vector2(380, 330);
            SceneView.duringSceneGui += DrawScene;
        }

        private void OnDisable()
        {
            SceneView.duringSceneGui -= DrawScene;
            SceneView.RepaintAll();
            if (_map)
            {
                DestroyImmediate(_map);
            }
        }

        private void Exit()
        {
            if (SwitchScene(Runtime))
            {
                Close();
            }
        }

        private void OnDestroy()
        {
            // 直接点窗口的关闭按钮时，等 Unity 完成窗口销毁再切场景。脚本重载只触发 OnDisable。
            if (InLane && CanEdit())
            {
                EditorApplication.delayCall += ExitAfterClose;
            }
        }

        private static void ExitAfterClose()
        {
            if (!CanEdit() || !InLane || HasOpenInstances<SceneEditorWindow>())
            {
                return;
            }
            if (!SwitchScene(Runtime))
            {
                Open();
            }
        }

        private void DrawScene(SceneView view)
        {
            if (_tab == 0 && InLane && CanEdit())
            {
                _preview?.Draw();
            }
        }

        private void OnGUI()
        {
            if (!CanEdit())
            {
                EditorGUILayout.HelpBox("停止运行后可继续编辑场景。", MessageType.Info);
                return;
            }
            if (!InLane)
            {
                if (GUILayout.Button("进入场景编辑"))
                {
                    Open();
                }
                return;
            }

            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                int tab = GUILayout.Toolbar(_tab, Tabs, EditorStyles.toolbarButton);
                if (_tab != tab)
                {
                    _tab = tab;
                    _error = null;
                    SceneView.RepaintAll();
                }
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("退出编辑", EditorStyles.toolbarButton))
                {
                    Exit();
                    GUIUtility.ExitGUI();
                }
            }

            using var content = new EditorGUILayout.VerticalScope(EditorStyles.inspectorDefaultMargins);
            if (!string.IsNullOrEmpty(_error))
            {
                EditorGUILayout.HelpBox(_error, MessageType.Error);
            }
            switch (_tab)
            {
                case 0: DrawTools(); break;
                case 1: DrawMap(); break;
                case 2: (_report ??= new LaneBakeReportView()).Draw(); break;
            }
        }

        private BattleNavigationMap Published()
        {
            if (_published != null)
            {
                return _published;
            }
            if (_loadError == null)
            {
                try
                {
                    using var file = File.OpenRead(LaneBaker.Folder + "Lane.bytes");
                    return _published = BattleNavigationMap.Read(file);
                }
                catch (Exception ex) when (ex is IOException || ex is InvalidDataException || ex is UnauthorizedAccessException)
                {
                    _loadError = $"无法读取已发布导航图，可先预览或重新烘焙。\n{ex.Message}";
                }
            }
            EditorGUILayout.HelpBox(_loadError, MessageType.Warning);
            return null;
        }

        private void DrawTools()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("添加地形"))
                {
                    LaneShapeEditor.Create();
                }
                if (GUILayout.Button(_preview?.IsPreview == true ? "刷新预览" : "预览导航"))
                {
                    Bake(true);
                }
                if (GUILayout.Button("烘焙发布"))
                {
                    Bake(false);
                }
                if (GUILayout.Button("导出截图"))
                {
                    EditorUtility.RevealInFinder(LaneCapture.Capture() + "/overview.png");
                }
            }
            if (_preview == null)
            {
                var map = Published();
                if (map == null)
                {
                    return;
                }
                _preview = new LaneSurfacePreview();
                _preview.SetMap(map, false);
            }
            EditorGUILayout.Space();
            _preview.DrawControls();
            if (_preview.IsPreview && GUILayout.Button("关闭预览"))
            {
                var map = Published();
                if (map != null)
                {
                    _preview.SetMap(map, false);
                }
                else
                {
                    _preview = null;
                }
                SceneView.RepaintAll();
            }
        }

        private void Bake(bool previewOnly)
        {
            _error = null;
            _report = null;
            try
            {
                var map = LaneBaker.Execute(previewOnly);
                _preview ??= new LaneSurfacePreview();
                _preview.SetMap(map, previewOnly);
                if (!previewOnly)
                {
                    _published = map;
                    if (_map)
                    {
                        DestroyImmediate(_map);
                    }
                    _tab = 2;
                }
            }
            catch (Exception ex)
            {
                _tab = 2;
                _error = ex.Message;
                Debug.LogException(ex);
            }
            SceneView.RepaintAll();
        }

        private void DrawMap()
        {
            EditorGUILayout.LabelField("已发布导航图", EditorStyles.boldLabel);
            EditorGUILayout.LabelField("深色为墙体，橙色为英雄中心无法到达的区域，金色为主路，蓝色为基地。", EditorStyles.wordWrappedMiniLabel);
            var map = Published();
            if (map == null)
            {
                return;
            }
            if (!_map)
            {
                _map = LanePreview.CreateTexture(map);
            }
            GUI.DrawTexture(GUILayoutUtility.GetRect(1, 1, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true)),
                _map, ScaleMode.ScaleToFit);
        }
    }
}
