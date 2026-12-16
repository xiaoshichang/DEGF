using System;

namespace Moba.Battle
{
    public enum BattlePropertyFlag
    {
        Initial,
        Sync
    }

    /// <summary>描述局内开局属性和可同步状态。未标注的运行时引用、组件和句柄不参与状态传输。</summary>
    [AttributeUsage(AttributeTargets.Property)]
    public sealed class BattlePropertyAttribute : Attribute
    {
        public BattlePropertyFlag Flag { get; }

        public BattlePropertyAttribute(BattlePropertyFlag flag)
        {
            Flag = flag;
        }
    }
}
