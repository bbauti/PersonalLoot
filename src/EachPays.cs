using System.Collections.Generic;
using RoR2;
using UnityEngine;
using UnityEngine.Networking;

namespace PersonalLoot
{
    /// <summary>Shops and chests that every player can use once: a purchase closes them for the buyer only.</summary>
    internal static class EachPays
    {
        // The purchase being processed right now, when the game must not close the object for everybody.
        private static PurchaseInteraction paying;
        private static int dropCountBefore;
        // What is being bought right now, until it has an item ready for its buyer. Some chests call Open and ItemDrop in the same purchase, in any order.
        private static PersonalUse serving;

        public static void Hook()
        {
            On.RoR2.PurchaseInteraction.Awake += (orig, self) =>
            {
                PersonalUse.AddTo(self.gameObject);
                orig(self);
            };
            On.RoR2.PurchaseInteraction.GetInteractability += (orig, self, activator) =>
                self.TryGetComponent(out PersonalUse use) && use.UsedBy(Players.Of(activator)) ? Interactability.Disabled : orig(self, activator);
            On.RoR2.PurchaseInteraction.ShouldDisplayHologram += (orig, self, viewer) => orig(self, viewer) && !UsedByViewer(self, viewer);
            On.RoR2.PurchaseInteraction.ShouldShowOnScanner += (orig, self) => orig(self) && !(self.TryGetComponent(out PersonalUse use) && use.UsedBy(Players.Local()));
            On.RoR2.MultiShopController.ShouldDisplayHologram += (orig, self, viewer) => orig(self, viewer) && !UsedByViewer(self, viewer);

            On.RoR2.PurchaseInteraction.OnInteractionBegin += (orig, self, activator) =>
            {
                PlayerCharacterMasterController buyer = Players.Of(activator);
                if (!NetworkServer.active || !self.TryGetComponent(out PersonalUse use))
                {
                    orig(self, activator);
                    return;
                }
                use.Buyer = null;
                if (!buyer || !StaysOpen(self))
                {
                    orig(self, activator);
                    return;
                }
                if (use.UsedBy(buyer))
                {
                    return;
                }
                use.Buyer = buyer;
                // A chest is closed by the game after its last player; a shop is always closed by CloseTerminals.
                bool holdOpen = self.GetComponent<ShopTerminalBehavior>() || use.OthersLeft();
                dropCountBefore = self.TryGetComponent(out ChestBehavior chest) ? chest.dropCount : 0;
                paying = holdOpen ? self : null;
                serving = use;
                try
                {
                    orig(self, activator);
                }
                finally
                {
                    paying = null;
                    serving = null;
                }
            };
            On.RoR2.PurchaseInteraction.SetAvailable += (orig, self, available) =>
            {
                if (available || !paying || self != paying)
                {
                    orig(self, available);
                }
            };

            On.RoR2.ShopTerminalBehavior.SetHasBeenPurchased += (orig, self, purchased) =>
            {
                if (!purchased || !IsPaying(self))
                {
                    orig(self, purchased);
                }
            };
            On.RoR2.MultiShopController.OnPurchase += (orig, self, cost, result) =>
            {
                if (paying && cost.purchaseInteraction == paying)
                {
                    CloseTerminals(self);
                }
                else
                {
                    orig(self, cost, result);
                }
            };
            On.RoR2.ChestBehavior.Open += (orig, self) =>
            {
                if (IsPaying(self))
                {
                    self.ItemDrop();
                    return;
                }
                Serve(self);
                orig(self);
            };
            On.RoR2.ChestBehavior.ItemDrop += (orig, self) =>
            {
                if (IsPaying(self))
                {
                    UniquePickup rolled = self.currentPickup;
                    if (Serve(self))
                    {
                        orig(self);
                        self.currentPickup = rolled;
                        self.dropCount = dropCountBefore;
                        self.NetworkisChestOpened = false;
                    }
                }
                else if (!IsHeldOpen(self))
                {
                    Serve(self);
                    orig(self);
                }
            };
            On.RoR2.OptionChestBehavior.Open += (orig, self) =>
            {
                if (IsPaying(self))
                {
                    self.ItemDrop();
                    return;
                }
                StartServing(self);
                orig(self);
            };
            On.RoR2.OptionChestBehavior.ItemDrop += (orig, self) =>
            {
                if (IsPaying(self))
                {
                    List<UniquePickup> rolled = self.generatedPickups;
                    if (StartServing(self))
                    {
                        orig(self);
                        self.generatedPickups = rolled;
                        if (Settings.Rarity.Value != Rarity.SameItem)
                        {
                            self.Roll();
                        }
                    }
                }
                else if (!IsHeldOpen(self))
                {
                    StartServing(self);
                    orig(self);
                }
            };
            // The Artifact of Delusion asks each player about their own item.
            On.RoR2.PickupPickerController.SetDelusionOptionsFromInteractor += (orig, self, activator) =>
            {
                if (self.TryGetComponent(out PersonalUse use) && use.Taken.Count > 0 && self.TryGetComponent(out DelusionChestController question))
                {
                    PlayerCharacterMasterController player = Players.Of(activator);
                    question.DelusionPickupIndex = player && use.Taken.TryGetValue(player, out PickupIndex item) ? item : PickupIndex.none;
                    // The game only remembers the last player it made the choices for, who may not be the one answering.
                    question.interactor = activator;
                    question.interactorInventory = player ? player.master.inventory : null;
                }
                orig(self, activator);
            };
            On.RoR2.PickupPickerController.GetInteractability += (orig, self, activator) =>
                self.TryGetComponent(out PersonalUse use) && use.Taken.Count > 0 && !(Players.Of(activator) is PlayerCharacterMasterController player && use.Taken.ContainsKey(player))
                    ? Interactability.Disabled
                    : orig(self, activator);
        }

