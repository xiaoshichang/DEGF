using System;
using FixedTick;

namespace Moba.Battle
{
    /// <summary>每次只控制一个权威单位。指令经意图系统仲裁，单位自身保留战斗状态。</summary>
    public abstract class BattleController
    {
        protected BattleUnit Unit { get; private set; }
        protected BattleIntentSystem Intents { get; private set; }

        internal void Attach(BattleUnit unit)
        {
            if (Unit != null)
            {
                throw new InvalidOperationException("Controller is already bound.");
            }
            Unit = unit;
            Intents = unit.Battle.GetSystem<BattleIntentSystem>();
        }

        internal void Detach()
        {
            OnDetached();
            Unit = null;
            Intents = null;
        }

        protected virtual void OnDetached() { }
        protected internal abstract void FixedTick(in FixedFrameContext context);
    }
}
