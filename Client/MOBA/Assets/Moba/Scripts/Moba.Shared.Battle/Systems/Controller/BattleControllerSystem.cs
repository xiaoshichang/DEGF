using System;
using System.Collections.Generic;
using System.Linq;
using FixedTick;

namespace Moba.Battle
{
    /// <summary>只在权威模拟中运行。单位没有控制器时仍正常结算技能、控制和移动。</summary>
    public sealed class BattleControllerSystem : BattleSystem
    {
        private readonly Dictionary<BattleEntityId, Binding> _bindings = new();
        private Binding[] _ordered;

        // 本帧快照中的旧绑定在解绑时立即失效。即使重新绑定同一控制器，也从下一帧开始执行。
        private sealed class Binding
        {
            public BattleController Controller;
        }

        public void Bind(BattleEntityId id, BattleController controller)
        {
            if (controller == null)
            {
                throw new ArgumentNullException(nameof(controller));
            }
            if (!Battle.GetSystem<BattleEntitySystem>().TryGetEntity(id, out var entity) || entity is not BattleUnit unit)
            {
                throw new ArgumentException("Controller requires a live unit in this battle.", nameof(id));
            }
            if (_bindings.ContainsKey(id))
            {
                throw new InvalidOperationException("Unit already has a controller.");
            }
            controller.Attach(unit);
            _bindings.Add(id, new Binding { Controller = controller });
            _ordered = null;
        }

        public bool Unbind(BattleEntityId id)
        {
            if (!Detach(id))
            {
                return false;
            }
            Battle.GetSystem<BattleIntentSystem>().ClearControl(id);
            return true;
        }

        internal bool Detach(BattleEntityId id)
        {
            if (!_bindings.Remove(id, out var binding))
            {
                return false;
            }
            _ordered = null;
            var controller = binding.Controller;
            binding.Controller = null;
            controller.Detach();
            return true;
        }

        public override void FixedTick(in FixedFrameContext context)
        {
            _ordered ??= _bindings.OrderBy(pair => pair.Key.Value).Select(pair => pair.Value).ToArray();
            foreach (var binding in _ordered)
            {
                binding.Controller?.FixedTick(context);
            }
        }
    }
}
