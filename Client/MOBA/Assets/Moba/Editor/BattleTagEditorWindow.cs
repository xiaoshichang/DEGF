using System;
using System.IO;
using System.Linq;
using System.Runtime.Serialization.Json;
using DE.Share.DataFramework;
using Moba.Tags;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEditor.IMGUI.Controls;
using UnityEngine;
using Entry = Moba.Tags.BattleTagDictionary.Entry;
using Node = Moba.Tags.BattleTagDictionary.Node;

namespace Moba.Editor
{
    public sealed class BattleTagEditorWindow : EditorWindow, ISerializationCallbackReceiver
    {
        private static readonly JsonConfigStore<BattleTagDictionary> Store = new("Json/BattleTags.json", data => data.Build());
        private static string Root => HeroEditorWindow.DataRoot;
        private static string FilePath => Store.GetFilePath(Root);

        [NonSerialized] private BattleTagDictionary _data;
        [SerializeField] private byte[] _draft;
        [SerializeField] private long _writeTime;
        [SerializeField] private bool _dirty;
        [SerializeField] private string _selected;
        private Node[] _nodes;
        private Node _current;
        private BattleTagTree _tree;
        private SearchField _search;
        private string _error;
        private readonly EditorColumns _columns = new();

        [MenuItem("MOBA/战斗标签编辑器")]
        internal static void Open() => GetWindow<BattleTagEditorWindow>("战斗标签编辑器");

        // 避免 Unity 内联序列化递归的 Children 数组，保留脚本重载前尚未保存的说明。
        public void OnBeforeSerialize()
        {
            if (!_dirty)
            {
                _draft = null;
                return;
            }
            using var stream = new MemoryStream();
            new DataContractJsonSerializer(typeof(BattleTagDictionary)).WriteObject(stream, _data);
            _draft = stream.ToArray();
        }

        public void OnAfterDeserialize()
        {
            if (!_dirty || _draft == null)
            {
                return;
            }
            using var stream = new MemoryStream(_draft);
            _data = (BattleTagDictionary)new DataContractJsonSerializer(typeof(BattleTagDictionary)).ReadObject(stream);
        }

        private void OnEnable()
        {
            minSize = new Vector2(990, 450);
            saveChangesMessage = "是否保存战斗标签并重新编译？";
            _search = new SearchField();
            _search.downOrUpArrowKeyPressed += () => _tree.SetFocusAndEnsureSelectedItem();
            if (_dirty)
            {
                hasUnsavedChanges = true;
                Rebuild(_data, _data.Build(draft: true), _selected);
            }
            else
            {
                Load();
            }
        }

        private void Load()
        {
            try
            {
                long time = File.GetLastWriteTimeUtc(FilePath).Ticks;
                var data = Store.Read(FilePath);
                Rebuild(data, data.Build(), _selected);
                _writeTime = time;
                _dirty = hasUnsavedChanges = false;
            }
            catch (Exception ex)
            {
                _error = ex.Message;
            }
        }

        private void Rebuild(BattleTagDictionary data, Node[] nodes, string selection)
        {
            _data = data;
            _nodes = nodes;
            _tree = new BattleTagTree(nodes, SelectNode, (node, rect) => EditNode(rect, node));
            SelectNode(nodes.FirstOrDefault(n => n.Name == selection) ?? nodes[0]);
            _tree.Reveal(_current);
            _error = null;
            Repaint();
        }

        private void SelectNode(Node node)
        {
            _current = node;
            _selected = node.Name;
            _columns.ResetInspector();
            EditorGUIUtility.editingTextField = false;
        }

        private Node ParentOf(Node node) => node.Parent == 0 ? null : _nodes[node.Parent - 1];

        private Entry[] ChildrenOf(Node parent) => parent == null ? _data.Tags : parent.Definition.Children ?? Array.Empty<Entry>();

        private void Change(Node parent, Entry[] children, string selection)
        {
            // 只复制从修改位置到根的分支，校验失败时保留原草稿。
            while (parent != null)
            {
                var old = parent.Definition;
                var updated = new Entry
                {
                    Name = old.Name,
                    DisplayName = old.DisplayName,
                    Description = old.Description,
                    Children = children.Length == 0 ? null : children
                };
                parent = ParentOf(parent);
                children = ChildrenOf(parent).Select(t => t == old ? updated : t).ToArray();
            }
            var next = new BattleTagDictionary { Tags = children };
            Rebuild(next, next.Build(draft: true), selection);
            _dirty = hasUnsavedChanges = true;
        }

