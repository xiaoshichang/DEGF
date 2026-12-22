using System;

namespace Moba.Battle
{
    public enum BattlePropertyFlag
    {
        Initial,
        Sync,
        Inherit
    }

    /// <summary>描述局内开局属性和可同步状态。未标注的运行时引用、组件和句柄不参与状态传输。</summary>
    [AttributeUsage(AttributeTargets.Property | AttributeTargets.Field)]
    public sealed class BattlePropertyAttribute : Attribute
    {
        public BattlePropertyFlag Flag { get; }

        /// <summary>动态容器必须明确声明最大元素数。</summary>
        public int MaxCount { get; set; }

        public BattlePropertyAttribute(BattlePropertyFlag flag = BattlePropertyFlag.Inherit)
        {
            Flag = flag;
        }
    }
}
