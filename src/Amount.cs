using System.Collections.Generic;
using RoR2;
using UnityEngine;
using UnityEngine.Networking;

namespace PersonalLoot
{
    /// <summary>An item for everybody from every source is a lot of loot, so the multiplayer extras are taken back.</summary>
    internal static class Amount
    {
        private static readonly List<GameObject> spawned = new List<GameObject>();
        private static bool collecting;

        public static void Hook()
        {
            SceneDirector.onPrePopulateSceneServer += _ =>
            {
                spawned.Clear();
                // The Simulacrum has the same number of chests for any number of players.
                collecting = Drops.Active && !(Run.instance is InfiniteTowerRun);
            };
            SceneDirector.onSpawnInteractableServer += (_, spawnedObject, __) =>
            {
                if (collecting && spawnedObject && IsExtraLoot(spawnedObject))
                {
                    spawned.Add(spawnedObject);
                }
            };
            SceneDirector.onPostPopulateSceneServer += _ =>
            {
                collecting = false;
                RemoveSurplus();
                spawned.Clear();
            };
        }

        /// <summary>How many times to roll the Sacrifice drop of one kill. Zero most of the times that the drops have to be reduced.</summary>
        public static int SacrificeRolls()
        {
            return Settings.ModeOf(Source.Sacrifice) == SourceMode.Vanilla
                ? 1
                : Balance.Times(Settings.SacrificeChance.Value * Keep(Settings.ExtraSacrifice.Value), LootRoll.Rng.nextNormalizedFloat);
        }

        private static float Keep(float extraPercent)
        {
            return Balance.KeepFraction(Run.instance.participatingPlayerCount, extraPercent);
        }

        private static bool IsExtraLoot(GameObject interactable)
        {
            Source source = Settings.SourceOf(interactable);
            return source != Source.OtherChests && Settings.ModeOf(source) != SourceMode.Vanilla;
        }

        private static void RemoveSurplus()
        {
            if (spawned.Count == 0)
            {
                return;
            }
            int total = spawned.Count;
            int keep = Mathf.RoundToInt(total * Keep(Settings.ExtraChests.Value));
            while (spawned.Count > keep)
            {
                int index = LootRoll.Rng.RangeInt(0, spawned.Count);
                NetworkServer.Destroy(spawned[index]);
                spawned.RemoveAt(index);
            }
            Log.Debug($"Stage loot: kept {keep} of {total} chests, shops and shrines");
        }
    }
}
