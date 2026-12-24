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
    public sealed partial class AbilityEditorWindow : EditorWindow
    {
        internal static event Action Saved;
        private static string DataRoot => HeroEditorWindow.DataRoot;
        private static readonly string[] Tabs = { "基础配置", "操作方式", "冲突规则", "技能行为" };

        [SerializeField] private AbilityConfig _ability;
        [SerializeField] private long _writeTime;
        [SerializeField] private bool _dirty;
        private Vector2 _scroll;
        private int _tab;
        private string _readError;

        private string FilePath => AbilityConfigLoader.GetFilePath(_ability.Id, DataRoot);

        [MenuItem("MOBA/技能编辑器")]
        private static void OpenWindow() => GetWindow<AbilityEditorWindow>("技能编辑器");

        internal static void Open(int abilityId)
        {
            var window = GetWindow<AbilityEditorWindow>("技能编辑器");
            window.SelectAbility(abilityId);
            window.Focus();
        }

        private void OnEnable()
        {
            minSize = new Vector2(490, 460);
            wantsMouseMove = true;
            BattleRulesEditorWindow.Saved += LoadGlobal;
            LoadGlobal();
            if (_dirty)
                SetDirty(true);
            else
                Load(_ability?.Id);
        }

        private void SetDirty(bool dirty)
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
                    throw new InvalidDataException("技能目录中没有 JSON 文件。");
                long writeTime = File.GetLastWriteTimeUtc(path).Ticks;
                _ability = AbilityConfigLoader.Read(path);
                _writeTime = writeTime;
                _readError = null;
                _scroll = default;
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
                return;
            if (_dirty)
            {
                int choice = EditorUtility.DisplayDialogComplex("技能配置尚未保存", saveChangesMessage, "保存", "取消", "放弃修改");
                if (choice == 1) return;
                if (choice == 0)
                {
                    SaveChanges();
                    if (_dirty) return;
                }
            }
            Load(id);
        }

        public override void SaveChanges()
        {
            try
            {
                string error = AbilityConfigLoader.Validate(_ability);
                if (error != null) throw new InvalidDataException(error);
                if (File.GetLastWriteTimeUtc(FilePath).Ticks != _writeTime)
                    throw new IOException("技能配置已在外部修改，请重新加载，避免覆盖外部改动。");

                // 技能可能被多个英雄共用。写入前对磁盘上的英雄检查修改后的消耗。
                var abilities = AbilityConfigLoader.LoadAll(DataRoot);
                abilities[_ability.Id] = _ability;
                foreach (var hero in HeroConfigLoader.LoadAll(DataRoot).Values)
                {
                    error = hero.ValidateAbilityReferences(abilities);
                    if (error != null) throw new InvalidDataException(error);
                }

                BattleRulesConfigLoader.Load(DataRoot).CompileSkill(_ability);
                AbilityConfigLoader.Save(_ability, DataRoot);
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
            if (_tab == 2 && Event.current.type == EventType.MouseMove) Repaint();
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                var anchor = GUILayoutUtility.GetRect(new GUIContent("选择技能"), EditorStyles.toolbarButton);
                if (GUI.Button(anchor, "选择技能", EditorStyles.toolbarButton))
                {
                    try
                    {
                        var abilities = AbilityConfigLoader.LoadAll(DataRoot);
                        AbilityPicker.Show(anchor, abilities.Values, _ability?.Id ?? 0, SelectAbility);
                    }
                    catch (Exception ex) when (ex is not ExitGUIException)
                    {
                        _readError = ex.Message;
                    }
                }
                if (GUILayout.Button("定位 JSON", EditorStyles.toolbarButton))
                    EditorUtility.RevealInFinder(_ability == null ? AbilityConfigLoader.GetDirectory(DataRoot) : FilePath);
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("重新加载", EditorStyles.toolbarButton)
                    && (!_dirty || EditorUtility.DisplayDialog("重新加载", "放弃当前技能的修改并从磁盘读取？", "重新加载", "取消")))
                {
                    Load(_ability?.Id);
                    LoadGlobal();
                    GUIUtility.ExitGUI();
                }
                using (new EditorGUI.DisabledScope(!_dirty || AbilityConfigLoader.Validate(_ability) != null))
                {
                    if (GUILayout.Button("保存 JSON", EditorStyles.toolbarButton)) SaveChanges();
                }
            }
            if (_readError != null) EditorGUILayout.HelpBox(_readError, MessageType.Error);
            if (_ability == null) return;

            EditorGUILayout.Space();
            EditorGUILayout.LabelField($"{_ability.Id}   {_ability.Name}", EditorStyles.boldLabel);
            int tab = GUILayout.Toolbar(_tab, Tabs);
            if (tab != _tab) _scroll = default;
            if (tab == 2 && _tab != 2) LoadGlobal();
            _tab = tab;
            if (tab == 2 && GUILayout.Button("打开全局战斗规则编辑器")) BattleRulesEditorWindow.Open();
            using var view = new EditorGUILayout.ScrollViewScope(_scroll);
            _scroll = view.scrollPosition;
            EditorGUI.BeginChangeCheck();
            switch (_tab)
            {
                case 0: DrawConfig(); break;
                case 1: DrawOperation(); break;
                case 2: DrawConflict(); break;
                case 3: EditorGUILayout.HelpBox("技能行为的编辑方式待定。", MessageType.Info); break;
            }
            if (EditorGUI.EndChangeCheck()) SetDirty(true);
            string error = AbilityConfigLoader.Validate(_ability);
            if (error != null) EditorGUILayout.HelpBox(error, MessageType.Error);
        }

        private void DrawConfig()
        {
            EditorGUILayout.Space();
            using (new EditorGUI.DisabledScope(true)) EditorGUILayout.IntField("技能 ID", _ability.Id);
            _ability.Name = EditorGUILayout.TextField("名称", _ability.Name);
            BattleRuleFields.SkillTags("技能标签", ref _ability.Tags);
            EditorGUILayout.LabelField("描述");
            _ability.Description = EditorGUILayout.TextArea(_ability.Description, EditorStyles.textArea, GUILayout.MinHeight(58));
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("施法", EditorStyles.boldLabel);
            _ability.ManaCost = EditorGUILayout.IntField("法力消耗", _ability.ManaCost);
            _ability.CastPointSeconds = EditorGUILayout.DoubleField("前摇（秒）", _ability.CastPointSeconds);
            _ability.RecoverySeconds = EditorGUILayout.DoubleField("后摇（秒）", _ability.RecoverySeconds);
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("冷却与充能", EditorStyles.boldLabel);
            _ability.CooldownSeconds = EditorGUILayout.DoubleField("冷却（秒）", _ability.CooldownSeconds);
            _ability.MaxCharges = EditorGUILayout.IntField("充能上限", _ability.MaxCharges);
            _ability.RechargeSeconds = EditorGUILayout.DoubleField("每层恢复时间（秒）", _ability.RechargeSeconds);
        }

        private void DrawOperation()
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("目标与距离", EditorStyles.boldLabel);
            _ability.TargetType = DrawOption("目标类型", _ability.TargetType, AbilityOperationOptions.Targets);
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("操作与预览", EditorStyles.boldLabel);
            var target = Enum.Parse<AbilityTargetType>(_ability.TargetType);
            _ability.InputMode = DrawOption("输入方式", _ability.InputMode, AbilityOperationOptions.InputModes, target);
            _ability.OutOfRangePolicy = DrawOption("超距策略", _ability.OutOfRangePolicy, AbilityOperationOptions.OutOfRangePolicies, target);
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("范围与指示器", EditorStyles.boldLabel);
            _ability.CastRange = EditorGUILayout.DoubleField("施法距离（米）", _ability.CastRange);
            _ability.IndicatorType = DrawOption("指示器", _ability.IndicatorType, AbilityOperationOptions.IndicatorTypes, target);
            var type = Enum.Parse<AbilityIndicatorType>(_ability.IndicatorType);
            ref var shape = ref _ability.Shape;
            // 切换类型后保留旧值供编辑者手动清除，直到校验通过。
            bool circle = type is AbilityIndicatorType.SelfCircle or AbilityIndicatorType.GroundCircle or AbilityIndicatorType.PlacementCircle;
            if (circle || shape.Radius != 0)
                shape.Radius = EditorGUILayout.DoubleField("作用半径（米）", shape.Radius);
            if (circle || type == AbilityIndicatorType.Sector || shape.InnerRadius != 0)
                shape.InnerRadius = EditorGUILayout.DoubleField("内圈半径（米，0 关闭）", shape.InnerRadius);
            if (type is AbilityIndicatorType.DirectionArrow or AbilityIndicatorType.ReturnArrow or AbilityIndicatorType.Rectangle
                or AbilityIndicatorType.Knockback || shape.Width != 0)
                shape.Width = EditorGUILayout.DoubleField("完整宽度（米）", shape.Width);
            if (type == AbilityIndicatorType.Sector || shape.AngleDegrees != 0)
                shape.AngleDegrees = EditorGUILayout.DoubleField("扇形夹角（度）", shape.AngleDegrees);
            if (type == AbilityIndicatorType.Knockback || shape.Distance != 0)
                shape.Distance = EditorGUILayout.DoubleField("击退距离（米）", shape.Distance);
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("技能描述", EditorStyles.boldLabel);
            EditorGUILayout.LabelField(_ability.Description, EditorStyles.wordWrappedLabel);
        }

        private static string DrawOption(string label, string current, IReadOnlyList<AbilityOperationOption> options,
            AbilityTargetType? target = null)
        {
            var choices = new List<AbilityOperationOption>();
            var titles = new List<string>();
            foreach (var option in options)
            {
                if (target.HasValue && !option.Supports(target.Value)) continue;
                choices.Add(option);
                titles.Add($"{option.Title}  ({option.Name})");
            }
            // 切换目标后保留冲突的原值，由编辑者明确选择替代项。
            int index = choices.FindIndex(option => option.Name == current);
            if (index < 0)
            {
                index = choices.Count;
                titles.Add($"不兼容  ({current})");
            }
            int selected = EditorGUILayout.Popup(label, index, titles.ToArray());
            if (selected == choices.Count) return current;
            var choice = choices[selected];
            if (choice.Hint != null)
                EditorGUILayout.HelpBox(choice.Hint, MessageType.Info);
            return choice.Name;
        }
    }
}
