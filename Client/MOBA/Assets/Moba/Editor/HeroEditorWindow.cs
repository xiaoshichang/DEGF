using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Moba.Share.Data;
using Moba.Battle;
using UnityEditor;
using UnityEngine;

namespace Moba.Editor
{
    /// <summary>直接编辑双端共用的英雄 JSON。只有明确保存时才写入选中的文件。</summary>
    public sealed class HeroEditorWindow : EditorWindow
    {
        internal static string DataRoot => Path.GetFullPath(Path.Combine(Application.dataPath, "../../../Data/MOBA"));

        private sealed class Entry
        {
            public string Path;
            public string Label;
            public Texture2D Icon;
            public string Error;
        }

        private readonly List<Entry> _entries = new();
        private SortedList<int, AbilityConfig> _abilities;
        private Vector2 _listScroll, _formScroll;
        private string _search = "";
        private string _scanError;
        private string _readError;
        [SerializeField] private string _path;
        [SerializeField] private HeroConfig _hero;
        [SerializeField] private long _writeTime;
        [SerializeField] private bool _dirty;
        private GameObject _prefab;
        private Sprite _icon;

        [MenuItem("MOBA/英雄编辑器")]
        private static void Open() => GetWindow<HeroEditorWindow>("英雄编辑器");

        private void OnEnable()
        {
            minSize = new Vector2(720, 520);
            AbilityEditorWindow.Saved += RefreshAbilities;
            Scan();
            if (_dirty)
            {
                LoadAssets();
                SetDirty(true);
            }
            else
            {
                SelectCurrent();
            }
        }

        private void OnDisable() => AbilityEditorWindow.Saved -= RefreshAbilities;

        private void RefreshAbilities()
        {
            // 更新列表和技能预览，保留当前英雄表单中尚未保存的改动。
            Scan();
            Repaint();
        }

        private void Scan()
        {
            _entries.Clear();
            _scanError = null;
            try
            {
                _abilities = AbilityConfigLoader.LoadAll(DataRoot);
                foreach (var path in HeroConfigLoader.EnumerateFiles(DataRoot))
                {
                    var entry = new Entry { Path = path, Label = Path.GetFileName(path) };
                    _entries.Add(entry);
                    try
                    {
                        var h = HeroConfigLoader.Read(path);
                        entry.Label = $"{h.Id}   {h.Title} · {h.Role}\n{h.Name}";
                        entry.Error = h.ValidateAbilityReferences(_abilities);
                        entry.Icon = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/" + h.Presentation.IconPath);
                    }
                    catch (Exception ex)
                    {
                        entry.Error = ex.Message;
                    }
                }
            }
            catch (Exception ex)
            {
                _scanError = ex.Message;
            }
        }

        private void SelectCurrent()
        {
            Select(_entries.FirstOrDefault(e => e.Path == _path) ?? _entries.FirstOrDefault());
        }

        private void Select(Entry entry)
        {
            _path = entry?.Path;
            _hero = null;
            _readError = null;
            _formScroll = default;
            SetDirty(false);
            if (entry == null)
            {
                return;
            }
            try
            {
                _writeTime = File.GetLastWriteTimeUtc(_path).Ticks;
                _hero = HeroConfigLoader.Read(_path);
                LoadAssets();
            }
            catch (Exception ex)
            {
                _readError = ex.Message;
            }
        }

        private void LoadAssets()
        {
            _prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/" + _hero.Presentation.PrefabPath);
            _icon = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/" + _hero.Presentation.IconPath);
        }

        private void SetDirty(bool dirty)
        {
            _dirty = hasUnsavedChanges = dirty;
            saveChangesMessage = $"保存对 {Path.GetFileName(_path)} 的修改？";
        }

        private bool CanLeave()
        {
            if (!_dirty)
            {
                return true;
            }
            int action = EditorUtility.DisplayDialogComplex("英雄配置尚未保存", saveChangesMessage, "保存", "取消", "放弃修改");
            if (action == 0)
            {
                SaveChanges();
            }
            return action == 2 || !_dirty;
        }

