using System;
using System.Collections.Generic;
using FixedNumerics;
using FixedTick;
using ModifierChange = Moba.Battle.BattleEntityAttributeComponent.ModifierChange;

namespace Moba.Battle
{
    /// <summary>AbilityInstance 持有一次施法的执行图。定义和节点只读，运行数据归本次上下文。</summary>
    public sealed class AbilityGraph
    {
        private readonly AbilityGraphDefinition _definition;
        public AbilityContext Context { get; }
        internal readonly NodeRuntime[] Runtime;
        internal StatefulNode PhaseNode;
        internal bool Running { get; private set; }
        private int _cursor;
        internal int Cursor => _cursor;

        internal AbilityGraph(BattleUnit caster, AbilitySpec spec, BattleTarget target)
        {
            _definition = spec.Ability.Graph;
            Runtime = _definition.CanSuspend ? new NodeRuntime[_definition.RuntimeCount] : Array.Empty<NodeRuntime>();
            Context = new AbilityContext(caster, spec, target);
        }

        private bool Invoke(AbilityCallback entry) => _definition.Invoke((int)entry, Context);

        internal bool AbilityInitSeq() => Invoke(AbilityCallback.AbilityInitSeq);
        internal bool AbilityWindupStartSeq() => Invoke(AbilityCallback.AbilityWindupStartSeq);
        internal NodeStatus Tick()
        {
            var result = _definition.Tick(Context, ref _cursor);
            Running = result == NodeStatus.Running;
            return result;
        }

        // 位移落地、松手、盾破可能发生在技能系统调度之后。完成信号在原逻辑步续跑。
        internal bool Signal(NodeSignal signal)
        {
            if (PhaseNode?.CompletesOn(signal) != true) return false;
            // 先解除等待，再续跑。清理动作绑定时可能同步触发第二次移除通知。
            PhaseNode = null;
            AbilityInstanceHandler.AdvanceExecution(Context.Instance);
            return true;
        }

        internal void Abort()
        {
            if (!Running) return;
            Running = false;
            PhaseNode = null;
            _definition.Abort(Context, _cursor);
        }

        internal void AbilityRecoveryStartSeq() => Invoke(AbilityCallback.AbilityRecoveryStartSeq);
        internal void AbilityRecoveryEndSeq() => Invoke(AbilityCallback.AbilityRecoveryEndSeq);
        internal void AbilityAbortSeq() => Invoke(AbilityCallback.AbilityAbortSeq);
    }

    // 三个端口共享同一枚弹道的上下文。同一个节点下一次执行会创建新图。
    public sealed class ProjectileGraph
    {
        internal readonly CreateProjectileNode Node;
        public ProjectileContext Context { get; }

        internal ProjectileGraph(uint id, AbilityContext source, CreateProjectileNode node, GraphValue[] inputs, FixedVector2 direction)
        {
            Node = node;
            Context = new ProjectileContext(id, source, node, inputs, direction);
        }

        internal void Launch() => Node.OnLaunch?.Execute(Context);
        internal void Hit(BattleEntityId target, FixedVector2 position, int index)
        {
            if (Node.SettleHit)
            {
                Context.Battle.GetSystem<BattleSettlementSystem>().EnqueueHit(this, target, position, index);
            }
            else if (Node.OnHit != null)
            {
                Context.Hit(Node.OnHit, target, position, index);
            }
        }
        internal void Destroy() => Node.OnDestroy?.Execute(Context);
    }

    /// <summary>同一 Buff 的各个回调共用一个 <see cref="BuffContext"/>。输入在创建时按值捕获，局部变量跨回调保留。</summary>
    /// <remarks>
    /// CreateBuff 生成的实例由 BattleBuffSystem 驱动。Owner 是持有者，Caster 是施加者，
    /// OwnerAbility 指向原施法。独立 BuffGraph 由调用方安排回调时机，没有 OwnerAbility。
    /// 所有入口都能读取 Caster、Owner 和 StackCount。各入口的只读参数见 <see cref="BuffCallback"/>。
    /// 返回值只表示当前子流程是否成功。系统不会根据它回滚层数、续期或移除操作。
    /// </remarks>
    public sealed class BuffGraph
    {
        internal readonly BuffGraphDefinition Definition;
        internal readonly BuffLifetimeBinding Binding;
        internal readonly BattleArea Area;
        public BuffContext Context { get; }

        public BuffGraph(BuffGraphDefinition definition, BattleUnit caster, BattleEntityId owner,
            BattleEffectContext origin, GraphValue[] inputs, FixedPoint searchRange = default)
        {
            definition.ValidateStandalone();
            if (inputs.Length != definition.Inputs.Length)
            {
                throw new ArgumentException("Buff 输入数量与声明不符。");
            }
            for (int i = 0; i < inputs.Length; ++i)
            {
                if (definition.Inputs[i].Type != inputs[i].Type)
                {
                    throw new ArgumentException($"Buff 输入 {definition.Inputs[i].Name} 类型不符。");
                }
            }
            Definition = definition;
            Context = new BuffContext(Definition, caster, owner, origin,
                (GraphValue[])inputs.Clone(), searchRange);
        }

