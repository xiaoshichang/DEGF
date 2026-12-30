using UnityEngine;

namespace Moba.Client
{
    internal sealed partial class BattlePresentationCues
    {
        /// <summary>一次 Cue 回调的播放实例。动作表只绑定一次，各动作在自己的时间窗口内持有播放资源。</summary>
        private sealed class GameplayCueInstance
        {
            internal readonly CueAction[] Actions;
            internal GameplayCueParameters Source { get; private set; }
            private readonly GameplayCueEvent _phase;
            private readonly LiveAction[] _live;

            internal static GameplayCueInstance Begin(GameplayCueConfig cue, GameplayCueEvent phase, bool restoring = false)
            {
                var actions = cue.Actions(phase);
                if (restoring && actions.Length > 0)
                {
                    actions = System.Array.FindAll(actions, action =>
                        action.Type is not (CueActionType.PlaySound or CueActionType.CameraShake or CueActionType.CustomAction));
                }
                return actions.Length == 0 ? null : new GameplayCueInstance(actions, phase);
            }

            private GameplayCueInstance(CueAction[] actions, GameplayCueEvent phase)
            {
                Actions = actions;
                _phase = phase;
                _live = new LiveAction[actions.Length];
            }

            // age 来自当前播放时钟和宿主起点。返回值只决定瞬时回调是否仍有待播放的动作。
            internal bool Sample(BattlePresentationCues manager, in GameplayCueParameters source, double age, double lifetime)
            {
                Source = source;
                bool pending = false;
                for (int i = 0; i < Actions.Length; ++i)
                {
                    var action = Actions[i];
                    double start = action.Start >= 0 ? action.Start : lifetime + action.Start;
                    double elapsed = age - start;
                    if (action.Duration > 0 && elapsed >= action.Duration)
                    {
                        Stop(i);
                        continue;
                    }
                    pending = true;
                    int slot = action.Anchor switch
                    {
                        CueAnchor.Caster => source.Caster,
                        CueAnchor.Owner => source.Owner,
                        CueAnchor.Target => source.Target,
                        _ => -1
                    };
                    float time = (float)elapsed * action.Speed;
                    if (elapsed < 0 || action.Anchor == CueAnchor.Target && slot < 0 ||
                        action.Type == CueActionType.PlaySound && !action.Loop && time >= action.Sound.length)
                    {
                        Stop(i);
                        continue;
                    }
                    manager.QueueAction(this, i, slot, elapsed, time);
                }
                return pending;
            }

            // 在动画采样后使用本帧挂点。共享来源变化时只有外观资源改变才需要替换动作。
            internal void Apply(BattlePresentationCues manager, int index, GameObject prefab, Pose pose, Vector3 scale,
                float time, float playbackRate)
            {
                if (_live[index] != null && _live[index].Prefab != prefab)
                {
                    Stop(index);
                }
                var live = _live[index] ??= manager.StartAction(Actions[index], prefab);
                live.Sample(Source, _phase, pose, scale, time, playbackRate);
            }

            internal void Stop(int index)
            {
                _live[index]?.Stop();
                _live[index] = null;
            }

            internal void End()
            {
                for (int i = 0; i < _live.Length; ++i)
                {
                    Stop(i);
                }
            }
        }
    }
}
