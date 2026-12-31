using System.Collections.Generic;
using System.Linq;
using Moba.Battle;
using Moba.Share.Data;
using UnityEditor;
using static Moba.Editor.HeroEditorWindow;

namespace Moba.Editor
{
    public sealed class AreaEditorWindow : SkillObjectEditorWindow
    {
        private AreaConfig _item;
        protected override string FilePath => AreaConfigLoader.GetFilePath(Id, DataRoot);

        [MenuItem("MOBA/区域编辑器")]
        private static void ShowEditor() => GetWindow<AreaEditorWindow>("区域编辑器");

        internal static void Open(int id) => GetWindow<AreaEditorWindow>("区域编辑器").SelectItem(id);

        protected override IEnumerable<(int Id, string Name)> Items() =>
            AreaConfigLoader.LoadAll(DataRoot).Values.Select(v => (v.Id, v.Name));

        protected override void LoadDraft(bool create)
        {
            _item = create ? new AreaConfig { Radius = 3, Duration = 4 } : AreaConfigLoader.Load(Id, DataRoot);
            Name = _item.Name;
            if (!create) ReadReferences(n => n.AreaId == Id);
        }

        protected override void DrawDraft()
        {
            EditorGUILayout.LabelField("区域范围与生命周期", EditorStyles.boldLabel);
            _item.Radius = EditorGUILayout.DoubleField("半径（米）", _item.Radius);
            _item.Duration = EditorGUILayout.DoubleField("持续时间（秒）", _item.Duration);
            _item.ActivationDelay = EditorGUILayout.DoubleField("生效延迟（秒）", _item.ActivationDelay);
            _item.DestroyOnEnter = EditorGUILayout.Toggle("首次进入后销毁", _item.DestroyOnEnter);
            _item.MaxCount = EditorGUILayout.IntField("每人上限（0 不额外限制）", _item.MaxCount);
            _item.ReviveDelay = EditorGUILayout.DoubleField("一次复起延迟（秒）", _item.ReviveDelay);
            _item.ReviveHealthRatio = EditorGUILayout.DoubleField("复起生命比例", _item.ReviveHealthRatio);
            _item.AllyOnly = EditorGUILayout.Toggle("仅己方显示", _item.AllyOnly);
        }

        protected override void DrawProperties()
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("表现绑定", EditorStyles.boldLabel);
            PresentationCueEditorWindow.DrawBindings(_item.Presentation, binding =>
            {
                _item.Presentation = binding;
                hasUnsavedChanges = true;
                Repaint();
            }, nameof(AbilityNodeKind.CreateArea));
        }

        protected override void SaveDraft()
        {
            _item.Id = Id;
            _item.Name = Name;
            _ = new BattleConfig(DataRoot, areaDraft: _item);
            PresentationCueEditorWindow.ValidateBindings(_item, PresentationCueEditorWindow.Catalog);
            AreaConfigLoader.Save(_item, DataRoot);
        }
    }
}
