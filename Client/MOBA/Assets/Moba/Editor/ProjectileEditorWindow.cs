using System;
using System.Collections.Generic;
using System.Linq;
using Moba.Battle;
using Moba.Share.Data;
using UnityEditor;
using static Moba.Editor.HeroEditorWindow;

namespace Moba.Editor
{
    public sealed class ProjectileEditorWindow : SkillObjectEditorWindow
    {
        private ProjectileConfig _item;
        protected override string FilePath => ProjectileConfigLoader.GetFilePath(Id, DataRoot);

        [MenuItem("MOBA/弹道编辑器")]
        private static void ShowEditor() => GetWindow<ProjectileEditorWindow>("弹道编辑器");

        internal static void Open(int id) => GetWindow<ProjectileEditorWindow>("弹道编辑器").SelectItem(id);

        protected override IEnumerable<(int Id, string Name)> Items() =>
            ProjectileConfigLoader.LoadAll(DataRoot).Values.Select(v => (v.Id, v.Name));

        protected override void LoadDraft(bool create)
        {
            _item = create ? new ProjectileConfig { Type = nameof(ProjectileType.Tracking), Speed = 12 } : ProjectileConfigLoader.Load(Id, DataRoot);
            Name = _item.Name;
            if (!create) ReadReferences(n => n.ProjectileId == Id);
        }

        protected override void DrawDraft()
        {
            EditorGUILayout.LabelField("弹道运动与命中", EditorStyles.boldLabel);
            var current = Enum.Parse<ProjectileType>(_item.Type);
            var type = (ProjectileType)EditorGUILayout.EnumPopup("类型", current);
            if (type != current)
            {
                _item.Type = type.ToString();
                if (type == ProjectileType.Tracking)
                {
                    _item.Range = _item.Width = 0;
                    _item.Limit = 0;
                }
                else if (current == ProjectileType.Tracking)
                {
                    _item.BounceRadius = 0;
                    _item.Range = 10;
                    _item.Width = 0.5;
                    _item.Limit = 1;
                }
            }
            _item.Speed = EditorGUILayout.DoubleField("弹速（米/秒）", _item.Speed);
            if (type == ProjectileType.Tracking)
            {
                _item.BounceRadius = EditorGUILayout.DoubleField("弹射半径（0 关闭）", _item.BounceRadius);
                if (_item.BounceRadius <= 0) _item.Limit = 0;
                else _item.Limit = EditorGUILayout.IntSlider("命中上限（含首个）", Math.Max(2, _item.Limit), 2, BattleSeat.Capacity);
            }
            else
            {
                _item.Range = EditorGUILayout.DoubleField("射程（米）", _item.Range);
                _item.Width = EditorGUILayout.DoubleField("完整宽度（米）", _item.Width);
                _item.Limit = EditorGUILayout.IntSlider("命中上限", _item.Limit, 1, BattleSeat.Capacity);
            }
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
            }, nameof(AbilityNodeKind.CreateProjectile));
        }

        protected override void SaveDraft()
        {
            _item.Id = Id;
            _item.Name = Name;
            _ = new BattleConfig(DataRoot, projectileDraft: _item);
            PresentationCueEditorWindow.ValidateBindings(_item, PresentationCueEditorWindow.Catalog);
            ProjectileConfigLoader.Save(_item, DataRoot);
        }
    }
}
