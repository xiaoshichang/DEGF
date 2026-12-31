using System.Collections.Generic;

namespace Moba.Battle
{
    /// <summary>在帧末一次性采集动态集合。离场来源只保留到最后一条引用消失。</summary>
    public sealed class BattleWorldSnapshotSystem : BattleSystem
    {
        private readonly BattleWorldSource _source = new();
        private readonly List<uint> _stale = new();
        public BattleWorldState World { get; private set; }

        protected override void OnInit() => Capture();

        internal void Depart(BattleSummon unit)
        {
            _source.Departed.Add(unit.Id.Value, new SummonOrigin
            {
                OwnerId = unit.OwnerId.Value,
                DefinitionId = unit.Definition.Id
            });
        }

        private bool Referenced(uint id)
        {
            foreach (var item in Battle.FrameEvents)
            {
                if (item.Source.Value == id || item.Target.Value == id) return true;
            }
            foreach (var area in _source.Areas.Values)
            {
                if (area.SourceId == id) return true;
            }
            foreach (var shot in _source.Projectiles.Values)
            {
                if (shot.SourceId == id) return true;
            }
            foreach (var entity in Battle.GetSystem<BattleEntitySystem>().Entities)
            {
                if (entity is not BattleUnit unit) continue;
                if (unit.Action.Current.TargetId == id) return true;
                foreach (var buff in unit.Buffs.States)
                {
                    if (buff.SourceId == id) return true;
                }
            }
            return false;
        }

        internal void Publish()
        {
            Battle.GetSystem<BattleSummonSystem>().Publish(_source.Summons);
            Battle.GetSystem<BattleProjectileSystem>().Publish(_source.Projectiles);
            Battle.GetSystem<BattleAreaSystem>().Publish(_source.Areas);
            Battle.GetSystem<BattleBuffSystem>().PublishLinks(_source.Links);
            _stale.Clear();
            foreach (uint id in _source.Departed.Keys)
            {
                if (!Referenced(id)) _stale.Add(id);
            }
            foreach (uint id in _stale) _source.Departed.Remove(id);
            Capture();
        }

        private void Capture()
        {
            var world = new BattleWorldState();
            world.Capture(_source);
            World = world;
        }

        internal void ApplyProxy(in BattleWorldState world)
        {
            World = world;
            Battle.GetSystem<BattleSummonSystem>().ApplyProxy(world);
        }

        protected override void OnUnInit()
        {
            _stale.Clear();
            _source.Links.Clear();
            _source.Areas.Clear();
            _source.Summons.Clear();
            _source.Projectiles.Clear();
            _source.Departed.Clear();
            World = default;
        }
    }
}
