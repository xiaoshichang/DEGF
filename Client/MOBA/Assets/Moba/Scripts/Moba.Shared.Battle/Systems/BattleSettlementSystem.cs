using System;
using System.Collections.Generic;
using FixedNumerics;
using FixedTick;

namespace Moba.Battle
{
    /// <summary>仅权威模拟注册。通知中追加的请求排在队尾，整批完成后按首次致死顺序确认死亡。</summary>
    public sealed class BattleSettlementSystem : BattleSystem
    {
        // 本步刚提交的按住格挡先于同一步所有命中，消除施法者遍历顺序的影响。
        private readonly List<(BattleUnit Owner, BuffGraph Graph)> _guards = new();
        private readonly Queue<Action<FixedPoint>> _queue = new();
        private readonly List<BattleUnit> _pendingDeaths = new();
        internal void MarkLethal(BattleUnit unit) => _pendingDeaths.Add(unit);
        private readonly List<BattleDamageResult> _damage = new();
        private readonly List<BattleHealResult> _healing = new();
        public IReadOnlyList<BattleDamageResult> DamageResults => _damage;
        public IReadOnlyList<BattleHealResult> HealResults => _healing;
        public event Action<BattleDamageResult> DamageResolved;
        public event Action<BattleHealResult> HealResolved;
        private BattleEntitySystem _entities;
        private bool _derived;
        private readonly Dictionary<(BattleEntityId, BattleShieldType), long> _pendingShields = new();

        protected override void OnInit() => _entities = Battle.GetSystem<BattleEntitySystem>();

        public void Enqueue(BattleDamageRequest request) => SubmitDamage(request, false);

        internal void SubmitDamage(BattleDamageRequest request, bool inSettlement, Action<BattleDamageResult> applied = null)
        {
            if (_derived)
            {
                throw new InvalidOperationException("Derived damage cannot trigger another settlement.");
            }
            if (request.Amount <= 0 || request.Amount > int.MaxValue || request.Penetration < 0 || request.Type > BattleDamageType.True)
            {
                throw new ArgumentException("Invalid damage.");
            }
            for (int i = 0; i < request.Tags.Count; i++)
            {
                if (!request.Tags[i].Matches(BattleTags.Damage))
                {
                    throw new ArgumentException("Expected damage tags.");
                }
            }
            ValidateSource(request.Context);
            if (inSettlement)
            {
                Damage(request, Battle.Time, applied);
            }
            else
            {
                _queue.Enqueue(now => Damage(request, now, applied));
            }
        }

        // 创建时已捕获输入，到队首时检查之前的伤害是否已击杀持有者。
        internal void Enqueue(BattleUnit owner, BuffGraph graph)
        {
            if (graph.Binding == BuffLifetimeBinding.Action && graph.Definition.HasBlock)
            {
                _guards.Add((owner, graph));
                return;
            }
            _queue.Enqueue(now =>
            {
                if (owner.Life.IsAlive)
                {
                    Battle.GetSystem<BattleBuffSystem>().Apply(owner, graph, now);
                }
            });
        }

        // 保留前置请求的顺序。读写 Buff 的序列在同一队列位置执行，回调追加的请求仍排在队尾。
        internal void Enqueue(GraphNode[] nodes, AbilityContext context, int start) =>
            _queue.Enqueue(_ => GraphNode.Run(nodes, context, start, nodes.Length));

        internal void EnqueueHit(ProjectileGraph graph, BattleEntityId target, FixedVector2 position, int index)
        {
            var shot = graph.Context;
            // 同一逻辑步可能穿过多人。各次接触独立捕获目标和命中点，弹道阶段在下一步才切换。
            _queue.Enqueue(_ => shot.Hit(graph.Node.OnHit, target, position, index));
        }

        internal void FinishContact(AbilityContext cast) =>
            _queue.Enqueue(_ => Battle.GetSystem<BattleMovementSystem>().ResolveContact(cast));

        public void Enqueue(BattleHealRequest request) => Enqueue(request, null);

        internal void Enqueue(BattleHealRequest request, BattleEvent? hit, AbilityNodeDefinition node = null)
        {
            if (_derived)
            {
                throw new InvalidOperationException("Derived damage cannot trigger healing.");
            }
            if (request.Amount <= 0 || request.Amount > int.MaxValue)
            {
                throw new ArgumentException("Invalid healing.");
            }
            ValidateSource(request.Context);
            _queue.Enqueue(now => Heal(request, now, hit, node));
        }

        private void ValidateSource(BattleEffectContext context)
        {
            if (!context.Instigator.IsValid) return;
            if (_entities.TryGetEntity(context.Instigator, out var source))
            {
                var owner = source is BattleSummon summon ? summon.OwnerId : source.Id;
                if (owner == context.OwnerId) return;
            }
            else if (Battle.GetSystem<BattleWorldSnapshotSystem>().World.TryOrigin(context.Instigator.Value, out var origin)
                && origin.OwnerId == context.OwnerId.Value)
            {
                // 离场后仍可由上一帧在途弹道结算，保留出手时的归属。
                return;
            }
            throw new ArgumentException("Unknown settlement source.");
        }

