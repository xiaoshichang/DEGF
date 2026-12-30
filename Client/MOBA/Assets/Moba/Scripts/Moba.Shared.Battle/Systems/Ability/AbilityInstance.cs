namespace Moba.Battle
{
    /// <summary>一次起手的不可变身份。持续普攻可共享请求序号，每次起手拥有独立动作序号。</summary>
    public readonly struct AbilityInstance
    {
        public uint ActionSequence { get; }
        public uint CommandSeq { get; }
        public AbilitySpec Spec { get; }
        public BattleTarget Target { get; }

        public AbilityGraph Graph { get; }
        public AbilityContext Context => Graph.Context;

        internal AbilityInstance(uint sequence, AbilitySpec spec, uint commandSeq, in BattleTarget target, BattleUnit owner)
        {
            ActionSequence = sequence;
            CommandSeq = commandSeq;
            Spec = spec;
            Target = target;
            Graph = new AbilityGraph(owner, spec, Target);
            Graph.Context.Instance = this;
        }
    }
}
