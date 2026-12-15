using DE.Server.Entities;
using FixedTick;
using Moba.Timing;

namespace Moba;

public partial class MobaServerSpaceEntity : ServerSpaceEntity
{
    private const int TickRate = 30;
    private FixedTickScheduler? _scheduler;

    public MobaServerSpaceEntity(SpaceInitializer initializer) : base(initializer)
    {
    }

    /// <summary>空间组件准备完成后，从本空间的第一个逻辑帧开始调度。</summary>
    protected override void PostInitialize()
    {
        base.PostInitialize();
        _scheduler = new FixedTickScheduler(Guid, TickRate, OnFixedTick);
        _scheduler.Start();
    }

    /// <summary>在拆除空间组件前停止调度，兼容尚未创建调度器的初始化失败路径。</summary>
    protected override void PreUnInitialize()
    {
        _scheduler?.Stop();
        base.PreUnInitialize();
    }

    private void OnFixedTick(FixedTickContext context)
    {
        // 后续在此按帧推进本空间的权威模拟。
    }
}