        internal void Enqueue(BattleHero actor, BattleCombatInput input)
        {
            if (_derived)
            {
                throw new InvalidOperationException("Derived damage cannot trigger another settlement.");
            }
            if (!_entities.TryGetEntity(input.Target, out var entity) || entity is not BattleHero target)
            {
                throw new ArgumentException("Unknown settlement target.");
            }
            // 外部输入在入队前检查，不能让调试请求在逻辑步中途造成护盾总量溢出。
            if (input.Kind == BattleChangeKind.AddShield)
            {
                var key = (target.Id, input.ShieldType);
                if (!_pendingShields.TryGetValue(key, out long total))
                {
                    total = target.Shield.Total(input.ShieldType);
                }
                total += input.Amount.ToInt();
                if (total > int.MaxValue)
                {
                    throw new ArgumentException("Shield total exceeds Int32.");
                }
                _pendingShields[key] = total;
            }
            _queue.Enqueue(now =>
            {
                var context = new BattleEffectContext(actor.Id, now);
                switch (input.Kind)
                {
                    case BattleChangeKind.ApplyDamage:
                        FixedVector2.TryNormalize(actor.Transform.Position - target.Transform.Position, out var incoming);
                        Damage(new BattleDamageRequest(context, target.Id, input.DamageType, input.Amount, input.Penetration, input.Tags, incoming), now);
                        break;
                    case BattleChangeKind.ApplyHeal:
                        Heal(new BattleHealRequest(context, target.Id, input.Amount), now);
                        break;
                    case BattleChangeKind.AddShield when target.Life.IsAlive:
                        target.Shield.Add(context, input.ShieldType, input.Amount.ToInt(), now + input.Duration);
                        break;
                    case BattleChangeKind.RemoveShield:
                        target.Shield.Remove(input.Handle);
                        break;
                    case BattleChangeKind.AddDefense when target.Life.IsAlive:
                        target.Life.AddDefense(context, input.Defense, input.Tags, now + input.Duration);
                        break;
                    case BattleChangeKind.Kill when target.Life.IsAlive:
                        target.Resources.LoseHealth(target.Resources.CurrentHealth, context, null);
                        break;
                    case BattleChangeKind.Respawn when target.Life.State == BattleLifeState.Dead:
                        BattleHeroRespawnSystem.Respawn(target);
                        break;
                }
            });
        }

        private void Damage(BattleDamageRequest request, FixedPoint now, Action<BattleDamageResult> applied = null)
        {
            _derived = request.IsDerived;
            try { ResolveDamage(request, now, applied); }
            finally { _derived = false; }
        }

        private void ResolveDamage(BattleDamageRequest request, FixedPoint now, Action<BattleDamageResult> applied)
        {
            _entities.TryGetEntity(request.Target, out var entity);
            var target = entity as BattleUnit;
            var result = new BattleDamageResult
            {
                Request = request, HitTime = now, HealthBefore = target?.Resources.CurrentHealth ?? 0,
                Outcome = target != null && target.Life.IsAlive ? target.Life.Defend(request.Tags) : BattleDamageOutcome.InvalidTarget
            };
            if (result.Outcome == BattleDamageOutcome.Applied && Battle.GetSystem<BattleBuffSystem>().TryBlock(target, request))
                result.Outcome = BattleDamageOutcome.Blocked;
            if (result.Outcome == BattleDamageOutcome.Applied)
            {
                bool basic = !request.IsDerived && request.Tags.HasTag(BattleTags.Damage_Source_BasicAttack);
                if (basic)
                {
                    Battle.GetSystem<BattleBuffSystem>().BeforeBasicAttackResult(result);
                    request = result.Request;
                }
                result.Resistance = request.Type switch
                {
                    BattleDamageType.Physical => target.Attributes.Armor.CurrentValue,
                    BattleDamageType.Magical => target.Attributes.MagicResist.CurrentValue,
                    _ => 0
                };
                result.EffectiveResistance = Math.Max(0, result.Resistance - request.Penetration);
                result.MitigatedDamage = (request.Amount * 100 / FixedPoint.FromInt(100L + result.EffectiveResistance)).ToInt();
                target.Shield.Absorb(result);
                result.HealthLost = Math.Min(result.HealthBefore, result.MitigatedDamage - result.ShieldAbsorbed);
                target.Resources.LoseHealth(result.HealthLost, request.Context, result);
                if (result.ShieldAbsorbed > 0)
                {
                    Battle.GetSystem<BattleBuffSystem>().Absorb(target, result);
                }
                Battle.GetSystem<BattleBuffSystem>().OnDamageTaken(result);
                applied?.Invoke(result);
                if (basic)
                {
                    Battle.GetSystem<BattleBuffSystem>().AfterBasicAttackResult(result);
                }
            }
            else if (result.Outcome != BattleDamageOutcome.InvalidTarget)
            {
                var type = result.Outcome == BattleDamageOutcome.Immune ? BattleEventType.DamageImmune : BattleEventType.DamageBlocked;
                Battle.Events.Add(new BattleEvent(type, request.Target, 0, request.Context.Instigator));
            }

            if (target != null)
            {
                target.Life.LastDamage = result;
            }
            _damage.Add(result);
            DamageResolved?.Invoke(result);
        }

