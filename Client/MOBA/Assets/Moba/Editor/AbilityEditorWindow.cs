using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Moba.Battle;
using Moba.Share.Data;
using UnityEditor;
using UnityEngine;

namespace Moba.Editor
{
    /// <summary>编辑单个技能的共享 JSON。切换技能和关闭窗口前保留保存或放弃的选择。</summary>
    public sealed partial class AbilityEditorWindow : GraphEditorWindow
    {
        internal static event Action Saved;
        protected override AbilityConfig Skill => _ability;
        private static readonly string[] Tabs = { "基础配置", "操作方式", "冲突规则", "技能行为", "技能表现" };

        [SerializeField] private AbilityConfig _ability;
        [SerializeField] private long _writeTime;
        [SerializeField] private bool _dirty;
        private AbilityConfig[] _items = Array.Empty<AbilityConfig>();
        private string _listError;
        private int _tab;
        private string _readError;

        private string FilePath => AbilityConfigLoader.GetFilePath(_ability.Id, DataRoot);

        [MenuItem("MOBA/技能编辑器")]
        private static void OpenWindow() => GetWindow<AbilityEditorWindow>("技能编辑器");

        internal static void Open(int abilityId)
        {
            var window = GetWindow<AbilityEditorWindow>("技能编辑器");
            window.SelectAbility(abilityId);
            window.Columns.Reveal();
            window.Focus();
        }

        private void OnEnable()
        {
            minSize = new Vector2(960, 460);
            wantsMouseMove = true;
            BattleRulesEditorWindow.Saved += LoadGlobal;
            LoadGlobal();
            ReadList();
            ReadGraphReferences();
            if (_dirty)
            {
                SetDirty(true);
            }
            else
            {
                Load(_ability?.Id);
            }
        }

        protected override void SetDirty(bool dirty)
        {
            _dirty = hasUnsavedChanges = dirty;
            saveChangesMessage = $"保存对技能 {_ability.Id} 的修改？";
        }

        private void Load(int? id)
        {
            try
            {
                string path = id.HasValue ? AbilityConfigLoader.GetFilePath(id.Value, DataRoot)
                    : AbilityConfigLoader.EnumerateFiles(DataRoot).FirstOrDefault();
                if (path == null)
                {
                    throw new InvalidDataException("技能目录中没有 JSON 文件。");
                }
                long writeTime = File.GetLastWriteTimeUtc(path).Ticks;
                _ability = AbilityConfigLoader.Read(path);
                ResetGraphView();
                _writeTime = writeTime;
                _readError = null;
                Columns.ResetInspector();
                SetDirty(false);
            }
            catch (Exception ex)
            {
                _readError = ex.Message;
            }
            Repaint();
        }

        private void SelectAbility(int id)
        {
            if (_ability?.Id == id)
            {
                return;
            }
            if (_dirty)
            {
                int choice = EditorUtility.DisplayDialogComplex("技能配置尚未保存", saveChangesMessage, "保存", "取消", "放弃修改");
                if (choice == 1)
                {
                    return;
                }
                if (choice == 0)
                {
                    SaveChanges();
                    if (_dirty)
                    {
                        return;
                    }
                }
            }
            Load(id);
        }

        public override void SaveChanges()
        {
            try
            {
                ReadGraphReferences();
                string error = ValidateDraft();
                if (error != null)
                {
                    throw new InvalidDataException(error);
                }
                if (File.GetLastWriteTimeUtc(FilePath).Ticks != _writeTime)
                {
                    throw new IOException("技能配置已在外部修改，请重新加载，避免覆盖外部改动。");
                }

                // 校验所有使用这项技能的英雄、召唤物及节点引用。
                _ = new BattleConfig(DataRoot, abilityDraft: _ability);
                PresentationCueEditorWindow.ValidateBindings(_ability, PresentationCueEditorWindow.Catalog);
                AbilityConfigLoader.Save(_ability, DataRoot);
                ReadList();
                _writeTime = File.GetLastWriteTimeUtc(FilePath).Ticks;
                SetDirty(false);
                base.SaveChanges();
                Saved?.Invoke();
                ShowNotification(new GUIContent($"已保存 {_ability.Id}.json"));
            }
            catch (Exception ex)
            {
                EditorUtility.DisplayDialog("无法保存技能", ex.Message, "确定");
            }
        }

