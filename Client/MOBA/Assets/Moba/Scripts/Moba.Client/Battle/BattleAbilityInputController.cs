using System;
using Moba.Battle;
using Moba.Share.Data;
using UnityEngine;

namespace Moba.Client
{
    internal enum BattleAbilityInputPhase
    {
        Idle, Pressing, Aiming, SelectingTarget, SelectingPoint, Holding, Charging
    }

    /// <summary>本地手势的值副本。只有确认的指令进入输入队列，预览不参与预测和快照。</summary>
    internal struct BattleAbilityInputState
    {
        internal BattleAbilityInputPhase Phase;
        internal AbilitySlot Slot;
        internal AbilityInputMode InputMode;
        internal AbilityIndicatorType IndicatorType;
        internal int? PointerId;
        internal Vector2 PressPosition;
        internal Vector2 Offset;
        internal BattleTarget PreviewTarget;
        internal BattleEntityId FirstTarget;
        internal uint BeginCommandSeq;
        internal bool IsCancelling;
        internal bool Selecting => Phase is BattleAbilityInputPhase.SelectingTarget or BattleAbilityInputPhase.SelectingPoint;
        internal bool Aiming => Phase is BattleAbilityInputPhase.Aiming or BattleAbilityInputPhase.Charging;
    }

    /// <summary>一局只允许一项待确认的技能操作，摇杆触点单独持有。</summary>
    internal sealed class BattleAbilityInputController
    {
        internal const float Radius = 88;
        private readonly ClientBattle _battle;
        private readonly BattleHero _hero;
        private readonly BattleAbilityTargetPicker _picker;
        private readonly (AbilityInputMode Mode, AbilityIndicatorType Indicator)[] _slots = new (AbilityInputMode, AbilityIndicatorType)[4];
        private BattleAbilityInputState _state;
        private string _notice;
        private float _noticeUntil;
        private BattleTarget _submittedTarget;
        private float _markUntil;

        internal BattleAbilityInputState State => _state;
        // 短暂标出本机点选的目标。服务器锁定与技能执行由各自的权威状态表达。
        internal BattleTarget Selection => _state.FirstTarget.IsValid ? _state.PreviewTarget
            : Time.unscaledTime < _markUntil ? _submittedTarget : default;
        private AbilitySpec Spec => _hero.Abilities[_state.Slot];
        private bool CanInput => _battle.Controls?.CanControl == true && !_battle.FrameStateSync.IsStopped
            && _battle.Players.TryGetLocalEntityId(out var id) && id == _hero.Id && BattleTargetRules.IsAlive(_hero);
        internal bool SelectingAlly => _state.Phase == BattleAbilityInputPhase.SelectingTarget && Spec.Ability.TargetType == AbilityTargetType.Ally;

        internal BattleAbilityInputController(ClientBattle battle, BattleConfig config, RectTransform[] plates)
        {
            _battle = battle;
            var views = battle.Presentation.Heroes;
            var local = battle.Battle.GetSystem<BattleInitDataSystem>().Heroes[views.LocalSlot];
            _hero = (BattleHero)battle.Battle.GetSystem<BattleEntitySystem>().GetEntity(local.EntityId);
            _picker = new BattleAbilityTargetPicker(_hero, views, plates);
            _slots[0] = (AbilityInputMode.Tap, AbilityIndicatorType.None);
            for (int i = 1; i < _slots.Length; ++i)
            {
                var ability = config.Abilities[_hero.Abilities[(AbilitySlot)i].AbilityId];
                _slots[i] = (Enum.Parse<AbilityInputMode>(ability.InputMode), Enum.Parse<AbilityIndicatorType>(ability.IndicatorType));
            }
        }