        private void Heal(BattleHealRequest request, FixedPoint now, BattleEvent? hit = null, AbilityNodeDefinition node = null)
        {
            _entities.TryGetEntity(request.Target, out var entity);
            var target = entity as BattleUnit;
            var result = new BattleHealResult
            {
                Request = request, HitTime = now, HealthBefore = target?.Resources.CurrentHealth ?? 0,
                ValidTarget = target != null && target.Life.IsAlive
            };
            if (result.ValidTarget)
            {
                (result.Applied, result.Overflow) = target.Resources.Heal(request.Amount, request.Context);
                if (node?.OverflowShieldCap > 0)
                {
                    int shield = Math.Min(node.OverflowShieldCap, (result.Overflow * node.OverflowShieldRatio).ToInt());
                    target.Shield.Replace(request.Context, BattleShieldType.Universal, shield, now + node.Duration);
                }
            }
            if (target != null)
            {
                target.Life.LastHeal = result;
            }
            if (result.Applied > 0 && hit.HasValue)
            {
                Battle.Events.Add(hit.Value);
            }
            _healing.Add(result);
            HealResolved?.Invoke(result);
        }

        public override void FixedTick(in FixedFrameContext context)
        {
            Battle.GetSystem<BattleSummonSystem>().PrepareSettlement();
            Battle.GetSystem<BattleBuffSystem>().CheckLinks();
            Resolve(Battle.Time);
            Battle.GetSystem<BattleSummonSystem>().Commit();
        }

        internal void ClearUnit(BattleUnit unit)
        {
            Battle.GetSystem<BattleProjectileSystem>().InvalidateTarget(unit.Id);
            unit.Action.End();
            unit.Controls.Clear();
            unit.Intent.Clear();
            unit.Movement.Stop();
            unit.Movement.IsBlocked = false;
            unit.Shield.Clear();
            unit.Collision.SetEnabled(false);
            if (Battle.Time == 0)
            {
                unit.Animation.SetInitialDeath();
            }
            foreach (var entity in _entities.Entities)
            {
                if (entity is not BattleUnit other)
                {
                    continue;
                }
                if (other.Action.Instance is AbilityInstance instance && instance.Target.EntityId == unit.Id
                    && other.Action.Current.Phase == AbilityPhase.Windup)
                {
                    other.Action.End();
                }
                if (other.Intent.TargetId != unit.Id.Value && other.Intent.SecondTargetId != unit.Id.Value)
                {
                    continue;
                }
                other.Intent.AbilityIntent = null;
                other.Movement.LastChaseFailure = BattleChaseFailure.TargetInvalid;
                if (other.Movement.Control == BattleMovementControl.Chase)
                {
                    other.Movement.Stop();
                }
            }
        }

        internal void Resolve(FixedPoint now)
        {
            _pendingShields.Clear();
            _damage.Clear();
            _healing.Clear();
            int count = 0;
            int cleaned = 0;
            foreach (var guard in _guards)
                Battle.GetSystem<BattleBuffSystem>().Apply(guard.Owner, guard.Graph, now);
            _guards.Clear();
            do
            {
                while (_queue.Count > 0)
                {
                    if (++count > 4096)
                    {
                        throw new InvalidOperationException("Settlement chain limit exceeded.");
                    }
                    _queue.Dequeue()(now);
                }
                // OnOwnerDeath 和 OnRemove 提交的新结算仍计入同一步的链长限制。
                while (cleaned < _pendingDeaths.Count)
                {
                    var dying = _pendingDeaths[cleaned++];
                    var buffs = Battle.GetSystem<BattleBuffSystem>();
                    if (dying.Life.State == BattleLifeState.PendingDeath)
                        buffs.OnOwnerDeath(dying.Id, dying.Life.PendingKiller);
                    buffs.RemoveOnDeath(dying.Id);
                    if (dying is BattleHero && dying.Life.State == BattleLifeState.PendingDeath)
                        Battle.GetSystem<BattleSummonSystem>().OwnerDied(dying.Id);
                }
            } while (_queue.Count > 0);
            foreach (var unit in _pendingDeaths)
            {
                if (unit.Life.State == BattleLifeState.Reviving)
                {
                    ClearUnit(unit);
                    unit.Animation.Update(BattleAnimationType.Death, now);
                    continue;
                }
                unit.Life.ConfirmDeath(now, unit is BattleHero ? now + 8 : default);
                var killingBlow = unit.Life.LastDeath.Value.Damage;
                if (killingBlow?.ConfirmedKill != null)
                {
                    killingBlow.ConfirmedKill();
                    killingBlow.ConfirmedKill = null;
                }
                ClearUnit(unit);
            }
            _pendingDeaths.Clear();
            Battle.GetSystem<BattleBuffSystem>().Publish();
        }
    }
}
