using System;
using FixedTick;

namespace Moba.Battle
{
    /// <summary>双端共享的单局逻辑状态。驱动层决定何时推进，每次调用只执行一个固定步长。</summary>
    public sealed class BattleInstance
    {
        public const int TickRate = 30;

        /// <summary>本局最近完成的逻辑帧，首帧执行前为零。</summary>
        public ulong CurrentTick { get; private set; }

        public void FixedTick(in FixedTickContext context)
        {
            if (context.TickRate != TickRate || context.Tick != checked(CurrentTick + 1))
            {
                throw new InvalidOperationException(
                    $"Cannot advance battle from tick {CurrentTick} at {TickRate} Hz to tick {context.Tick} at {context.TickRate} Hz.");
            }

            // 后续在此执行局内系统，全部完成后再提交本帧帧号。
            CurrentTick = context.Tick;
        }
    }
}
