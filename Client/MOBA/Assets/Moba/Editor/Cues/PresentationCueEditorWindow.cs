using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Moba.Battle;
using Moba.Client;
using Moba.Share.Data;
using UnityEditor;
using UnityEngine;

namespace Moba.Editor
{
    // 技能和创建节点只保存 ID。编辑目录时先修改副本，校验通过后再写入资源。
    internal sealed class PresentationCueEditorWindow : EditorWindow
    {
        [SerializeField] private PresentationCueCatalog _draft;
        [SerializeField] private int _index;
        private readonly EditorColumns _columns = new();
        private GameplayCueEvent _phase;
        private int _action = -1;
        private SerializedObject _serialized;

        internal static PresentationCueCatalog Catalog =>
            AssetDatabase.LoadAssetAtPath<PresentationCueCatalog>("Assets/" + PresentationCueCatalog.AssetPath);

        [MenuItem("MOBA/表现 Cue 编辑器")]
        private static void OpenMenu() => Open(null);

        internal static void Open(string id)
        {
            var window = GetWindow<PresentationCueEditorWindow>("表现 Cue");
            if (!string.IsNullOrEmpty(id))
            {
                window._columns.Reveal();
                window._index = Array.FindIndex(window._draft.Cues, cue => cue.Id == id);
                window._action = -1;
            }
            window.Focus();
        }

        private void OnEnable()
        {
            minSize = new Vector2(960, 460);
            saveChangesMessage = "保存表现 Cue 目录的修改？";
            if (_draft == null)
            {
                Reload();
            }
            else
            {
                BindDraft();
            }
        }

        private void Reload()
        {
            if (_draft != null)
            {
                DestroyImmediate(_draft);
            }
            _draft = Instantiate(Catalog);
            _index = Mathf.Clamp(_index, 0, Math.Max(0, _draft.Cues.Length - 1));
            _action = -1;
            _columns.Reveal();
            BindDraft();
            hasUnsavedChanges = false;
        }

        private void BindDraft()
        {
            // HideAndDontSave 包含 NotEditable，会让 PropertyField 将草稿字段显示为只读。
            _draft.hideFlags = HideFlags.HideInHierarchy | HideFlags.DontSave;
            _serialized = new SerializedObject(_draft);
        }

        private void OnDestroy()
        {
            if (_draft != null)
            {
                DestroyImmediate(_draft);
            }
        }

        public override void SaveChanges()
        {
            try
            {
                var error = _draft.Validate();
                if (error != null)
                {
                    throw new InvalidDataException(error);
                }
                static bool IsPrefab(GameObject obj) =>
                    PrefabUtility.IsPartOfPrefabAsset(obj) && obj.transform.parent == null;
                foreach (var cue in _draft.Cues)
                {
                    foreach (var phase in Phases)
                    {
                        foreach (var action in cue.Actions(phase))
                        {
                            if (action.UsesPrefab && (!IsPrefab(action.Prefab) ||
                                action.EnemyPrefab != null && !IsPrefab(action.EnemyPrefab)))
                            {
                                throw new InvalidDataException($"{cue.Id} 只能引用 Project 中的 Prefab 根节点。");
                            }
                        }
                    }
                }
                foreach (var ability in AbilityConfigLoader.LoadAll(HeroEditorWindow.DataRoot).Values)
                {
                    ValidateBindings(ability, _draft);
                }
                foreach (var buff in BuffConfigLoader.LoadAll(HeroEditorWindow.DataRoot).Values)
                {
                    ValidateBindings(buff, _draft);
                }
                foreach (var projectile in ProjectileConfigLoader.LoadAll(HeroEditorWindow.DataRoot).Values)
                {
                    ValidateBindings(projectile, _draft);
                }
                foreach (var area in AreaConfigLoader.LoadAll(HeroEditorWindow.DataRoot).Values)
                {
                    ValidateBindings(area, _draft);
                }
                ValidateStatusBindings(BattleRulesConfigLoader.Load(HeroEditorWindow.DataRoot), _draft);
                var asset = Catalog;
                Undo.RecordObject(asset, "Save presentation cues");
                asset.Cues = _draft.Cues;
                EditorUtility.SetDirty(asset);
                AssetDatabase.SaveAssetIfDirty(asset);
                Reload();
                base.SaveChanges();
                ShowNotification(new GUIContent("Cue 目录已保存"));
            }
            catch (Exception ex) { EditorUtility.DisplayDialog("无法保存 Cue", ex.Message, "确定"); }
        }