        private void OnGUI()
        {
            if (_tab == 2 && Event.current.type == EventType.MouseMove)
            {
                Repaint();
            }
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                var picker = GUILayoutUtility.GetRect(new GUIContent("选择技能"), EditorStyles.toolbarButton);
                if (GUI.Button(picker, "选择技能", EditorStyles.toolbarButton))
                    AbilityPicker.Show(picker, _items, _ability?.Id ?? 0, id => { SelectAbility(id); Columns.Reveal(); });
                if (_ability != null) GUILayout.Label($"{_ability.Id}   {_ability.Name}", EditorStyles.boldLabel);
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("定位 JSON", EditorStyles.toolbarButton))
                {
                    EditorUtility.RevealInFinder(_ability == null ? AbilityConfigLoader.GetDirectory(DataRoot) : FilePath);
                }
                if (GUILayout.Button("重新加载", EditorStyles.toolbarButton)
                    && (!_dirty || EditorUtility.DisplayDialog("重新加载", "放弃当前技能的修改并从磁盘读取？", "重新加载", "取消")))
                {
                    ReadGraphReferences();
                    ReadList();
                    Load(_ability?.Id);
                    LoadGlobal();
                    GUIUtility.ExitGUI();
                }
                using (new EditorGUI.DisabledScope(!_dirty || ValidateDraft() != null))
                {
                    if (GUILayout.Button("保存 JSON", EditorStyles.toolbarButton))
                    {
                        SaveChanges();
                    }
                }
            }
            if (_readError != null)
            {
                EditorGUILayout.HelpBox(_readError, MessageType.Error);
            }
            if (_listError != null) EditorGUILayout.HelpBox(_listError, MessageType.Error);
            using var body = new EditorGUILayout.HorizontalScope();
            Columns.List(position.width, "技能 ID", DrawList);
            if (_ability == null) return;
            DrawPages(ref _tab, Tabs, 3, DrawMain, DrawInspector, tab => { if (tab == 2) LoadGlobal(); });
        }

        private void ReadList()
        {
            try
            {
                _items = AbilityConfigLoader.LoadAll(DataRoot).Values.ToArray();
                _listError = null;
            }
            catch (Exception ex) { _listError = ex.Message; }
        }

        private void DrawList()
        {
            foreach (var item in _items)
            {
                bool selected = item.Id == _ability?.Id;
                var skill = selected ? _ability : item;
                if (!Columns.Item($"{skill.Id}   {skill.Name}" + (selected && _dirty ? " *" : ""), selected, skill.Description)) continue;
                SelectAbility(item.Id);
                Columns.ResetContent();
                GUIUtility.ExitGUI();
            }
        }

        private void DrawMain()
        {
            if (_tab == 2 && GUILayout.Button("打开全局战斗规则编辑器")) BattleRulesEditorWindow.Open();
            EditorGUI.BeginChangeCheck();
            switch (_tab)
            {
                case 0: DrawConfig(); break;
                case 1: DrawOperation(); break;
                case 2: DrawConflict(); break;
                case 4:
                    if (GUILayout.Button("打开表现 Cue 编辑器"))
                    {
                        PresentationCueEditorWindow.Open(null);
                    }
                    EditorGUILayout.LabelField("Ability", EditorStyles.boldLabel);
                    PresentationCueEditorWindow.DrawBindings(_ability.Presentation, binding =>
                    {
                        _ability.Presentation = binding;
                        SetDirty(true);
                        Repaint();
                    });
                    if (_ability.Graph != null)
                    {
                        foreach (var node in _ability.Graph.Nodes)
                        {
                            if (Kind(node) is not (AbilityNodeKind.CreateProjectile or AbilityNodeKind.Dash or AbilityNodeKind.Channel))
                            {
                                continue;
                            }
                            EditorGUILayout.Space();
                            EditorGUILayout.LabelField(NodeTitle(node), EditorStyles.boldLabel);
                            DrawNodeBindings(node);
                        }
                    }
                    break;
            }
            if (EditorGUI.EndChangeCheck())
            {
                SetDirty(true);
            }
            string error = ValidateDraft();
            if (error != null)
            {
                EditorGUILayout.HelpBox(error, MessageType.Error);
            }
        }

        private void OnFocus()
        {
            ReadList();
            ReadGraphReferences();
        }

        protected override string ValidateDraft()
        {
            string error = AbilityConfigLoader.Validate(_ability);
            if (error != null || ReferenceError != null)
            {
                return error ?? ReferenceError;
            }
            try
            {
                _ability.CreateAbility(BuffDefinitions, Objects);
                return null;
            }
            catch (Exception ex)
            {
                return ex.Message;
            }
        }

        private void DrawInspector()
        {
            EditorGUI.BeginChangeCheck();
            EditorGUILayout.LabelField(nameof(AbilityConfig), EditorStyles.boldLabel);
            using (new EditorGUI.DisabledScope(true)) EditorGUILayout.IntField("id", _ability.Id);
            _ability.Name = EditorGUILayout.TextField("name", _ability.Name);
            BattleRuleFields.SkillTags("tags", ref _ability.Tags, useNames: true);
            using (new EditorGUILayout.HorizontalScope())
            {
                var rect = EditorGUI.PrefixLabel(EditorGUILayout.GetControlRect(), new GUIContent("技能被动"));
                int current = _ability.PassiveBuffId;
                bool known = Buffs.TryGetValue(current, out var buff);
                if (GUI.Button(rect, known ? $"{current} · {buff.Name}" : current == 0 ? "选择被动 Buff" : $"缺失 {current}"))
                {
                    AbilityPicker.Show(rect, Buffs.Values.Where(b => b.Passive), current, id =>
                    {
                        _ability.PassiveBuffId = id;
                        SetDirty(true);
                        Repaint();
                    });
                }
                if (known && GUILayout.Button("编辑", GUILayout.Width(44))) BuffEditorWindow.Open(current);
                if (current != 0 && GUILayout.Button("清除", GUILayout.Width(44))) _ability.PassiveBuffId = 0;
            }
            EditorGUILayout.LabelField("description");
            _ability.Description = EditorGUILayout.TextArea(_ability.Description, EditorStyles.textArea, GUILayout.MinHeight(58));
            if (EditorGUI.EndChangeCheck()) SetDirty(true);
        }

        private void DrawConfig()
        {
            if (_ability.IsBasicAttack)
            {
                EditorGUILayout.LabelField(nameof(AbilityType), nameof(AbilityType.BasicAttack));
                _ability.AttackType = EnumName(new GUIContent("attackType"), typeof(BasicAttackType), _ability.AttackType);
                _ability.RecoverySeconds = EditorGUILayout.DoubleField("recoverySeconds", _ability.RecoverySeconds);
                EditorGUILayout.HelpBox("射程、攻击间隔和前摇读取英雄属性。确认出手时采样 AttackDamage。Buff 可以通过 AddAbilityOverride 覆盖普攻技能。", MessageType.Info);
                return;
            }
            EditorGUILayout.LabelField("施法", EditorStyles.boldLabel);
            _ability.ManaCost = EditorGUILayout.IntField("manaCost", _ability.ManaCost);
            bool toggle = _ability.InputMode == nameof(AbilityInputMode.Toggle);
            if (toggle)
            {
                EditorGUILayout.HelpBox("开关开启及每次续费消耗 manaCost，绑定 Buff 的持续时间为续费间隔，关闭时开始冷却。", MessageType.Info);
            }
            else
            {
                _ability.ManaCostTiming = EnumField("manaCostTiming", _ability.ManaCostTiming);
            }
            _ability.CastPointSeconds = EditorGUILayout.DoubleField("castPointSeconds", _ability.CastPointSeconds);
            _ability.RecoverySeconds = EditorGUILayout.DoubleField("recoverySeconds", _ability.RecoverySeconds);
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("冷却与充能", EditorStyles.boldLabel);
            _ability.CooldownSeconds = EditorGUILayout.DoubleField("cooldownSeconds", _ability.CooldownSeconds);
            if (!toggle)
            {
                _ability.CooldownStartTiming = EnumField("cooldownStartTiming", _ability.CooldownStartTiming);
            }
            if (_ability.ManaCostTiming == AbilityCastTiming.WindupStart || _ability.CooldownStartTiming == AbilityCastTiming.WindupStart)
            {
                EditorGUILayout.HelpBox("WindupStart 时已扣除的法力或已登记的冷却，在施法被打断时保留。", MessageType.Info);
            }
            _ability.MaxCharges = EditorGUILayout.IntField("maxCharges", _ability.MaxCharges);
            _ability.RechargeSeconds = EditorGUILayout.DoubleField("rechargeSeconds", _ability.RechargeSeconds);
        }

        private void DrawOperation()
        {
            EditorGUILayout.Space();
            if (_ability.IsBasicAttack)
            {
                EditorGUILayout.LabelField("activationPolicy", nameof(AbilityActivationPolicy.Repeat));
                EditorGUILayout.LabelField("targetType", _ability.TargetType);
                EditorGUILayout.LabelField("inputMode", _ability.InputMode);
                EditorGUILayout.LabelField("outOfRangePolicy", _ability.OutOfRangePolicy);
                EditorGUILayout.HelpBox("普攻由攻击指令和自动选敌触发。出手前持续确认目标，超距时交给追击。", MessageType.Info);
                return;
            }
            EditorGUILayout.LabelField(nameof(AbilityOperationOptions), EditorStyles.boldLabel);
            _ability.TargetType = DrawOption<AbilityTargetType>("targetType", _ability.TargetType, AbilityOperationOptions.Targets);
            EditorGUILayout.Space();
            var target = Enum.Parse<AbilityTargetType>(_ability.TargetType);
            _ability.InputMode = DrawOption<AbilityInputMode>("inputMode", _ability.InputMode, AbilityOperationOptions.InputModes, target);
            _ability.OutOfRangePolicy = DrawOption<AbilityOutOfRangePolicy>("outOfRangePolicy", _ability.OutOfRangePolicy,
                AbilityOperationOptions.OutOfRangePolicies, target);
            EditorGUILayout.Space();
            _ability.CastRange = EditorGUILayout.DoubleField(new GUIContent("castRange", "施法距离（米）"), _ability.CastRange);
            if (_ability.InputMode == nameof(AbilityInputMode.Charge))
            {
                var charge = _ability.Charge ??= new ChargeConfig { MaxDuration = 1.5, AutoRelease = true };
                charge.MaxDuration = EditorGUILayout.DoubleField("最大蓄力时间（秒）", charge.MaxDuration);
                charge.MinCastRange = EditorGUILayout.DoubleField("初始射程（米）", charge.MinCastRange);
                charge.AutoRelease = EditorGUILayout.Toggle("满蓄自动释放", charge.AutoRelease);
            }
            else _ability.Charge = null;
            _ability.IndicatorType = DrawOption<AbilityIndicatorType>("indicatorType", _ability.IndicatorType, AbilityOperationOptions.IndicatorTypes, target);
            var type = Enum.Parse<AbilityIndicatorType>(_ability.IndicatorType);
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("shape · " + nameof(AbilityShapeConfig), EditorStyles.boldLabel);
            ref var shape = ref _ability.Shape;
            // 切换类型后保留旧值供编辑者手动清除，直到校验通过。
            bool circle = type is AbilityIndicatorType.SelfCircle or AbilityIndicatorType.GroundCircle or AbilityIndicatorType.PlacementCircle;
            if (circle || shape.Radius != 0)
            {
                shape.Radius = EditorGUILayout.DoubleField(new GUIContent("radius", "作用半径（米）"), shape.Radius);
            }
            if (circle || type == AbilityIndicatorType.Sector || shape.InnerRadius != 0)
            {
                shape.InnerRadius = EditorGUILayout.DoubleField(new GUIContent("innerRadius", "内圈半径（米，0 关闭）"), shape.InnerRadius);
            }
            if (type is AbilityIndicatorType.DirectionArrow or AbilityIndicatorType.ReturnArrow or AbilityIndicatorType.Rectangle
                or AbilityIndicatorType.Knockback || shape.Width != 0)
            {
                shape.Width = EditorGUILayout.DoubleField(new GUIContent("width", "完整宽度（米）"), shape.Width);
            }
            if (type == AbilityIndicatorType.Sector || shape.AngleDegrees != 0)
            {
                shape.AngleDegrees = EditorGUILayout.DoubleField(new GUIContent("angleDegrees", "扇形夹角（度）"), shape.AngleDegrees);
            }
            if (type == AbilityIndicatorType.Knockback || shape.Distance != 0)
            {
                shape.Distance = EditorGUILayout.DoubleField(new GUIContent("distance", "击退距离（米）"), shape.Distance);
            }
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("description", EditorStyles.boldLabel);
            EditorGUILayout.LabelField(_ability.Description, EditorStyles.wordWrappedLabel);
        }

        private static string DrawOption<T>(string label, string current, IReadOnlyList<AbilityOperationOption> options,
            AbilityTargetType? target = null) where T : struct, Enum
        {
            var choices = new List<AbilityOperationOption>();
            var titles = new List<GUIContent>();
            foreach (var option in options)
            {
                if (target.HasValue && !option.Supports(target.Value))
                {
                    continue;
                }
                choices.Add(option);
                titles.Add(new GUIContent(option.Name, option.Title));
            }
            // 切换目标后保留冲突的原值，由编辑者明确选择替代项。
            int index = choices.FindIndex(option => option.Name == current);
            if (index < 0)
            {
                index = choices.Count;
                titles.Add(new GUIContent(current, "当前 targetType 不支持此选项"));
            }
            int selected = EditorGUILayout.Popup(new GUIContent(label, typeof(T).Name), index, titles.ToArray());
            if (selected == choices.Count)
            {
                EditorGUILayout.HelpBox($"{label} = {current} 与 targetType = {target} 不兼容。", MessageType.Warning);
                return current;
            }
            var choice = choices[selected];
            if (choice.Hint != null)
            {
                EditorGUILayout.HelpBox(choice.Hint, MessageType.Info);
            }
            return choice.Name;
        }
    }
}
