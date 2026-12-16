using System;
using FixedNumerics;

namespace Moba.Battle.Serialization
{
    /// <summary>按字段约定的每世界单位刻度数转换。协议精度独立于定点数的存储格式。</summary>
    public static class BattleQuantization
    {
        /// <summary>取最近的刻度，中点远离零。超出 Int32 范围时抛出 OverflowException。</summary>
        public static int Quantize(FixedPoint value, int unitsPerWorldUnit)
        {
            if (unitsPerWorldUnit <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(unitsPerWorldUnit));
            }

            return FixedMath.Round(value * unitsPerWorldUnit).ToInt();
        }

        /// <summary>按比例还原。无法精确表示的刻度遵循 FixedPoint.FromRatio 的向零截断规则。</summary>
        public static FixedPoint Dequantize(int value, int unitsPerWorldUnit)
        {
            if (unitsPerWorldUnit <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(unitsPerWorldUnit));
            }

            return FixedPoint.FromRatio(value, unitsPerWorldUnit);
        }
    }
}
