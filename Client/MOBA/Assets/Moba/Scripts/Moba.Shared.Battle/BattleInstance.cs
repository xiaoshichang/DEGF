using System;
using System.Collections.Generic;
using Collision2D;
using FixedTick;

namespace Moba.Battle
{
    /// <summary>双端共享的单局逻辑状态。驱动层决定何时推进，每次调用只执行一个固定步长。</summary>
    public sealed class BattleInstance
    {
        public const int FrameRate = 30;
        private CollisionWorld2D _collisionWorld;

        public IReadOnlyList<BattleSeat> Lineup { get; private set; } = Array.Empty<BattleSeat>();

        public bool IsInitialized => _collisionWorld != null;

        /// <summary>每场战斗独占一个碰撞世界，局内系统在逻辑帧内显式更新和查询。</summary>
        public ICollisionWorld2D CollisionWorld => _collisionWorld;

        /// <summary>本局最近完成的逻辑帧，首帧执行前为零。</summary>
        public ulong CurrentFrameID { get; private set; }

        /// <summary>由双端驱动在开局时调用，建立本局碰撞世界，首个逻辑步从第 1 帧开始。</summary>
        public void Init(IReadOnlyList<BattleSeat> lineup = null)
        {
            if (IsInitialized)
            {
                throw new InvalidOperationException("The battle is already initialized.");
            }
            _collisionWorld = new CollisionWorld2D();
            Lineup = lineup ?? Array.Empty<BattleSeat>();
            CurrentFrameID = 0;
        }

        public void FixedTick(in FixedFrameContext context)
        {
            if (!IsInitialized)
            {
                throw new InvalidOperationException("The battle must be initialized before advancing a frame.");
            }
            if (context.FrameRate != FrameRate || context.FrameID != checked(CurrentFrameID + 1))
            {
                throw new InvalidOperationException(
                    $"Cannot advance battle from frame {CurrentFrameID} at {FrameRate} Hz to frame {context.FrameID} at {context.FrameRate} Hz.");
            }

            // 后续在此执行局内系统，全部完成后再提交本帧帧号。
            CurrentFrameID = context.FrameID;
        }

        /// <summary>结束本局，撤销碰撞世界并使旧句柄失效。允许重复清理，保留最终帧号供驱动层记录。</summary>
        public void UnInit()
        {
            _collisionWorld?.UnInit();
            _collisionWorld = null;
            Lineup = Array.Empty<BattleSeat>();
        }
    }
}
