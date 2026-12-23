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
        internal static string Title(string name) => name switch
        {
            "None" => "无", "BasicAttack" => "普攻", "Skill" => "技能", "Move" => "移动", "Independent" => "独立能力",
            "Exclusive" => "独占", "Keep" => "保留", "Replace" => "替换", "Clear" => "清除", "Reject" => "拒绝",
            "Allow" => "允许", "Interrupt" => "打断", "Continue" => "继续", "Suspend" => "暂停", "Inherit" => "继承",
            "Windup" => "前摇", "Charging" => "蓄力", "Holding" => "持续按住", "Channeling" => "引导",
            "Dashing" => "位移中", "Recovery" => "后摇", "Root" => "定身", "Silence" => "沉默",
            "Disarm" => "缴械", "Stun" => "眩晕", "Sleep" => "睡眠", "Fear" => "恐惧", "Charm" => "魅惑",
            "Taunt" => "嘲讽", "Knockback" => "击退", "Knockup" => "击飞", "Slow" => "减速", "Blind" => "致盲",
            "Disable" => "禁止行动", "ForcedMovement" => "强制运动", "Displacement" => "位移技",
            "Defense" => "防御", "Channel" => "引导", "Charge" => "蓄力", "Toggle" => "开关",
            "Cleanse" => "净化", "EnhanceAttack" => "强化普攻",
            _ => name
        };

        internal static string Choice<T>(string label, string value) where T : struct, Enum
        {
            var names = Enum.GetNames(typeof(T));
            int next = EditorGUILayout.Popup(label, Array.IndexOf(names, value), names.Select(Title).ToArray());
            return names[next];
        }

        internal static void Toggle(ref string[] values, string value, string title)
        {
            bool has = values != null && Array.IndexOf(values, value) >= 0;
            if (GUILayout.Toggle(has, title, EditorStyles.miniButton) == has) return;
            var list = new List<string>(values ?? Array.Empty<string>());
            if (has) list.Remove(value);
            else list.Add(value);
            values = list.ToArray();
        }
    }
}
