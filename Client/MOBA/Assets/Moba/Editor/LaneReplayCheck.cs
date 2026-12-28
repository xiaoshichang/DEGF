using System;
using System.IO;
using Moba.Battle;
using Moba.Share.Data;
using UnityEngine;

namespace Moba.Editor
{
    /// <summary>批处理重演服务器场景或录像，按顺序比较原始刻度，报告第一处差异。</summary>
    public static class LaneReplayCheck
    {
        public static void Verify()
        {
            string[] args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-laneReplay");
            if (i < 0 || i + 2 >= args.Length)
            {
                throw new ArgumentException("Expected -laneReplay <case.json> <server.trace>.");
            }
            var config = new BattleConfig(HeroEditorWindow.DataRoot);
            using var stream = File.OpenRead(LaneBaker.Folder + "Lane.bytes");
            var map = BattleNavigationMap.Read(stream);
            using var server = File.OpenText(args[i + 2]);
            int lines = 0;
            BattleNavigationTrace.Run(args[i + 1], config.Definitions, map, actual =>
            {
                string expected = server.ReadLine();
                ++lines;
                if (expected != actual)
                {
                    throw new InvalidDataException($"First difference at line {lines}. Server [{expected}] Unity [{actual}]");
                }
            });
            if (!server.EndOfStream)
            {
                throw new InvalidDataException($"Unity stopped before {server.ReadLine()}");
            }
            Debug.Log($"Lane replay matched {lines} lines for {args[i + 1]}.");
        }
    }
}
