using System;
using System.IO;
using System.Linq;
using System.Runtime.Serialization.Json;
using Moba.Battle;
using Moba.Share.Data;
using UnityEditor;
using UnityEngine;
using static Moba.Editor.BattleRuleFields;

namespace Moba.Editor
{
    public sealed partial class AbilityEditorWindow : ISerializationCallbackReceiver
    {
        [SerializeField] private byte[] _draft;
        [NonSerialized] private BattleRulesConfig _global;
        private string _globalError;

        // Unity 内联序列化会把空的嵌套覆盖对象实例化。重载脚本时连同未通过校验的草稿原样保留。
        public void OnBeforeSerialize()
        {
            if (!_dirty) { _draft = null; return; }
            using var stream = new MemoryStream();
            new DataContractJsonSerializer(typeof(AbilityConfig)).WriteObject(stream, _ability);
            _draft = stream.ToArray();
        }

        public void OnAfterDeserialize()
        {
            if (_dirty && _draft?.Length > 0)
            {
                using var stream = new MemoryStream(_draft);
                _ability = (AbilityConfig)new DataContractJsonSerializer(typeof(AbilityConfig)).ReadObject(stream);
            }
        }

        private void LoadGlobal()
        {
            try
            {
                _global = BattleRulesConfigLoader.Load(DataRoot);
                _globalError = null;
            }
            catch (Exception ex)
            {
                _global = null;
                _globalError = ex.Message;
            }
            Repaint();
        }

        private void OnDisable() => BattleRulesEditorWindow.Saved -= LoadGlobal;

        private void DrawConflict()
        {
            var c = _ability.Conflict;
            EditorGUILayout.Space();

            if (c == null)
            {
                if (GUILayout.Button("添加技能冲突配置"))
                {
                    _ability.Conflict = new AbilityConflictConfig();
                    GUI.changed = true;
                }
            }
            else
            {
                if (GUILayout.Button("移除本技能冲突配置（含标签）"))
                {
                    _ability.Conflict = null;
                    GUI.changed = true;
                    return;
                }
                string group = c.Group.ToString();
                string choice = Choice<AbilityActivationGroup>("激活组", group);
                if (choice != group) c.ActivationGroup = choice;
                EditorGUILayout.LabelField("技能标签", EditorStyles.boldLabel);
                using (new EditorGUILayout.HorizontalScope())
                {
                    foreach (AbilityTag tag in Enum.GetValues(typeof(AbilityTag)))
                        if (tag != AbilityTag.None) Toggle(ref c.Tags, AbilityConflictConfig.TagPrefix + tag, Title(tag.ToString()));
                }
                if (c.Group == AbilityActivationGroup.Exclusive || c.IntentOverrides != null || c.ActionOverrides != null
                    || c.PhaseOverrides?.Length > 0)
                    DrawOverrides(c);
            }

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("最终生效值（使用已保存的全局规则）", EditorStyles.boldLabel);
            if (_globalError != null) EditorGUILayout.HelpBox(_globalError, MessageType.Error);
            else if (AbilityConfigLoader.Validate(_ability) == null) BattleRuleMatrix.Resolved(_global.CompileSkill(_ability));
        }

        private void DrawOverrides(AbilityConflictConfig c)
        {
            EditorGUILayout.Space(8);
            var rows = c.PhaseOverrides ?? Array.Empty<ActionRuleConfig>();
            var available = AbilityConflictConfig.Phases(_ability).Select(p => p.ToString()).ToArray();
            var phases = available.Union(rows.Select(row => row.Phase)).ToArray();
            var grid = BattleRuleMatrix.Begin("覆盖规则", phases.Length + 2);
            if (grid.Override(0, "待处理意图", c.IntentOverrides != null))
            {
                c.IntentOverrides ??= new IntentRuleConfig();
                grid.Intent(0, c.IntentOverrides, true);
            }
            else c.IntentOverrides = null;

            if (grid.Override(1, "所有动作阶段", c.ActionOverrides != null))
            {
                c.ActionOverrides ??= new ActionRuleConfig();
                grid.Action(1, c.ActionOverrides, true);
            }
            else c.ActionOverrides = null;

            for (int i = 0; i < phases.Length; i++)
            {
                string phase = phases[i];
                var row = rows.FirstOrDefault(r => r.Phase == phase);
                string title = Title(phase) + (available.Contains(phase) ? "" : " (不匹配)");
                bool enabled = grid.Override(i + 2, title, row != null);
                if (enabled != (row != null))
                {
                    if (enabled)
                    {
                        row = new ActionRuleConfig { Phase = phase };
                        rows = rows.Append(row).ToArray();
                    }
                    else rows = rows.Where(r => r != row).ToArray();
                    c.PhaseOverrides = rows;
                }
                if (enabled) grid.Action(i + 2, row, true);
            }
            EditorGUILayout.LabelField("勾选行名开启覆盖，点击单元格修改。指定阶段优先于所有动作阶段，继承时沿用上层设置。", EditorStyles.wordWrappedMiniLabel);
        }
    }
}
