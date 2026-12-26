using System;
using System.IO;
using System.Linq;
using System.Runtime.Serialization.Json;
using Moba.Battle;
using Moba.Share.Data;
using UnityEditor;
using UnityEngine;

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

        private static bool Explicit(string value) => value != null && value != "Inherit";
        private static bool Empty(ActionRuleConfig row) => !Explicit(row.Move) && !Explicit(row.BasicAttack) &&
            !Explicit(row.Skill) && !Explicit(row.Independent) && !Explicit(row.ExistingMovement);

        private void SaveOverride(AbilityConflictConfig conflict)
        {
            var intent = conflict.IntentOverrides;
            if (intent != null && !Explicit(intent.Move) && !Explicit(intent.BasicAttack) && !Explicit(intent.Skill) && !Explicit(intent.Independent))
                conflict.IntentOverrides = null;
            if (conflict.ActionOverrides != null && Empty(conflict.ActionOverrides)) conflict.ActionOverrides = null;
            if (conflict.PhaseOverrides != null)
            {
                conflict.PhaseOverrides = conflict.PhaseOverrides.Where(row => !Empty(row)).ToArray();
                if (conflict.PhaseOverrides.Length == 0) conflict.PhaseOverrides = null;
            }
            _ability.Conflict = conflict.Group == AbilityActivationGroup.Exclusive && conflict.IntentOverrides == null &&
                conflict.ActionOverrides == null && conflict.PhaseOverrides == null ? null : conflict;
            SetDirty(true);
            Repaint();
        }

        private void SetIntent(BattleOperation operation, string value)
        {
            var conflict = _ability.Conflict ?? new AbilityConflictConfig();
            var row = conflict.IntentOverrides ??= new IntentRuleConfig();
            switch (operation)
            {
                case BattleOperation.Move: row.Move = value; break;
                case BattleOperation.BasicAttack: row.BasicAttack = value; break;
                case BattleOperation.Skill: row.Skill = value; break;
                case BattleOperation.Independent: row.Independent = value; break;
            }
            SaveOverride(conflict);
        }

        private void SetAction(string phase, int column, string value)
        {
            var conflict = _ability.Conflict ?? new AbilityConflictConfig();
            ActionRuleConfig row;
            if (phase == null) row = conflict.ActionOverrides ??= new ActionRuleConfig();
            else
            {
                var rows = conflict.PhaseOverrides ?? Array.Empty<ActionRuleConfig>();
                row = rows.FirstOrDefault(r => r.Phase == phase);
                if (row == null)
                {
                    row = new ActionRuleConfig { Phase = phase };
                    conflict.PhaseOverrides = rows.Append(row).ToArray();
                }
            }
            switch (column)
            {
                case (int)BattleOperation.Move: row.Move = value; break;
                case (int)BattleOperation.BasicAttack: row.BasicAttack = value; break;
                case (int)BattleOperation.Skill: row.Skill = value; break;
                case (int)BattleOperation.Independent: row.Independent = value; break;
                case 4: row.ExistingMovement = value; break;
            }
            SaveOverride(conflict);
        }

        private void DrawConflict()
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("conflict · " + nameof(AbilityConflictConfig), EditorStyles.boldLabel);
            var conflict = _ability.Conflict;
            var group = conflict?.Group ?? AbilityActivationGroup.Exclusive;
            var choice = EnumField("activationGroup", group);
            if (choice != group)
            {
                conflict ??= new AbilityConflictConfig();
                conflict.ActivationGroup = choice == AbilityActivationGroup.Exclusive ? null : choice.ToString();
                SaveOverride(conflict);
                GUIUtility.ExitGUI();
            }
            if (group == AbilityActivationGroup.Independent)
            {
                EditorGUILayout.HelpBox("Independent 不占用主动作，使用当前意图和动作的 Independent 列。", MessageType.Info);
                if (conflict.IntentOverrides != null || conflict.ActionOverrides != null || conflict.PhaseOverrides?.Length > 0)
                    EditorGUILayout.HelpBox("已有覆盖仍保留。请切回 Exclusive，右键清除覆盖后再切换。", MessageType.Warning);
                return;
            }
            if (_globalError != null)
            {
                EditorGUILayout.HelpBox(_globalError, MessageType.Error);
                return;
            }

            // 用运行时的编译结果显示当前技能草稿。没有覆盖的单元格只读父级值，不把继承结果写回 JSON。
            var resolved = _global.CompileSkill(_ability);
            var specific = conflict?.PhaseOverrides ?? Array.Empty<ActionRuleConfig>();
            var phases = AbilityConflictConfig.Phases(_ability).Select(p => p.ToString()).Union(specific.Select(r => r.Phase)).ToArray();
            var common = conflict?.ActionOverrides;
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("灰色为继承值，蓝色为当前行覆盖。左键修改，右键恢复继承。悬停查看来源。", EditorStyles.wordWrappedMiniLabel);
            var grid = BattleRuleMatrix.BeginSkill(1 + phases.Length + (common == null ? 0 : 1));
            grid.Label(0, "intentOverrides");
            for (int col = 0; col < 4; ++col)
            {
                var op = (BattleOperation)col;
                bool own = Explicit(conflict?.IntentOverrides?[op]);
                grid.SkillCell<BattleIntentConflict>(0, col, resolved.Intent[op].ToString(), own,
                    own ? "intentOverrides" : "BattleRules.json", v => SetIntent(op, v));
            }

            int line = 1;
            if (common != null) DrawActionRow(grid, line++, null, common, null, null);
            bool hasInactive = false;
            foreach (string phase in phases)
            {
                bool active = resolved.TryGetAction(Enum.Parse<AbilityPhase>(phase), out var action);
                hasInactive |= !active;
                var row = specific.FirstOrDefault(r => r.Phase == phase);
                DrawActionRow(grid, line++, phase, row, common, active ? action : null);
            }
            if (hasInactive)
                EditorGUILayout.HelpBox("* 标记的阶段已不适用。右键清除该行覆盖，或恢复对应的技能配置。", MessageType.Warning);
            if (phases.Length != 0)
                EditorGUILayout.LabelField("阶段单元格的 actionOverrides 子菜单可设置所有阶段的共用值。phaseOverrides 优先于 actionOverrides。",
                    EditorStyles.wordWrappedMiniLabel);
        }

        private static string ActionValue(ActionRuleConfig row, int col) =>
            col == 4 ? row?.ExistingMovement : row?[(BattleOperation)col];

        private void DrawActionRow(BattleRuleMatrix grid, int line, string phase, ActionRuleConfig row,
            ActionRuleConfig common, BattleActionRule? resolved)
        {
            bool inactive = phase != null && !resolved.HasValue;
            grid.Label(line, phase == null ? "actionOverrides" : inactive ? $"{phase} *" : phase);
            for (int i = 0; i < 5; ++i)
            {
                int col = i;
                string raw = ActionValue(row, col);
                bool own = Explicit(raw);
                string value = own ? raw : null;
                if (resolved is BattleActionRule rule)
                    value = col == 4 ? rule.ExistingMovement.ToString() : rule.Incoming[(BattleOperation)col].ToString();
                string source = phase == null ? "actionOverrides" : own ? $"phaseOverrides.{phase}" :
                    Explicit(ActionValue(common, col)) ? "actionOverrides" : "BattleRules.json";
                Action<string> change = v => SetAction(phase, col, v);
                Action<string> all = resolved.HasValue ? v => SetAction(null, col, v) : null;
                if (col == 4) grid.SkillCell<BattleExistingMovement>(line, col, value, own, source, change, all, inactive);
                else grid.SkillCell<BattleActionConflict>(line, col, value, own, source, change, all, inactive);
            }
        }
    }
}
