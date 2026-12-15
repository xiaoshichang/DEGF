using DE.Share.Entities;
using DE.Server.Entities;
using Demo.Share.Data;

namespace Demo;


public partial class ServerAvatarBasicInfoComponent : ServerEntityComponent
{
    [EntityProperty(EntityPropertyFlag.ClientServer | EntityPropertyFlag.AllClients | EntityPropertyFlag.Persistent)]
    private string __Name = null!;

    [EntityProperty(EntityPropertyFlag.ClientServer | EntityPropertyFlag.AllClients | EntityPropertyFlag.Persistent)]
    private int __CharacterID;

    /// <summary>准备基础身份默认值，迁移快照随后覆盖；名字和角色编号通过属性同步广播。</summary>
    protected override void PreInitialize()
    {
        base.PreInitialize();
        __Name = string.Empty;
        __CharacterID = CharacterIds.Warrior;
    }

    /// <summary>为新创建的角色补全显示名称；已恢复的名字保持不变。</summary>
    protected override void PostInitialize()
    {
        base.PostInitialize();
        if (string.IsNullOrWhiteSpace(Name))
        {
            Name = "Player-" + OwnerEntity.Guid.ToString("N").Substring(0, 6);
        }
    }
}
