using System;
using System.IO;
using System.Linq;
using Moba.Battle;
using Moba.Share.Data;
using UnityEditor;
using UnityEngine;
using static Moba.Editor.BattleRuleFields;

namespace Moba.Editor
{
    public sealed class BattleRulesEditorWindow : EditorWindow
    {
        internal static event System.Action Saved;
        private static readonly string[] Tabs = { "意图冲突", "动作冲突", "状态限制", "规则预览" };
        private static string Root => HeroEditorWindow.DataRoot;
        private static string FilePath => BattleRulesConfigLoader.GetFilePath(Root);

        [SerializeField] private BattleRulesConfig _rules;
        [SerializeField] private long _writeTime;
        [SerializeField] private bool _dirty;
        private Vector2 _scroll;
        private int _tab, _status;
        private string _error, _abilityError;
        private AbilityConfig[] _skills;
        private readonly BattleRulePreview _preview = new();

        [MenuItem("MOBA/战斗规则编辑器")]
        internal static void Open() => GetWindow<BattleRulesEditorWindow>("战斗规则编辑器");

        private void OnEnable()
        {
            minSize = new Vector2(570, 480);
            wantsMouseMove = true;
            saveChangesMessage = "是否保存对全局战斗规则的修改？";
            AbilityEditorWindow.Saved += LoadSkills;
            if (_dirty)
            {
                hasUnsavedChanges = true;
                LoadSkills();
            }
            else
            {
                Load();
            }
        }

        private void OnDisable() => AbilityEditorWindow.Saved -= LoadSkills;

        private void LoadSkills()
        {
            try
            {
                _skills = AbilityConfigLoader.LoadAll(Root).Values.ToArray();
                _abilityError = null;
            }
            catch (Exception ex)
            {
                _abilityError = ex.Message;
            }
            Repaint();
        }

        private void Load()
        {
            try
            {
                long timestamp = File.GetLastWriteTimeUtc(FilePath).Ticks;
                _rules = BattleRulesConfigLoader.Load(Root);
                _writeTime = timestamp;
                _dirty = hasUnsavedChanges = false;
                _error = null;
                LoadSkills();
            }
            catch (Exception ex)
            {
                _error = ex.Message;
            }
        }

        public override void SaveChanges()
        {
            try
            {
                string error = BattleRulesConfigLoader.Validate(_rules);
                if (error != null)
                {
                    throw new InvalidDataException(error);
                }
                if (File.GetLastWriteTimeUtc(FilePath).Ticks != _writeTime)
                {
                    throw new IOException("规则在外部已修改，请重新加载后再保存。");
                }
                _rules.Compile(AbilityConfigLoader.LoadAll(Root).Values);
                PresentationCueEditorWindow.ValidateStatusBindings(_rules, PresentationCueEditorWindow.Catalog);
                BattleRulesConfigLoader.Save(_rules, Root);
                _writeTime = File.GetLastWriteTimeUtc(FilePath).Ticks;
                _dirty = hasUnsavedChanges = false;
                base.SaveChanges();
                Saved?.Invoke();
                ShowNotification(new GUIContent("已保存全局战斗规则"));
            }
            catch (Exception ex)
            {
                EditorUtility.DisplayDialog("无法保存规则", ex.Message, "确定");
            }
        }

        private void OnGUI()
        {
            if (Event.current.type == EventType.MouseMove && _tab != 3)
            {
                Repaint();
            }
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                if (GUILayout.Button("定位 JSON", EditorStyles.toolbarButton))
                {
                    EditorUtility.RevealInFinder(FilePath);
                }
                if (GUILayout.Button("重新加载", EditorStyles.toolbarButton)
                    && (!_dirty || EditorUtility.DisplayDialog("重新加载", "放弃当前规则修改？", "重新加载", "取消")))
                {
                    Load();
                    GUIUtility.ExitGUI();
                }
                GUILayout.FlexibleSpace();
                using (new EditorGUI.DisabledScope(!_dirty || BattleRulesConfigLoader.Validate(_rules) != null))
                    if (GUILayout.Button("保存 JSON", EditorStyles.toolbarButton))
                    {
                        SaveChanges();
                    }
            }
            if (_error != null)
            {
                EditorGUILayout.HelpBox(_error, MessageType.Error);
            }
            if (_rules == null)
            {
                return;
            }

            int tab = GUILayout.Toolbar(_tab, Tabs);
            if (_tab != tab)
            {
                _scroll = default;
                if (tab == 3)
                {
                    LoadSkills();
                }
                _tab = tab;
            }
            using var view = new EditorGUILayout.ScrollViewScope(_scroll);
            _scroll = view.scrollPosition;
            using var body = new EditorGUILayout.VerticalScope(new GUIStyle { padding = new RectOffset(10, 10, 8, 8) });
            if (_tab != 3)
            {
                EditorGUI.BeginChangeCheck();
                switch (_tab)
                {
                    case 0: DrawIntent(); break;
                    case 1: DrawAction(); break;
                    case 2: DrawStatus(); break;
                }
                if (EditorGUI.EndChangeCheck())
                {
                    _dirty = hasUnsavedChanges = true;
                }
            }
            string error = BattleRulesConfigLoader.Validate(_rules);
            if (error != null)
            {
                EditorGUILayout.HelpBox(error, MessageType.Error);
            }
            else if (_tab == 3)
            {
                if (_abilityError != null)
                {
                    EditorGUILayout.HelpBox(_abilityError, MessageType.Error);
                }
                else
                {
                    _preview.Draw(_rules, _skills);
                }
            }
        }

