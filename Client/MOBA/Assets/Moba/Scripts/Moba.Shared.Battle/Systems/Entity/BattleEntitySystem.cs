using System.Collections.Generic;

namespace Moba.Battle
{
    /// <summary>按 ID 查询，按创建顺序遍历。实体只在全部系统初始化之后创建。</summary>
    public sealed class BattleEntitySystem : BattleSystem
    {
        private readonly Dictionary<BattleEntityId, BattleEntity> _entities = new();
        private readonly List<BattleEntity> _ordered = new();
        private readonly BattleEntitySimulationMode _initialMode;

        public BattleEntityIdAllocator Ids { get; } = new();
        public IReadOnlyList<BattleEntity> Entities { get; }

        internal BattleEntitySystem(BattleEntitySimulationMode initialMode)
        {
            _initialMode = initialMode;
            Entities = _ordered.AsReadOnly();
        }

        public BattleEntity GetEntity(BattleEntityId id) => _entities[id];
        public bool TryGetEntity(BattleEntityId id, out BattleEntity entity) => _entities.TryGetValue(id, out entity);

        internal void CreateInitialEntities()
        {
            foreach (var hero in Battle.GetSystem<BattleInitDataSystem>().Heroes)
            {
                AddUnit(new BattleHero(hero));
            }
        }

        internal void AddUnit(BattleUnit unit)
        {
            // 先登记，组件初始化失败时也能通过 DestroyAll 回收。
            Ids.ReserveThrough(unit.Id.Value);
            _entities.Add(unit.Id, unit);
            _ordered.Add(unit);
            unit.Init(Battle, _initialMode);
            if (_initialMode == BattleEntitySimulationMode.Authority) unit.Abilities.InitializePassives();
        }

        internal bool DestroyEntity(BattleEntityId id)
        {
            if (!_entities.TryGetValue(id, out var entity))
            {
                return false;
            }
            if (_initialMode == BattleEntitySimulationMode.Authority)
            {
                Battle.GetSystem<BattleControllerSystem>().Detach(id);
            }
            entity.UnInit();
            _entities.Remove(id);
            _ordered.Remove(entity);
            return true;
        }

        internal void DestroyAll()
        {
            for (int i = _ordered.Count - 1; i >= 0; --i)
            {
                DestroyEntity(_ordered[i].Id);
            }
        }
    }
}
