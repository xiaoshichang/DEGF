using System;
using System.Collections.Generic;
using System.Linq;
using Moba.Battle;
using Moba.Share.Data;
using UnityEditor;
using UnityEngine;

namespace Moba.Editor
{
    internal static class BattleRuleFields
    {
        internal static string Title(string name) => BattleTagRegistry.TryGet(name, out var tag) ? tag.DisplayName : name switch
        {
            "None" => "无", "BasicAttack" => "普攻", "Skill" => "技能", "Move" => "移动", "Independent" => "独立能力",
            "Exclusive" => "独占", "Keep" => "保留", "Replace" => "替换", "Clear" => "清除", "Reject" => "拒绝",
            "Allow" => "允许", "Interrupt" => "打断", "Continue" => "继续", "Suspend" => "暂停", "Inherit" => "继承",
            "Windup" => "前摇", "Charging" => "蓄力", "Holding" => "持续按住", "Channeling" => "引导",
            "Dashing" => "位移中", "Executing" => "技能执行中", "Recovery" => "后摇",
            "Fear" => "恐惧", "Charm" => "魅惑", "Taunt" => "嘲讽",
            "Disable" => "禁止行动", "ForcedMovement" => "强制运动",
            _ => name
        };

        internal static string Choice<T>(string label, string value) where T : struct, Enum
        {
            var names = Enum.GetNames(typeof(T));
            int next = EditorGUILayout.Popup(label, Array.IndexOf(names, value), names.Select(Title).ToArray());
            return names[next];
        }

        internal static void SkillTags(string label, ref string[] names, bool useNames = false) =>
            Tags(label, ref names, BattleTags.Ability, useNames);

        internal static void Tags(string label, ref string[] names, BattleTag root, bool useNames = true)
        {
            var selected = names ?? Array.Empty<string>();
            bool hasControl = selected.Any(name => BattleTagRegistry.TryGet(name, out var tag) && tag.Matches(BattleTags.State_Control));
            var options = BattleTagRegistry.All.Where(t => t.Matches(root) && !selected.Contains(t.Name) &&
                (!t.Matches(BattleTags.State_Control) || !hasControl && BattleStatusRule.IsControl(t))).ToArray();
            GUIContent Label(BattleTag tag) => useNames ? new GUIContent(tag.Name, $"{tag.DisplayName}  {tag.Description}")
                : new GUIContent($"{tag.DisplayName}    {tag.Name}", tag.Description);
            using (new EditorGUILayout.HorizontalScope())
            {
                int pick = EditorGUILayout.Popup(new GUIContent(label), 0, options.Select(Label).Prepend(new GUIContent("＋ 添加标签")).ToArray());
                if (pick > 0)
                {
                    names = selected.Append(options[pick - 1].Name).ToArray();
                }
                if (GUILayout.Button("管理标签", EditorStyles.miniButton, GUILayout.Width(70)))
                {
                    BattleTagEditorWindow.Open();
                }
            }
            foreach (string name in selected)
            {
                using var row = new EditorGUILayout.HorizontalScope();
                EditorGUILayout.LabelField(BattleTagRegistry.TryGet(name, out var tag) ? Label(tag) : new GUIContent($"未知标签 {name}"));
                if (GUILayout.Button("移除", EditorStyles.miniButton, GUILayout.Width(50)))
                {
                    names = selected.Where(n => n != name).ToArray();
                    GUI.changed = true;
                }
            }
        }

        internal static void Toggle(ref string[] values, string value, string title)
        {
            bool has = values != null && Array.IndexOf(values, value) >= 0;
            if (GUILayout.Toggle(has, title, EditorStyles.miniButton) == has)
            {
                return;
            }
            var list = new List<string>(values ?? Array.Empty<string>());
            if (has)
            {
                list.Remove(value);
            }
            else
            {
                list.Add(value);
            }
            values = list.ToArray();
        }
    }
}
