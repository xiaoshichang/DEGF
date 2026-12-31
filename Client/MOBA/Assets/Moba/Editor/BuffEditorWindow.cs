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
        protected override BuffConfig Buff => _buff;
        private string FilePath => BuffConfigLoader.GetFilePath(_buff.Id, DataRoot);

        [MenuItem("MOBA/Buff 编辑器")]
        private static void ShowWindow() => GetWindow<BuffEditorWindow>("Buff 编辑器");

        internal static void Open(int id)
        {
            var window = GetWindow<BuffEditorWindow>("Buff 编辑器");
            window.SelectBuff(id);
            window.Columns.Reveal();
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
            minSize = new Vector2(960, 470);
            wantsMouseMove = true;
            ReadGraphReferences();
            if (_dirty)
            {
                SetDirty(true);
            }
            else if (Buffs.Count > 0)
            {
                Load(Buffs.ContainsKey(_selected) ? _selected : Buffs.Keys[0]);
            }
        }

        private void OnFocus() => ReadGraphReferences();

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
                ReadGraphReferences();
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
            Columns.ResetInspector();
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
                BattleConfig.CompileAbilities(skills, buffs, definitions, Objects, out _);
                PresentationCueEditorWindow.ValidateBindings(_buff, PresentationCueEditorWindow.Catalog);
                BuffConfigLoader.Save(_buff, DataRoot);
                _writeTime = File.GetLastWriteTimeUtc(FilePath).Ticks;
                SetDirty(false);
                base.SaveChanges();
                ReadGraphReferences();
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
                var picker = GUILayoutUtility.GetRect(new GUIContent("选择 Buff"), EditorStyles.toolbarButton);
                if (GUI.Button(picker, "选择 Buff", EditorStyles.toolbarButton))
                    AbilityPicker.Show(picker, Buffs.Values, _selected, id => { SelectBuff(id); Columns.Reveal(); });
                if (_buff != null) GUILayout.Label($"{_buff.Id}   {_buff.Name}", EditorStyles.boldLabel);
                GUILayout.FlexibleSpace();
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
                        Columns.Reveal();
                        ResetGraphView();
                        SetDirty(true);
                        GUIUtility.ExitGUI();
                    }
                }
                if (GUILayout.Button("定位 JSON", EditorStyles.toolbarButton))
                {
                    EditorUtility.RevealInFinder(_writeTime == 0 ? BuffConfigLoader.GetDirectory(DataRoot) : FilePath);
                }
                if (GUILayout.Button("重新加载", EditorStyles.toolbarButton) && CanSwitch())
                {
                    ReadGraphReferences();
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
            if (ReferenceError != null)
            {
                EditorGUILayout.HelpBox(ReferenceError, MessageType.Error);
            }
            using var body = new EditorGUILayout.HorizontalScope();
            Columns.List(position.width, "Buff ID", DrawList);
            if (_buff == null) return;
            DrawPages(ref _tab, Tabs, 1, DrawMain, DrawInspector);
        }

        private void DrawList()
        {
            if (_buff != null && _writeTime == 0)
                Columns.Item($"{_buff.Id}   {_buff.Name} *", true);
            foreach (var item in Buffs.Values)
            {
                bool selected = _buff?.Id == item.Id;
                var buff = selected ? _buff : item;
                if (!Columns.Item($"{buff.Id}   {buff.Name}" + (selected && _dirty ? " *" : ""), selected,
                    buff.Passive ? "技能被动" : $"{buff.Duration} 秒    {string.Join(" ", buff.Tags ?? Array.Empty<string>())}")) continue;
                SelectBuff(item.Id);
                Columns.ResetContent();
                GUIUtility.ExitGUI();
            }
        }

        private void DrawInspector()
        {
            EditorGUI.BeginChangeCheck();
            using (new EditorGUI.DisabledScope(true)) EditorGUILayout.IntField("ID", _buff.Id);
            _buff.Name = EditorGUILayout.TextField("名称", _buff.Name);
            BattleRuleFields.Tags("状态标签", ref _buff.Tags, BattleTags.State);
            if (EditorGUI.EndChangeCheck()) SetDirty(true);
        }

        private void DrawMain()
        {
            EditorGUI.BeginChangeCheck();
            if (_tab == 0)
            {
                EditorGUILayout.LabelField("持续时间与叠层", EditorStyles.boldLabel);
                _buff.Passive = EditorGUILayout.Toggle(new GUIContent("技能被动", "随基础技能获得，死亡和复活时保留原实例。可在 OnOwnerDeath 重置层数和局部变量。"), _buff.Passive);
                if (_buff.Passive)
                {
                    _buff.Duration = _buff.TickInterval = 0;
                    _buff.TickCount = _buff.MaxStacks = 0;
                    _buff.MergeSameSource = false;
                }
                else
                {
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
                    _buff.MergeSameSource = EditorGUILayout.Toggle("合并同一施加者的效果", _buff.MergeSameSource);
                    int stacks = _buff.MergeSameSource ? EditorGUILayout.IntField("最大层数", Math.Max(1, _buff.MaxStacks)) : 1;
                    _buff.MaxStacks = stacks > 1 ? stacks : 0;
                }
                EditorGUILayout.Space();
                InspectParameters();
            }
            else
            {
                PresentationCueEditorWindow.DrawBindings(_buff.Presentation, binding =>
                {
                    _buff.Presentation = binding;
                    SetDirty(true);
                    Repaint();
                }, nameof(AbilityNodeKind.CreateBuff));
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
