using System;
using System.IO;
using System.Linq;
using Moba.Battle;
using Moba.Share.Data;
using UnityEditor;
using UnityEngine;
using static Moba.Editor.HeroEditorWindow;

namespace Moba.Editor
{
    public sealed class SummonEditorWindow : EditorWindow
    {
        private SummonConfig _item;
        private Vector2 _scroll;
        private long _writeTime;
        private string _error;
        private string FilePath => SummonConfigLoader.GetFilePath(_item.Id, DataRoot);

        [MenuItem("MOBA/召唤物编辑器")]
        private static void ShowEditor() => GetWindow<SummonEditorWindow>("召唤物编辑器");

        internal static void Open(int id) => GetWindow<SummonEditorWindow>("召唤物编辑器").SelectItem(id);

        private void OnEnable()
        {
            saveChangesMessage = "保存召唤物的修改？";
            SelectItem(0);
        }

        private void SelectItem(int id)
        {
            if (hasUnsavedChanges && !EditorUtility.DisplayDialog("召唤物", "放弃未保存的修改？", "放弃", "取消")) return;
            try
            {
                var items = SummonConfigLoader.LoadAll(DataRoot);
                if (id == 0 && items.Count > 0) id = items.Keys[0];
                if (id <= 0)
                {
                    _item = new SummonConfig
                    {
                        Id = items.Count == 0 ? 1 : items.Keys.Last() + 1,
                        MovementMode = nameof(BattleUnitMovementMode.Stationary),
                        Presentation = new UnitPresentationConfig(),
                        Attributes = new UnitAttributeConfig
                        {
                            MaxHealth = 500, CollisionRadius = .4, PathingRadius = .5, AttackIntervalSeconds = 1
                        },
                        Abilities = Array.Empty<UnitAbilityBindingConfig>()
                    };
                    _writeTime = 0;
                }
                else
                {
                    _item = items[id];
                    _writeTime = File.GetLastWriteTimeUtc(FilePath).Ticks;
                }
                _error = null;
                hasUnsavedChanges = false;
                Repaint();
            }
            catch (Exception ex) { _error = ex.Message; }
        }

        public override void SaveChanges()
        {
            try
            {
                if (File.Exists(FilePath) && File.GetLastWriteTimeUtc(FilePath).Ticks != _writeTime)
                    throw new IOException("文件已存在或已被其他程序修改，请重新打开。");
                _ = new BattleConfig(DataRoot, summonDraft: _item);
                if (!AssetDatabase.LoadAssetAtPath<GameObject>("Assets/" + _item.Presentation.PrefabPath))
                    throw new InvalidDataException("找不到召唤物模型。");
                SummonConfigLoader.Save(_item, DataRoot);
                _writeTime = File.GetLastWriteTimeUtc(FilePath).Ticks;
                _error = null;
                base.SaveChanges();
            }
            catch (Exception ex) { _error = ex.Message; }
        }

        private void OnGUI()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                if (GUILayout.Button("打开", EditorStyles.toolbarDropDown))
                {
                    var menu = new GenericMenu();
                    foreach (var item in SummonConfigLoader.LoadAll(DataRoot).Values)
                        menu.AddItem(new GUIContent($"{item.Id} · {item.Name}"), item.Id == _item?.Id, () => SelectItem(item.Id));
                    menu.ShowAsContext();
                }
                if (GUILayout.Button("新建", EditorStyles.toolbarButton)) SelectItem(-1);
                if (_item != null && GUILayout.Button("保存", EditorStyles.toolbarButton)) SaveChanges();
            }
            if (_error != null) EditorGUILayout.HelpBox(_error, MessageType.Error);
            if (_item == null) return;
            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            EditorGUI.BeginChangeCheck();
            using (new EditorGUI.DisabledScope(_writeTime != 0))
                _item.Id = EditorGUILayout.IntField("ID", _item.Id);
            _item.Name = EditorGUILayout.TextField("名称", _item.Name);
            _item.Presentation.PrefabPath = EditorGUILayout.TextField("模型路径", _item.Presentation.PrefabPath);
            _item.Presentation.ModelScale = EditorGUILayout.DoubleField("模型缩放（0 为默认）", _item.Presentation.ModelScale);
            _item.MovementMode = EditorGUILayout.EnumPopup("移动模式", Enum.Parse<BattleUnitMovementMode>(_item.MovementMode)).ToString();
            DrawAttributes(_item.Attributes);
            EditorGUILayout.LabelField("技能槽", EditorStyles.boldLabel);
            foreach (AbilitySlot slot in Enum.GetValues(typeof(AbilitySlot)))
            {
                using var row = new EditorGUILayout.HorizontalScope();
                var binding = _item.Abilities.FirstOrDefault(x => x.Slot == slot.ToString());
                int id = EditorGUILayout.IntField(slot.ToString(), binding?.AbilityId ?? 0);
                if (id != 0 && binding == null)
                    _item.Abilities = _item.Abilities.Append(new UnitAbilityBindingConfig { Slot = slot.ToString(), AbilityId = id }).ToArray();
                else if (id == 0 && binding != null)
                    _item.Abilities = _item.Abilities.Where(x => x != binding).ToArray();
                else if (binding != null) binding.AbilityId = id;
                using var disabled = new EditorGUI.DisabledScope(id == 0);
                if (GUILayout.Button("编辑技能", GUILayout.Width(75))) AbilityEditorWindow.Open(id);
            }
            EditorGUILayout.LabelField("AI 行为（从上到下按优先级执行）", EditorStyles.boldLabel);
            _item.Behavior = DrawBehavior(_item.Behavior);
            if (EditorGUI.EndChangeCheck()) hasUnsavedChanges = true;
            EditorGUILayout.EndScrollView();
        }

        private static BehaviorConfig DrawBehavior(BehaviorConfig behavior)
        {
            string[] choices = { "无", nameof(BehaviorKind.AutoAttack), nameof(BehaviorKind.Priority) };
            int index = EditorGUILayout.Popup(behavior == null ? 0 : Array.IndexOf(choices, behavior.Type), choices);
            if (index == 0) return null;
            if (behavior?.Type != choices[index]) behavior = new BehaviorConfig { Type = choices[index] };
            if (index == 1) return behavior;
            EditorGUI.indentLevel++;
            var children = behavior.Children ?? Array.Empty<BehaviorConfig>();
            for (int i = 0; i < children.Length; ++i) children[i] = DrawBehavior(children[i]);
            if (GUILayout.Button("添加子行为")) children = children.Append(new BehaviorConfig { Type = choices[1] }).ToArray();
            behavior.Children = Array.FindAll(children, child => child != null);
            EditorGUI.indentLevel--;
            return behavior;
        }
    }
}