        private void EditNode(Rect anchor, Node parent, Node existing = null)
        {
            string prefix = parent == null ? "" : parent.Name + ".";
            UnityEditor.PopupWindow.Show(anchor, new BattleTagForm(prefix, existing, entry =>
            {
                var siblings = ChildrenOf(parent);
                entry.Children = existing?.Definition.Children;
                var entries = existing == null ? siblings.Append(entry) : siblings.Select(t => t == existing.Definition ? entry : t);
                Change(parent, entries.ToArray(), prefix + entry.Name);
            }));
        }

        private void Delete(Node node)
        {
            if (!EditorUtility.DisplayDialog("删除标签", $"{node.Name}\n保存后将从词典中移除。", "删除", "取消"))
            {
                return;
            }
            try
            {
                var parent = ParentOf(node);
                Change(parent, ChildrenOf(parent).Where(t => t != node.Definition).ToArray(), parent?.Name);
            }
            catch (Exception ex)
            {
                EditorUtility.DisplayDialog("无法删除标签", ex.Message, "确定");
            }
            GUIUtility.ExitGUI();
        }

        public override void SaveChanges()
        {
            try
            {
                if (_writeTime != File.GetLastWriteTimeUtc(FilePath).Ticks)
                {
                    throw new IOException("标签词典在外部已修改，请重新加载。");
                }
                Store.Save(_data, Root);
                _writeTime = File.GetLastWriteTimeUtc(FilePath).Ticks;
                _dirty = hasUnsavedChanges = false;
                base.SaveChanges();
                // 词典位于 Assets 外，避免 Unity 复用旧的生成结果。
                CompilationPipeline.RequestScriptCompilation(RequestScriptCompilationOptions.CleanBuildCache);
            }
            catch (Exception ex)
            {
                EditorUtility.DisplayDialog("无法保存标签", ex.Message, "确定");
            }
        }

