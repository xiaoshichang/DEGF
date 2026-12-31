using System;
using System.Collections.Generic;
using Moba.Battle;
using FixedNumerics;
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
        internal uint BeginCommandSeq, OverrideBuffInstanceId;
        internal bool IsCancelling;
        internal float ChargeStart;
        internal FixedPoint PreviewRange(AbilitySpec spec) => Phase == BattleAbilityInputPhase.Charging
            ? spec.Ability.RangeAt((FixedPoint)(Time.unscaledTime - ChargeStart)) : spec.CastRange;
        internal bool Selecting => Phase is BattleAbilityInputPhase.SelectingTarget or BattleAbilityInputPhase.SelectingPoint;
        internal bool Aiming => Phase is BattleAbilityInputPhase.Aiming or BattleAbilityInputPhase.Charging;
    }

    /// <summary>只用于本机操作。非法请求也保留原始位置或单位，用于显示错误。</summary>
    internal readonly struct BattleAbilityPreview
    {
        internal readonly BattleAbilityInputState State;
        internal readonly AbilitySpec Spec;
        internal readonly BattleTargetResult Result;
        internal BattleTarget Requested => State.PreviewTarget;
        internal BattleTarget Effective => Result.Target;
        internal bool Invalid => Requested.Kind != BattleTargetKind.None && Result.Status == BattleTargetStatus.Invalid;

        internal BattleAbilityPreview(in BattleAbilityInputState state, AbilitySpec spec, BattleTargetResult result)
        {
            State = state;
            Spec = spec;
            Result = result;
        }
    }

    /// <summary>一局只允许一项待确认的技能操作，摇杆触点单独持有。</summary>
    internal sealed class BattleAbilityInputController
    {
        internal const float Radius = 88;
        private readonly ClientBattle _battle;
        private readonly BattleHero _hero;
        private readonly BattleAbilityTargetPicker _picker;
        private readonly Dictionary<int, (AbilityInputMode Mode, AbilityIndicatorType Indicator)> _bindings = new();
        private BattleAbilityInputState _state;
        private string _notice;
        private float _noticeUntil;
        private BattleTarget _submittedTarget;
        private uint _submittedSeq;
        private Vector2 _pickScreen;
        private bool _pickSelf;

        internal BattleAbilityInputState State => _state;
        internal BattleHero Hero => _hero;
        private bool AwaitingTarget => _submittedSeq > _battle.FrameStateSync.LastProcessedCommandSeq;
        internal BattleTarget Pending => AwaitingTarget ? _submittedTarget : default;
        internal BattleAbilityPreview Preview => _state.Phase == BattleAbilityInputPhase.Idle ? default
            : new(_state, Spec, _state.PreviewTarget.Kind == BattleTargetKind.None ? default : Evaluate(_state.PreviewTarget));
        private AbilitySpec Spec => _hero.Abilities[_state.Slot];
        internal bool CanInput => !_battle.Input.Dead && _battle.Controls?.CanControl == true && !_battle.FrameStateSync.IsStopped
            && _battle.Players.TryGetLocalEntityId(out var id) && id == _hero.Id && BattleTargetRules.IsAlive(_hero);
        internal bool SelectingAlly => _state.Phase == BattleAbilityInputPhase.SelectingTarget && Spec.Ability.TargetType == AbilityTargetType.Ally;

        internal BattleAbilityInputController(ClientBattle battle, BattleConfig config, RectTransform[] plates)
        {
            _battle = battle;
            var views = battle.Presentation.Entities;
            _hero = (BattleHero)battle.Battle.GetSystem<BattleEntitySystem>().GetEntity(views.LocalHero.EntityId);
            _picker = new BattleAbilityTargetPicker(_hero, views, plates);
            foreach (var ability in config.Abilities.Values)
            {
                _bindings.Add(ability.Id, ability.IsBasicAttack
                    ? (AbilityInputMode.Tap, AbilityIndicatorType.None)
                    : (Enum.Parse<AbilityInputMode>(ability.InputMode), Enum.Parse<AbilityIndicatorType>(ability.IndicatorType)));
            }
        }

        internal string ButtonHint(AbilitySlot slot) => _bindings[_hero.Abilities[slot].AbilityId].Mode switch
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
                if (_state.IsCancelling)
                {
                    return "Release to cancel";
                }
                if (Time.unscaledTime < _noticeUntil)
                {
                    return _notice;
                }
                return _state.Phase switch
                {
                    BattleAbilityInputPhase.Idle when AwaitingTarget && _submittedTarget.Kind == BattleTargetKind.None => "Selecting attack target",
                    BattleAbilityInputPhase.SelectingPoint => "Tap the ground",
                    BattleAbilityInputPhase.SelectingTarget when SelectingAlly => "Select an ally or your portrait",
                    BattleAbilityInputPhase.SelectingTarget when _state.InputMode == AbilityInputMode.SelectPair =>
                        _state.FirstTarget.IsValid ? "Select second enemy   1 / 2" : "Select first enemy   0 / 2",
                    BattleAbilityInputPhase.SelectingTarget => "Select an enemy",
                    BattleAbilityInputPhase.Holding => "Hold to maintain",
                    BattleAbilityInputPhase.Charging => $"Charging {Spec.Ability.ChargeRatio((FixedPoint)(Time.unscaledTime - _state.ChargeStart)).ToFloat():P0}   /   Drag to aim",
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
            if (!CanInput || _state.PointerId.HasValue)
            {
                return;
            }
            if (_state.Selecting && _state.Slot == slot)
            {
                Cancel();
                return;
            }
            _battle.Controls.BeginGesture();
            _noticeUntil = 0;
            var spec = _hero.Abilities[slot];
            var binding = _bindings[spec.AbilityId];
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
                OverrideBuffInstanceId = spec.OverrideBuffInstanceId,
                InputMode = binding.Mode,
                IndicatorType = binding.Indicator,
                PointerId = pointer,
                ChargeStart = Time.unscaledTime,
                PressPosition = position
            };
            if (binding.Mode == AbilityInputMode.MoveTap)
            {
                _state.PreviewTarget = MoveTarget();
            }
            if (binding.Mode is not (AbilityInputMode.Hold or AbilityInputMode.Charge))
            {
                return;
            }
            if (binding.Mode == AbilityInputMode.Hold)
            {
                _state.PreviewTarget = BattleTarget.FromDirection(_hero.Transform.Direction);
            }
            if (!_battle.Input.SendCommand(BattleCommand.BeginAbility(slot, _state.PreviewTarget, _state.OverrideBuffInstanceId), out _state.BeginCommandSeq))
            {
                _state = default;
                Notice("Input unavailable");
            }
        }

        internal void Drag(AbilitySlot slot, int pointer, Vector2 position, bool cancelling, bool release)
        {
            if (_state.Slot != slot || _state.PointerId != pointer || _state.Selecting)
            {
                return;
            }
            if (!CanInput || (release && cancelling))
            {
                Cancel();
                return;
            }
            _state.IsCancelling = cancelling;
            _state.Offset = Vector2.ClampMagnitude(position - _state.PressPosition, Radius);
            if (_state.Aiming)
            {
                _state.PreviewTarget = _picker.Aim(Spec, _state.Offset, Radius, _state.PreviewRange(Spec));
            }
            if (!release)
            {
                return;
            }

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
                    var error = BattleAbilityTargetPicker.Error(Evaluate(_state.PreviewTarget));
                    if (error != null)
                    {
                        Cancel();
                        Notice(error);
                        return;
                    }
                    if (_state.InputMode == AbilityInputMode.Charge)
                    {
                        Finish(_state.PreviewTarget);
                    }
                    else
                    {
                        Cast(_state.PreviewTarget);
                    }
                    return;
                case AbilityInputMode.Hold:
                    Finish(default);
                    return;
                case AbilityInputMode.MoveTap:
                    Cast(MoveTarget());
                    return;
                case AbilityInputMode.Tap:
                case AbilityInputMode.Toggle:
                    // 普攻交给服务器选敌。自身开关也只提交一次，不在本地翻转状态。
                    Cast(default);
                    return;
            }
        }

        private BattleTarget MoveTarget()
        {
            var stick = _battle.Input.StickDirection;
            return stick == Vector2.zero ? BattleTarget.FromDirection(_hero.Transform.Direction) : BattleAbilityTargetPicker.Direction(stick);
        }

        internal bool BeginPick(int pointer, Vector2 screen, bool self = false)
        {
            if (!_state.Selecting || _state.PointerId.HasValue || !CanInput)
            {
                return false;
            }
            _state.PointerId = pointer;
            _pickSelf = self;
            _battle.Controls.BeginGesture();
            DragPick(screen, false);
            return true;
        }

        internal void DragPick(Vector2 screen, bool cancelling)
        {
            _pickScreen = screen;
            _state.IsCancelling = cancelling;
            var target = _state.Phase == BattleAbilityInputPhase.SelectingPoint ? BattleAbilityTargetPicker.Ground(screen)
                : _pickSelf ? BattleTarget.FromEntity(_hero.Id) : _picker.PickUnit(screen, Spec.Ability.TargetType);
            _state.PreviewTarget = _state.FirstTarget.IsValid && target.Kind == BattleTargetKind.Entity
                ? BattleTarget.FromEntityPair(_state.FirstTarget, target.EntityId) : target;
        }

        private BattleTargetResult Evaluate(in BattleTarget target)
        {
            if (_state.InputMode == AbilityInputMode.SelectPair && target.Kind == BattleTargetKind.Entity)
            {
                return _picker.FirstEnemy(Spec, target.EntityId);
            }
            return _picker.Evaluate(Spec, target);
        }

        internal void EndPick(int pointer, Vector2 screen, bool cancel)
        {
            if (!_state.Selecting || _state.PointerId != pointer)
            {
                return;
            }
            _state.PointerId = null;
            _state.IsCancelling = false;
            _state.PreviewTarget = default;
            if (cancel || !CanInput || !CheckFirst())
            {
                return;
            }
            DragPick(screen, false);
            var target = _state.PreviewTarget;
            _state.PreviewTarget = default;
            var error = BattleAbilityTargetPicker.Error(Evaluate(target));
            if (error != null)
            {
                Notice(error);
            }
            else if (_state.InputMode == AbilityInputMode.SelectPair && !_state.FirstTarget.IsValid)
            {
                _state.FirstTarget = target.EntityId;
                _noticeUntil = 0;
            }
            else
            {
                Cast(target);
            }
        }

        private bool CheckFirst()
        {
            if (!_state.FirstTarget.IsValid || _picker.FirstEnemy(Spec, _state.FirstTarget).Status == BattleTargetStatus.Ready)
            {
                return true;
            }
            _state.FirstTarget = default;
            _state.PointerId = null;
            _state.IsCancelling = false;
            _state.PreviewTarget = default;
            Notice("First target lost");
            return false;
        }

        internal void Update()
        {
            if (_state.Phase == BattleAbilityInputPhase.Idle)
            {
                return;
            }
            if (!CanInput || _state.OverrideBuffInstanceId != Spec.OverrideBuffInstanceId)
            {
                Cancel();
            }
            else if (_state.BeginCommandSeq != 0 && _state.BeginCommandSeq <= _battle.FrameStateSync.LastProcessedCommandSeq
                && _hero.Intent.HeldCommandSeq != _state.BeginCommandSeq)
            {
                // 权威端已拒绝或打断按住操作，不再发送过期的 Release 或 Cancel。
                _battle.Input.ForgetHeldAbility(_state.BeginCommandSeq);
                _state = default;
                Notice("Ability interrupted");
            }
            else if (_state.Aiming)
            {
                _state.PreviewTarget = _picker.Aim(Spec, _state.Offset, Radius, _state.PreviewRange(Spec));
                if (_state.Phase == BattleAbilityInputPhase.Charging && Spec.Ability.AutoRelease &&
                    Time.unscaledTime - _state.ChargeStart >= Spec.Ability.MaxChargeDuration.ToFloat())
                {
                    if (_state.IsCancelling || BattleAbilityTargetPicker.Error(Evaluate(_state.PreviewTarget)) != null)
                        Cancel();
                    else
                        Finish(_state.PreviewTarget);
                }
            }
            else if (_state.InputMode == AbilityInputMode.MoveTap)
            {
                _state.PreviewTarget = MoveTarget();
            }
            else if (_state.Selecting && CheckFirst() && _state.PointerId.HasValue)
            {
                DragPick(_pickScreen, _state.IsCancelling);
            }
        }

        private void Cast(BattleTarget target)
        {
            _noticeUntil = 0;
            var command = BattleCommand.CastAbility(_state.Slot, target, _state.OverrideBuffInstanceId);
            if (!_battle.Input.SendCommand(command, out uint sequence))
            {
                Notice("Input unavailable");
            }
            else if (_state.Slot == AbilitySlot.BasicAttack || target.Kind is BattleTargetKind.Entity or BattleTargetKind.EntityPair)
            {
                _submittedTarget = target;
                _submittedSeq = sequence;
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
            {
                _battle.Input.FinishHeldAbility(BattleCommand.CancelAbility(_state.Slot, _state.BeginCommandSeq));
            }
            _state = default;
            _noticeUntil = 0;
            _submittedSeq = 0;
        }
    }
}
