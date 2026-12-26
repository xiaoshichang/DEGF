namespace Moba.Battle
{
    /// <summary>AbilityInstance 持有一次施法的执行图。定义和节点只读，运行数据归本次上下文。</summary>
    public sealed class AbilityGraph
    {
        private readonly AbilityGraphDefinition _definition;
        public AbilityContext Context { get; }

        internal AbilityGraph(BattleHero caster, AbilitySpec spec, BattleTarget target)
        {
            _definition = spec.Ability.Graph;
            Context = new AbilityContext(caster, spec, target);
        }

        private bool Invoke(AbilityCallback entry)
        {
            foreach (var node in _definition.Sequence(entry))
                if (!node.Execute(this)) return false;
            return true;
        }

        internal bool AbilityInitSeq() => Invoke(AbilityCallback.AbilityInitSeq);
        internal bool AbilityWindupStartSeq() => Invoke(AbilityCallback.AbilityWindupStartSeq);
        internal void AbilityWindupEndSeq() => Invoke(AbilityCallback.AbilityWindupEndSeq);
        internal void AbilityRecoveryStartSeq() => Invoke(AbilityCallback.AbilityRecoveryStartSeq);
        internal void AbilityRecoveryEndSeq() => Invoke(AbilityCallback.AbilityRecoveryEndSeq);
        internal void AbilityAbortSeq() => Invoke(AbilityCallback.AbilityAbortSeq);
    }
}
