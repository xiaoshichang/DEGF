using System;
using Moba.Battle;

namespace Moba.Client
{
    /// <summary>联机和回放共用的单次渲染输入。</summary>
    internal ref struct BattlePresentationRenderParams
    {
        internal ulong FrameID;
        internal BattleWorldState World;
        internal BattleWorldState NextWorld;
        internal ReadOnlySpan<BattleHeroState> Heroes;
        internal ReadOnlySpan<BattleHeroState> NextHeroes;
        internal float RenderAlpha;
        internal float LocalAlpha;
        internal int PredictedSlot;
        internal BattleHeroState PredictedPrevious;
        internal BattleHeroState PredictedCurrent;
        internal double PredictedSeconds;
        internal ClientBasicAttackPrediction Attack;
        internal BattleAbilityInputController Input;
        internal ClientBattleFrameStateSync Sync;
        internal bool IsReplay;
        internal float PlaybackRate;
    }

    /// <summary>只在本轮 Render 内借用权威帧，禁止跨帧持有历史窗口中的数据。</summary>
    internal readonly ref struct BattlePresentationFrame
    {
        internal readonly ReadOnlySpan<BattleHeroState> Heroes;
        internal readonly ReadOnlySpan<BattleHeroState> NextHeroes;
        internal readonly BattleWorldState World;
        internal readonly BattleWorldState NextWorld;
        internal BattleWorldState VisibleWorld => RenderAlpha >= 1 ? NextWorld : World;
        internal readonly float RenderAlpha;
        internal readonly double RenderSeconds;
        internal readonly int PredictedSlot;
        internal readonly BattleHeroState PredictedPrevious;
        internal readonly BattleHeroState PredictedCurrent;
        internal readonly float LocalAlpha;
        internal readonly double PredictedSeconds;
        internal readonly double? AttackWindup;
        internal readonly uint CancelledAttack;

        internal BattlePresentationFrame(in BattlePresentationRenderParams args)
        {
            World = args.World;
            NextWorld = args.NextHeroes.IsEmpty ? World : args.NextWorld;
            Heroes = args.Heroes;
            NextHeroes = args.NextHeroes.IsEmpty ? Heroes : args.NextHeroes;
            RenderAlpha = args.NextHeroes.IsEmpty ? 0 : args.RenderAlpha;
            RenderSeconds = (args.FrameID + (double)RenderAlpha) / BattleInstance.FrameRate;
            LocalAlpha = args.LocalAlpha;
            PredictedSlot = args.PredictedSlot;
            PredictedPrevious = args.PredictedPrevious;
            PredictedCurrent = args.PredictedCurrent;
            PredictedSeconds = args.PredictedSeconds;
            CancelledAttack = args.Attack?.CancelledActionSequence ?? 0;
            bool atNext = RenderAlpha >= 1;
            AttackWindup = args.Attack == null || Heroes.IsEmpty ? null : args.Attack.Sample(
                atNext ? NextHeroes[PredictedSlot] : Heroes[PredictedSlot], atNext ? args.FrameID + 1 : args.FrameID,
                RenderSeconds, PredictedSeconds);
        }
    }
}
