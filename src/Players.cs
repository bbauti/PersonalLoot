using System.Collections.Generic;
using RoR2;
using UnityEngine.Networking;

namespace PersonalLoot
{
    internal static class Players
    {
        /// <summary>The player behind a body, or null for enemies and allies.</summary>
        public static PlayerCharacterMasterController Of(CharacterBody body)
        {
            CharacterMaster master = body ? body.master : null;
            return master ? master.playerCharacterMasterController : null;
        }

        public static PlayerCharacterMasterController Of(Interactor interactor)
        {
            return interactor ? Of(interactor.GetComponent<CharacterBody>()) : null;
        }

        public static bool IsDead(PlayerCharacterMasterController player)
        {
            return !player.master || player.master.IsDeadAndOutOfLivesServer();
        }

        public static bool IsLocal(NetworkInstanceId playerId)
        {
            foreach (NetworkUser user in NetworkUser.readOnlyLocalPlayersList)
            {
                if (user && user.masterController && user.masterController.netId == playerId)
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>The first player on this machine, or null.</summary>
        public static PlayerCharacterMasterController Local()
        {
            return NetworkUser.readOnlyLocalPlayersList.Count > 0 ? NetworkUser.readOnlyLocalPlayersList[0].masterController : null;
        }

        public static NetworkConnection ConnectionOf(PlayerCharacterMasterController player)
        {
            NetworkUser user = player ? player.networkUser : null;
            return user ? user.connectionToClient : null;
        }

        public static List<PlayerCharacterMasterController> Connected()
        {
            var players = new List<PlayerCharacterMasterController>();
            foreach (PlayerCharacterMasterController player in PlayerCharacterMasterController.instances)
            {
                if (player && player.isConnected && player.master)
                {
                    players.Add(player);
                }
            }
            return players;
        }
    }
}
