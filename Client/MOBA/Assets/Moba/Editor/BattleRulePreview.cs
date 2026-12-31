using System;
using System.Linq;
using Moba.Battle;
using Moba.Share.Data;
using UnityEditor;
using UnityEngine;
using static Moba.Editor.BattleRuleFields;

namespace Moba.Editor
{
    /// <summary>只读预览。状态模板先作用于既有意图和动作，再仲裁一条新的普通操作。</summary>
    internal sealed class BattleRulePreview
    {
        private int _pending, _active, _phase;
        private string[] _selected = Array.Empty<string>();
        private bool _cleanse, _sameTarget;
        internal int Incoming;

        private static string Source(string common, string phase = null) =>
            phase != null && phase != "Inherit" ? "阶段覆盖"
                : common != null && common != "Inherit" ? "技能覆盖" : "全局默认";

        internal void Draw(BattleRulesConfig rules, AbilityConfig[] skills)
        {
            EditorGUILayout.HelpBox("使用当前全局草稿和磁盘上的技能。模拟一条新操作，状态和动作不会写入对局。", MessageType.Info);
            var exclusive = skills.Where(s => s.Conflict?.Group != AbilityActivationGroup.Independent).ToArray();
            var staged = exclusive.Where(s => AbilityConflictConfig.Phases(s).Any()).ToArray();

            AbilityConflictRules Pick(string label, ref int index, string first, AbilityConfig[] options)
            {
                var names = new[] { first }.Concat(options.Select(s => $"{s.Id}  {s.Name}")).ToArray();
                index = EditorGUILayout.Popup(label, index < names.Length ? index : 0, names);
                return index == 0 ? null : rules.CompileSkill(options[index - 1]);
            }

            var pending = Pick("待处理意图", ref _pending, "无", exclusive);
            var active = Pick("当前动作", ref _active, "无", staged);
            string key = null;
            BattleActionRule? action = null;
            var activeConflict = _active > 0 ? staged[_active - 1].Conflict : null;
            ActionRuleConfig phaseOverride = null;
            if (active != null)
            {
                var phases = Enum.GetValues(typeof(AbilityPhase)).Cast<AbilityPhase>()
                    .Where(p => active.TryGetAction(p, out _)).ToArray();
                _phase = EditorGUILayout.Popup("动作阶段", _phase < phases.Length ? _phase : 0,
                    phases.Select(p => Title(p.ToString())).ToArray());
                var phase = phases[_phase];
                phaseOverride = activeConflict?.PhaseOverrides?.SingleOrDefault(row => row.Phase == phase.ToString());
                key = (staged[_active - 1].IsBasicAttack ? AbilityType.BasicAttack : AbilityType.Skill) + "." + phase;
                active.TryGetAction(phase, out var resolved);
                action = resolved;
            }
            var incoming = Pick("新操作", ref Incoming, "移动", skills);
            var operation = Incoming == 0 ? BattleOperation.Move : skills[Incoming - 1].IsBasicAttack ? BattleOperation.BasicAttack
                : incoming.ActivationGroup == AbilityActivationGroup.Independent ? BattleOperation.Independent : BattleOperation.Skill;
            bool repeat = _pending > 0 && exclusive[_pending - 1].IsBasicAttack && operation == BattleOperation.BasicAttack
                && (_active == 0 || staged[_active - 1].IsBasicAttack);
            if (repeat)
            {
                _sameTarget = EditorGUILayout.ToggleLeft("与原普攻为同一目标，保留原序号和起手", _sameTarget);
            }

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("叠加状态", EditorStyles.boldLabel);
            for (int i = 0; i < rules.StatusRules.Length; i += 6)
            {
                using var line = new EditorGUILayout.HorizontalScope();
                foreach (var state in rules.StatusRules.Skip(i).Take(6))
                {
                    Toggle(ref _selected, state.Status, Title(state.Status));
                }
            }
            _cleanse = EditorGUILayout.ToggleLeft("模拟净化，排除所有可净化状态", _cleanse);
            var states = rules.StatusRules.Where(s => _selected.Contains(s.Status) && !(_cleanse && s.Dispellable)).ToArray();
            var forced = states.Where(s => s.Priority > 0).OrderByDescending(s => s.Priority).FirstOrDefault();
            var incomingTags = Incoming > 0 ? skills[Incoming - 1].ResolveTags() : default;
            var blockedBy = states.Where(s => s.Blocks(operation, incomingTags)).ToArray();
            var interruptedBy = states.Where(s => key != null && s.Interrupt.Contains(key)).ToArray();
            var policy = BlockedIntentPolicy.Keep;
            if (pending != null)
            {
                var kind = exclusive[_pending - 1].IsBasicAttack ? BattleOperation.BasicAttack : BattleOperation.Skill;
                var pendingTags = exclusive[_pending - 1].ResolveTags();
                foreach (var state in states.Where(s => s.Blocks(kind, pendingTags)))
                {
                    var value = Enum.Parse<BlockedIntentPolicy>(state.BlockedIntent);
                    if (value > policy)
                    {
                        policy = value;
                    }
                }
            }

            string Join(string[] values) => values.Length == 0 ? "无" : string.Join("、", values.Select(Title));
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("状态合并", EditorStyles.boldLabel);
            EditorGUILayout.LabelField("禁止项", Join(states.SelectMany(s => s.Block).Distinct().ToArray()));
            EditorGUILayout.LabelField("强制行为", forced == null ? "无" : $"{Title(forced.Behavior)}  ({forced.Priority})");
            EditorGUILayout.LabelField("状态对旧意图", pending == null ? "无" : Title(policy.ToString()));
            EditorGUILayout.LabelField("打断旧动作的状态", Join(interruptedBy.Select(s => s.Status).ToArray()));
            EditorGUILayout.LabelField("阻止新操作的状态", Join(blockedBy.Select(s => s.Status).ToArray()));

            foreach (var state in blockedBy)
            {
                var blocked = state.BlockedTags;
                for (int i = 0; i < blocked.Count; i++)
                {
                    for (int j = 0; j < incomingTags.Count; j++)
                    {
                        if (incomingTags[j].Matches(blocked[i]))
                        {
                            EditorGUILayout.LabelField($"{Title(state.Status)} 禁止 {blocked[i]}，命中 {incomingTags[j]}", EditorStyles.wordWrappedLabel);
                        }
                    }
                }
            }

            if (policy == BlockedIntentPolicy.Clear)
            {
                pending = null;
            }
            if (interruptedBy.Length > 0)
            {
                action = null;
            }
            var row = pending?.Intent ?? rules.Intent(BattleIntentKind.None);
            var result = BattleCommandArbiter.Resolve(operation, row, action, blockedBy.Length > 0,
                out var intent, out var effect, repeat && _sameTarget && pending != null);
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("新操作仲裁 · " + Title(operation.ToString()), EditorStyles.boldLabel);
            var intentOverride = pending != null ? exclusive[_pending - 1].Conflict?.IntentOverrides : null;
            EditorGUILayout.LabelField("意图规则", $"{Title(row[operation].ToString())}  ·  {Source(intentOverride?[operation])}");
            if (action.HasValue)
            {
                var common = activeConflict?.ActionOverrides;
                EditorGUILayout.LabelField("动作规则", $"{Title(action.Value.Incoming[operation].ToString())}  ·  {Source(common?[operation], phaseOverride?[operation])}");
                EditorGUILayout.LabelField("进入阶段时已有移动", $"{Title(action.Value.ExistingMovement.ToString())}  ·  {Source(common?.ExistingMovement, phaseOverride?.ExistingMovement)}");
            }
            string decision = result == BattleCommandResult.Accepted ? "接受" : "拒绝";
            string change = effect == BattleActionConflict.Interrupt ? "打断" : "不打断";
            EditorGUILayout.HelpBox($"{decision}新操作    意图 {Title(intent.ToString())}    动作 {change}", MessageType.Info);
        }
    }
}
