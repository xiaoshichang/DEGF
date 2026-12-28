using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;
using ActionKey = System.ValueTuple<Moba.Client.CueAction, Moba.Client.CueHost, int, uint, ulong>;

namespace Moba.Client
{
    internal sealed partial class BattleCuePlayer
    {
        private readonly Dictionary<int, (AnimationClip clip, float time)> _animations = new();
        private readonly List<(CueAction action, GameplayCueEvent phase, GameplayCueParameters source,
            int slot, float time, ulong serial, uint ownerInstance)> _pending = new();
        private Dictionary<ActionKey, LiveAction> _live = new(), _next = new();
        private readonly Dictionary<Transform, Renderer[]> _renderers = new();
        private readonly Dictionary<Renderer, MaterialPropertyBlock> _original = new();
        private readonly Stack<MaterialPropertyBlock> _blocks = new();
        private readonly MaterialPropertyBlock _working = new();

        internal Vector3 CameraOffset { get; private set; }

        private void BeginFrame()
        {
            _animations.Clear();
            _pending.Clear();
            CameraOffset = Vector3.zero;
            foreach (var pair in _original)
            {
                if (pair.Key != null) pair.Key.SetPropertyBlock(pair.Value.isEmpty ? null : pair.Value);
                _blocks.Push(pair.Value);
            }
            _original.Clear();
        }

        private bool Schedule(CueAction[] actions, GameplayCueEvent phase, in GameplayCueParameters source,
            double age, double lifetime, ulong serial, bool restored, uint ownerInstance = 0)
        {
            bool pending = false;
            foreach (var action in actions)
            {
                if (restored && action.Type is CueActionType.PlaySound or CueActionType.CameraShake or CueActionType.CustomAction)
                    continue;
                double start = action.Start >= 0 ? action.Start : lifetime + action.Start;
                double elapsed = age - start;
                if (action.Duration > 0 && elapsed >= action.Duration) continue;
                pending = true;
                if (elapsed < 0) continue;
                int slot = action.Anchor switch
                {
                    CueAnchor.Caster => source.Caster,
                    CueAnchor.Owner => source.Owner,
                    CueAnchor.Target => source.Target,
                    _ => -1
                };
                if (action.Anchor == CueAnchor.Target && slot < 0) continue;
                float time = (float)elapsed * action.Speed;
                switch (action.Type)
                {
                    case CueActionType.PlayAnimation:
                        float length = action.Clip.length;
                        _animations[slot] = (action.Clip, action.Loop ? time % length : Mathf.Min(time, length));
                        break;
                    case CueActionType.CameraShake:
                        if (slot == _heroes.LocalSlot)
                            CameraOffset += action.Amplitude * (Mathf.Sin(time * action.Frequency * 2 * Mathf.PI)
                                * (1 - (float)elapsed / action.Duration));
                        break;
                    default:
                        _pending.Add((action, phase, source, slot, time, serial, ownerInstance));
                        break;
                }
            }
            return pending;
        }

        private void ApplyActions(float playbackRate)
        {
            foreach (var (action, phase, source, slot, time, serial, ownerInstance) in _pending)
            {
                var pose = source.Pose;
                if (slot >= 0)
                {
                    var socket = Socket(slot, action.Socket);
                    if (action.Type == CueActionType.SetMaterialProperty)
                    {
                        OverrideProperty(socket, action);
                        continue;
                    }
                    pose = new Pose(socket.position, socket.rotation);
                }
                else if (action.Anchor == CueAnchor.CastPoint) pose.position = source.Point;

                if (!action.AlignRotation) pose.rotation = Quaternion.identity;
                pose.position += pose.rotation * action.Offset;
                pose.rotation *= Quaternion.Euler(action.Rotation);
                var scale = action.Scale;
                if (action.ScaleByRadius) { scale.x *= source.Radius; scale.z *= source.Radius; }
                bool enemy = _initial[source.Caster].Seat.TeamId != _initial[_heroes.LocalSlot].Seat.TeamId;
                var prefab = action.UsesPrefab ? (enemy && action.EnemyPrefab ? action.EnemyPrefab : action.Prefab) : null;
                if (action.Type == CueActionType.PlayEffect)
                {
                    if (!_pools.TryGetValue(prefab, out var pool)) _pools.Add(prefab, pool = new Pool());
                    pool.Take(prefab, _scene.Root).Sample(pose.position, pose.rotation, scale, time);
                    continue;
                }

                // 音频和自定义脚本有私有状态。不能按数组下标把活跃实例换给另一枚弹道或另一次命中。
                uint id = source.InstanceId != 0 ? source.InstanceId : source.ActionSequence;
                ActionKey key = ownerInstance != 0
                    ? (action, source.Host, source.Owner, ownerInstance, serial)
                    : (action, source.Host, source.Caster, id, serial);
                if (action.Type == CueActionType.PlaySound && !action.Loop && time >= action.Sound.length) continue;
                if (_live.Remove(key, out var live) && live.Prefab != prefab)
                {
                    live.Stop();
                    live = null;
                }
                live ??= new LiveAction(action, prefab, _scene.Root);
                _next.Add(key, live);
                live.Sample(source, phase, pose, scale, time, playbackRate);
            }
            foreach (var live in _live.Values) live.Stop();
            _live.Clear();
            (_live, _next) = (_next, _live);
        }

