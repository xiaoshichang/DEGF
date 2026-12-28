using System;
using Moba.Battle;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static Moba.Client.PanelLayout;

namespace Moba.Client
{
    internal sealed class BattleReplayBar
    {
        private readonly ClientBattleReplay _replay;
        private readonly Slider _timeline;
        private readonly TMP_Text _play;
        private readonly TMP_Text _time;
        private int _step = -1;

        internal BattleReplayBar(PanelLayout layout, ClientBattleReplay replay, Action<int> observe)
        {
            _replay = replay;
            var center = new Vector2(.5f, .5f);
            var navy = new Color32(18, 49, 72, 255);
            var gold = new Color32(255, 219, 152, 255);
            var bar = Create(layout.Body, "Replay", new(.5f, 0), new(0, 86), new(1100, 132));
            Fill(bar, new Color32(8, 24, 40, 238)).raycastTarget = true;

            Button Control(string text, float x, float width)
            {
                var rect = Create(bar, text, center, new(x, -19), new(width, 62));
                return layout.ButtonLabel(rect, text, navy, gold);
            }

            var play = Control("PAUSE", -465, 134);
            _play = play.GetComponentInChildren<TMP_Text>();
            play.onClick.AddListener(replay.Toggle);
            Control("-1", -344, 88).onClick.AddListener(() => replay.Seek(replay.Step - 1));
            Control("+1", -246, 88).onClick.AddListener(replay.StepForward);
            var speed = Control("1x", -143, 96);
            speed.onClick.AddListener(() =>
            {
                replay.Speed = replay.Speed == 4 ? .25f : replay.Speed * 2;
                speed.GetComponentInChildren<TMP_Text>().text = $"{replay.Speed}x";
            });
            _time = layout.Label(Create(bar, "Position", center, new(70, -19), new(312, 62)), "", 22, Color.white);
            Control("< HERO", 307, 138).onClick.AddListener(() => observe(-1));
            Control("HERO >", 459, 144).onClick.AddListener(() => observe(1));

            var track = Create(bar, "Timeline", center, new(0, 34), new(1040, 46));
            Fill(track, Color.clear).raycastTarget = true;
            Fill(Create(track, "Track", center, Vector2.zero, new(1040, 8)), navy);
            var fill = Create(track, "Elapsed", center, Vector2.zero, new(0, -38));
            Fill(fill, new Color32(63, 202, 193, 255));
            var handle = Create(track, "Cursor", center, Vector2.zero, new(16, -16));
            var knob = Fill(handle, gold);
            _timeline = track.gameObject.AddComponent<Slider>();
            _timeline.targetGraphic = knob;
            _timeline.minValue = 0;
            _timeline.maxValue = replay.Count;
            _timeline.wholeNumbers = true;
            _timeline.fillRect = fill;
            _timeline.handleRect = handle;
            _timeline.onValueChanged.AddListener(value => replay.Seek((int)value));
            Refresh();
        }

        internal void Refresh()
        {
            _play.text = _replay.Playing ? "PAUSE" : _replay.Step == _replay.Count ? "RESTART" : "PLAY";
            if (_step == _replay.Step)
            {
                return;
            }
            _step = _replay.Step;
            _timeline.SetValueWithoutNotify(_step);
            _time.SetText("{0:0.00} s  /  {1:0.00} s", (float)_step / BattleInstance.FrameRate, (float)_replay.Count / BattleInstance.FrameRate);
        }
    }
}
