namespace Moba.Battle
{
    /// <summary>单局共享系统。初始化只能依赖已初始化的系统，实体在所有系统就绪后统一创建。</summary>
    public abstract class BattleSystem
    {
        public BattleInstance Battle { get; private set; }

        internal void Init(BattleInstance battle)
        {
            Battle = battle;
            OnInit();
        }

        internal void UnInit()
        {
            OnUnInit();
            Battle = null;
        }

        protected virtual void OnInit()
        {
        }

        protected virtual void OnUnInit()
        {
        }
    }
}
