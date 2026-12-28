using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.IMGUI.Controls;
using UnityEngine;
using Node = Moba.Tags.BattleTagDictionary.Node;

namespace Moba.Editor
{
    internal sealed class BattleTagTree : TreeView
    {
        private readonly Node[] _nodes;
        private readonly Action<Node> _select;
        private readonly Action<Node, Rect> _addChild;

        internal BattleTagTree(Node[] nodes, Action<Node> select, Action<Node, Rect> addChild) : base(new TreeViewState())
        {
            _nodes = nodes;
            _select = select;
            _addChild = addChild;
            rowHeight = 26;
            showBorder = true;
            showAlternatingRowBackgrounds = true;
            Reload();
            ExpandAll();
        }

        protected override TreeViewItem BuildRoot()
        {
            var root = new TreeViewItem(0, -1, "");
            var items = _nodes.Select(n => new TreeViewItem(n.Id, n.Name.Count(c => c == '.'), n.Name)).ToList();
            SetupParentsAndChildrenFromDepths(root, items);
            return root;
        }

        protected override bool DoesItemMatchSearch(TreeViewItem item, string search)
        {
            var node = _nodes[item.id - 1];
            return node.Name.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0
                || node.Definition.Title.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0
                || node.Definition.Description.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        protected override void SelectionChanged(IList<int> ids)
        {
            if (ids.Count == 1)
            {
                _select(_nodes[ids[0] - 1]);
            }
        }

        protected override bool CanMultiSelect(TreeViewItem item) => false;

        internal void Reveal(Node node)
        {
            searchString = "";
            SetSelection(new[] { (int)node.Id }, TreeViewSelectionOptions.RevealAndFrame);
        }

        protected override void RowGUI(RowGUIArgs args)
        {
            var node = _nodes[args.item.id - 1];
            var row = args.rowRect;
            float left = row.x + GetContentIndent(args.item);
            var add = new Rect(row.xMax - 25, row.y + 3, 22, 20);
            string name = node.Definition.Name;
            var entry = node.Definition;
            bool missing = string.IsNullOrWhiteSpace(entry.Description);
            string title = missing ? "待补说明" : entry.DisplayName ?? "";
            var label = new Rect(left, row.y, Mathf.Max(0, add.x - left - 6), row.height);
            var textStyle = args.item.hasChildren ? EditorStyles.boldLabel : EditorStyles.label;
            string tip = node.Name + "\n" + entry.Description;
            if (hasSearch)
            {
                float y = row.center.y;
                GUI.Label(new Rect(left, y - 18, label.width, 19), new GUIContent(name + "   " + title, tip), textStyle);
                GUI.Label(new Rect(left, y, label.width, 18), new GUIContent(node.Name, tip), EditorStyles.miniLabel);
            }
            else
            {
                float width = Mathf.Min(label.width * 0.42f, EditorStyles.miniLabel.CalcSize(new GUIContent(title)).x + 5);
                var note = new Rect(label.xMax - width, row.y + 3, width, 20);
                label.xMax = note.x - 3;
                GUI.Label(label, new GUIContent(name, tip), textStyle);
                GUI.Label(note, new GUIContent(title, tip), EditorStyles.miniLabel);
            }
            if (GUI.Button(add, new GUIContent("+", "在 " + node.Name + " 下新建标签"), EditorStyles.miniButton))
            {
                _addChild(node, add);
            }
        }

        protected override float GetCustomRowHeight(int row, TreeViewItem item) => hasSearch ? 40 : 26;
    }
}
