using System;
using System.IO;
using Moba.Battle;
using Moba.Share.Data;
using UnityEditor;
using UnityEngine;

namespace Moba.Editor
{
    /// <summary>在编辑器内直接读取权威轨迹，不创建联机对局或预测实体。</summary>
    public sealed class BattleReplayWindow : EditorWindow
    {
        private BattleReplayFile _file;
        private BattleFrameState _state;
        private BattleConfig _config;
        private Texture2D _map;
        private int _step, _slot;
        private string _error, _events;
        private bool _playing;
        private double _clock, _fraction;
        private int _speed = 2;
        private static readonly float[] Speeds = { .25f, .5f, 1, 2, 4 };
        private static readonly string[] Labels = { "¼×", "½×", "1×", "2×", "4×" };
        private Vector2 _scroll;

        [MenuItem("MOBA/战斗回放")]
        private static void ShowReplay()
        {
            var window = GetWindow<BattleReplayWindow>("战斗回放");
            window.minSize = new Vector2(780, 500);
        }

        private void Open()
        {
            string path = EditorUtility.OpenFilePanelWithFilters("选择录像或测试场景", "", new[] { "录像和场景", "json" });
            if (path.Length == 0)
            {
                return;
            }
            CloseFile();
            try
            {
                _config = new BattleConfig(HeroEditorWindow.DataRoot);
                using var lane = File.OpenRead(LaneBaker.Folder + "Lane.bytes");
                var map = BattleNavigationMap.Read(lane);
                _file = BattleReplayFile.Open(path, _config.Definitions, map);
                _map = LanePreview.CreateTexture(map);
                _error = null;
                Seek(0);
            }
            catch (Exception ex)
            {
                CloseFile();
                _error = ex.Message;
            }
        }

        private void Seek(int step)
        {
            try
            {
                _step = Mathf.Clamp(step, 0, _file.Count);
                _state = _file.Seek(_step);
                _error = null;
                var log = new System.Text.StringBuilder();
                foreach (var entry in _file.Read(_step).Operations)
                {
                    string detail = entry.Kind.ToString();
                    if (entry.Kind == ReplayOperationKind.Command)
                    {
                        BattleCommandCodec.Decode(entry.Input, out var command);
                        detail = $"#{entry.Input.CommandSeq} {command.Type} {entry.Result}";
                        if (command.Type == BattleCommandType.MoveDirection)
                        {
                            detail += $" ({command.Movement.DirectionX}, {command.Movement.DirectionY})";
                        }
                        else
                        {
                            detail += $" {command.Slot} {command.Target.Kind} {command.Target.EntityId.Value}";
                        }
                    }
                    else if (entry.Kind == ReplayOperationKind.Change)
                    {
                        var change = entry.Change;
                        detail = change.Handle == 0 ? $"{change.Kind} {change.Amount}" : $"{change.Kind} #{change.Handle}";
                        if (change.Kind == BattleChangeKind.Add || change.Kind == BattleChangeKind.Update)
                        {
                            detail += $" {change.Modifier.Attribute} {change.Modifier.Operation} {change.Modifier.Magnitude}";
                        }
                    }
                    log.AppendLine($"实体 {entry.Entity.Value}  {detail}");
                }
                for (int i = 0; i < _state.Events.Length; i++)
                {
                    var item = _state.Events[i];
                    log.AppendLine($"事件 #{i}  {item.Type}  {item.Source.Value} → {item.Target.Value}  {item.Amount}");
                }
                _events = log.Length == 0 ? "本步无输入或事件" : log.ToString();
                if (_step == _file.Count)
                {
                    _playing = false;
                }
            }
            catch (Exception ex)
            {
                _playing = false;
                _error = ex.Message;
            }
            Repaint();
        }

        private void Update()
        {
            if (!_playing)
            {
                return;
            }
            double now = EditorApplication.timeSinceStartup;
            _fraction += (now - _clock) * Speeds[_speed] * BattleInstance.FrameRate;
            _clock = now;
            int count = (int)_fraction;
            if (count <= 0)
            {
                return;
            }
            _fraction -= count;
            Seek(_step + count);
        }

