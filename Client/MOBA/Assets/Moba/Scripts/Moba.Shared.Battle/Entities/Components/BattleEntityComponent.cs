namespace Moba.Battle
{
    /// <summary>组件与所属实体同生共灭，逐帧计算由系统统一驱动。</summary>
    public abstract class BattleEntityComponent
    {
        public BattleEntity Owner { get; private set; }

        internal void Init(BattleEntity owner)
        {
            Owner = owner;
            OnInit();
        }

        internal void UnInit()
        {
            OnUnInit();
            Owner = null;
        }

        protected virtual void OnInit()
        {
        }

        protected virtual void OnUnInit()
        {
        }
    }
}
