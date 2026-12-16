namespace FixedTick
{
    /// <summary>单个逻辑帧的不可变上下文。重放时可独立构造，无需修改正在运行的时钟。</summary>
    public readonly struct FixedFrameContext
    {
        public FixedFrameContext(ulong frameID, int frameRate)
        {
            FixedFrameMath.ValidateFrameRate(frameRate);
            FrameID = frameID;
            FrameRate = frameRate;
        }

        public ulong FrameID { get; }
        public int FrameRate { get; }
    }
}