        private void OverrideProperty(Transform socket, CueAction action)
        {
            if (!_renderers.TryGetValue(socket, out var renderers))
                _renderers.Add(socket, renderers = socket.GetComponentsInChildren<Renderer>(true));
            int property = Shader.PropertyToID(action.Property);
            foreach (var renderer in renderers)
            {
                if (!renderer.sharedMaterial || !renderer.sharedMaterial.HasProperty(property)) continue;
                if (!_original.ContainsKey(renderer))
                {
                    var block = _blocks.Count > 0 ? _blocks.Pop() : new MaterialPropertyBlock();
                    renderer.GetPropertyBlock(block);
                    _original.Add(renderer, block);
                }
                renderer.GetPropertyBlock(_working);
                _working.SetFloat(property, action.Value);
                renderer.SetPropertyBlock(_working);
            }
        }

        private void StopActions()
        {
            BeginFrame();
            foreach (var live in _live.Values) live.Stop();
            _live.Clear();
            foreach (var pool in _pools.Values) pool.Finish();
        }

        private sealed class LiveAction
        {
            internal readonly GameObject Prefab;
            private readonly Transform _root;
            private readonly Vector3 _baseScale;
            private readonly AudioSource _audio;
            private readonly float _speed;
            private readonly CustomCueAction _custom;
            private bool _started, _paused;

            internal LiveAction(CueAction action, GameObject prefab, Transform parent)
            {
                Prefab = prefab;
                if (action.Type == CueActionType.PlaySound)
                {
                    _root = new GameObject(action.Sound.name).transform;
                    _root.SetParent(parent, false);
                    _audio = _root.gameObject.AddComponent<AudioSource>();
                    _audio.playOnAwake = false;
                    _audio.clip = action.Sound;
                    _speed = action.Speed;
                    _audio.volume = action.Volume;
                    _audio.spatialBlend = action.SpatialBlend;
                    _audio.loop = action.Loop;
                }
                else
                {
                    _root = Object.Instantiate(prefab, parent).transform;
                    _custom = _root.GetComponent<CustomCueAction>();
                    _baseScale = _root.localScale;
                }
            }

            internal void Sample(in GameplayCueParameters source, GameplayCueEvent phase, Pose pose, Vector3 scale,
                float time, float playbackRate)
            {
                _root.SetPositionAndRotation(pose.position, pose.rotation);
                if (_custom != null)
                {
                    _root.localScale = Vector3.Scale(_baseScale, scale);
                    if (!_started)
                    {
                        _root.gameObject.SetActive(true);
                        _custom.Begin(source, phase, time);
                        _started = true;
                    }
                    _custom.Sample(source, time);
                    return;
                }
                if (playbackRate <= 0)
                {
                    if (_started && !_paused) _audio.Pause();
                    _paused = true;
                    return;
                }
                _audio.pitch = Mathf.Min(playbackRate * _speed, 3f);
                float position = time % _audio.clip.length;
                if (!_started)
                {
                    _audio.time = position;
                    _audio.Play();
                    _started = true;
                }
                else if (_paused)
                {
                    _audio.time = position;
                    _audio.UnPause();
                }
                else if (_audio.isPlaying && Mathf.Abs(_audio.time - position) > .1f)
                {
                    // 倍速超过 AudioSource.pitch 的上限或预测时间校正时重新对齐。
                    _audio.time = position;
                }
                _paused = false;
            }

            internal void Stop()
            {
                if (_custom != null) _custom.End();
                _root.gameObject.SetActive(false);
                Object.Destroy(_root.gameObject);
            }
        }
    }
}
