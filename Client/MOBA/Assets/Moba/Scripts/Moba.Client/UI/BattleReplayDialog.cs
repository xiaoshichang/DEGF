using System;
using System.IO;
using System.Linq;
using Assets.Scripts.DE.Client.UI;
using Moba.Battle;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static Moba.Client.PanelLayout;
using static Moba.Client.RoomActions;

namespace Moba.Client
{
    /// <summary>只读取本地录像，编辑器和独立客户端都可直接粘贴文件路径。</summary>
    internal sealed class BattleReplayDialog
    {
        private static readonly Color Gold = new Color32(255, 219, 152, 255);
        private static readonly Color Navy = new Color32(18, 49, 72, 255);
        private readonly PanelLayout _layout;
        private readonly RectTransform _overlay;
        private readonly RectTransform _card;
        private readonly TMP_InputField _path;
        private readonly TMP_Text _status;
        private readonly string _directory;
        private string[] _files = Array.Empty<string>();
        private int _index;

        internal BattleReplayDialog(PanelLayout layout)
        {
            _layout = layout;
            var center = new Vector2(.5f, .5f);
            _overlay = Create(UIModule.Instance.DialogLayerNode.transform, "Replays", center, Vector2.zero, Vector2.zero);
            _overlay.anchorMin = Vector2.zero;
            _overlay.anchorMax = Vector2.one;
            Fill(_overlay, new Color32(2, 10, 18, 200)).raycastTarget = true;
            var actions = _overlay.gameObject.AddComponent<UIActionSet>();
            _card = Create(_overlay, "Recordings", center, Vector2.zero, new(920, 480));
            layout.Changed += Align;
            Align();
            Fill(_card, new Color32(10, 27, 45, 255));

            RectTransform Row(string name, float x, float y, float width, float height = 64)
                => Create(_card, name, center, new(x, y), new(width, height));
            Button Button(string label, float x, float y, float width)
                => layout.ButtonLabel(Row(label, x, y, width), label, Navy, Color.white);

            Fill(Row("Accent", 0, 237, 920, 6), Gold);
            layout.Label(Row("Title", 0, 172, 820), "BATTLE REPLAYS", 34, Gold);
            _directory = Environment.GetEnvironmentVariable("MOBA_REPLAY_DIR");
            if (string.IsNullOrWhiteSpace(_directory))
            {
                _directory = Path.Combine(Application.persistentDataPath, "Replays");
            }
            var folder = layout.Label(Row("Folder", 0, 100, 820), _directory, 20, Color.white);
            folder.richText = false;
            folder.overflowMode = TextOverflowModes.Ellipsis;

            _path = UnityEngine.Object.Instantiate(layout.Find<TMP_InputField>("LoginAddress"), _card, false);
            var rect = (RectTransform)_path.transform;
            rect.pivot = center;
            Place(rect, center, new(0, 22));
            _path.name = "Recording path";
            _path.text = "";
            _path.richText = false;
            _path.keyboardType = TouchScreenKeyboardType.Default;
            ((TMP_Text)_path.placeholder).text = "Paste a replay or scenario .json path";
            _status = layout.Label(Row("Selection", 0, -63, 820, 80), "", 21, Gold);
            _status.richText = false;
            _status.overflowMode = TextOverflowModes.Ellipsis;
            _path.onValueChanged.AddListener(_ => _status.text = "");
            var previous = Button("<", -360, 22, 96);
            var next = Button(">", 360, 22, 96);
            previous.onClick.AddListener(() => Select(_index - 1));
            next.onClick.AddListener(() => Select(_index + 1));
            actions.Bind(Game.Input.Cancel, Button("BACK", -322, -163, 170), Close);
#if UNITY_EDITOR
            Button("BROWSE", -115, -163, 190).onClick.AddListener(() =>
            {
                var cases = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../Server/MOBA/Moba.Battle.Tests/Cases"));
                var path = UnityEditor.EditorUtility.OpenFilePanelWithFilters("Open battle replay",
                    Directory.Exists(cases) ? cases : _directory, new[] { "Battle replays and cases", "json" });
                if (path.Length == 0)
                {
                    return;
                }
                _path.text = path;
                _status.text = Path.GetFileName(path);
            });
#endif
            Button("REFRESH", 105, -163, 190).onClick.AddListener(Refresh);
            var play = layout.ButtonLabel(Row("Play", 322, -163, 170), "PLAY", Gold, Navy);
            play.onClick.AddListener(Play);
            Refresh();

            void Refresh()
            {
                try
                {
                    _files = Directory.Exists(_directory)
                        ? new DirectoryInfo(_directory).GetFiles().Where(f => IsRecording(f.Name)).OrderByDescending(f => f.LastWriteTimeUtc)
                            .Select(f => f.FullName).ToArray()
                        : Array.Empty<string>();
                    if (_files.Length > 0)
                    {
                        Select(0);
                    }
                    else
                    {
                        _status.text = "No recordings in this folder. Enter a file path above.";
                    }
                }
                catch (Exception error)
                {
                    _files = Array.Empty<string>();
                    _status.text = error.Message;
                }
                previous.interactable = next.interactable = _files.Length > 1;
            }
        }

        private void Align()
        {
            _card.localScale = _layout.Body.localScale;
            _card.anchoredPosition = _layout.Body.anchoredPosition;
        }

        private void Select(int index)
        {
            _index = (index + _files.Length) % _files.Length;
            _path.text = _files[_index];
            _status.text = $"{_index + 1} / {_files.Length}    {Path.GetFileName(_path.text)}";
        }

        private static bool IsRecording(string path) => path.EndsWith(".json", StringComparison.OrdinalIgnoreCase);

        private void Play()
        {
            try
            {
                string path = _path.text.Trim().Trim('"');
                if (!BattleCase.TryParsePath(path, out _, out _))
                {
                    throw new InvalidDataException("Select a .json replay or scenario.");
                }
                Game.StartReplay(path);
            }
            catch (Exception error)
            {
                if (_overlay.gameObject.activeSelf)
                {
                    _status.text = error.Message;
                }
                else
                {
                    _layout.Status.text = error.Message;
                }
            }
        }

        internal void Close()
        {
            if (_overlay == null)
            {
                return;
            }
            _layout.Changed -= Align;
            _overlay.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(_overlay.gameObject);
        }
    }
}
