using Moba.Battle;

namespace Moba;

/// <summary>维护本局的主控关系，使输入队列和玩家绑定具有相同的生命周期。</summary>
public sealed class ServerBattlePlayers
{
    private readonly ServerBattle _owner;
    private readonly BattlePlayerBindings _players = new();

    internal ServerBattlePlayers(ServerBattle owner)
    {
        _owner = owner;
    }

    /// <summary>开局尚未发布 CurrentBattle，按冻结席位从本房间成员表取真人，AI 没有主控绑定。</summary>
    internal void Init(ServerMOBASpace room, IReadOnlyList<HeroInitData> heroes)
    {
        foreach (var hero in heroes)
        {
            if (!hero.Seat.IsAI)
            {
                Bind((ServerMOBAAvatar)room.AvatarManageCmpt.Avatars[hero.Seat.AvatarId], hero.EntityId);
            }
        }
    }

    /// <summary>只允许当前房间成员与本局已分配的实体编号建立主控关系。</summary>
    public void BindPlayer(ServerMOBAAvatar avatar, BattleEntityId entityId)
    {
        if (!_owner.IsMember(avatar))
        {
            throw new InvalidOperationException("The Avatar is not a member of this battle's room.");
        }
        if (!_owner.EntityIds.IsAllocated(entityId))
        {
            throw new ArgumentOutOfRangeException(nameof(entityId), "The entity ID has not been allocated in this battle.");
        }
        Bind(avatar, entityId);
    }

    private void Bind(ServerMOBAAvatar avatar, BattleEntityId entityId)
    {
        _players.Bind(avatar.Guid, entityId);
        try
        {
            _owner.Input.AddPlayer(avatar, entityId);
        }
        catch
        {
            _players.Unbind(avatar.Guid);
            throw;
        }
    }

    /// <summary>从已认证的 RPC 所属 Avatar 解析执行者，拒绝其他房间和旧局的输入。</summary>
    public bool TryGetControlledEntityId(Guid battleId, ServerMOBAAvatar avatar, out BattleEntityId entityId)
    {
        entityId = default;
        return battleId == _owner.BattleId && _owner.IsMember(avatar) && _players.TryGetEntityId(avatar.Guid, out entityId);
    }

    public bool TryGetAvatarId(BattleEntityId entityId, out Guid avatarId) => _players.TryGetAvatarId(entityId, out avatarId);

    public bool UnbindPlayer(Guid avatarId)
    {
        if (!_players.Unbind(avatarId))
        {
            return false;
        }
        _owner.Input.RemovePlayer(avatarId);
        return true;
    }

    internal void UnInit() => _players.Clear();
}
