using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization.Json;
using Moba.Battle;
using Moba.Share.Data;
using UnityEditor;
using UnityEngine;

namespace Moba.Editor
{
    /// <summary>独立 Buff 的定义、事件图和表现绑定。与技能编辑器共享画布和表达式作用域。</summary>
    public sealed class BuffEditorWindow : GraphEditorWindow, ISerializationCallbackReceiver
    {
        private static readonly string[] Tabs = { "基础与参数", "事件图", "表现" };
        [SerializeField] private int _selected;
        [SerializeField] private long _writeTime;
        [SerializeField] private byte[] _draft;
        [SerializeField] private bool _dirty;
        private BuffConfig _buff;
        private int _tab, _newId;
        private Vector2 _scroll;
        protected override BuffConfig Buff => _buff;
        private string FilePath => BuffConfigLoader.GetFilePath(_buff.Id, DataRoot);

        [MenuItem("MOBA/Buff 编辑器")]
        private static void ShowWindow() => GetWindow<BuffEditorWindow>("Buff 编辑器");

        internal static void Open(int id)
        {
            var window = GetWindow<BuffEditorWindow>("Buff 编辑器");
            window.SelectBuff(id);
            window.Focus();
        }

        public void OnBeforeSerialize()
        {
            _draft = null;
            if (_dirty)
            {
                using var stream = new MemoryStream();
                new DataContractJsonSerializer(typeof(BuffConfig)).WriteObject(stream, _buff);
                _draft = stream.ToArray();
            }
        }

        public void OnAfterDeserialize()
        {
            if (_dirty && _draft?.Length > 0)
            {
                using var stream = new MemoryStream(_draft);
                _buff = (BuffConfig)new DataContractJsonSerializer(typeof(BuffConfig)).ReadObject(stream);
            }
        }

        private void OnEnable()
        {
            minSize = new Vector2(790, 470);
            wantsMouseMove = true;
            ReadBuffs();
            if (_dirty)
            {
                SetDirty(true);
            }
            else if (Buffs.Count > 0)
            {
                Load(Buffs.ContainsKey(_selected) ? _selected : Buffs.Keys[0]);
            }
        }

        private void OnFocus() => ReadBuffs();

        protected override void SetDirty(bool dirty)
        {
            _dirty = hasUnsavedChanges = dirty;
            saveChangesMessage = $"保存对 Buff {_buff.Id} 的修改？";
        }

        private bool CanSwitch()
        {
            if (!_dirty)
            {
                return true;
            }
            int choice = EditorUtility.DisplayDialogComplex("Buff 配置尚未保存", saveChangesMessage, "保存", "取消", "放弃修改");
            if (choice == 0)
            {
                SaveChanges();
                return !_dirty;
            }
            return choice == 2;
        }

        private void SelectBuff(int id)
        {
            if (_selected != id && CanSwitch())
            {
                ReadBuffs();
                Load(id);
            }
        }

        private void Load(int id)
        {
            if (!Buffs.TryGetValue(id, out var buff))
            {
                ShowNotification(new GUIContent($"未找到 Buff {id}"));
                return;
            }
            _buff = buff;
            _selected = id;
            _writeTime = File.GetLastWriteTimeUtc(FilePath).Ticks;
            ResetGraphView();
            _scroll = default;
            SetDirty(false);
            Repaint();
        }

        private SortedList<int, BuffConfig> DraftConfigs()
        {
            return new SortedList<int, BuffConfig>(Buffs) { [_buff.Id] = _buff };
        }

        protected override string ValidateDraft()
        {
            var error = BuffConfigLoader.Validate(_buff);
            if (error != null)
            {
                return error;
            }
            try
            {
                BuffConfig.CompileAll(DraftConfigs());
                return null;
            }
            catch (Exception ex)
            {
                return ex.Message;
            }
        }

        public override void SaveChanges()
        {
            try
            {
                var error = BuffConfigLoader.Validate(_buff);
                if (error != null)
                {
                    throw new InvalidDataException(error);
                }
                var buffs = BuffConfigLoader.LoadAll(DataRoot);
                if (_writeTime == 0 ? File.Exists(FilePath) : File.GetLastWriteTimeUtc(FilePath).Ticks != _writeTime)
                {
                    throw new IOException("Buff 文件已在外部修改，请重新加载后再保存。");
                }
                buffs[_buff.Id] = _buff;
                var definitions = BuffConfig.CompileAll(buffs);
                var skills = AbilityConfigLoader.LoadAll(DataRoot);
                BattleConfig.ResolveOverrides(skills, buffs);
                foreach (var skill in skills.Values)
                {
                    skill.CreateAbility(definitions);
                }
                PresentationCueEditorWindow.ValidateBindings(_buff, PresentationCueEditorWindow.Catalog);
                BuffConfigLoader.Save(_buff, DataRoot);
                _writeTime = File.GetLastWriteTimeUtc(FilePath).Ticks;
                SetDirty(false);
                base.SaveChanges();
                ReadBuffs();
                ShowNotification(new GUIContent($"已保存 {_buff.Id}.json"));
            }
            catch (Exception ex)
            {
                EditorUtility.DisplayDialog("无法保存 Buff", ex.Message, "确定");
            }
        }