        internal BuffGraph(BattleUnit owner, AbilitySpec spec)
        {
            Definition = spec.Ability.PassiveBuff;
            Binding = BuffLifetimeBinding.Ability;
            var origin = new BattleEffectContext(owner.Id, owner.Battle.Time, abilityId: spec.AbilityId,
                ownerId: owner is BattleSummon summon ? summon.OwnerId : owner.Id);
            Context = new BuffContext(Definition, owner, owner.Id, origin, Array.Empty<GraphValue>(), spec.CastRange, slot: spec.Slot);
        }

        internal BuffGraph(GraphNode node, GraphContext source, BattleEntityId owner, GraphValue[] inputs)
        {
            Definition = node.Data.Buff;
            Binding = node.Data.Binding;
            var cast = source.Cast;
            Area = Binding == BuffLifetimeBinding.Area ? cast.Area : null;
            Context = new BuffContext(Definition, source.Caster, owner, cast?.Origin ?? source.Origin,
                inputs, cast?.SearchRange ?? source.SearchRange, cast?.Instance,
                cast == null ? ((BuffContext)source).SourceSlot : cast.Spec.Slot);
        }

        // 重新获得光环时只沿用施加者、区域和原输入，层数和局部变量从新实例开始。
        internal BuffGraph(BuffGraph previous)
        {
            Definition = previous.Definition;
            Binding = previous.Binding;
            Area = previous.Area;
            var source = previous.Context;
            var inputs = new GraphValue[source.Input.Count];
            for (int i = 0; i < inputs.Length; ++i) inputs[i] = source.Input[i];
            Context = new BuffContext(Definition, source.Caster, source.Owner,
                source.Origin, inputs, source.SearchRange, source.OwnerAbility);
        }

        private bool Run(GraphNode[] sequence, AbilityVariableDefinition[] parameters, ReadOnlySpan<GraphValue> values, Span<GraphValue> outputs = default)
        {
            // 同一个 Buff 可以同步触发另一回调。只暂存外层参数，局部变量的写入始终保留。
            var previous = Context.Variables;
            Span<GraphValue> saved = stackalloc GraphValue[previous.Arguments.Length];
            previous.Arguments.CopyTo(saved);
            previous.Arguments.Clear();
            Context.Variables = previous.WithParameters(parameters);
            try
            {
                values.CopyTo(Context.Variables.Arguments);
                bool success = GraphNode.Run(sequence, Context, 0, sequence.Length);
                if (!outputs.IsEmpty) Context.Variables.Arguments.CopyTo(outputs);
                return success;
            }
            finally
            {
                Context.Variables.Arguments.Clear();
                Context.Variables = previous;
                saved.CopyTo(previous.Arguments);
            }
        }

        private bool Invoke(BuffCallback entry, ReadOnlySpan<GraphValue> values = default)
        {
            var sequence = Definition.Sequence(entry);
            if (sequence.Length == 0) return true;
            bool success = Run(sequence, BuffGraphDefinition.Parameters(entry), values);
            FinishCallback();
            return success;
        }

        private void FinishCallback()
        {
            if (Context.RemoveRequested && Context.Instance != null)
            {
                Context.RemoveRequested = false;
                Context.Battle.GetSystem<BattleBuffSystem>().Remove(Context.Instance.Id, BuffRemoveReason.Consumed);
            }
        }

        /// <summary>首次施加先执行 OnCreate。每次施加都执行 OnApply，随后才通知已有实例的层数变化。</summary>
        /// <remarks>OnCreate 和 OnApply 均无额外参数。OnStackChanged 可读变化前的 PreviousStackCount。
        /// 调用方先登记实例或更新到期时间。输入和局部变量随实例保留，初始赋层不触发 OnStackChanged。</remarks>
        public bool Apply()
        {
            int previous = Context.StackCount;
            if (previous < Definition.MaxStacks)
            {
                Context.StackCount = previous + 1;
            }

            // 独立驱动的图没有 Instance。运行中的实例若在回调里移除自身，后续入口就不再执行。
            var instance = Context.Instance;
            bool success = true;
            if (previous == 0)
            {
                success = Invoke(BuffCallback.BuffCreateSeq);
                if (Context.Instance != instance)
                {
                    return success;
                }
            }
            success &= Invoke(BuffCallback.BuffApplySeq);
            if (previous > 0 && previous != Context.StackCount && Context.Instance == instance)
            {
                success &= NotifyStackChanged(previous);
            }
            return success;
        }

        /// <inheritdoc cref="BuffCallback.BuffWallHitSeq"/>
        internal void OnWallHit() => Invoke(BuffCallback.BuffWallHitSeq);

