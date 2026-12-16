using FixedTick;

namespace Moba.Battle
{
    /// <summary>仅需要逐帧运行的系统实现此接口。</summary>
    public interface IBattleFixedTick
    {
        void FixedTick(in FixedFrameContext context);
    }
}
