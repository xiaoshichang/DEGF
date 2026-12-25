using System;
using FixedNumerics;

namespace Moba.Battle
{
    [Flags]
    public enum BattleTerrain : byte
    {
        Ground = 0,
        Lane = 1,
        Base = 2,
        Wall = 4
    }

    /// <summary>地图逻辑坐标以原点为中心，单位为米。客户端和服务器共享烘焙面。</summary>
    public sealed partial class BattleNavigationMap
    {
        public const int HalfExtent = 100;
        public const int Precision = (int)FixedPoint.Scale;
        private const uint Magic = 0x56414E4D;
        public FixedPoint Radius { get; }
    }
}