        public override void SaveChanges()
        {
            string error = ValidationError();
            if (error != null)
            {
                EditorUtility.DisplayDialog("无法保存", error, "确定");
                return;
            }

            try
            {
                if (File.GetLastWriteTimeUtc(_path).Ticks != _writeTime)
                {
                    EditorUtility.DisplayDialog("配置已在外部修改", "请先重新加载文件，避免覆盖外部改动。", "确定");
                    return;
                }
                // 保存前重新读取磁盘，避免扫描后被删除或修改的技能留下无效引用。
                string referenceError = _hero.ValidateAbilityReferences(AbilityConfigLoader.LoadAll(DataRoot));
                if (referenceError != null)
                {
                    EditorUtility.DisplayDialog("无法保存", referenceError, "确定");
                    return;
                }
                HeroConfigLoader.Save(_hero, DataRoot);
                _writeTime = File.GetLastWriteTimeUtc(_path).Ticks;
                SetDirty(false);
                Scan();
                base.SaveChanges();
                ShowNotification(new GUIContent("已保存 " + Path.GetFileName(_path)));
            }
            catch (Exception ex)
            {
                EditorUtility.DisplayDialog("保存失败", ex.Message, "确定");
            }
        }

        private string ValidationError()
        {
            if (_scanError != null)
            {
                return _scanError;
            }
            var error = HeroConfigLoader.Validate(_hero) ?? _hero.ValidateAbilityReferences(_abilities);
            if (error != null)
            {
                return error;
            }
            if (_prefab == null || !PrefabUtility.IsPartOfPrefabAsset(_prefab))
            {
                return "请指定项目中的英雄预制体。";
            }
            if (_icon == null)
            {
                return "请指定已导入为 Sprite 的头像。";
            }
            return null;
        }

