using RoR2;
using RoR2.Artifacts;
using UnityEngine;

namespace PersonalLoot
{
    /// <summary>Marks the drops of every enabled source. Nothing else in the game is touched.</summary>
    internal static class Sources
    {
        public static void Hook()
        {
            On.RoR2.ChestBehavior.ItemDrop += (orig, self) =>
            {
                using (Mark(self, self.dropTable))
                {
                    orig(self);
                }
            };
            On.RoR2.OptionChestBehavior.ItemDrop += (orig, self) =>
            {
                using (Mark(self, self.dropTable, self.numOptions))
                {
                    orig(self);
                }
            };
            On.RoR2.RouletteChestController.EjectPickupServer += (orig, self, pickup) =>
            {
                using (Mark(self, self.dropTable))
                {
                    orig(self, pickup);
                }
            };
            // A chest that turns out to be an enemy.
            On.EntityStates.Mimic.Death.SpawnDropletServer += (orig, self) =>
            {
                using (Mark(Source.SmallChest, self.GetComponent<ChestBehavior>() is ChestBehavior chest && chest ? chest.dropTable : null))
                {
                    orig(self);
                }
            };
            On.RoR2.ShopTerminalBehavior.DropPickup_bool += (orig, self, isDuplicated) =>
            {
                // Printers, cauldrons and the bazaar use this class too, but have no multishop behind them.
                using (self.serverMultiShopController ? Mark(self.serverMultiShopController, self.dropTable, 0, self) : DropContext.Suspend())
                {
                    orig(self, isDuplicated);
                }
            };
            On.RoR2.ShrineChanceBehavior.AddShrineStack += (orig, self, activator) =>
            {
                using (Mark(Settings.SourceOf(self.gameObject), self.dropTable))
                {
                    orig(self, activator);
                    if (self.chanceDollWin && DropContext.Current != null)
                    {
                        DropContext.Current.Table = self.chanceDollDropTable;
                    }
                }
            };
            On.RoR2.Artifacts.SacrificeArtifactManager.OnServerCharacterDeath += (orig, report) =>
            {
                // Repeated or skipped as a whole, so it also works with mods that set their own drop chance.
                int rolls = Drops.Active ? Amount.SacrificeRolls() : 1;
                using (Mark(Source.Sacrifice, SacrificeArtifactManager.dropTable))
                {
                    for (int i = 0; i < rolls; i++)
                    {
                        orig(report);
                    }
                }
            };
            On.RoR2.BossGroup.DropRewards += (orig, self) =>
            {
                using (Mark(Source.Bosses, self.dropTable, drops: Settings.OneBossRewardEach.Value ? 1 + self.bonusRewardCount : int.MaxValue))
                {
                    orig(self);
                }
            };
            On.RoR2.ArenaMissionController.EndRound += (orig, self) =>
            {
                int round = self.currentRound - 1;
                PickupDropTable table = round >= 0 && round < self.playerRewardOrder.Length ? self.playerRewardOrder[round] : null;
                using (Mark(Source.VoidFields, table, self.numRewardOptions, drops: 1))
                {
                    orig(self);
                }
            };
            On.RoR2.InfiniteTowerWaveController.DropRewards += (orig, self) =>
            {
                using (Mark(Source.Simulacrum, self.rewardDropTable, self.rewardOptionCount, drops: 1))
                {
                    orig(self);
                }
            };
            On.RoR2.PickupDropletController.CreatePickupDroplet_CreatePickupInfo_Vector3_Vector3 += (orig, info, position, velocity) =>
            {
                if (DropContext.Current == null || DropContext.Current.DropsLeft-- > 0)
                {
                    orig(info, position, velocity);
                }
            };
        }

        private static DropContext.Scope Mark(Component opened, PickupDropTable table, int optionCount = 0, Component paidAt = null)
        {
            Source source = Settings.SourceOf(opened.gameObject);
            Log.Debug($"{opened.name} opened: {source}, {Settings.ModeOf(source)}");
            return Mark(source, table, optionCount, EachPays.BuyerOf(paidAt ? paidAt : opened));
        }

        private static DropContext.Scope Mark(Source source, PickupDropTable table, int optionCount = 0, PlayerCharacterMasterController buyer = null, int drops = int.MaxValue)
        {
            return Drops.Active && Settings.ModeOf(source) != SourceMode.Vanilla
                ? DropContext.Begin(source, table, buyer, optionCount, drops)
                : DropContext.Suspend();
        }
    }
}