        private void OnGUI()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                var anchor = GUILayoutUtility.GetRect(new GUIContent("选择 Buff"), EditorStyles.toolbarButton);
                if (GUI.Button(anchor, "选择 Buff", EditorStyles.toolbarButton))
                {
                    AbilityPicker.Show(anchor, Buffs.Values, _selected, SelectBuff);
                }
                GUILayout.Label("新 ID", EditorStyles.miniLabel, GUILayout.Width(38));
                _newId = EditorGUILayout.IntField(_newId, GUILayout.Width(88));
                using (new EditorGUI.DisabledScope(_newId <= 0 || Buffs.ContainsKey(_newId)))
                {
                    if (GUILayout.Button("新建", EditorStyles.toolbarButton) && CanSwitch())
                    {
                        _selected = _newId;
                        _buff = new BuffConfig { Id = _newId, Name = "新 Buff", Duration = 1 };
                        _writeTime = 0;
                        _tab = 0;
                        _newId = 0;
                        _scroll = default;
                        ResetGraphView();
                        SetDirty(true);
                        GUIUtility.ExitGUI();
                    }
                }
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("定位 JSON", EditorStyles.toolbarButton))
                {
                    EditorUtility.RevealInFinder(_writeTime == 0 ? BuffConfigLoader.GetDirectory(DataRoot) : FilePath);
                }
                if (GUILayout.Button("重新加载", EditorStyles.toolbarButton) && CanSwitch())
                {
                    ReadBuffs();
                    if (Buffs.Count > 0)
                    {
                        Load(Buffs.ContainsKey(_selected) ? _selected : Buffs.Keys[0]);
                    }
                    GUIUtility.ExitGUI();
                }
                using (new EditorGUI.DisabledScope(!_dirty))
                {
                    if (GUILayout.Button("保存 JSON", EditorStyles.toolbarButton))
                    {
                        SaveChanges();
                    }
                }
            }
            if (BuffError != null)
            {
                EditorGUILayout.HelpBox(BuffError, MessageType.Error);
            }
            if (_buff == null)
            {
                return;
            }
            EditorGUILayout.LabelField($"{_buff.Id}    {_buff.Name}", EditorStyles.boldLabel);
            _tab = GUILayout.Toolbar(_tab, Tabs);
            if (_tab == 1)
            {
                DrawGraph();
                return;
            }
            using var view = new EditorGUILayout.ScrollViewScope(_scroll);
            _scroll = view.scrollPosition;
            EditorGUI.BeginChangeCheck();
            if (_tab == 0)
            {
                _buff.Name = EditorGUILayout.TextField("名称", _buff.Name);
                bool counted = EditorGUILayout.Toggle("按跳数结束", _buff.TickCount > 0);
                if (counted)
                {
                    _buff.Duration = 0;
                    _buff.TickCount = Mathf.Max(1, EditorGUILayout.IntField("周期次数", Mathf.Max(1, _buff.TickCount)));
                }
                else
                {
                    _buff.TickCount = 0;
                    _buff.Duration = EditorGUILayout.DoubleField("持续时间（秒）", _buff.Duration);
                }
                _buff.TickInterval = EditorGUILayout.DoubleField("周期间隔（秒）", _buff.TickInterval);
                _buff.RefreshSameSource = EditorGUILayout.Toggle("同一施加者刷新", _buff.RefreshSameSource);
                int stacks = _buff.RefreshSameSource ? EditorGUILayout.IntField("最大层数", Math.Max(1, _buff.MaxStacks)) : 1;
                _buff.MaxStacks = stacks > 1 ? stacks : 0;
                var controls = Enum.GetValues(typeof(BattleStatusKind)).Cast<BattleStatusKind>().Where(BattleStatusRule.SupportsBuff);
                _buff.Control = VariableChoice(new GUIContent("控制类型"), _buff.Control, controls.Select(kind => kind.ToString()));
                BattleRuleFields.Tags("状态标签", ref _buff.Tags, BattleTags.State);
                EditorGUILayout.Space();
                InspectParameters();
            }
            else
            {
                PresentationCueEditorWindow.DrawBindings(ref _buff.Presentation, nameof(AbilityNodeKind.CreateBuff));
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
    }
}