        private void OnGUI()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                if (GUILayout.Button("打开录像或场景", EditorStyles.toolbarButton))
                {
                    Open();
                }
                if (_file != null)
                {
                    if (GUILayout.Button("上一步", EditorStyles.toolbarButton))
                    {
                        _playing = false;
                        Seek(_step - 1);
                    }
                    if (GUILayout.Button(_playing ? "暂停" : "播放", EditorStyles.toolbarButton))
                    {
                        if (_step == _file.Count)
                        {
                            Seek(0);
                        }
                        _playing = !_playing && _error == null && _step < _file.Count;
                        _clock = EditorApplication.timeSinceStartup;
                        _fraction = 0;
                    }
                    if (GUILayout.Button("下一步", EditorStyles.toolbarButton))
                    {
                        _playing = false;
                        Seek(_step + 1);
                    }
                    _speed = EditorGUILayout.Popup(_speed, Labels, EditorStyles.toolbarPopup, GUILayout.Width(65));
                    GUILayout.FlexibleSpace();
                    GUILayout.Label($"{_step / (double)BattleInstance.FrameRate:F3} s    {_step} / {_file.Count}");
                }
            }
            if (_error != null)
            {
                EditorGUILayout.HelpBox(_error, MessageType.Error);
            }
            if (_file == null || _state == null)
            {
                return;
            }
            int step = EditorGUILayout.IntSlider("逻辑步", _step, 0, _file.Count);
            if (step != _step)
            {
                _playing = false;
                Seek(step);
            }
            using var row = new EditorGUILayout.HorizontalScope();
            float size = Mathf.Min(position.width - 330, position.height - 70);
            var rect = GUILayoutUtility.GetRect(size, size, GUILayout.Width(size), GUILayout.Height(size));
            GUI.DrawTexture(rect, _map);
            for (int i = 0; i < _state.Heroes.Length; ++i)
            {
                var hero = _file.Init.Heroes[i];
                var sample = _state.Heroes[i];
                var p = sample.Position;
                float x = rect.center.x + size * p.X.ToFloat() / (2 * BattleNavigationMap.HalfExtent);
                float y = rect.center.y - size * p.Y.ToFloat() / (2 * BattleNavigationMap.HalfExtent);
                var marker = new Rect(x - 10, y - 10, 20, 20);
                EditorGUI.DrawRect(marker, hero.Seat.TeamId == 1 ? new Color(.08f, .26f, .62f) : new Color(.66f, .13f, .08f));
                if (GUI.Button(marker, (i + 1).ToString(), EditorStyles.whiteBoldLabel))
                {
                    _slot = i;
                }
            }
            using var column = new EditorGUILayout.VerticalScope();
            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            for (int i = 0; i < _state.Heroes.Length; ++i)
            {
                var sample = _state.Heroes[i];
                string name = _config.Heroes[_file.Init.Heroes[i].Seat.HeroId].Title;
                if (GUILayout.Toggle(_slot == i, $"{i + 1}  {name}     HP {sample.Health}/{sample.MaxHealth}     {sample.Movement.Control}",
                        EditorStyles.miniButton))
                {
                    _slot = i;
                }
            }
            var selected = _state.Heroes[_slot];
            var a = selected.Attributes;
            EditorGUILayout.Space();
            GUILayout.Label($"实体 {_file.Init.Heroes[_slot].EntityId.Value}     位置 {selected.Position}");
            GUILayout.Label($"法力 {a.Mana}/{a.MaxMana}    攻击 {a.AttackDamage}    护甲 {a.Armor}    魔抗 {a.MagicResist}");
            GUILayout.Label($"移速 {a.MoveSpeed}    射程 {a.AttackRange}    动画 {selected.CurrentAnimation.Type}");
            GUILayout.Label("当前步操作", EditorStyles.boldLabel);
            GUILayout.Label(_events, EditorStyles.wordWrappedLabel);
            GUILayout.Label("操作时间轴", EditorStyles.boldLabel);
            int index = 0;
            var steps = _file.OperationSteps;
            int end = steps.Count;
            while (index < end)
            {
                int mid = (index + end) / 2;
                if (steps[mid] < _step)
                {
                    index = mid + 1;
                }
                else
                {
                    end = mid;
                }
            }
            for (int i = Math.Max(0, index - 3); i < Math.Min(steps.Count, index + 4); ++i)
            {
                int t = steps[i];
                if (GUILayout.Button($"{t / (double)BattleInstance.FrameRate:F3} s    第 {t} 步", EditorStyles.miniButton))
                {
                    _playing = false;
                    Seek(t);
                }
            }
            EditorGUILayout.EndScrollView();
        }

        private void CloseFile()
        {
            _playing = false;
            _file?.Dispose();
            _file = null;
            _state = null;
            if (_map != null)
            {
                DestroyImmediate(_map);
            }
        }

        private void OnDisable() => CloseFile();
    }
}