        internal string ButtonHint(AbilitySlot slot) => _slots[(int)slot].Mode switch
        {
            AbilityInputMode.MoveTap => "MOVE",
            AbilityInputMode.Toggle => "TOGGLE",
            AbilityInputMode.Hold => "HOLD",
            AbilityInputMode.SelectTarget => _hero.Abilities[slot].Ability.TargetType == AbilityTargetType.Ally ? "ALLY" : "ENEMY",
            AbilityInputMode.SelectPair => "PAIR",
            AbilityInputMode.TapPoint => "PLACE",
            AbilityInputMode.Aim => "AIM",
            AbilityInputMode.Charge => "CHARGE",
            AbilityInputMode.Tap => "TAP",
            _ => throw new InvalidOperationException("Unknown ability input mode.")
        };

        internal string Hint
        {
            get
            {
                if (_state.IsCancelling) return "Release to cancel";
                if (Time.unscaledTime < _noticeUntil) return _notice;
                return _state.Phase switch
                {
                    BattleAbilityInputPhase.SelectingPoint => "Tap the ground",
                    BattleAbilityInputPhase.SelectingTarget when SelectingAlly => "Select an ally or your portrait",
                    BattleAbilityInputPhase.SelectingTarget when _state.InputMode == AbilityInputMode.SelectPair =>
                        _state.FirstTarget.IsValid ? "Select second enemy   1 / 2" : "Select first enemy   0 / 2",
                    BattleAbilityInputPhase.SelectingTarget => "Select an enemy",
                    BattleAbilityInputPhase.Holding => "Hold to maintain",
                    BattleAbilityInputPhase.Charging => "Charging   /   Drag to aim",
                    BattleAbilityInputPhase.Aiming => "Drag to aim   /   Release to confirm",
                    _ => null
                };
            }
        }

        private void Notice(string message)
        {
            _notice = message;
            _noticeUntil = Time.unscaledTime + 1.2f;
        }

        internal void Press(AbilitySlot slot, int pointer, Vector2 position)
        {
            if (!CanInput || _state.PointerId.HasValue) return;
            if (_state.Selecting && _state.Slot == slot)
            {
                Cancel();
                return;
            }
            _battle.Controls.BeginGesture();
            _noticeUntil = _markUntil = 0;
            var binding = _slots[(int)slot];
            _state = new BattleAbilityInputState
            {
                Phase = binding.Mode switch
                {
                    AbilityInputMode.Aim => BattleAbilityInputPhase.Aiming,
                    AbilityInputMode.Hold => BattleAbilityInputPhase.Holding,
                    AbilityInputMode.Charge => BattleAbilityInputPhase.Charging,
                    _ => BattleAbilityInputPhase.Pressing
                },
                Slot = slot,
                InputMode = binding.Mode,
                IndicatorType = binding.Indicator,
                PointerId = pointer,
                PressPosition = position
            };
            if (binding.Mode is not (AbilityInputMode.Hold or AbilityInputMode.Charge)) return;
            if (binding.Mode == AbilityInputMode.Hold)
                _state.PreviewTarget = BattleTarget.FromDirection(_hero.Transform.Direction);
            if (!_battle.Input.SendCommand(BattleCommand.BeginAbility(slot, _state.PreviewTarget), out _state.BeginCommandSeq))
            {
                _state = default;
                Notice("Input unavailable");
            }
        }