        private void OnGUI()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                if (GUILayout.Button("定位 JSON", EditorStyles.toolbarButton))
                {
                    EditorUtility.RevealInFinder(FilePath);
                }
                if (GUILayout.Button("重新加载", EditorStyles.toolbarButton)
                    && (!_dirty || EditorUtility.DisplayDialog("重新加载", "放弃所有未保存的修改？", "重新加载", "取消")))
                {
                    Load();
                    GUIUtility.ExitGUI();
                }
                using (new EditorGUI.DisabledScope(_dirty))
                    if (GUILayout.Button("重新编译", EditorStyles.toolbarButton))
                    {
                        CompilationPipeline.RequestScriptCompilation(RequestScriptCompilationOptions.CleanBuildCache);
                    }
                GUILayout.FlexibleSpace();
                GUILayout.Label(_dirty ? "有未保存的修改" : "BattleTags.json", EditorStyles.miniLabel);
                using (new EditorGUI.DisabledScope(!_dirty))
                    if (GUILayout.Button("保存并编译", EditorStyles.toolbarButton))
                    {
                        SaveChanges();
                    }
            }
            if (_error != null)
            {
                EditorGUILayout.HelpBox(_error, MessageType.Error);
            }
            if (_tree == null)
            {
                return;
            }
            var missing = _nodes.FirstOrDefault(n => string.IsNullOrWhiteSpace(n.Definition.Description));
            if (missing != null && GUILayout.Button($"请补充 {missing.Name} 的说明    ·    点击定位", EditorStyles.helpBox))
            {
                SelectNode(missing);
                _tree.Reveal(missing);
                GUIUtility.ExitGUI();
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                _columns.List(position.width, "标签 ID", DrawList);
                using (new EditorGUILayout.VerticalScope(GUILayout.ExpandWidth(true))) DrawTree();
                _columns.Inspector(position.width, () => DrawDetails(_current));
            }
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                GUILayout.Label($"{_nodes.Length} 个标签", EditorStyles.miniLabel);
                GUILayout.FlexibleSpace();
                GUILayout.Label("保存会重新编译 Unity 脚本，服务端需单独编译。", EditorStyles.miniLabel);
            }
        }

        private void DrawList()
        {
            foreach (var node in _nodes)
            {
                string title = node.Definition.Title;
                if (!_columns.Item($"{node.Id}   {title}\n{node.Name}", node == _current, node.Name + "\n" + node.Definition.Description)) continue;
                SelectNode(node);
                _tree.Reveal(node);
                GUIUtility.ExitGUI();
            }
        }

        private void PathButton(string label, Node parent, Node existing = null)
        {
            var area = GUILayoutUtility.GetRect(new GUIContent(label), GUI.skin.button, GUILayout.Height(23), GUILayout.ExpandWidth(true));
            if (GUI.Button(area, label))
            {
                EditNode(area, parent, existing);
            }
        }

        private void DrawTree()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                PathButton("＋ 新建根节点", null);
                if (GUILayout.Button("全部展开", GUILayout.Height(23)))
                {
                    _tree.ExpandAll();
                }
                if (GUILayout.Button("全部折叠", GUILayout.Height(23)))
                {
                    _tree.CollapseAll();
                }
            }
            var rect = EditorGUILayout.GetControlRect(false, 20);
            _tree.searchString = _search.OnGUI(rect, _tree.searchString);
            if (!_tree.hasSearch && Event.current.type == EventType.Repaint)
            {
                GUI.Label(new Rect(rect.x + 18, rect.y, rect.width - 38, 18), "搜索路径、显示名称或说明", EditorStyles.centeredGreyMiniLabel);
            }
            var area = GUILayoutUtility.GetRect(0, 0, GUILayout.ExpandHeight(true), GUILayout.ExpandWidth(true));
            _tree.OnGUI(area);
            if (_tree.hasSearch && _tree.GetRows().Count == 0)
            {
                GUI.Label(area, "找不到匹配的标签", EditorStyles.centeredGreyMiniLabel);
            }
        }

        private static void CopyRow(string label, string value)
        {
            using var line = new EditorGUILayout.HorizontalScope();
            GUILayout.Label(label, EditorStyles.miniBoldLabel, GUILayout.Width(58));
            EditorGUILayout.LabelField(value, EditorStyles.wordWrappedLabel);
            if (GUILayout.Button("复制", EditorStyles.miniButton, GUILayout.Width(44)))
            {
                EditorGUIUtility.systemCopyBuffer = value;
            }
        }

        private void DrawDetails(Node node)
        {
            var entry = node.Definition;
            using (new EditorGUILayout.HorizontalScope())
            {
                if (node.Parent != 0 && GUILayout.Button(new GUIContent("上一级", _nodes[node.Parent - 1].Name),
                        EditorStyles.miniButton, GUILayout.Width(54)))
                {
                    SelectNode(_nodes[node.Parent - 1]);
                    _tree.Reveal(_current);
                    GUIUtility.ExitGUI();
                }
                GUILayout.Label(entry.Name, new GUIStyle(EditorStyles.boldLabel) { fontSize = 17 }, GUILayout.Height(26), GUILayout.MinWidth(80));
            }
            CopyRow("标签 ID", node.Id.ToString());
            CopyRow("完整路径", node.Name);
            CopyRow("C# 成员", "BattleTags." + node.Name.Replace('.', '_'));
            EditorGUILayout.Space(8);
            EditorGUI.BeginChangeCheck();
            entry.DisplayName = EditorGUILayout.TextField("显示名称", entry.DisplayName ?? "");
            EditorGUILayout.Space(6);
            EditorGUILayout.LabelField("详细说明", EditorStyles.boldLabel);
            var style = new GUIStyle(EditorStyles.textArea) { wordWrap = true };
            entry.Description = EditorGUILayout.TextArea(entry.Description, style, GUILayout.MinHeight(110));
            if (EditorGUI.EndChangeCheck())
            {
                _dirty = hasUnsavedChanges = true;
            }
            EditorGUILayout.Space(8);
            using (new EditorGUILayout.HorizontalScope())
            {
                PathButton("＋ 添加子标签", node);
                PathButton("修改本级名称", ParentOf(node), node);
                bool hasChildren = node.Last > node.Id;
                using var disabled = new EditorGUI.DisabledScope(hasChildren);
                var delete = new GUIContent("删除", hasChildren ? "请先删除下级标签。" : "删除当前标签");
                if (GUILayout.Button(delete, GUILayout.Width(56), GUILayout.Height(23)))
                {
                    Delete(node);
                }
            }
        }
    }
}
