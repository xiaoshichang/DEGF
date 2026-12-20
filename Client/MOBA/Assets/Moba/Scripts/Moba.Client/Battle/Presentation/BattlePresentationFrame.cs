using System;
using Moba.Battle;

namespace Moba.Client
{
    /// <summary>只在本轮 Render 内借用权威帧，禁止跨帧持有历史窗口中的数据。</summary>
    internal readonly ref struct BattlePresentationFrame
    {
        internal readonly ReadOnlySpan<BattleHeroState> Heroes;
        internal readonly ReadOnlySpan<BattleHeroState> NextHeroes;
        internal readonly float RenderAlpha;
        internal readonly int PredictedSlot;
        internal readonly BattleHeroState PredictedPrevious;
        internal readonly BattleHeroState PredictedCurrent;
        internal readonly float LocalAlpha;

        internal BattlePresentationFrame(ReadOnlySpan<BattleHeroState> from, ReadOnlySpan<BattleHeroState> next,
            float renderAlpha, int predictedSlot, in BattleHeroState predictedPrevious, in BattleHeroState predictedCurrent,
            float localAlpha)
        {
            Heroes = from;
            NextHeroes = next;
            RenderAlpha = renderAlpha;
            PredictedSlot = predictedSlot;
            PredictedPrevious = predictedPrevious;
            PredictedCurrent = predictedCurrent;
            LocalAlpha = localAlpha;
        }
    }
}
