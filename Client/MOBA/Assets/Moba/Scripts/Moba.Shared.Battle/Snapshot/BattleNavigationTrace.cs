#if UNITY_EDITOR || DEVELOPMENT_BUILD
#define DE_DEBUG
#endif

#if DE_DEBUG
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Moba.Battle
{
    /// <summary>按逻辑步导出双端可比较的导航状态。仅诊断使用，不增加快照或录像字段。</summary>
    public static class BattleNavigationTrace
    {
        public static void Run(string path, IReadOnlyDictionary<int, HeroDefinition> definitions,
            BattleNavigationMap map, Action<string> emit)
        {
            if (!BattleCase.TryParsePath(path, out var source, out int variant))
            {
                throw new InvalidDataException("Expected a battle case or recording.");
            }
            emit($"map={map.ContentHash:X16} algorithm={BattleNavigationMap.AlgorithmVersion}");
            using var replay = BattleCase.Load(source, variant).Simulate(definitions, map, (battle, frame) =>
            {
                var state = frame.State;
                foreach (var entity in battle.GetSystem<BattleEntitySystem>().Entities)
                {
                    if (entity is not BattleHero hero)
                    {
                        continue;
                    }
                    int seat = hero.Seat.SeatId;
                    ref readonly var h = ref state.Heroes[seat - 1];
                    var movement = hero.Movement;
                    var line = new StringBuilder($"step={state.FrameID} seat={seat} position={new NavPoint(h.Position)}");
                    line.Append($" control={movement.Control} target={h.LockedTargetId} traveled={movement.State.Traveled.Raw} path=");
                    foreach (var p in movement.RemainingPath)
                    {
                        line.Append(new NavPoint(p));
                    }
                    line.Append($" action={h.Action.ActionSequence} phase={h.Action.Phase} attackTarget={h.Action.TargetId} health={h.Health}");
                    for (int i = 0; i < h.ProjectileCount; ++i)
                    {
                        var shot = h.Projectile(i);
                        line.Append($" shot={shot.Id}/{shot.TargetId}/{new NavPoint(shot.Position)}");
                    }
                    emit(line.ToString());
                }
                foreach (var e in state.Events)
                {
                    emit($"step={state.FrameID} event={e.Type} source={e.Source.Value} target={e.Target.Value} amount={e.Amount}");
                }
            });
        }
    }
}
#endif