        /// <summary>Marks what is being bought as used by its buyer. True only the first time in each purchase.</summary>
        private static bool StartServing(Component chest)
        {
            if (!serving || serving.gameObject != chest.gameObject)
            {
                return false;
            }
            serving.MarkUsed();
            serving = null;
            return true;
        }

        /// <summary>The same, and the chest gets an item that it hasn't given yet.</summary>
        private static bool Serve(ChestBehavior chest)
        {
            if (!StartServing(chest))
            {
                return false;
            }
            List<PickupIndex> given = chest.GetComponent<PersonalUse>().Given;
            if (given.Count > 0)
            {
                chest.currentPickup = LootRoll.For(chest.currentPickup, chest.dropTable, given);
            }
            given.Add(chest.currentPickup.pickupIndex);
            return true;
        }

        /// <summary>The player who paid for what an object is dropping, when it only drops for them. Also whoever answered the Artifact of Delusion.</summary>
        public static PlayerCharacterMasterController BuyerOf(Component dropper)
        {
            if (dropper.TryGetComponent(out DelusionChestController question) && question.isDelusionSelected)
            {
                return Players.Of(question.interactor);
            }
            return dropper.TryGetComponent(out PersonalUse use) ? use.Buyer : null;
        }

        private static bool IsHeldOpen(Component chest)
        {
            return !IsPaying(chest) && chest.TryGetComponent(out PersonalUse use) && use.Buyer && use.OthersLeft();
        }

        private static bool IsPaying(Component component)
        {
            return paying && paying.gameObject == component.gameObject;
        }

        private static bool StaysOpen(PurchaseInteraction purchase)
        {
            // It only looks like a chest: it attacks, and drops its item when it dies.
            if (purchase.GetComponent<CharacterBody>())
            {
                return false;
            }
            Component shop = purchase;
            if (purchase.TryGetComponent(out ShopTerminalBehavior terminal))
            {
                shop = terminal.serverMultiShopController;
                if (!shop || terminal.serverMultiShopController.isTripleDroneVendor)
                {
                    return false;
                }
            }
            Source source = Settings.SourceOf(shop.name);
            return Drops.Active && source != Source.ScavengerBag && Settings.ModeOf(source) == SourceMode.EachPays;
        }

        private static void CloseTerminals(MultiShopController shop)
        {
            int bought = System.Array.IndexOf(shop.terminalGameObjects, paying.gameObject);
            // The Executive Card asks for only the bought terminal to close, and nobody asks for the opposite again.
            bool closeAll = bought < 0 || shop.doCloseOnTerminalPurchase[bought];
            if (bought >= 0)
            {
                shop.doCloseOnTerminalPurchase[bought] = true;
            }
            PlayerCharacterMasterController buyer = paying.GetComponent<PersonalUse>().Buyer;
            bool anyOpen = false;
            for (int i = 0; i < shop.terminalGameObjects.Length; i++)
            {
                GameObject terminal = shop.terminalGameObjects[i];
                var purchase = terminal.GetComponent<PurchaseInteraction>();
                var use = terminal.GetComponent<PersonalUse>();
                if (closeAll || i == bought)
                {
                    use.Buyer = buyer;
                    use.MarkUsed();
                }
                if (purchase.available && !use.OthersLeft())
                {
                    purchase.Networkavailable = false;
                    terminal.GetComponent<ShopTerminalBehavior>().SetNoPickup();
                }
                anyOpen |= purchase.available;
            }
            shop.Networkavailable = anyOpen;
        }

        private static bool UsedByViewer(Component component, GameObject viewer)
        {
            PlayerCharacterMasterController player = viewer ? Players.Of(viewer.GetComponent<CharacterBody>()) : null;
            if (!player)
            {
                return false;
            }
            if (!(component is MultiShopController shop))
            {
                return component.TryGetComponent(out PersonalUse use) && use.UsedBy(player);
            }
            foreach (GameObject terminal in shop.terminalGameObjects)
            {
                if (terminal && terminal.TryGetComponent(out PersonalUse use) && !use.UsedBy(player))
                {
                    return false;
                }
            }
            return true;
        }
    }
}