        /// <summary>OnStackChanged 在层数增减后执行，适合按新层数重算效果强度。</summary>
        /// <remarks>
        /// <see cref="BattleBuffSystem.SetStacks"/> 只在层数实际变化时触发回调，且不会自动续期。
        /// PreviousStackCount 只在本次回调内可读。
        /// </remarks>
        /// <param name="stacks">新的总层数。进入子流程前已写入 StackCount。</param>
        public bool StackChanged(int stacks)
        {
            if (stacks < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(stacks));
            }
            int previous = Context.StackCount;
            if (stacks == previous)
            {
                return true;
            }
            Context.StackCount = stacks;
            return NotifyStackChanged(previous);
        }

        private bool NotifyStackChanged(int previous) =>
            Invoke(BuffCallback.BuffStackChangedSeq, stackalloc GraphValue[] { new((FixedPoint)previous) });

        /// <summary>OnTick 在每个周期到达时执行，适合持续伤害等重复效果。</summary>
        /// <remarks>
        /// CreateBuff 生效满一个 tickInterval 后触发第一次。周期从生效时刻计算，同源合并和单纯续期均保留原节奏。
        /// 按时间结束先判断到期，按次数结束则先执行末跳。仅在首次生效时结算的效果接到 OnCreate。
        /// </remarks>
        /// <param name="index">本次周期序号。系统从 1 开始计数，TickIndex 仅在本次回调内可读。</param>
        public bool Tick(int index) => Invoke(BuffCallback.BuffTickSeq, stackalloc GraphValue[] { new((FixedPoint)index) });

        /// <inheritdoc cref="BuffCallback.BuffAbilityCommitSeq"/>
        internal void OnAbilityCommit(AbilitySpec spec) => Invoke(BuffCallback.BuffAbilityCommitSeq, stackalloc GraphValue[]
        {
            new((FixedPoint)(Context.Instance != null && Context.Instance == spec.OverrideBuff ? 1 : 0)),
            new((FixedPoint)spec.AbilityId)
        });

        /// <inheritdoc cref="BuffCallback.OnDamageTakenSeq"/>
        internal void OnDamageTaken(BattleDamageResult result)
        {
            var damage = result.Request;
            bool direct = !damage.IsDerived && !damage.Tags.HasTag(BattleTags.Damage_Periodic);
            Invoke(BuffCallback.OnDamageTakenSeq, stackalloc GraphValue[]
            {
                new(damage.Context.Instigator), new((FixedPoint)result.HealthLost), new((FixedPoint)(direct ? 1 : 0))
            });
        }

        /// <inheritdoc cref="BuffCallback.OnOwnerDeathSeq"/>
        internal void OnOwnerDeath(BattleEntityId killer)
        {
            const BuffCallback entry = BuffCallback.OnOwnerDeathSeq;
            Span<GraphValue> args = stackalloc GraphValue[] { new(killer), new((FixedPoint)Context.StackCount) };
            bool success = Run(Definition.Sequence(entry), BuffGraphDefinition.Parameters(entry), args, args);
            FinishCallback();

            // 等死亡回调退出后再改层，OnStackChanged 使用自己的参数，且不会重复通知已移除的实例。
            var stacks = args[1].Number;
            if (!success || Context.Instance == null || stacks == Context.StackCount ||
                stacks < 1 || stacks > int.MaxValue || stacks.Raw % FixedPoint.Scale != 0) return;
            Context.Battle.GetSystem<BattleBuffSystem>().SetStacks(Context.Instance.Id, stacks.ToInt());
        }

        /// <inheritdoc cref="BuffCallback.BeforeBasicAttackResultSeq"/>
        internal void BeforeBasicAttackResult(BattleDamageResult result)
        {
            var hit = result.Request;
            const BuffCallback entry = BuffCallback.BeforeBasicAttackResultSeq;
            Span<GraphValue> args = stackalloc GraphValue[]
            {
                new(hit.Target), new(hit.BaseDamage), new(hit.BaseDamageMultiplier), new(hit.BonusDamage)
            };
            if (!Run(Definition.Sequence(entry), BuffGraphDefinition.Parameters(entry), args, args)) return;
            var multiplier = args[2].Number;
            var bonus = args[3].Number;
            if (multiplier == hit.BaseDamageMultiplier && bonus == hit.BonusDamage) return;
            // 单份图计算失败或结果越界时，保留前面已经生效的倍率和附伤。
            if (multiplier < 0 || bonus < 0 ||
                hit.BaseDamage.ToDecimal() * multiplier.ToDecimal() + bonus.ToDecimal() > int.MaxValue) return;
            result.Request = new BattleDamageRequest(hit.Context, hit.Target, hit.Type, hit.BaseDamage,
                hit.Penetration, hit.Tags, hit.IncomingDirection, bonus, multiplier);
        }

        /// <inheritdoc cref="BuffCallback.AfterBasicAttackResultSeq"/>
        internal void AfterBasicAttackResult(BattleDamageResult result) => Invoke(BuffCallback.AfterBasicAttackResultSeq, stackalloc GraphValue[]
        {
            new(result.Request.Target), new(result.Request.Amount), new((FixedPoint)result.HealthLost), new((FixedPoint)result.ShieldAbsorbed),
            new(result.Request.BaseDamage), new(result.Request.BaseDamageMultiplier), new(result.Request.BonusDamage)
        });

