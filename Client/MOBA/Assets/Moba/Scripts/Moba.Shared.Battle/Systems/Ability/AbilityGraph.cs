using System;
using System.Collections.Generic;
using FixedNumerics;
using FixedTick;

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

        private bool Invoke(AbilityCallback entry) => _definition.Invoke((int)entry, Context);

        internal bool AbilityInitSeq() => Invoke(AbilityCallback.AbilityInitSeq);
        internal bool AbilityWindupStartSeq() => Invoke(AbilityCallback.AbilityWindupStartSeq);
        internal void AbilityWindupEndSeq() => Invoke(AbilityCallback.AbilityWindupEndSeq);
        internal void AbilityRecoveryStartSeq() => Invoke(AbilityCallback.AbilityRecoveryStartSeq);
        internal void AbilityRecoveryEndSeq() => Invoke(AbilityCallback.AbilityRecoveryEndSeq);
        internal void AbilityAbortSeq() => Invoke(AbilityCallback.AbilityAbortSeq);
    }

    // 三个端口共享同一枚弹道的上下文。同一个节点下一次执行会创建新图。
    public sealed class ProjectileGraph
    {
        internal readonly CreateProjectileNode Node;
        public ProjectileContext Context { get; }

        internal ProjectileGraph(uint id, AbilityContext source, CreateProjectileNode node, GraphValue[] inputs)
        {
            Node = node;
            Context = new ProjectileContext(id, source, node, inputs);
        }

        internal void Launch() => Node.OnLaunch?.Execute(Context);
        internal void Hit(BattleEntityId target, FixedVector2 position, int index)
        {
            if (Node.OnHit != null) Context.Hit(Node.OnHit, target, position, index);
        }
        internal void Destroy() => Node.OnDestroy?.Execute(Context);
    }

    /// <summary>同一 Buff 的五个回调共用一个 <see cref="BuffContext"/>。输入在创建时按值捕获，局部变量跨回调保留。</summary>
    /// <remarks>
    /// CreateBuff 生成的实例由 BattleBuffSystem 驱动。Owner 是持有者，Caster 是施加者，
    /// OwnerAbility 指向原施法。独立 BuffGraph 由调用方安排回调时机，没有 OwnerAbility。
    /// 返回值只表示当前子流程是否成功。系统不会根据它回滚层数、续期或移除操作。
    /// </remarks>
    public sealed class BuffGraph
    {
        private readonly BuffGraphDefinition _definition;
        internal readonly CreateBuffNode Node;
        public BuffContext Context { get; }

        public BuffGraph(BuffGraphDefinition definition, BattleHero caster, BattleEntityId owner,
            BattleEffectContext origin, GraphValue[] inputs, FixedPoint searchRange = default)
        {
            if (inputs.Length != definition.Inputs.Length) throw new ArgumentException("Buff 输入数量与声明不符。");
            for (int i = 0; i < inputs.Length; ++i)
                if (definition.Inputs[i].Type != inputs[i].Type)
                    throw new ArgumentException($"Buff 输入 {definition.Inputs[i].Name} 类型不符。");
            _definition = definition;
            Context = new BuffContext(definition.Variables, definition.Inputs, caster, owner, origin,
                (GraphValue[])inputs.Clone(), searchRange);
        }

        internal BuffGraph(CreateBuffNode node, AbilityContext cast, BattleEntityId owner, GraphValue[] inputs)
        {
            Node = node;
            Context = new BuffContext(node.Data.Variables, node.Data.Inputs, cast.Caster, owner, cast.Origin,
                inputs, cast.SearchRange, cast.Instance);
        }

        private bool Invoke(BuffCallback entry) => Node == null
            ? _definition.Invoke((int)entry, Context)
            : Node.Callbacks[(int)entry]?.Execute(Context) ?? true;

        /// <summary>OnApply 在新实例生效时执行，用于初始化计数器或执行一次性效果。</summary>
        /// <remarks>
        /// CreateBuff 排到结算队首时，持有者仍存活才会登记实例并调用一次 OnApply。
        /// 此时可以读取 Input 和初始 StackCount。初始赋层不会额外触发 OnStackChanged。
        /// 再次执行 CreateBuff 会产生另一个实例，各自执行 OnApply。
        /// </remarks>
        /// <param name="stacks">初始层数。CreateBuff 创建的实例从 1 层开始。</param>
        public bool Apply(int stacks = 1)
        {
            Context.StackCount = stacks;
            return Invoke(BuffCallback.BuffApplySeq);
        }

        /// <summary>OnRefresh 在已有实例续期时执行，用于处理每次续期的额外效果。</summary>
        /// <remarks>
        /// <see cref="BattleBuffSystem.Refresh"/> 先把到期时间设为当前时间加 duration，再调用此入口。
        /// 输入快照、局部变量、层数和周期进度均保留。刷新不会再次执行 OnApply，也不会立即补一次 OnTick。
        /// 单独调用此方法只执行回调，计时由调用方维护。
        /// </remarks>
        public bool Refresh() => Invoke(BuffCallback.BuffRefreshSeq);

        /// <summary>OnStackChanged 在层数增减后执行，适合按新层数重算效果强度。</summary>
        /// <remarks>
        /// <see cref="BattleBuffSystem.SetStacks"/> 只在层数实际变化时调用此入口，且不会自动续期。
        /// 需要比较前后层数时，可在 OnApply 中保存初始层数，在本回调处理完后更新该局部变量。
        /// </remarks>
        /// <param name="stacks">新的总层数。进入子流程前已写入 StackCount。</param>
        public bool StackChanged(int stacks)
        {
            Context.StackCount = stacks;
            return Invoke(BuffCallback.BuffStackChangedSeq);
        }

        /// <summary>OnTick 在每个周期到达时执行，适合持续伤害等重复效果。</summary>
        /// <remarks>
        /// CreateBuff 生效满一个 tickInterval 后触发第一次。周期从生效时刻计算，刷新保留原节奏。
        /// 系统先判断到期，若同一帧到期则只执行 OnRemove。需要生效时立即结算的效果可接到 OnApply。
        /// </remarks>
        /// <param name="index">本次周期序号。系统从 1 开始计数，TickIndex 仅在本次回调内可读。</param>
        public bool Tick(int index)
        {
            Context.TickIndex = index;
            try { return Invoke(BuffCallback.BuffTickSeq); }
            finally { Context.TickIndex = 0; }
        }

        /// <summary>OnRemove 在实例移除时执行，用于收尾，或按移除原因决定是否触发最终效果。</summary>
        /// <remarks>
        /// BattleBuffSystem 先将实例移出活动列表，再调用一次此入口。此时仍可读取输入、局部变量和最后的层数。
        /// 持有者死亡时，回调在死亡确认前执行，可以提交新的结算。整局卸载时直接清空实例，跳过此回调。
        /// </remarks>
        /// <param name="reason">到期为 Expired，持有者死亡为 Death，主动移除由调用方指定。RemoveReason 仅在此回调内可读。</param>
        public bool Remove(BuffRemoveReason reason)
        {
            Context.RemoveReason = reason;
            try { return Invoke(BuffCallback.BuffRemoveSeq); }
            finally { Context.RemoveReason = default; }
        }
    }

    public sealed class BuffInstance
    {
        public uint Id { get; }
        public BuffContext Context => Graph.Context;
        public FixedPoint Start { get; }
        public FixedPoint End { get; internal set; }
        public int Ticks { get; internal set; }
        internal readonly BuffGraph Graph;
        internal AbilityNodeDefinition Data => Graph.Node.Data;

        internal BuffInstance(uint id, BuffGraph graph, FixedPoint now)
        {
            Id = id;
            Graph = graph;
            Start = now;
            End = now + Data.Duration;
        }
    }

    /// <summary>每次 CreateBuff 都创建独立实例。按创建顺序推进，目标死亡或到期后移除。</summary>
    public sealed class BattleBuffSystem : BattleSystem
    {
        private readonly List<BuffInstance> _active = new();
        public IReadOnlyList<BuffInstance> Active => _active;
        internal uint LastId { get; private set; }

        internal void Apply(BuffGraph graph, FixedPoint now)
        {
            var instance = new BuffInstance(checked(++LastId), graph, now);
            _active.Add(instance);
            graph.Apply();
        }

        public bool Refresh(uint id)
        {
            var buff = _active.Find(b => b.Id == id);
            if (buff == null) return false;
            buff.End = Battle.Time + buff.Data.Duration;
            buff.Graph.Refresh();
            return true;
        }

        public bool SetStacks(uint id, int stacks)
        {
            if (stacks < 1) throw new ArgumentOutOfRangeException(nameof(stacks));
            var buff = _active.Find(b => b.Id == id);
            if (buff == null) return false;
            if (buff.Context.StackCount != stacks) buff.Graph.StackChanged(stacks);
            return true;
        }

        public bool Remove(uint id, BuffRemoveReason reason)
        {
            int index = _active.FindIndex(b => b.Id == id);
            if (index < 0) return false;
            RemoveAt(index, reason);
            return true;
        }

        private void RemoveAt(int index, BuffRemoveReason reason)
        {
            var buff = _active[index];
            _active.RemoveAt(index);
            buff.Graph.Remove(reason);
        }

        internal void RemoveOnDeath(BattleEntityId owner)
        {
            for (int i = 0; i < _active.Count;)
            {
                if (_active[i].Context.Owner == owner) RemoveAt(i, BuffRemoveReason.Death);
                else ++i;
            }
        }

        public override void FixedTick(in FixedFrameContext context)
        {
            var now = Battle.Time;
            for (int i = 0; i < _active.Count;)
            {
                var buff = _active[i];
                if (now >= buff.End)
                {
                    RemoveAt(i, BuffRemoveReason.Expired);
                    continue;
                }
                var interval = buff.Data.TickInterval;
                if (interval > 0 && now >= buff.Start + interval * (buff.Ticks + 1))
                    buff.Graph.Tick(++buff.Ticks);
                ++i;
            }
        }

        protected override void OnUnInit() => _active.Clear();
    }
}
