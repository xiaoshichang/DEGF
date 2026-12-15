using Assets.Scripts.DE.Client.Framework;
using DE.Client.Entities;

namespace Moba.Client
{
    public sealed class MobaGameInstance : GameInstance
    {
        /// <summary>Start the entity loop and retire old spaces without an MMO loading screen.</summary>
        public override void Init()
        {
            base.Init();
            AddGameSystem(new EntityUpdateSystem());
            SpaceEntered += ReleasePreviousSpaces;
        }

        /// <summary>Detach space notifications before the framework releases entities.</summary>
        public override void UnInit()
        {
            SpaceEntered -= ReleasePreviousSpaces;
            base.UnInit();
        }

        private static void ReleasePreviousSpaces(ClientSpaceTransition transition)
        {
            foreach (var previous in transition.PreviousSpaces)
            {
                transition.PlayerAvatar.DestroyRetiredSpace(previous.Space);
            }
        }
    }
}
