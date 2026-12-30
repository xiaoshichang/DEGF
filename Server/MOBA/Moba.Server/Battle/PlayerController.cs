using FixedTick;
using Moba.Battle;

namespace Moba;

/// <summary>玩家死亡时仍需消费输入，由意图系统拒绝操作并推进会话确认。</summary>
internal sealed class PlayerController(PlayerInputQueue queue) : BattleController
{
    protected override void FixedTick(in FixedFrameContext context) => queue.Process(context, Intents);

    protected override void OnDetached() => queue.Clear();
}
