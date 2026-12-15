namespace FixedTick
{
    /// <summary>单个逻辑帧的不可变上下文。重放时可独立构造，无需修改正在运行的时钟。</summary>
    public readonly struct FixedTickContext
    {
        public FixedTickContext(ulong tick, int tickRate)
        {
            FixedTickMath.ValidateTickRate(tickRate);
            Tick = tick;
            TickRate = tickRate;
        }

        public ulong Tick { get; }
        public int TickRate { get; }
    }
}