        private void OnGUI()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                if (GUILayout.Button("新增 Cue", EditorStyles.toolbarButton))
                {
                    Undo.RecordObject(_draft, "Add cue");
                    _index = _draft.Cues.Length;
                    ArrayUtility.Add(ref _draft.Cues, new GameplayCueConfig { Id = "Cue.New" });
                    _columns.Reveal();
                    _action = -1;
                    hasUnsavedChanges = true;
                    GUIUtility.ExitGUI();
                }
                if (GUILayout.Button("定位资源", EditorStyles.toolbarButton))
                {
                    EditorGUIUtility.PingObject(Catalog);
                }
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("重新加载", EditorStyles.toolbarButton) && (!hasUnsavedChanges ||
                    EditorUtility.DisplayDialog("表现 Cue", "放弃未保存的修改？", "放弃", "取消")))
                {
                    Reload();
                }
                if (GUILayout.Button("保存", EditorStyles.toolbarButton))
                {
                    SaveChanges();
                }
            }
            _serialized.Update();
            using var body = new EditorGUILayout.HorizontalScope();
            _columns.List(position.width, "Cue ID", DrawList);
            if (_index < 0 || _index >= _draft.Cues.Length) return;
            _columns.Main(DrawMain);
            _columns.Inspector(position.width, DrawInspector);
            if (_serialized.ApplyModifiedProperties())
            {
                hasUnsavedChanges = true;
            }
        }

        private SerializedProperty Selected => _serialized.FindProperty("Cues").GetArrayElementAtIndex(_index);

        private void DrawList()
        {
            for (int i = 0; i < _draft.Cues.Length; ++i)
            {
                if (!_columns.Item(_draft.Cues[i].Id ?? "", i == _index)) continue;
                _index = i;
                _action = -1;
                _columns.ResetContent();
                GUIUtility.ExitGUI();
            }
        }

        private void DrawMain()
        {
            EditorGUILayout.LabelField(_draft.Cues[_index].Id, EditorStyles.boldLabel);
            EditorGUILayout.LabelField("选择动作，在右侧编辑参数。", EditorStyles.miniLabel);
            var selected = Selected;
            foreach (var phase in Phases) DrawActions(selected, phase);
        }

        private void DrawInspector()
        {
            var selected = Selected;
            EditorGUILayout.PropertyField(selected.FindPropertyRelative("Id"));
            EditorGUILayout.PropertyField(selected.FindPropertyRelative(nameof(GameplayCueConfig.InstancingPolicy)),
                new GUIContent("Buff 实例策略", "PerInstance 每个 Buff 独立播放。PerOwner 同一持有者共享一份，最后一个来源消失时结束。"));
            if (_action >= 0)
            {
                var actions = selected.FindPropertyRelative(_phase.ToString());
                if (_action < actions.arraySize)
                {
                    EditorGUILayout.Space();
                    EditorGUILayout.LabelField($"{_phase}   #{_action + 1}", EditorStyles.boldLabel);
                    DrawAction(actions.GetArrayElementAtIndex(_action));
                }
            }
            EditorGUILayout.HelpBox("瞬时回调需填写 Duration。WhileActive 的负 Start 从结束时间倒推。PlayAnimation、CameraShake 和 SetMaterialProperty 请选择英雄挂点。", MessageType.Info);
            if (_draft.Validate() is string error) EditorGUILayout.HelpBox(error, MessageType.Error);
            if (GUILayout.Button("删除 Cue") && EditorUtility.DisplayDialog("删除 Cue", _draft.Cues[_index].Id, "删除", "取消"))
            {
                var cues = _serialized.FindProperty("Cues");
                cues.DeleteArrayElementAtIndex(_index);
                _index = Math.Min(_index, cues.arraySize - 1);
                _action = -1;
                _columns.Reveal();
            }
        }

        private void SelectAction(GameplayCueEvent phase, int index)
        {
            _phase = phase;
            _action = index;
            _columns.ResetInspector();
            GUI.FocusControl(null);
        }

        private static readonly GameplayCueEvent[] Phases = (GameplayCueEvent[])Enum.GetValues(typeof(GameplayCueEvent));
        private static readonly string[] ActionNames = Enum.GetNames(typeof(CueActionType));
        private static readonly string[] AnchorNames = Enum.GetNames(typeof(CueAnchor));

        private void DrawActions(SerializedProperty selected, GameplayCueEvent phase)
        {
            string key = phase.ToString();
            string hint = phase switch
            {
                GameplayCueEvent.OnActive => "首次激活一次，跳转和断线恢复时跳过",
                GameplayCueEvent.WhileActive => "首次可见时建立一次，按绝对时间采样，Duration 为 0 时跟随宿主",
                GameplayCueEvent.Executed => "一次性触发，例如提交、命中或刷新",
                _ => "阶段结束或宿主移除时触发一次"
            };
            var actions = selected.FindPropertyRelative(key);
            EditorGUILayout.Space();
            EditorGUILayout.LabelField($"{key}   ({actions.arraySize})", EditorStyles.boldLabel);
            EditorGUILayout.LabelField(hint, EditorStyles.wordWrappedMiniLabel);
            for (int i = 0; i < actions.arraySize; ++i)
            {
                using var box = new EditorGUILayout.VerticalScope(EditorStyles.helpBox);
                var item = actions.GetArrayElementAtIndex(i);
                var type = item.FindPropertyRelative(nameof(CueAction.Type));
                using (new EditorGUILayout.HorizontalScope())
                {
                    bool active = _action == i && _phase == phase;
                    if (GUILayout.Toggle(active, $"#{i + 1}   编辑", EditorStyles.miniButton, GUILayout.Width(68)) && !active)
                        SelectAction(phase, i);
                    int choice = EditorGUILayout.Popup(type.enumValueIndex, ActionNames, GUILayout.MinWidth(155));
                    if (choice != type.enumValueIndex)
                    {
                        type.enumValueIndex = choice;
                        SelectAction(phase, i);
                        var next = (CueActionType)choice;
                        // Unity 会序列化隐藏字段，切换类型时清除不再使用的资源依赖。
                        if (next is not (CueActionType.PlayEffect or CueActionType.CustomAction))
                        {
                            item.FindPropertyRelative(nameof(CueAction.Prefab)).objectReferenceValue = null;
                            item.FindPropertyRelative(nameof(CueAction.EnemyPrefab)).objectReferenceValue = null;
                        }
                        if (next != CueActionType.PlaySound)
                        {
                            item.FindPropertyRelative(nameof(CueAction.Sound)).objectReferenceValue = null;
                        }
                        if (next != CueActionType.PlayAnimation)
                        {
                            item.FindPropertyRelative(nameof(CueAction.Clip)).objectReferenceValue = null;
                        }
                        if (next is CueActionType.CameraShake or CueActionType.PlayAnimation or CueActionType.SetMaterialProperty)
                        {
                            var attach = item.FindPropertyRelative(nameof(CueAction.Anchor));
                            if ((CueAnchor)attach.enumValueIndex is CueAnchor.Origin or CueAnchor.CastPoint)
                            {
                                attach.enumValueIndex = (int)CueAnchor.Owner;
                            }
                        }
                    }
                    if (i > 0 && GUILayout.Button("上移", GUILayout.Width(44)))
                    {
                        actions.MoveArrayElement(i, i - 1);
                        SelectAction(phase, i - 1);
                        break;
                    }
                    if (GUILayout.Button("移除", GUILayout.Width(44)))
                    {
                        actions.DeleteArrayElementAtIndex(i);
                        if (_phase == phase && _action >= i) _action = _action == i ? -1 : _action - 1;
                        break;
                    }
                }
            }
            if (!GUILayout.Button($"添加 {key} 动作"))
            {
                return;
            }
            _serialized.ApplyModifiedProperties();
            Undo.RecordObject(_draft, "Add cue action");
            var cue = _draft.Cues[_index];
            var list = cue.Actions(phase);
            ArrayUtility.Add(ref list, new CueAction());
            typeof(GameplayCueConfig).GetField(key).SetValue(cue, list);
            _serialized.Update();
            SelectAction(phase, list.Length - 1);
            hasUnsavedChanges = true;
        }

        private static void DrawAction(SerializedProperty item)
        {
            var kind = (CueActionType)item.FindPropertyRelative(nameof(CueAction.Type)).enumValueIndex;
            void Field(string name) => EditorGUILayout.PropertyField(item.FindPropertyRelative(name));
            var anchor = item.FindPropertyRelative(nameof(CueAction.Anchor));
            anchor.enumValueIndex = EditorGUILayout.Popup("Anchor", anchor.enumValueIndex, AnchorNames);
            bool attached = (CueAnchor)anchor.enumValueIndex is CueAnchor.Caster or CueAnchor.Owner or CueAnchor.Target;
            if (attached && kind is not (CueActionType.CameraShake or CueActionType.PlayAnimation))
            {
                Field(nameof(CueAction.Socket));
            }
            Field(nameof(CueAction.Start));
            Field(nameof(CueAction.Duration));
            if (kind != CueActionType.SetMaterialProperty)
            {
                Field(nameof(CueAction.Speed));
            }
            switch (kind)
            {
                case CueActionType.PlayEffect:
                case CueActionType.CustomAction:
                    Field(nameof(CueAction.Prefab));
                    Field(nameof(CueAction.EnemyPrefab));
                    Field(nameof(CueAction.Offset));
                    Field(nameof(CueAction.Rotation));
                    Field(nameof(CueAction.Scale));
                    Field(nameof(CueAction.AlignRotation));
                    Field(nameof(CueAction.ScaleByRadius));
                    break;
                case CueActionType.PlaySound:
                    Field(nameof(CueAction.Sound));
                    Field(nameof(CueAction.Volume));
                    Field(nameof(CueAction.SpatialBlend));
                    Field(nameof(CueAction.Loop));
                    Field(nameof(CueAction.Offset));
                    Field(nameof(CueAction.AlignRotation));
                    break;
                case CueActionType.CameraShake:
                    Field(nameof(CueAction.Amplitude));
                    Field(nameof(CueAction.Frequency));
                    break;
                case CueActionType.PlayAnimation:
                    Field(nameof(CueAction.Clip));
                    Field(nameof(CueAction.Loop));
                    break;
                case CueActionType.SetMaterialProperty:
                    Field(nameof(CueAction.Property));
                    Field(nameof(CueAction.Value));
                    break;
            }
        }

        private sealed class CuePicker : SearchPicker<string>
        {
            internal CuePicker(PresentationCueCatalog catalog, string key, string type, string current, Action<string> select)
                : base("选项", $"绑定 {key} · 搜索 Cue ID、阶段、动作或资源名", Items(catalog, key, type, current), current, select) { }

            private static IEnumerable<(string, string, string)> Items(PresentationCueCatalog catalog, string key, string type, string current)
            {
                yield return (null, "无", "清空当前绑定");
                if (!string.IsNullOrEmpty(current) && !Array.Exists(catalog.Cues, cue => cue.Id == current))
                    yield return (current, current + "（缺失）", "当前引用在已保存的 Cue 目录中不存在。");

                var choices = catalog.Cues.Select(cue => (Cue: cue, Error: BindingError(cue, key, type)));
                foreach (var (cue, error) in choices.OrderBy(item => item.Error != null))
                {
                    var summary = Phases.Where(phase => cue.Actions(phase).Length != 0)
                        .Select(phase => $"{phase} · {string.Join("、", cue.Actions(phase).Select(Describe))}");
                    string details = string.Join("  /  ", summary);
                    yield return error == null ? (cue.Id, cue.Id, details)
                        : (cue.Id, cue.Id + "（不适用）", error + "\n" + details);
                }
            }

            private static string Describe(CueAction action)
            {
                string asset = action.Type switch
                {
                    CueActionType.PlayEffect or CueActionType.CustomAction =>
                        (action.Prefab ? action.Prefab.name : "缺少 Prefab") + (action.EnemyPrefab ? " / " + action.EnemyPrefab.name : ""),
                    CueActionType.PlaySound => action.Sound ? action.Sound.name : "缺少音频",
                    CueActionType.PlayAnimation => action.Clip ? action.Clip.name : "缺少动画",
                    CueActionType.SetMaterialProperty => action.Property,
                    _ => null
                };
                return asset == null ? action.Type.ToString() : $"{action.Type} {asset}";
            }
        }

        private static readonly string[] AbilityKeys = { "Windup", "Commit", "Recovery", "Abort", "Hit" };
        private static readonly string[] ProjectileKeys = { "Active", "Hit", "Destroy" };
        private static readonly string[] BuffKeys = { "Active", "Refresh", "Remove" };
        private static readonly string[] ChannelKeys = { "Active" };
        private static readonly string[] DashKeys = { "Active", "Land" };

        private static string[] Keys(string type) => type switch
        {
            null => AbilityKeys,
            nameof(AbilityNodeKind.CreateProjectile) => ProjectileKeys,
            nameof(AbilityNodeKind.CreateBuff) => BuffKeys,
            nameof(AbilityNodeKind.Channel) or nameof(AbilityNodeKind.CreateArea) => ChannelKeys,
            nameof(AbilityNodeKind.Dash) => DashKeys,
            _ => Array.Empty<string>()
        };

        internal static void DrawBindings(PresentationBindings binding, Action<PresentationBindings> apply, string type = null)
        {
            var catalog = Catalog;
            foreach (var key in Keys(type))
            {
                var field = typeof(PresentationBindings).GetField(key);
                string id = binding == null ? null : (string)field.GetValue(binding);
                if (id == "") id = null;
                string label = char.ToLowerInvariant(key[0]) + key.Substring(1);
                using var row = new EditorGUILayout.HorizontalScope();
                var anchor = EditorGUI.PrefixLabel(EditorGUILayout.GetControlRect(), new GUIContent(label));
                bool missing = id != null && !Array.Exists(catalog.Cues, cue => cue.Id == id);
                string text = id == null ? "无" : missing ? id + "（缺失）" : id;
                if (EditorGUI.DropdownButton(anchor, new GUIContent(text, text + "\n点击搜索表现 Cue"), FocusType.Keyboard))
                {
                    // 弹窗在自己的 GUI 事件中回填，由所属编辑器保存草稿并标记修改。
                    UnityEditor.PopupWindow.Show(anchor, new CuePicker(catalog, key, type, id, choice =>
                    {
                        if (choice == id) return;
                        var updated = binding ?? new PresentationBindings();
                        field.SetValue(updated, choice);
                        apply(updated);
                    }));
                }
                if (GUILayout.Button("编辑", GUILayout.Width(44))) Open(id);
            }
        }

        internal static void ValidateStatusBindings(BattleRulesConfig rules, PresentationCueCatalog catalog)
        {
            foreach (var row in rules.StatusRules)
            {
                if (!string.IsNullOrEmpty(row.IconPath) && !AssetDatabase.LoadAssetAtPath<Sprite>("Assets/" + row.IconPath))
                {
                    throw new InvalidDataException($"状态 {row.Status} 头顶图标无效：{row.IconPath}");
                }
                Check(row.Presentation, nameof(AbilityNodeKind.CreateBuff), $"状态 {row.Status}", catalog);
            }
        }

        internal static void ValidateBindings(ProjectileConfig projectile, PresentationCueCatalog catalog) =>
            Check(projectile.Presentation, nameof(AbilityNodeKind.CreateProjectile), $"弹道 {projectile.Id}", catalog);

        internal static void ValidateBindings(AreaConfig area, PresentationCueCatalog catalog) =>
            Check(area.Presentation, nameof(AbilityNodeKind.CreateArea), $"区域 {area.Id}", catalog);

        internal static void ValidateBindings(BuffConfig buff, PresentationCueCatalog catalog) =>
            Check(buff.Presentation, nameof(AbilityNodeKind.CreateBuff), $"Buff {buff.Id}", catalog);

        internal static void ValidateBindings(AbilityConfig skill, PresentationCueCatalog catalog)
        {
            Check(skill.Presentation, null, $"技能 {skill.Id}", catalog);
            if (skill.Graph != null)
            {
                foreach (var node in skill.Graph.Nodes)
                {
                    Check(node.Presentation, node.Type, $"技能 {skill.Id} 节点 {node.Id}", catalog);
                }
            }
        }

        private static string BindingError(GameplayCueConfig cue, string key, string type)
        {
            bool instant = key is not ("Active" or "Windup" or "Recovery");
            if (instant && cue.Executed.Length == 0) return "需要配置 Executed。";
            if (!instant && !cue.HasLifecycle) return "需要配置 OnActive、WhileActive 或 Removed。";
            if (!instant && type == nameof(AbilityNodeKind.CreateProjectile) && cue.WhileActive.Any(p => p.Start < 0))
                return "弹道结束时刻未知，不能使用负 Start。";
            return null;
        }

        private static void Check(PresentationBindings binding, string type, string owner, PresentationCueCatalog catalog)
        {
            if (binding == null)
            {
                return;
            }
            foreach (var field in typeof(PresentationBindings).GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                string id = (string)field.GetValue(binding);
                if (string.IsNullOrEmpty(id))
                {
                    continue;
                }
                var cue = Array.Find(catalog.Cues, c => c.Id == id);
                string context = $"{owner} {field.Name} [{id}]";
                if (cue == null || !Keys(type).Contains(field.Name))
                {
                    throw new InvalidDataException($"{context} 引用了缺失或不适用的 Cue。");
                }
                string error = BindingError(cue, field.Name, type);
                if (error != null) throw new InvalidDataException($"{context} {error}");
            }
        }
    }
}
