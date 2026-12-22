using System;
using System.IO;
using System.Linq;
using Moba.Battle;
using Moba.Share.Data;
using UnityEditor;
using UnityEngine;

namespace Moba.Editor
{
    /// <summary>编辑单个技能的共享 JSON。切换技能和关闭窗口前保留保存或放弃的选择。</summary>
    public sealed class AbilityEditorWindow : EditorWindow
    {
        internal static event Action Saved;
        private static string DataRoot => HeroEditorWindow.DataRoot;
        private static readonly string[] Targets = Enum.GetNames(typeof(AbilityTargetType));
        private static readonly string[] Tabs = { "基础配置", "技能行为" };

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
            minSize = new Vector2(440, 460);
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
                _tab = 0;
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
            {
                _tab = 0;
                return;
            }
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
            _tab = GUILayout.Toolbar(_tab, Tabs);
            if (_tab == 1)
            {
                EditorGUILayout.HelpBox("技能行为的编辑方式待定。当前仅支持编辑基础配置。", MessageType.Info);
                return;
            }
            using var view = new EditorGUILayout.ScrollViewScope(_scroll);
            _scroll = view.scrollPosition;
            EditorGUI.BeginChangeCheck();
            DrawConfig();
            if (EditorGUI.EndChangeCheck()) SetDirty(true);
            string error = AbilityConfigLoader.Validate(_ability);
            if (error != null) EditorGUILayout.HelpBox(error, MessageType.Error);
        }

        private void DrawConfig()
        {
            EditorGUILayout.Space();
            using (new EditorGUI.DisabledScope(true)) EditorGUILayout.IntField("技能 ID", _ability.Id);
            _ability.Name = EditorGUILayout.TextField("名称", _ability.Name);
            EditorGUILayout.LabelField("描述");
            _ability.Description = EditorGUILayout.TextArea(_ability.Description, EditorStyles.textArea, GUILayout.MinHeight(58));
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("施法", EditorStyles.boldLabel);
            int target = EditorGUILayout.Popup("目标类型", Array.IndexOf(Targets, _ability.TargetType), Targets);
            _ability.TargetType = Targets[target];
            _ability.CastRange = EditorGUILayout.DoubleField("施法距离（米）", _ability.CastRange);
            _ability.ManaCost = EditorGUILayout.IntField("法力消耗", _ability.ManaCost);
            _ability.CastPointSeconds = EditorGUILayout.DoubleField("前摇（秒）", _ability.CastPointSeconds);
            _ability.RecoverySeconds = EditorGUILayout.DoubleField("后摇（秒）", _ability.RecoverySeconds);
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("冷却与充能", EditorStyles.boldLabel);
            _ability.CooldownSeconds = EditorGUILayout.DoubleField("冷却（秒）", _ability.CooldownSeconds);
            _ability.MaxCharges = EditorGUILayout.IntField("充能上限", _ability.MaxCharges);
            _ability.RechargeSeconds = EditorGUILayout.DoubleField("每层恢复时间（秒）", _ability.RechargeSeconds);
        }
    }
}