        internal bool TryBlock(BattleDamageRequest hit)
        {
            var instance = Context.Instance;
            var block = instance.Block;
            Context.Resolve(hit.Context.Instigator, out var attacker);
            var direction = hit.IncomingDirection;
            if (attacker != null)
                FixedVector2.TryNormalize(attacker.Transform.Position - instance.Owner.Transform.Position, out direction);
            ReadOnlySpan<GraphValue> args = stackalloc GraphValue[]
            {
                new(hit.Context.Instigator), new(direction),
                new((FixedPoint)(hit.Tags.HasTag(BattleTags.Damage_Source_BasicAttack) ? 1 : 0)),
                new((FixedPoint)(hit.IsDerived ? 1 : 0)), new(hit.Amount), new((FixedPoint)(attacker is BattleHero ? 1 : 0))
            };
            if (block.Condition != null && !Run(block.Condition, BuffGraphDefinition.BlockParameters, args)) return false;
            // 先消费，保证同帧后续攻击不会再次进入回调。
            instance.Block = null;
            if (block.OnBlock != null) Run(block.OnBlock, BuffGraphDefinition.BlockParameters, args);
            FinishCallback();
            return true;
        }

        internal void KnockbackHit(GraphNode[] nodes, BattleEntityId target)
        {
            Run(nodes, BuffGraphDefinition.KnockbackHit, stackalloc GraphValue[] { new(target) });
            FinishCallback();
        }

        /// <inheritdoc cref="AddShieldNode.OnAbsorb"/>
        internal void OnAbsorb(GraphNode[] sequence, BattleDamageRequest damage, int amount) =>
            Run(sequence, BuffGraphDefinition.ShieldAbsorb, stackalloc GraphValue[]
            {
                new(damage.Context.Instigator), new(damage.IncomingDirection), new((FixedPoint)amount),
                new((FixedPoint)(damage.Tags.HasTag(BattleTags.Damage_Source_BasicAttack) ? 1 : 0)),
                new((FixedPoint)(damage.IsDerived ? 1 : 0))
            });

        /// <inheritdoc cref="AddShieldNode.OnBreak"/>
        internal void OnBreak(GraphNode[] sequence) => Run(sequence, Array.Empty<AbilityVariableDefinition>(), default);

        /// <summary>OnBasicAttackRecoveryStart 在持有者的普攻出手逻辑完成后、后摇开始前触发一次。</summary>
        /// <remarks>
        /// 取消前摇或复核失败不触发。失明或攻击力为零时仍触发。远程普攻不等待弹道命中。
        /// AttackTarget 和 AttackDamage 来自出手上下文。若本击使用当前 Buff 安装的覆盖，IsOverride 为 1。
        /// 回调可通过 RemoveSelf 消耗当前实例。已发射的弹道仍持有原普攻的上下文。
        /// </remarks>
        public bool OnBasicAttackRecoveryStart(AbilityContext attack)
        {
            // 回调中可以主动撤销覆盖，本击是否由该 Buff 授予在出手时就已确定。
            return Invoke(BuffCallback.BuffBasicAttackRecoveryStartSeq, stackalloc GraphValue[]
            {
                new((FixedPoint)(Context.Instance != null && Context.Instance == attack.Spec.OverrideBuff ? 1 : 0)),
                new(attack.Target.EntityId), new(attack.AttackDamage)
            });
        }

