using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Moba.Share.Data;
using UnityEditor;
using UnityEngine;
using static Moba.Editor.HeroEditorWindow;

namespace Moba.Editor
{
    public abstract class SkillObjectEditorWindow : EditorWindow
    {
        private long _writeTime;
        private Vector2 _scroll;
        private string _error;
        protected int Id;
        protected string Name;
        protected abstract IEnumerable<(int Id, string Name)> Items();
        protected abstract string FilePath { get; }
        protected abstract void LoadDraft(bool create);
        protected abstract void DrawDraft();
        protected abstract void SaveDraft();

        protected void OnEnable()
        {
            saveChangesMessage = "保存配置修改？";
            SelectItem(0);
        }

        protected void SelectItem(int id)
        {
            if (id > 0 && id == Id && _writeTime != 0 && hasUnsavedChanges) return;
            if (hasUnsavedChanges && !EditorUtility.DisplayDialog("切换配置", "放弃未保存的修改？", "放弃", "取消")) return;
            try
            {
                if (id == 0) id = Items().FirstOrDefault().Id;
                bool create = id <= 0;
                Id = create ? checked(Items().LastOrDefault().Id + 1) : id;
                _references = Array.Empty<string>();
                LoadDraft(create);
                _writeTime = create ? 0 : File.GetLastWriteTimeUtc(FilePath).Ticks;
                hasUnsavedChanges = false;
                _error = null;
                Repaint();
            }
            catch (Exception ex)
            {
                Id = 0;
                _error = ex.Message;
            }
        }

        public override void SaveChanges()
        {
            try
            {
                if (File.Exists(FilePath) ? File.GetLastWriteTimeUtc(FilePath).Ticks != _writeTime : _writeTime != 0)
                    throw new IOException("文件已存在或被其他程序修改，请重新打开。");
                SaveDraft();
                _writeTime = File.GetLastWriteTimeUtc(FilePath).Ticks;
                _error = null;
                base.SaveChanges();
            }
            catch (Exception ex) { _error = ex.Message; }
        }

        protected void OnGUI()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                if (GUILayout.Button("打开", EditorStyles.toolbarDropDown))
                {
                    try
                    {
                        var menu = new GenericMenu();
                        foreach (var item in Items())
                            menu.AddItem(new GUIContent($"{item.Id} · {item.Name}"), item.Id == Id, () => SelectItem(item.Id));
                        menu.ShowAsContext();
                    }
                    catch (Exception ex) { _error = ex.Message; }
                }
                if (GUILayout.Button("新建", EditorStyles.toolbarButton)) SelectItem(-1);
                if (Id != 0 && GUILayout.Button("保存", EditorStyles.toolbarButton)) SaveChanges();
            }
            if (_error != null) EditorGUILayout.HelpBox(_error, MessageType.Error);
            if (Id == 0) return;
            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            EditorGUI.BeginChangeCheck();
            if (_writeTime == 0) Id = Math.Max(1, EditorGUILayout.IntField("ID", Id));
            else EditorGUILayout.LabelField("ID", Id.ToString());
            Name = EditorGUILayout.TextField("名称", Name);
            DrawDraft();
            if (EditorGUI.EndChangeCheck()) hasUnsavedChanges = true;
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("引用此配置的技能", EditorStyles.boldLabel);
            if (_writeTime == 0) EditorGUILayout.LabelField("新配置保存后可在技能图中选择。");
            else foreach (var skill in _references) EditorGUILayout.LabelField(skill);
            EditorGUILayout.EndScrollView();
        }

        private string[] _references = Array.Empty<string>();

        protected void ReadReferences(Func<AbilityNodeConfig, bool> matches)
        {
            _references = AbilityConfigLoader.LoadAll(DataRoot).Values
                .Where(skill => skill.Graph?.Nodes?.Any(matches) == true)
                .Select(skill => $"{skill.Id} · {skill.Name}").ToArray();
        }
    }
}
