using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Moba.Client
{
    internal sealed partial class BattlePresentationCues
    {
        private readonly Dictionary<int, (AnimationClip clip, float time)> _animations = new();
        private readonly List<(GameplayCueInstance instance, int index, int slot, float time)> _pending = new();
        private readonly Dictionary<GameObject, Stack<LiveAction>> _pools = new();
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
                if (pair.Key != null)
                {
                    pair.Key.SetPropertyBlock(pair.Value.isEmpty ? null : pair.Value);
                }
                _blocks.Push(pair.Value);
            }
            _original.Clear();
        }

        // 动画先于挂点求值，后提交的动画和材质覆盖仍优先。
        private void QueueAction(GameplayCueInstance instance, int index, int slot, double elapsed, float time)
        {
            var action = instance.Actions[index];
            switch (action.Type)
            {
                case CueActionType.PlayAnimation:
                    float length = action.Clip.length;
                    _animations[slot] = (action.Clip, action.Loop ? time % length : Mathf.Min(time, length));
                    break;
                case CueActionType.CameraShake:
                    if (slot == _entities.LocalHero.Slot)
                    {
                        CameraOffset += action.Amplitude * (Mathf.Sin(time * action.Frequency * 2 * Mathf.PI)
                            * (1 - (float)elapsed / action.Duration));
                    }
                    break;
                default:
                    _pending.Add((instance, index, slot, time));
                    break;
            }
        }

        private void ApplyActions(float playbackRate)
        {
            foreach (var (instance, index, slot, time) in _pending)
            {
                var action = instance.Actions[index];
                var source = instance.Source;
                if (slot >= 0 && _entities.HeroAt(slot).Hidden ||
                    source.Host == CueHost.Buff && _entities.HeroAt(source.Owner).Hidden)
                {
                    instance.Stop(index);
                    continue;
                }
                var pose = source.Pose;
                if (slot >= 0)
                {
                    var socket = _entities.HeroAt(slot).Socket(action.Socket);
                    if (action.Type == CueActionType.SetMaterialProperty)
                    {
                        OverrideProperty(socket, action);
                        continue;
                    }
                    pose = new Pose(socket.position, socket.rotation);
                }
                else if (action.Anchor == CueAnchor.CastPoint)
                {
                    pose.position = source.Point;
                }

                if (!action.AlignRotation)
                {
                    pose.rotation = Quaternion.identity;
                }
                pose.position += pose.rotation * action.Offset;
                pose.rotation *= Quaternion.Euler(action.Rotation);
                var scale = action.Scale;
                if (action.ScaleByRadius)
                {
                    scale.x *= source.Radius;
                    scale.z *= source.Radius;
                }
                bool enemy = _entities.HeroAt(source.Caster).TeamId != _entities.LocalHero.TeamId;
                var prefab = action.UsesPrefab ? (enemy && action.EnemyPrefab ? action.EnemyPrefab : action.Prefab) : null;
                instance.Apply(this, index, prefab, pose, scale, time, playbackRate);
            }
        }

        private void OverrideProperty(Transform socket, CueAction action)
        {
            if (!_renderers.TryGetValue(socket, out var renderers))
            {
                _renderers.Add(socket, renderers = socket.GetComponentsInChildren<Renderer>(true));
            }
            int property = Shader.PropertyToID(action.Property);
            foreach (var renderer in renderers)
            {
                if (!renderer.sharedMaterial || !renderer.sharedMaterial.HasProperty(property))
                {
                    continue;
                }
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

        private LiveAction StartAction(CueAction action, GameObject prefab)
        {
            if (action.Type != CueActionType.PlayEffect)
            {
                return new LiveAction(action, prefab, _scene.Root);
            }
            if (!_pools.TryGetValue(prefab, out var pool))
            {
                _pools.Add(prefab, pool = new Stack<LiveAction>());
            }
            return pool.Count > 0 ? pool.Pop() : new LiveAction(action, prefab, _scene.Root, pool);
        }

        private sealed class LiveAction
        {
            internal readonly GameObject Prefab;
            private readonly Transform _root;
            private readonly Vector3 _baseScale;
            private readonly AudioSource _audio;
            private readonly float _speed;
            private readonly CustomCueAction _custom;
            private readonly Stack<LiveAction> _pool;
            private readonly ParticleSystem[] _particles;
            private float _lastParticleTime;
            private bool _started, _paused;

            internal LiveAction(CueAction action, GameObject prefab, Transform parent, Stack<LiveAction> pool = null)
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
                    return;
                }

                _root = Object.Instantiate(prefab, parent).transform;
                _baseScale = _root.localScale;
                if (action.Type == CueActionType.CustomAction)
                {
                    _custom = _root.GetComponent<CustomCueAction>();
                    return;
                }
                _pool = pool;
                _particles = _root.GetComponentsInChildren<ParticleSystem>(true);
                foreach (var particle in _particles)
                {
                    var main = particle.main;
                    main.stopAction = ParticleSystemStopAction.None;
                    particle.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                    if (particle.useAutoRandomSeed)
                    {
                        particle.randomSeed = 1;
                    }
                }
            }

            internal void Sample(in GameplayCueParameters source, GameplayCueEvent phase, Pose pose, Vector3 scale,
                float time, float playbackRate)
            {
                _root.SetPositionAndRotation(pose.position, pose.rotation);
                if (_pool != null)
                {
                    _root.localScale = Vector3.Scale(_baseScale, scale);
                    if (!_root.gameObject.activeSelf)
                    {
                        _root.gameObject.SetActive(true);
                    }
                    // time 已包含动作速度。相同时刻只更新挂点，首次采样和回退从零模拟。
                    if (_started && time == _lastParticleTime)
                    {
                        return;
                    }
                    bool restart = !_started || time < _lastParticleTime;
                    float delta = restart ? time : time - _lastParticleTime;
                    foreach (var particle in _particles)
                    {
                        particle.Simulate(delta, withChildren: false, restart: restart, fixedTimeStep: false);
                    }
                    _lastParticleTime = time;
                    _started = true;
                    return;
                }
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
                    if (_started && !_paused)
                    {
                        _audio.Pause();
                    }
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
                if (_custom != null)
                {
                    _custom.End();
                }
                _root.gameObject.SetActive(false);
                if (_pool != null)
                {
                    // 录像跳转也会归还旧实例。下次取用时不能沿用上一次播放的进度。
                    _started = false;
                    _pool.Push(this);
                }
                else
                {
                    Object.Destroy(_root.gameObject);
                }
            }
        }
    }
}
