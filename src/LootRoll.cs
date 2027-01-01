using System.Collections.Generic;
using RoR2;

namespace PersonalLoot
{
    /// <summary>Server-side rolls. They use their own generator, so the run's own rolls don't change.</summary>
    internal static class LootRoll
    {
        private static Xoroshiro128Plus rng;
        private static Run rngRun;
        private static int rngStage = -1;

        private static readonly List<PickupIndex> candidates = new List<PickupIndex>();

        public static Xoroshiro128Plus Rng
        {
            get
            {
                Run run = Run.instance;
                if (rng == null || rngRun != run || rngStage != run.stageClearCount)
                {
                    rngRun = run;
                    rngStage = run.stageClearCount;
                    rng = new Xoroshiro128Plus(run.seed ^ ((ulong)(rngStage + 1) * 0x9E3779B97F4A7C15UL));
                }
                return rng;
            }
        }

        public static UniquePickup For(UniquePickup original, PickupDropTable table, List<PickupIndex> taken)
        {
            switch (Settings.Rarity.Value)
            {
                case Rarity.SameItem:
                    return original;
                case Rarity.Independent:
                    return Independent(original, table, taken);
                default:
                    return SameRarity(original, table, taken);
            }
        }

        private static UniquePickup Independent(UniquePickup original, PickupDropTable table, List<PickupIndex> taken)
        {
            if (!table)
            {
                return SameRarity(original, table, taken);
            }
            UniquePickup rolled = table.GeneratePickup(Rng);
            for (int attempt = 0; attempt < 8 && Repeats(rolled.pickupIndex, taken); attempt++)
            {
                rolled = table.GeneratePickup(Rng);
            }
            return rolled.isValid ? original.WithPickupIndex(rolled.pickupIndex) : original;
        }

        private static UniquePickup SameRarity(UniquePickup original, PickupDropTable table, List<PickupIndex> taken)
        {
            PickupDef def = PickupCatalog.GetPickupDef(original.pickupIndex);
            // A boss item belongs to the boss that dropped it: another one of the same colour would be from a different boss.
            if (def == null || def.isBoss)
            {
                return original;
            }
            Collect(original.pickupIndex, table as BasicPickupDropTable, taken);
            if (candidates.Count == 0)
            {
                Collect(original.pickupIndex, table as BasicPickupDropTable, null);
            }
            return candidates.Count > 0 ? original.WithPickupIndex(Rng.NextElementUniform(candidates)) : original;
        }

        /// <summary>Everything of the same kind that can appear in this run. Mods add their own kinds to these groups.</summary>
        private static void Collect(PickupIndex original, BasicPickupDropTable table, List<PickupIndex> taken)
        {
            candidates.Clear();
            PickupIndex[] group = PickupTransmutationManager.GetAvailableGroupFromPickupIndex(original);
            if (group == null)
            {
                return;
            }
            foreach (PickupIndex pickup in group)
            {
                if (!Repeats(pickup, taken) && Fits(pickup, table))
                {
                    candidates.Add(pickup);
                }
            }
        }

        /// <summary>The table's own filter, so that damage chests still give damage items.</summary>
        private static bool Fits(PickupIndex pickup, BasicPickupDropTable table)
        {
            ItemDef item = table ? ItemCatalog.GetItemDef(PickupCatalog.GetPickupDef(pickup).itemIndex) : null;
            if (!item)
            {
                return true;
            }
            if (table.qualifyingItemTags.Length > 0 && !System.Array.Exists(table.qualifyingItemTags, item.ContainsTag))
            {
                return false;
            }
            // WorldUnique is left out: the groups already respect it, and Quality sets it on all of its items.
            return System.Array.TrueForAll(table.requiredItemTags, item.ContainsTag)
                && !System.Array.Exists(table.bannedItemTags, tag => tag != ItemTag.WorldUnique && item.ContainsTag(tag));
        }

        private static bool Repeats(PickupIndex pickup, List<PickupIndex> taken)
        {
            return taken != null && Settings.AvoidRepeats.Value && taken.Contains(pickup);
        }
    }
}