        /// <summary>OnRemove 在实例移除时执行，用于收尾，或按移除原因决定是否触发最终效果。</summary>
        /// <remarks>
        /// BattleBuffSystem 先将实例移出活动列表，再调用一次此入口。此时仍可读取输入、局部变量和最后的层数。
        /// 持有者死亡时，回调在死亡确认前执行，可以提交新的结算。整局卸载时直接清空实例，跳过此回调。
        /// </remarks>
        /// <param name="reason">到期为 Expired，持有者死亡为 Death，执行 RemoveSelf 为 Consumed，主动移除由调用方指定。RemoveReason 仅在此回调内可读。</param>
        public bool Remove(BuffRemoveReason reason) => Invoke(BuffCallback.BuffRemoveSeq, stackalloc GraphValue[] { new((FixedPoint)(int)reason) });
    }

    /// <summary>随持有者同步的效果信息。修正句柄与节点上下文仅在权威端保存。</summary>
    public struct BattleBuffState
    {
        [BattleProperty] public uint Id;
        [BattleProperty] public uint SourceId;
        [BattleProperty] public int AbilityId;
        [BattleProperty] internal byte SlotIndex;
        public AbilitySlot Slot { get => (AbilitySlot)SlotIndex; set => SlotIndex = (byte)value; }
        [BattleProperty] public int BuffId;
        [BattleProperty] public FixedPoint Start;
        [BattleProperty] public FixedPoint End;
        [BattleProperty] public int Stacks;
    }

    public sealed class BuffInstance
    {
        public uint Id { get; }
        public BuffContext Context => Graph.Context;
        public FixedPoint Start { get; }
        public FixedPoint End { get; internal set; }
        public int Ticks { get; internal set; }
        internal readonly BuffGraph Graph;
        internal BuffGraphDefinition Data => Graph.Definition;

        internal readonly BattleUnit Owner;
        internal BuffInstance Partner;
        internal FixedPoint LinkRange;
        internal ulong ShieldHandle;
        internal AddShieldNode ShieldNode;
        internal AddBlockNode Block;
        internal KnockbackMotion Motion;
        internal BattleStatusRule ControlRule => Data.ControlTag is BattleTag tag ? Owner.Definition.ConflictRules[tag] : null;

        internal void Absorbed(BattleDamageRequest damage, BattleShieldAbsorption entry)
        {
            if (ShieldNode.OnAbsorb != null)
            {
                Graph.OnAbsorb(ShieldNode.OnAbsorb, damage, entry.Amount);
            }
            if (entry.Broken)
            {
                ShieldHandle = 0;
                if (ShieldNode.OnBreak != null) Graph.OnBreak(ShieldNode.OnBreak);
            }
            if (Context.RemoveRequested)
            {
                Context.RemoveRequested = false;
                Context.Battle.GetSystem<BattleBuffSystem>().Remove(Id, BuffRemoveReason.Consumed);
            }
        }

        // 匿名修正独立叠加，具名修正只在当前 Buff 实例内查找。
        private List<(string Key, BattleModifierHandle Handle)> _modifiers;
        internal IReadOnlyList<(string Key, BattleModifierHandle Handle)> Modifiers => _modifiers;

        private int FindModifierIndex(string key)
        {
            if (key == null || _modifiers == null)
            {
                return -1;
            }
            for (int i = 0; i < _modifiers.Count; ++i)
            {
                if (_modifiers[i].Key == key)
                {
                    return i;
                }
            }
            return -1;
        }

        internal void AddModifier(BattleAttributeModifier modifier)
        {
            int index = FindModifierIndex(modifier.Key);
            if (index >= 0)
            {
                // 先移除再新增，整批提交，避免中间状态触发属性通知或裁减生命。
                var handles = Owner.Attributes.ApplyBatch(
                    (ModifierChange.Remove, _modifiers[index].Handle, null),
                    (ModifierChange.Add, default, new[] { modifier }));
                _modifiers[index] = (modifier.Key, handles[1]);
                return;
            }
            _modifiers ??= new();
            _modifiers.Add((modifier.Key, Owner.Attributes.AddModifiers(modifier)));
        }

        internal bool RemoveModifier(string key)
        {
            int index = FindModifierIndex(key);
            if (index < 0)
            {
                return false;
            }
            Owner.Attributes.RemoveModifiers(_modifiers[index].Handle);
            _modifiers.RemoveAt(index);
            return true;
        }

        internal BuffInstance(uint id, BattleUnit owner, BuffGraph graph, FixedPoint now, FixedPoint duration)
        {
            Owner = owner;
            Id = id;
            Graph = graph;
            Context.Instance = this;
            Start = now;
            End = graph.Binding == BuffLifetimeBinding.Ability ? default : now + duration;
        }

        internal void ResetDuration(FixedPoint now, FixedPoint duration)
        {
            // 按跳数计时的效果从原定下一跳开始重新计数。
            End = Data.TickCount > 0 ? Start + Data.TickInterval * Ticks + duration : now + duration;
        }

        internal void Remove(BuffRemoveReason reason)
        {
            if (ShieldHandle != 0)
            {
                Owner.Shield.Remove(ShieldHandle);
            }
            if (Data.ControlTag.HasValue)
            {
                Owner.Controls.Remove(this);
            }
            Owner.Abilities.RemoveAbilityOverride(this);
            if (_modifiers is { Count: > 0 })
            {
                // 一次撤销，避免逐项移除时中间的生命上限裁掉当前生命。
                var changes = new (ModifierChange, BattleModifierHandle, BattleAttributeModifier[])[_modifiers.Count];
                for (int i = 0; i < changes.Length; ++i)
                {
                    changes[i] = (ModifierChange.Remove, _modifiers[i].Handle, null);
                }
                Owner.Attributes.ApplyBatch(changes);
                _modifiers.Clear();
            }
            Graph.Remove(reason);
            Context.Instance = null;
        }

        internal BattleBuffState Capture() => new()
        {
            Id = Id, SourceId = Context.Caster.Id.Value, Slot = Context.SourceSlot, BuffId = Data.Id,
            AbilityId = Context.Origin.AbilityId,
            Start = Start, End = End, Stacks = Context.StackCount
        };
    }

    /// <summary>按创建顺序推进。启用同源合并时按施加者、持有者和 Buff ID 匹配。</summary>
    public sealed class BattleBuffSystem : BattleSystem
    {
        internal const int MaxPerUnit = 32;
        internal const int MaxLinks = 48;
        private int _linkCount;
        private readonly List<BuffInstance> _active = new();
        public IReadOnlyList<BuffInstance> Active => _active;
        internal uint LastId { get; private set; }

        // 先判免控和韧性，再创建或刷新整份 Buff。控制打断举盾等动作后，既定到期时间保持不变。
        private static FixedPoint Duration(BattleUnit owner, BuffGraphDefinition data)
        {
            if (data.ControlTag is BattleTag control && owner.Controls.Rejects(control))
            {
                return 0;
            }
            return data.ScalesWithTenacity ? data.Duration * (1 - owner.Attributes.Tenacity.CurrentValue) : data.Duration;
        }

        // 同一条链接的两份实例连续登记。先核对双方容量，再开放回调，移除时按实例关联。
        internal bool CreateLink(CreateLinkNode node, AbilityContext cast, BattleUnit first, BattleUnit second)
        {
            if (_linkCount >= MaxLinks || !first.Life.IsAlive || !second.Life.IsAlive ||
                !BattleTargetRules.IsWithinRange(first.Transform.Position, second.Transform.Position, node.Data.LinkRange))
                return false;
            int left = 0, right = 0;
            foreach (var buff in _active)
            {
                if (buff.Owner == first) ++left;
                if (buff.Owner == second) ++right;
            }
            if (left >= MaxPerUnit || right >= MaxPerUnit) return false;

            BuffInstance Create(BattleUnit owner, BattleUnit partner)
            {
                var graph = new BuffGraph(node, cast, owner.Id, new[] { new GraphValue(partner.Id) });
                return new BuffInstance(checked(++LastId), owner, graph, Battle.Time, graph.Definition.Duration)
                    { LinkRange = node.Data.LinkRange };
            }
            var a = Create(first, second);
            var b = Create(second, first);
            a.Partner = b;
            b.Partner = a;
            ++_linkCount;
            _active.Add(a);
            _active.Add(b);
            a.Graph.Apply();
            if (b.Context.Instance != null) b.Graph.Apply();
            return true;
        }

        internal void PublishLinks(Dictionary<uint, BattleLinkState> links)
        {
            links.Clear();
            if (_linkCount == 0) return;
            foreach (var buff in _active)
            {
                if (buff.Partner != null && buff.Id < buff.Partner.Id)
                    links.Add(buff.Id, new BattleLinkState { First = buff.Owner.Id.Value, Second = buff.Partner.Owner.Id.Value });
            }
        }

        internal void CheckLinks()
        {
            if (_linkCount == 0) return;
            for (int i = 0; i < _active.Count;)
            {
                var buff = _active[i];
                if (buff.Partner == null) { ++i; continue; }
                if (!BattleTargetRules.IsWithinRange(buff.Owner.Transform.Position, buff.Partner.Owner.Transform.Position, buff.LinkRange))
                    RemoveAt(i, BuffRemoveReason.SourceLost);
                else
                    i += 2;
            }
        }

        internal void Apply(BattleUnit owner, BuffGraph graph, FixedPoint now)
        {
            // 同一轮结算中，先前的致死伤害可能已经消耗了刚进入的区域。
            if (graph.Area != null && !graph.Area.Members.Contains(owner.Id)) return;
            var cast = graph.Context.Cast;
            if (graph.Binding == BuffLifetimeBinding.Action && (cast.Caster.Action.Instance?.Context != cast ||
                cast.Caster.Action.Current.Phase is not (AbilityPhase.Holding or AbilityPhase.Dashing)))
            {
                return;
            }
            var duration = Duration(owner, graph.Definition);
            if (graph.Binding != BuffLifetimeBinding.Ability && duration <= 0)
            {
                if (graph.Definition.ControlTag is BattleTag control && owner.Controls.Rejects(control))
                {
                    graph.Area?.Pending.Add((owner, graph));
                }
                return;
            }
            if (graph.Area != null && graph.Area.State.End < now + duration)
            {
                duration = graph.Area.State.End - now;
            }
            // 同帧同级强制移动由先登记的轨迹接管，落选的独立击退不能在其结束后补走。
            if (graph.Definition.HasKnockback && owner.Controls.Active is { } current &&
                current.ControlRule.Behavior == ForcedBehavior.ForcedMovement && current.Start == now)
                return;
            int count = 0;
            foreach (var active in _active)
            {
                if (active.Owner != owner)
                {
                    continue;
                }
                ++count;
                if (graph.Definition.MergeSameSource && active.Context.Caster == graph.Context.Caster &&
                    active.Data.Id == graph.Definition.Id)
                {
                    active.ResetDuration(now, duration);
                    active.Graph.Apply();
                    return;
                }
            }
            if (count >= MaxPerUnit)
            {
                if (graph.Binding == BuffLifetimeBinding.Action && owner == cast.Caster)
                {
                    owner.Action.End();
                }
                return;
            }
            if (graph.Binding == BuffLifetimeBinding.Toggle && !owner.Resources.TrySpendMana(cast.Spec.Ability.ManaCost))
            {
                return;
            }
            var instance = new BuffInstance(checked(++LastId), owner, graph, now, duration);
            if (graph.Binding == BuffLifetimeBinding.Toggle)
            {
                cast.Spec.ActiveToggle = instance;
            }
            _active.Add(instance);
            if (instance.Data.ControlTag.HasValue)
            {
                owner.Controls.Add(instance);
            }
            graph.Apply();
        }

        internal bool HasTag(BattleUnit owner, BattleTag tag)
        {
            foreach (var buff in _active)
            {
                if (buff.Owner == owner && buff.Data.Tags.HasTag(tag))
                {
                    return true;
                }
            }
            return false;
        }

        internal void Absorb(BattleUnit owner, BattleDamageResult result)
        {
            foreach (var entry in result.Absorptions)
            {
                foreach (var buff in _active)
                {
                    if (buff.Owner == owner && buff.ShieldHandle == entry.Shield.Handle)
                    {
                        buff.Absorbed(result.Request, entry);
                        break;
                    }
                }
            }
        }

        internal void Cleanse(BattleUnit owner)
        {
            owner.Controls.DispelManual();
            for (int i = _active.Count - 1; i >= 0; --i)
            {
                var buff = _active[i];
                if (buff.Owner != owner || !(buff.ControlRule?.Dispellable ?? buff.Data.Tags.HasTag(BattleTags.State_Dispellable)))
                {
                    continue;
                }
                // 仍在区域内时，免疫结束后恢复该来源，不重复触发整个 OnEnter。
                buff.Graph.Area?.Pending.Add((owner, new BuffGraph(buff.Graph)));
                bool second = buff.Partner != null && buff.Partner.Id < buff.Id;
                RemoveAt(i, BuffRemoveReason.Dispelled);
                if (second) --i;
            }
        }

        internal void ExitArea(BattleArea area, BattleUnit owner)
        {
            for (int i = _active.Count - 1; i >= 0; --i)
            {
                if (_active[i].Graph.Area == area && _active[i].Owner == owner)
                {
                    RemoveAt(i, BuffRemoveReason.Cancelled);
                }
            }
        }

        internal void EndAction(AbilityContext cast)
        {
            for (int i = _active.Count - 1; i >= 0; --i)
            {
                var buff = _active[i];
                if (buff.Graph.Binding == BuffLifetimeBinding.Action && buff.Context.Cast == cast)
                {
                    RemoveAt(i, BuffRemoveReason.Cancelled);
                }
            }
        }

        /// <summary>仅按当前有效时长重置到期时间，不叠层、不触发施加回调。</summary>
        public bool ResetDuration(uint id)
        {
            var buff = _active.Find(b => b.Id == id);
            if (buff == null)
            {
                return false;
            }
            var duration = Duration(buff.Owner, buff.Data);
            if (duration <= 0)
            {
                return false;
            }
            buff.ResetDuration(Battle.Time, duration);
            buff.Partner?.ResetDuration(Battle.Time, duration);
            return true;
        }

        public bool SetStacks(uint id, int stacks)
        {
            var buff = _active.Find(b => b.Id == id);
            if (buff == null)
            {
                return false;
            }
            if (buff.Data.MaxStacks > 1 && stacks > buff.Data.MaxStacks)
            {
                return false;
            }
            buff.Graph.StackChanged(stacks);
            return true;
        }

        // 独立实例也可以查询。按创建顺序取第一份，读取和移除使用同一匹配规则。
        internal BuffInstance Find(BattleUnit owner, BattleUnit caster, int buffId)
        {
            foreach (var buff in _active)
            {
                if (buff.Owner == owner && buff.Context.Caster == caster && buff.Data.Id == buffId)
                {
                    return buff;
                }
            }
            return null;
        }

        public bool Remove(uint id, BuffRemoveReason reason)
        {
            int index = _active.FindIndex(b => b.Id == id);
            if (index < 0)
            {
                return false;
            }
            RemoveAt(index, reason);
            return true;
        }

        private void RemoveAt(int index, BuffRemoveReason reason)
        {
            var buff = _active[index];
            if (buff.Partner != null)
            {
                --_linkCount;
                _active.RemoveRange(buff.Id < buff.Partner.Id ? index : index - 1, 2);
                buff.Remove(reason);
                buff.Partner.Remove(reason);
                return;
            }
            _active.RemoveAt(index);
            var cast = buff.Context.Cast;
            if (buff.Graph.Binding == BuffLifetimeBinding.Toggle)
            {
                cast.Spec.ActiveToggle = null;
                cast.Spec.CooldownEnd = Battle.Time + cast.Spec.Ability.CooldownSeconds;
            }
            buff.Remove(reason);
            if (buff.Graph.Binding == BuffLifetimeBinding.Action && buff.Owner.Action.Instance?.Context == cast &&
                buff.Owner.Life.IsAlive)
            {
                cast.Instance.Graph.Signal(NodeSignal.BindingRemoved);
            }
        }

        internal bool TryBlock(BattleUnit target, BattleDamageRequest hit)
        {
            for (int i = 0; i < _active.Count; i++)
            {
                var buff = _active[i];
                if (buff.Owner == target && buff.Block != null && buff.Graph.TryBlock(hit)) return true;
            }
            return false;
        }

        internal void BeforeBasicAttackResult(BattleDamageResult result) =>
            Dispatch(result.Request.Context.Instigator, BuffCallback.BeforeBasicAttackResultSeq, result,
                static (graph, hit) => graph.BeforeBasicAttackResult(hit));

        internal void AfterBasicAttackResult(BattleDamageResult result) =>
            Dispatch(result.Request.Context.Instigator, BuffCallback.AfterBasicAttackResultSeq, result,
                static (graph, hit) => graph.AfterBasicAttackResult(hit));

        internal void OnBasicAttackRecoveryStart(AbilityContext attack) =>
            Dispatch(attack.Caster.Id, BuffCallback.BuffBasicAttackRecoveryStartSeq, attack,
                static (graph, release) => graph.OnBasicAttackRecoveryStart(release));

        internal void OnAbilityCommit(BattleUnit owner, AbilitySpec spec) =>
            Dispatch(owner.Id, BuffCallback.BuffAbilityCommitSeq, spec, static (graph, ability) => graph.OnAbilityCommit(ability));

        internal void OnDamageTaken(BattleDamageResult result) =>
            Dispatch(result.Request.Target, BuffCallback.OnDamageTakenSeq, result, static (graph, taken) => graph.OnDamageTaken(taken));

        internal void OnOwnerDeath(BattleEntityId owner, BattleEntityId killer) =>
            Dispatch(owner, BuffCallback.OnOwnerDeathSeq, killer, static (graph, source) => graph.OnOwnerDeath(source));

        private void Dispatch<T>(BattleEntityId owner, BuffCallback entry, T data, Action<BuffGraph, T> dispatch)
        {
            uint last = LastId;
            for (int i = 0; i < _active.Count && _active[i].Id <= last;)
            {
                var buff = _active[i];
                if (buff.Owner.Id == owner && buff.Data.HasCallback(entry))
                {
                    dispatch(buff.Graph, data);
                }
                // RemoveSelf 会让下一份 Buff 前移到当前下标。
                if (i < _active.Count && _active[i] == buff)
                {
                    ++i;
                }
            }
        }

        internal void Publish()
        {
            foreach (var entity in Battle.GetSystem<BattleEntitySystem>().Entities)
            {
                if (entity is BattleUnit unit)
                {
                    unit.Buffs.States.Clear();
                    unit.Abilities.CaptureOverrides();
                }
            }
            foreach (var buff in _active)
            {
                buff.Owner.Buffs.States.Add(buff.Capture());
            }
        }

        internal void RemoveOnDeath(BattleEntityId owner)
        {
            for (int i = 0; i < _active.Count;)
            {
                var buff = _active[i];
                // 英雄死亡或等待复起时仍持有基础技能，召唤物离场时则连同技能一起销毁。
                bool keepPassive = buff.Graph.Binding == BuffLifetimeBinding.Ability && buff.Owner is BattleHero;
                if (buff.Context.Owner == owner && !keepPassive ||
                    buff.ControlRule?.RequiresSource == true && buff.Context.Caster.Id == owner)
                {
                    // 死亡者可能是链接第二端，成对移除后从第一端原位置继续清理。
                    var partner = buff.Partner;
                    if (partner != null && partner.Id < buff.Id) --i;
                    RemoveAt(i, BuffRemoveReason.Death);
                }
                else
                {
                    ++i;
                }
            }
        }

        public override void FixedTick(in FixedFrameContext context)
        {
            var now = Battle.Time;
            for (int i = 0; i < _active.Count;)
            {
                var buff = _active[i];
                if (buff.Data.ControlTag == BattleTags.State_Control_Charm && (!BattleTargetRules.IsSelectable(buff.Context.Caster) ||
                    !BattleTargetRules.IsVisible(buff.Owner, buff.Context.Caster)))
                {
                    RemoveAt(i, BuffRemoveReason.SourceLost);
                    continue;
                }
                if (buff.Graph.Binding != BuffLifetimeBinding.Ability && (buff.Motion == null || buff.Owner.Controls.Active != buff) && buff.Data.TickCount == 0 && now >= buff.End)
                {
                    // 开关的 End 既是下次续费时刻，也是客户端快照中的有效期。
                    if (buff.Graph.Binding == BuffLifetimeBinding.Toggle &&
                        buff.Owner.Resources.TrySpendMana(buff.Context.Cast.Spec.Ability.ManaCost))
                    {
                        buff.End += buff.Data.Duration;
                        ++i;
                        continue;
                    }
                    RemoveAt(i, BuffRemoveReason.Expired);
                    continue;
                }
                var interval = buff.Data.TickInterval;
                if (interval > 0 && now >= buff.Start + interval * (buff.Ticks + 1))
                {
                    buff.Graph.Tick(++buff.Ticks);
                    if (buff.Data.TickCount > 0 && now >= buff.End && i < _active.Count && _active[i] == buff)
                    {
                        RemoveAt(i, BuffRemoveReason.Expired);
                        continue;
                    }
                }
                if (i < _active.Count && _active[i] == buff)
                {
                    ++i;
                }
            }
        }

        protected override void OnUnInit()
        {
            _active.Clear();
            _linkCount = 0;
        }
    }
}
