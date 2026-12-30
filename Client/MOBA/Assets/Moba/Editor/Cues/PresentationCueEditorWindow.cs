using System;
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
        private Vector2 _list, _scroll;
        private SerializedObject _serialized;
        private string _filter = "";
        private GUIStyle _cueButton;

        internal static PresentationCueCatalog Catalog =>
            AssetDatabase.LoadAssetAtPath<PresentationCueCatalog>("Assets/" + PresentationCueCatalog.AssetPath);

        [MenuItem("MOBA/表现 Cue 编辑器")]
        private static void OpenMenu() => Open(null);

        internal static void Open(string id)
        {
            var window = GetWindow<PresentationCueEditorWindow>("表现 Cue");
            if (!string.IsNullOrEmpty(id))
            {
                window._filter = "";
                window._index = Array.FindIndex(window._draft.Cues, cue => cue.Id == id);
                window._scroll = default;
            }
            window.Focus();
        }

        private void OnEnable()
        {
            minSize = new Vector2(720, 410);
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
                    _filter = "";
                    hasUnsavedChanges = true;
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
            using (new EditorGUILayout.VerticalScope(GUILayout.Width(252)))
            {
                _filter = EditorGUILayout.TextField(_filter, EditorStyles.toolbarSearchField);
                using var list = new EditorGUILayout.ScrollViewScope(_list);
                _list = list.scrollPosition;
                _cueButton ??= new GUIStyle(GUI.skin.button) { alignment = TextAnchor.MiddleLeft };
                for (int i = 0; i < _draft.Cues.Length; ++i)
                {
                    string id = _draft.Cues[i].Id ?? "";
                    if (id.IndexOf(_filter, StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        continue;
                    }
                    if (GUILayout.Toggle(i == _index, id, _cueButton) && _index != i)
                    {
                        GUI.FocusControl(null);
                        _index = i;
                        _scroll = default;
                    }
                }
            }
            using var view = new EditorGUILayout.ScrollViewScope(_scroll);
            _scroll = view.scrollPosition;
            if (_index >= 0 && _index < _draft.Cues.Length)
            {
                var selected = _serialized.FindProperty("Cues").GetArrayElementAtIndex(_index);
                EditorGUILayout.PropertyField(selected.FindPropertyRelative("Id"));
                EditorGUILayout.PropertyField(selected.FindPropertyRelative(nameof(GameplayCueConfig.InstancingPolicy)),
                    new GUIContent("Buff 实例策略", "PerInstance 每个 Buff 独立播放。PerOwner 同一持有者共享一份，最后一个来源消失时结束。"));
                EditorGUILayout.HelpBox("瞬时回调需填写 Duration。WhileActive 的负 Start 从结束时间倒推。PlayAnimation、CameraShake 和 SetMaterialProperty 请选择英雄挂点。", MessageType.Info);
                foreach (var phase in Phases)
                {
                    DrawActions(selected, phase);
                }
                if (GUILayout.Button("删除 Cue") && EditorUtility.DisplayDialog("删除 Cue", _draft.Cues[_index].Id, "删除", "取消"))
                {
                    _serialized.FindProperty("Cues").DeleteArrayElementAtIndex(_index--);
                }
            }
            if (_serialized.ApplyModifiedProperties())
            {
                hasUnsavedChanges = true;
            }
            if (_draft.Validate() is string error)
            {
                EditorGUILayout.HelpBox(error, MessageType.Error);
            }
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
            EditorGUILayout.LabelField(hint, EditorStyles.miniLabel);
            for (int i = 0; i < actions.arraySize; ++i)
            {
                using var box = new EditorGUILayout.VerticalScope(EditorStyles.helpBox);
                var item = actions.GetArrayElementAtIndex(i);
                var type = item.FindPropertyRelative(nameof(CueAction.Type));
                using (new EditorGUILayout.HorizontalScope())
                {
                    item.isExpanded = EditorGUILayout.Foldout(item.isExpanded, $"#{i + 1}", true);
                    int choice = EditorGUILayout.Popup(type.enumValueIndex, ActionNames, GUILayout.MinWidth(155));
                    if (choice != type.enumValueIndex)
                    {
                        type.enumValueIndex = choice;
                        item.isExpanded = true;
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
                        break;
                    }
                    if (GUILayout.Button("移除", GUILayout.Width(44)))
                    {
                        actions.DeleteArrayElementAtIndex(i);
                        break;
                    }
                }
                if (!item.isExpanded)
                {
                    continue;
                }
                var kind = (CueActionType)type.enumValueIndex;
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
            actions.GetArrayElementAtIndex(list.Length - 1).isExpanded = true;
            hasUnsavedChanges = true;
        }

        private static string Select(string key, string id, PresentationCueCatalog catalog)
        {
            var names = catalog.Cues.Select(cue => cue.Id).ToList();
            int index = names.IndexOf(id) + 1;
            names.Insert(0, "无");
            if (index == 0 && !string.IsNullOrEmpty(id))
            {
                index = names.Count;
                names.Add(id + "（缺失）");
            }
            int selected = EditorGUILayout.Popup(key, index, names.ToArray());
            return selected == index ? id : selected == 0 ? null : names[selected];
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

        internal static void DrawBindings(ref PresentationBindings binding, string type = null)
        {
            var catalog = Catalog;
            foreach (var key in Keys(type))
            {
                var field = typeof(PresentationBindings).GetField(key);
                var id = binding == null ? null : (string)field.GetValue(binding);
                using var row = new EditorGUILayout.HorizontalScope();
                var choice = Select(char.ToLowerInvariant(key[0]) + key.Substring(1), id, catalog);
                if (choice != id)
                {
                    binding ??= new PresentationBindings();
                    field.SetValue(binding, choice);
                }
                if (GUILayout.Button("编辑", GUILayout.Width(44)))
                {
                    Open(choice);
                }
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
                bool instant = field.Name is not ("Active" or "Windup" or "Recovery");
                if (instant && cue.Executed.Length == 0)
                {
                    throw new InvalidDataException($"{context} 需要配置 Executed。");
                }
                if (!instant && !cue.HasLifecycle)
                {
                    throw new InvalidDataException($"{context} 需要配置 OnActive、WhileActive 或 Removed。");
                }
                if (!instant && type == nameof(AbilityNodeKind.CreateProjectile) && cue.WhileActive.Any(p => p.Start < 0))
                {
                    throw new InvalidDataException($"{context} 的弹道结束时刻未知，不能使用负 Start。");
                }
            }
        }
    }
}