        private void OnGUI()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                if (GUILayout.Button("重新扫描", EditorStyles.toolbarButton) && CanLeave())
                {
                    Scan();
                    SelectCurrent();
                    GUIUtility.ExitGUI();
                }
                if (GUILayout.Button("打开目录", EditorStyles.toolbarButton))
                {
                    EditorUtility.RevealInFinder(_path ?? HeroConfigLoader.GetDirectory(DataRoot));
                }
                GUILayout.FlexibleSpace();
                GUILayout.Label($"Data/MOBA/{HeroConfigLoader.RelativeDirectory}    ·    {_entries.Count} 个文件", EditorStyles.miniLabel);
            }
            if (_scanError != null)
            {
                EditorGUILayout.HelpBox(_scanError, MessageType.Error);
                return;
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                DrawList();
                using (new EditorGUILayout.VerticalScope())
                {
                    if (_readError != null)
                    {
                        EditorGUILayout.HelpBox(_readError, MessageType.Error);
                        if (GUILayout.Button("使用外部编辑器修复"))
                        {
                            EditorUtility.OpenWithDefaultApp(_path);
                        }
                    }
                    else if (_hero != null)
                    {
                        DrawForm();
                    }
                    else
                    {
                        EditorGUILayout.HelpBox("目录内没有英雄 JSON 文件。", MessageType.Info);
                    }
                }
            }
        }

        private void DrawList()
        {
            using var panel = new EditorGUILayout.VerticalScope(EditorStyles.helpBox, GUILayout.Width(225));
            _search = EditorGUILayout.TextField(_search, EditorStyles.toolbarSearchField);
            using var scroll = new EditorGUILayout.ScrollViewScope(_listScroll);
            _listScroll = scroll.scrollPosition;
            var style = new GUIStyle(GUI.skin.button)
            {
                alignment = TextAnchor.MiddleLeft, clipping = TextClipping.Clip,
                padding = new RectOffset(48, 4, 4, 4)
            };
            foreach (var entry in _entries)
            {
                if (entry.Label.IndexOf(_search, StringComparison.OrdinalIgnoreCase) < 0)
                {
                    continue;
                }
                bool selected = entry.Path == _path;
                string label = (entry.Error != null ? "! " : "") + entry.Label + (selected && _dirty ? " *" : "");
                var item = new GUIContent(label, entry.Error ?? entry.Path);
                var rect = GUILayoutUtility.GetRect(199, 46, GUILayout.ExpandWidth(false));
                bool clicked = GUI.Toggle(rect, selected, item, style);
                if (entry.Icon != null)
                {
                    GUI.DrawTexture(new Rect(rect.x + 5, rect.y + 5, 36, 36), entry.Icon, ScaleMode.ScaleToFit);
                }
                if (clicked && !selected && CanLeave())
                {
                    Select(entry);
                    GUIUtility.ExitGUI();
                }
            }
        }

        private void DrawForm()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label($"{_hero.Id}   {_hero.Title}   /   {_hero.Role}", EditorStyles.boldLabel);
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("重新加载", GUILayout.Width(88)) &&
                    (!_dirty || EditorUtility.DisplayDialog("重新加载", "放弃当前编辑并从磁盘读取？", "重新加载", "取消")))
                {
                    Scan();
                    SelectCurrent();
                    GUIUtility.ExitGUI();
                }
                using (new EditorGUI.DisabledScope(!_dirty || ValidationError() != null))
                {
                    if (GUILayout.Button("保存 JSON", GUILayout.Width(100)))
                    {
                        SaveChanges();
                    }
                }
            }
            using var scroll = new EditorGUILayout.ScrollViewScope(_formScroll);
            _formScroll = scroll.scrollPosition;
            EditorGUI.BeginChangeCheck();
            DrawPresentation();
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("英雄信息", EditorStyles.boldLabel);
            using (new EditorGUI.DisabledScope(true)) EditorGUILayout.IntField("英雄 ID", _hero.Id);
            _hero.Name = EditorGUILayout.TextField("英文名", _hero.Name);
            _hero.Title = EditorGUILayout.TextField("称号", _hero.Title);
            _hero.Role = EditorGUILayout.TextField("职业", _hero.Role);
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("基础信息", EditorStyles.boldLabel);
            DrawAttributes(_hero.Attributes);
            if (EditorGUI.EndChangeCheck())
            {
                SetDirty(true);
            }
            EditorGUILayout.Space();
            DrawAbilities();
            string error = ValidationError();
            if (error != null)
            {
                EditorGUILayout.HelpBox(error, MessageType.Error);
            }
        }

        internal static void DrawAttributes(UnitAttributeConfig a)
        {
            a.MaxHealth = EditorGUILayout.IntField("最大生命", a.MaxHealth);
            a.MaxMana = EditorGUILayout.IntField("最大法力", a.MaxMana);
            a.AttackDamage = EditorGUILayout.IntField("攻击力", a.AttackDamage);
            a.AbilityPower = EditorGUILayout.IntField("法术强度", a.AbilityPower);
            a.Armor = EditorGUILayout.IntField("护甲", a.Armor);
            a.MagicResist = EditorGUILayout.IntField("魔法抗性", a.MagicResist);
            a.CollisionRadius = EditorGUILayout.DoubleField(new GUIContent("战斗碰撞半径（米）", "决定战斗碰撞体大小，可由体型效果修改。"), a.CollisionRadius);
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("移动", EditorStyles.boldLabel);
            a.MoveSpeed = EditorGUILayout.DoubleField("移动速度（米/秒）", a.MoveSpeed);
            a.PathingRadius = EditorGUILayout.DoubleField(new GUIContent("寻路半径（米）", "决定地形通行范围，战斗中固定。新增半径需重新烘焙地图。"), a.PathingRadius);
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("普通攻击", EditorStyles.boldLabel);
            a.AttackRange = EditorGUILayout.DoubleField("普攻射程（米）", a.AttackRange);
            a.AttackIntervalSeconds = EditorGUILayout.DoubleField("普攻间隔（秒）", a.AttackIntervalSeconds);
            a.AttackWindupSeconds = EditorGUILayout.DoubleField("普攻前摇（秒）", a.AttackWindupSeconds);
        }

        private void DrawPresentation()
        {
            EditorGUILayout.LabelField("头像与模型", EditorStyles.boldLabel);
            var presentation = _hero.Presentation;
            using var row = new EditorGUILayout.HorizontalScope();
            var icon = (Sprite)EditorGUILayout.ObjectField(_icon, typeof(Sprite), false, GUILayout.Width(80), GUILayout.Height(80));
            if (icon != _icon)
            {
                _icon = icon;
                presentation.IconPath = AssetPath(icon);
            }
            using var details = new EditorGUILayout.VerticalScope();
            EditorGUILayout.LabelField("头像", EditorStyles.miniBoldLabel);
            EditorGUILayout.LabelField(presentation.IconPath, EditorStyles.wordWrappedMiniLabel);
            var prefab = (GameObject)EditorGUILayout.ObjectField("英雄预制体", _prefab, typeof(GameObject), false);
            if (prefab != _prefab)
            {
                _prefab = prefab;
                presentation.PrefabPath = AssetPath(prefab);
            }
            EditorGUILayout.LabelField(presentation.PrefabPath, EditorStyles.wordWrappedMiniLabel);
        }

        private void DrawAbilities()
        {
            EditorGUILayout.LabelField("技能槽", EditorStyles.boldLabel);
            foreach (var binding in _hero.Abilities.OrderBy(b => b.Slot != nameof(AbilitySlot.BasicAttack)))
            {
                _abilities.TryGetValue(binding.AbilityId, out var ability);
                using var card = new EditorGUILayout.VerticalScope(EditorStyles.helpBox);
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Label(binding.Slot, EditorStyles.boldLabel, GUILayout.Width(88));
                    var rect = EditorGUILayout.GetControlRect(false);
                    string label = ability == null ? $"选择技能（缺少 {binding.AbilityId}）" : $"{ability.Id}  {ability.Name}    ·    选择技能";
                    if (GUI.Button(rect, label))
                    {
                        bool basic = binding.Slot == nameof(AbilitySlot.BasicAttack);
                        AbilityPicker.Show(rect, _abilities.Values.Where(a => a.IsBasicAttack == basic), binding.AbilityId, id =>
                        {
                            if (id == binding.AbilityId)
                            {
                                return;
                            }
                            binding.AbilityId = id;
                            SetDirty(true);
                            Repaint();
                        });
                    }
                    using (new EditorGUI.DisabledScope(ability == null))
                    {
                        if (GUILayout.Button("编辑技能", GUILayout.Width(72)))
                        {
                            AbilityEditorWindow.Open(binding.AbilityId);
                            GUIUtility.ExitGUI();
                        }
                        if (GUILayout.Button("定位 JSON", GUILayout.Width(76)))
                        {
                            EditorUtility.RevealInFinder(AbilityConfigLoader.GetFilePath(binding.AbilityId, DataRoot));
                        }
                    }
                }
                if (ability == null)
                {
                    EditorGUILayout.HelpBox($"缺少技能 {binding.AbilityId}，请重新选择。", MessageType.Error);
                    continue;
                }
                EditorGUILayout.LabelField(ability.Description, EditorStyles.wordWrappedMiniLabel);
                if (ability.IsBasicAttack)
                {
                    EditorGUILayout.LabelField($"{ability.AttackType}  ·  Repeat  ·  后摇 {ability.RecoverySeconds} 秒", EditorStyles.wordWrappedMiniLabel);
                    continue;
                }
                string charges = ability.MaxCharges == 0 ? "" : $"  ·  {ability.MaxCharges} 层，每层 {ability.RechargeSeconds} 秒";
                EditorGUILayout.LabelField($"{ability.TargetType}  ·  {ability.CastRange} 米  ·  法力 {ability.ManaCost}  ·  "
                    + $"冷却 {ability.CooldownSeconds} 秒  ·  前后摇 {ability.CastPointSeconds}/{ability.RecoverySeconds} 秒{charges}",
                    EditorStyles.wordWrappedMiniLabel);
            }
        }

        private static string AssetPath(UnityEngine.Object asset)
        {
            string path = AssetDatabase.GetAssetPath(asset);
            return path.StartsWith("Assets/", StringComparison.Ordinal) ? path.Substring(7) : string.Empty;
        }
    }
}