        private void DrawIntent()
        {
            _rules.BasicAttackAcquireRange = EditorGUILayout.DoubleField("普攻自动选敌半径（米）", _rules.BasicAttackAcquireRange);
            _rules.ChaseRepathInterval = EditorGUILayout.DoubleField("追击重规划间隔（秒）", _rules.ChaseRepathInterval);
            _rules.ChaseRepathDistance = EditorGUILayout.DoubleField("追击重规划位移（米）", _rules.ChaseRepathDistance);
            EditorGUILayout.LabelField("自动选敌至少覆盖普攻射程。持续追击时，目标位移和间隔同时达到阈值才重新规划。", EditorStyles.wordWrappedMiniLabel);
            EditorGUILayout.Space(8);
            var grid = BattleRuleMatrix.Begin("当前意图", _rules.IntentRules.Length, false);
            for (int i = 0; i < _rules.IntentRules.Length; i++)
            {
                var row = _rules.IntentRules[i];
                grid.Label(i, Title(row.Current));
                grid.Intent(i, row);
            }
            EditorGUILayout.Space(8);
            EditorGUILayout.LabelField("点击单元格修改规则。移动仅在摇杆起步时仲裁，转向和回中保留能力意图。", EditorStyles.wordWrappedMiniLabel);
        }

        private void DrawAction()
        {
            var actions = _rules.ActionRules.OrderBy(a => a.AbilityType).ToArray();
            var grid = BattleRuleMatrix.Begin("当前动作", actions.Length);
            for (int i = 0; i < actions.Length; i++)
            {
                var row = actions[i];
                grid.Label(i, Title(row.AbilityType) + " · " + Title(row.Phase));
                grid.Action(i, row);
            }
            EditorGUILayout.Space(8);
            EditorGUILayout.LabelField("点击单元格修改规则。已有移动指进入该阶段前已按住的方向。普攻已按实际阶段仲裁。", EditorStyles.wordWrappedMiniLabel);
        }

        private void DrawStatus()
        {
            int selected = BattleRuleMatrix.Status(_rules, _status);
            if (selected != _status)
            {
                GUI.FocusControl(null);
                _status = selected;
            }
            var row = _rules.StatusRules[_status];
            EditorGUILayout.Space(6);
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField(Title(row.Status), EditorStyles.boldLabel);
                    row.Dispellable = GUILayout.Toggle(row.Dispellable, "可净化", GUILayout.Width(80));
                }
                float width = EditorGUIUtility.labelWidth;
                EditorGUIUtility.labelWidth = 96;
                var icon = string.IsNullOrEmpty(row.IconPath) ? null : AssetDatabase.LoadAssetAtPath<Sprite>("Assets/" + row.IconPath);
                var selectedIcon = (Sprite)EditorGUILayout.ObjectField("血条图标", icon, typeof(Sprite), false);
                if (selectedIcon != icon)
                {
                    var path = AssetDatabase.GetAssetPath(selectedIcon);
                    if (!selectedIcon || path.StartsWith("Assets/", StringComparison.Ordinal))
                    {
                        row.IconPath = selectedIcon ? path.Substring("Assets/".Length) : null;
                    }
                    else
                    {
                        ShowNotification(new GUIContent("请选择 Assets 目录下的图标"));
                    }
                }
                SkillTags("禁止技能标签", ref row.BlockAbilityTags);
                row.BlockedIntent = Choice<BlockedIntentPolicy>("受限意图", row.BlockedIntent);
                using (new EditorGUILayout.HorizontalScope())
                {
                    row.Behavior = Choice<ForcedBehavior>("强制行为", row.Behavior);
                    EditorGUIUtility.labelWidth = 54;
                    row.Priority = EditorGUILayout.IntField("优先级", row.Priority, GUILayout.Width(132));
                }
                EditorGUIUtility.labelWidth = width;
                EditorGUILayout.LabelField("状态表现（与技能节点的表现叠加）", EditorStyles.boldLabel);
                PresentationCueEditorWindow.DrawBindings(ref row.Presentation, nameof(AbilityNodeKind.CreateBuff));
                EditorGUILayout.LabelField("血条上方按状态出现顺序从左到右排列图标，同一状态只显示一次。", EditorStyles.wordWrappedMiniLabel);
            }
            EditorGUILayout.LabelField("勾选即禁止或打断。点击行名编辑该状态的其他设置。强制行为按优先级仲裁，净化仅供预览。", EditorStyles.wordWrappedMiniLabel);
        }
    }
}
