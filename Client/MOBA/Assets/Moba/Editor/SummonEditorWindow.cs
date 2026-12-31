using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Moba.Battle;
using Moba.Share.Data;
using UnityEditor;
using UnityEngine;
using static Moba.Editor.HeroEditorWindow;

namespace Moba.Editor
{
    public sealed class SummonEditorWindow : SkillObjectEditorWindow
    {
        private SummonConfig _item;
        protected override string FilePath => SummonConfigLoader.GetFilePath(Id, DataRoot);

        [MenuItem("MOBA/召唤物编辑器")]
        private static void ShowEditor() => GetWindow<SummonEditorWindow>("召唤物编辑器");

        internal static void Open(int id) => GetWindow<SummonEditorWindow>("召唤物编辑器").SelectItem(id);

        protected override IEnumerable<(int Id, string Name)> Items() =>
            SummonConfigLoader.LoadAll(DataRoot).Values.Select(v => (v.Id, v.Name));

        protected override void LoadDraft(bool create)
        {
            _item = create ? new SummonConfig
            {
                MovementMode = nameof(BattleUnitMovementMode.Stationary),
                Presentation = new UnitPresentationConfig(),
                Attributes = new UnitAttributeConfig
                {
                    MaxHealth = 500, CollisionRadius = .4, PathingRadius = .5, AttackIntervalSeconds = 1
                },
                Abilities = Array.Empty<UnitAbilityBindingConfig>()
            } : SummonConfigLoader.Load(Id, DataRoot);
            Name = _item.Name;
            if (!create) ReadReferences(n => n.SummonId == Id);
        }

        protected override void SaveDraft()
        {
            _item.Id = Id;
            _item.Name = Name;
            _ = new BattleConfig(DataRoot, summonDraft: _item);
            if (!AssetDatabase.LoadAssetAtPath<GameObject>("Assets/" + _item.Presentation.PrefabPath))
                throw new InvalidDataException("找不到召唤物模型。");
            SummonConfigLoader.Save(_item, DataRoot);
        }

        protected override void DrawProperties()
        {
            _item.Presentation.PrefabPath = EditorGUILayout.TextField("模型路径", _item.Presentation.PrefabPath);
            _item.Presentation.ModelScale = EditorGUILayout.DoubleField("模型缩放（0 为默认）", _item.Presentation.ModelScale);
            _item.MovementMode = EditorGUILayout.EnumPopup("移动模式", Enum.Parse<BattleUnitMovementMode>(_item.MovementMode)).ToString();
        }

        protected override void DrawDraft()
        {
            EditorGUILayout.LabelField("基础属性", EditorStyles.boldLabel);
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
