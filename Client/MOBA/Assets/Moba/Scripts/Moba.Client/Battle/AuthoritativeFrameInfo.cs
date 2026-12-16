namespace Moba.Client
{
    /// <summary>成功应用一帧后的权威进度。确认号为截至该帧的累计值。</summary>
    public readonly struct AuthoritativeFrameInfo
    {
        internal AuthoritativeFrameInfo(ulong serverFrameID, long serverTimeUs, uint lastProcessedCommandSeq)
        {
            ServerFrameID = serverFrameID;
            ServerTimeUs = serverTimeUs;
            LastProcessedCommandSeq = lastProcessedCommandSeq;
        }

        public ulong ServerFrameID { get; }
        public long ServerTimeUs { get; }
        public uint LastProcessedCommandSeq { get; }
    }
}