        internal void Drag(AbilitySlot slot, int pointer, Vector2 position, bool cancelling, bool release)
        {
            if (_state.Slot != slot || _state.PointerId != pointer || _state.Selecting) return;
            if (!CanInput || (release && cancelling))
            {
                Cancel();
                return;
            }
            _state.IsCancelling = cancelling;
            _state.Offset = Vector2.ClampMagnitude(position - _state.PressPosition, Radius);
            if (_state.Aiming) _state.PreviewTarget = _picker.Aim(Spec, _state.Offset, Radius);
            if (!release) return;

            _state.PointerId = null;
            switch (_state.InputMode)
            {
                case AbilityInputMode.SelectTarget:
                case AbilityInputMode.SelectPair:
                    _state.Phase = BattleAbilityInputPhase.SelectingTarget;
                    return;
                case AbilityInputMode.TapPoint:
                    _state.Phase = BattleAbilityInputPhase.SelectingPoint;
                    return;
                case AbilityInputMode.Aim:
                case AbilityInputMode.Charge:
                    var error = _picker.Error(Spec, _state.PreviewTarget);
                    if (error != null)
                    {
                        Cancel();
                        Notice(error);
                        return;
                    }
                    if (_state.InputMode == AbilityInputMode.Charge) Finish(_state.PreviewTarget);
                    else Cast(_state.PreviewTarget);
                    return;
                case AbilityInputMode.Hold:
                    Finish(default);
                    return;
                case AbilityInputMode.MoveTap:
                    var stick = _battle.Input.StickDirection;
                    Cast(stick == Vector2.zero ? BattleTarget.FromDirection(_hero.Transform.Direction) : BattleAbilityTargetPicker.Direction(stick));
                    return;
                case AbilityInputMode.Tap:
                case AbilityInputMode.Toggle:
                    // 普攻交给服务器选敌。自身开关也只提交一次，不在本地翻转状态。
                    Cast(default);
                    return;
            }
        }

        internal bool BeginPick(int pointer)
        {
            if (!_state.Selecting || _state.PointerId.HasValue || !CanInput) return false;
            _state.PointerId = pointer;
            _battle.Controls.BeginGesture();
            return true;
        }

        internal void EndPick(int pointer, Vector2 screen, bool cancel, bool self = false)
        {
            if (!_state.Selecting || _state.PointerId != pointer) return;
            _state.PointerId = null;
            if (cancel || !CanInput || !CheckFirst()) return;
            var target = _state.Phase == BattleAbilityInputPhase.SelectingPoint ? BattleAbilityTargetPicker.Ground(screen)
                : self ? BattleTarget.FromEntity(_hero.Id) : _picker.PickUnit(screen, Spec.Ability.TargetType);
            if (_state.InputMode == AbilityInputMode.SelectPair && target.Kind == BattleTargetKind.Entity)
            {
                if (!_state.FirstTarget.IsValid)
                {
                    if (!_picker.ValidFirst(Spec, target.EntityId))
                    {
                        Notice("Out of range");
                        return;
                    }
                    _state.FirstTarget = target.EntityId;
                    _state.PreviewTarget = target;
                    _noticeUntil = 0;
                    return;
                }
                target = BattleTarget.FromEntityPair(_state.FirstTarget, target.EntityId);
            }

            var error = _picker.Error(Spec, target);
            if (error != null) Notice(error);
            else Cast(target);
        }

        private bool CheckFirst()
        {
            if (!_state.FirstTarget.IsValid || _picker.ValidFirst(Spec, _state.FirstTarget)) return true;
            _state.FirstTarget = default;
            _state.PreviewTarget = default;
            Notice("First target lost");
            return false;
        }

        internal void Update()
        {
            if (_state.Phase == BattleAbilityInputPhase.Idle) return;
            if (!CanInput) Cancel();
            else if (_state.Aiming) _state.PreviewTarget = _picker.Aim(Spec, _state.Offset, Radius);
            else CheckFirst();
        }

        private void Cast(BattleTarget target)
        {
            _noticeUntil = 0;
            if (!_battle.Input.SendCommand(BattleCommand.CastAbility(_state.Slot, target), out _))
                Notice("Input unavailable");
            else if (target.Kind is BattleTargetKind.Entity or BattleTargetKind.EntityPair)
            {
                _submittedTarget = target;
                _markUntil = Time.unscaledTime + .65f;
            }
            _state = default;
        }

        private void Finish(BattleTarget target)
        {
            _battle.Input.FinishHeldAbility(BattleCommand.ReleaseAbility(_state.Slot, _state.BeginCommandSeq, target));
            _state = default;
        }

        internal void Cancel()
        {
            if (_state.BeginCommandSeq != 0)
                _battle.Input.FinishHeldAbility(BattleCommand.CancelAbility(_state.Slot, _state.BeginCommandSeq));
            _state = default;
            _noticeUntil = _markUntil = 0;
        }
    }
}
