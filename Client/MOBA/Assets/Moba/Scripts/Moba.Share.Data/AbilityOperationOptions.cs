using System;
using System.Collections.Generic;
using System.IO;
using Moba.Battle;
using static Moba.Battle.AbilityTargetType;

namespace Moba.Share.Data
{
    public enum AbilityInputMode
    {
        Tap, Aim, Charge, SelectPair, Toggle, MoveTap, Hold, SelectTarget, TapPoint
    }

    /// <summary>瞄准时的预览样式，与实际命中判定分开。</summary>
    public enum AbilityIndicatorType
    {
        None, SelfCircle, DirectionArrow, Rectangle, Sector, ReturnArrow, DashArrow,
        GroundCircle, DashPoint, PlacementCircle, TargetCircle, Knockback, TargetPair
    }

    /// <summary>选项的持久化名称、编辑器标题及所需的目标类型。未限制目标时通用。</summary>
    public sealed class AbilityOperationOption
    {
        public string Name { get; }
        public string Title { get; }
        public string Hint { get; }
        private readonly AbilityTargetType[] _targets;

        internal AbilityOperationOption(Enum value, string title, params AbilityTargetType[] targets)
        {
            Name = value.ToString();
            Title = title;
            _targets = targets;
        }

        internal AbilityOperationOption(AbilityInputMode mode, string title, string hint, params AbilityTargetType[] targets)
            : this(mode, title, targets)
        {
            Hint = hint;
        }

        public bool Supports(AbilityTargetType target) => _targets.Length == 0 || Array.IndexOf(_targets, target) >= 0;
    }

    /// <summary>各维度独立声明可用选项。配置校验和编辑器共用同一份规则。</summary>
    public static class AbilityOperationOptions
    {
        public static readonly IReadOnlyList<AbilityOperationOption> Targets = Array.AsReadOnly(new AbilityOperationOption[]
        {
            new(Self, "自身"),
            new(Direction, "方向"),
            new(Point, "落点"),
            new(Enemy, "敌方单体"),
            new(Ally, "友方单体"),
            new(EnemyPair, "两名敌人")
        });

        public static readonly IReadOnlyList<AbilityOperationOption> InputModes = Array.AsReadOnly(new AbilityOperationOption[]
        {
            new(AbilityInputMode.Tap, "点击释放", "点击技能键立即提交一次施法。", Self),
            new(AbilityInputMode.Toggle, "点击开关", "点击开启，再次点击关闭，松手不关闭。", Self),
            new(AbilityInputMode.MoveTap, "移动定向点击", "点击时按移动摇杆方向释放，摇杆回中时沿角色当前朝向释放。", Direction),
            new(AbilityInputMode.Hold, "按住维持", "按下时锁定角色当前朝向，前摇结束后生效，松手结束。技能可提前结束。", Direction),
            new(AbilityInputMode.Aim, "拖动瞄准", "拖动技能轮盘调整目标，松手确认。", Direction, Point, Enemy, Ally),
            new(AbilityInputMode.SelectTarget, "点选单体", "点击技能键后，点选一个单位或其头像确认目标。", Enemy, Ally),
            new(AbilityInputMode.SelectPair, "依次点选双目标", "点击技能键后，依次点选两名不同的敌人，选齐后确认。", EnemyPair),
            new(AbilityInputMode.TapPoint, "点击地面", "点击技能键后，在场景中点选地面确认落点。", Point),
            new(AbilityInputMode.Charge, "按住蓄力", "按住蓄力并调整瞄准，松手或满蓄时释放。", Direction, Point)
        });

        public static readonly IReadOnlyList<AbilityOperationOption> IndicatorTypes = Array.AsReadOnly(new AbilityOperationOption[]
        {
            new(AbilityIndicatorType.None, "无"),
            new(AbilityIndicatorType.SelfCircle, "自身圆形", Self),
            new(AbilityIndicatorType.DirectionArrow, "方向箭头", Direction),
            new(AbilityIndicatorType.Rectangle, "矩形路径", Direction),
            new(AbilityIndicatorType.Sector, "扇形", Direction),
            new(AbilityIndicatorType.ReturnArrow, "往返箭头", Direction),
            new(AbilityIndicatorType.DashArrow, "位移箭头", Direction),
            new(AbilityIndicatorType.GroundCircle, "落点圆形", Point),
            new(AbilityIndicatorType.DashPoint, "位移落点", Point),
            new(AbilityIndicatorType.PlacementCircle, "放置范围", Point),
            new(AbilityIndicatorType.TargetCircle, "单体锁定圈", Enemy, Ally),
            new(AbilityIndicatorType.Knockback, "击退路径", Enemy),
            new(AbilityIndicatorType.TargetPair, "双目标连线", EnemyPair)
        });

        public static readonly IReadOnlyList<AbilityOperationOption> OutOfRangePolicies = Array.AsReadOnly(new AbilityOperationOption[]
        {
            new(AbilityOutOfRangePolicy.Reject, "拒绝释放"),
            new(AbilityOutOfRangePolicy.Chase, "追击至范围内", Enemy, Ally),
            new(AbilityOutOfRangePolicy.ClampToRange, "限制落点至射程内", Point)
        });

        internal static AbilityTargetType Validate(AbilityConfig config)
        {
            ValidateOption(Targets, config.TargetType, "目标类型");
            var target = Enum.Parse<AbilityTargetType>(config.TargetType);
            ValidateOption(InputModes, config.InputMode, "输入方式", target);
            ValidateOption(IndicatorTypes, config.IndicatorType, "指示器", target);
            ValidateOption(OutOfRangePolicies, config.OutOfRangePolicy, "超距策略", target);
            return target;
        }

        private static void ValidateOption(IReadOnlyList<AbilityOperationOption> options, string name, string label,
            AbilityTargetType? target = null)
        {
            foreach (var option in options)
            {
                if (option.Name != name)
                {
                    continue;
                }
                if (target.HasValue && !option.Supports(target.Value))
                {
                    throw new InvalidDataException($"{label}「{name}」不支持目标「{target}」。");
                }
                return;
            }
            throw new InvalidDataException($"未知的{label}「{name}」。");
        }
    }
}
