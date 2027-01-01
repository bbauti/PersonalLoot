using System;
using System.Collections.Generic;
using System.Reflection;
using Mono.Cecil.Cil;
using MonoMod.Cil;
using RoR2;
using UnityEngine;
using UnityEngine.Networking;

namespace PersonalLoot
{
    /// <summary>One droplet flies for everybody; when it lands, the game's own code runs once per player.</summary>
    internal static class Drops
    {
        private static readonly List<PickupIndex> taken = new List<PickupIndex>();

        public static void Hook()
        {
            On.RoR2.PickupDropletController.OnEnable += (orig, self) =>
            {
                orig(self);
                if (NetworkServer.active && DropContext.Current != null)
                {
                    self.gameObject.AddComponent<DropTag>().Context = DropContext.Current;
                }
            };
            // With the Artifact of Command this is also what creates the cube.
            On.RoR2.PickupDropletController.CreatePickup += (orig, self) => Split(self, () => orig(self));

            On.RoR2.GenericPickupController.Awake += (orig, self) =>
            {
                LootOwner.AddTo(self.gameObject);
                orig(self);
            };
            On.RoR2.PickupPickerController.Awake += (orig, self) =>
            {
                LootOwner.AddTo(self.gameObject);
                orig(self);
            };

            // Stopped here and not in AttemptGrant: other mods announce the item from there even when nothing is granted.
            try
            {
                IL.RoR2.GenericPickupController.OnTriggerStay += CheckOwnerOnTouch;
            }
            catch (Exception e)
            {
                Log.Output.LogWarning($"The game changed how items are picked up, using a slower check. {e.Message}");
                On.RoR2.GenericPickupController.OnTriggerStay += (orig, self, other) =>
                {
                    if (CanTouch(self, other.GetComponent<CharacterBody>()))
                    {
                        orig(self, other);
                    }
                };
            }
            On.RoR2.GenericPickupController.GetInteractability += (orig, self, activator) =>
                LootOwner.Allows(self, Players.Of(activator)) ? orig(self, activator) : Interactability.Disabled;
            On.RoR2.PickupPickerController.GetInteractability += (orig, self, activator) =>
                LootOwner.Allows(self, Players.Of(activator)) ? orig(self, activator) : Interactability.Disabled;

            // What a player leaves in exchange for their item is for everybody, as in the base game.
            On.RoR2.GenericPickupController.AttemptGrant += (orig, self, body) =>
            {
                PickupIndex before = self.pickup.pickupIndex;
                bool personal = self.TryGetComponent(out LootOwner loot) && loot.IsPersonal;
                if (personal && self.chestGeneratedFrom && self.chestGeneratedFrom.TryGetComponent(out PersonalUse chest) && Players.Of(body) is PlayerCharacterMasterController player && player)
                {
                    chest.Taken[player] = before;
                }
                orig(self, body);
                if (personal && !self.consumed && self.pickup.pickupIndex != before)
                {
                    loot.Share();
                }
            };

            // Otherwise the host would load a model and turn on the light and particles of items that it never shows.
            On.RoR2.GenericPickupController.UpdatePickupDisplay += (orig, self) =>
            {
                if (!LootOwner.IsHiddenHere(self))
                {
                    orig(self);
                }
            };
            On.RoR2.GenericPickupController.ShouldShowOnScanner += (orig, self) => orig(self) && !LootOwner.IsHiddenHere(self);
            On.RoR2.PickupPickerController.ShouldShowOnScanner += (orig, self) => orig(self) && !LootOwner.IsHiddenHere(self);

            // What comes out of a personal command cube or void potential stays with its owner and is not split again.
            On.RoR2.PickupPickerController.CreatePickup_UniquePickup += (orig, self, pickup) =>
            {
                PlayerCharacterMasterController owner = self.TryGetComponent(out LootOwner loot) ? loot.Owner : null;
                As(owner, () => orig(self, pickup));
            };

            // A player who comes back gets to see what was waiting for them.
            PlayerCharacterMasterController.onLinkedToNetworkUserServerGlobal += LootOwner.ShowAllTo;
            NetworkUser.onNetworkUserLost += user =>
            {
                if (NetworkServer.active && Settings.ShareWhenOwnerLeaves.Value && user.masterController)
                {
                    LootOwner.ShareAllOf(user.masterController);
                }
            };
            GlobalEventManager.onCharacterDeathServer += report =>
            {
                PlayerCharacterMasterController player = Players.Of(report.victimBody);
                if (NetworkServer.active && Settings.ShareWhenOwnerDies.Value && player && Players.IsDead(player) && !player.master.seekerSelfRevive)
                {
                    LootOwner.ShareAllOf(player);
                }
            };
        }

        /// <summary>True when drops have to be split at all. Solo runs are left untouched.</summary>
        public static bool Active => Settings.Enabled.Value && NetworkServer.active && Run.instance && Run.instance.participatingPlayerCount > 1;

        /// <summary>
        /// Runs only when a character touches the item. An ordinary hook would also run for every pair of items that touch, on every physics step.
        /// </summary>
        private static void CheckOwnerOnTouch(ILContext il)
        {
            var cursor = new ILCursor(il);
            int body = 0;
            ILLabel end = null;
            cursor.GotoNext(MoveType.After,
                i => i.MatchCallOrCallvirt<Component>(nameof(Component.GetComponent)),
                i => i.MatchStloc(out body),
                i => i.MatchLdloc(out _),
                i => i.MatchCallOrCallvirt(out _),
                i => i.MatchBrfalse(out end));
            cursor.Emit(OpCodes.Ldarg_0);
            cursor.Emit(OpCodes.Ldloc, body);
            cursor.Emit(OpCodes.Call, typeof(Drops).GetMethod(nameof(CanTouch), BindingFlags.Static | BindingFlags.NonPublic));
            cursor.Emit(OpCodes.Brfalse, end);
        }

        private static bool CanTouch(GenericPickupController pickup, CharacterBody body)
        {
            return !pickup.TryGetComponent(out LootOwner loot) || !loot.IsPersonal || loot.Allows(Players.Of(body));
        }

        public static void As(PlayerCharacterMasterController owner, Action create)
        {
            PlayerCharacterMasterController previous = LootOwner.Spawning;
            LootOwner.Spawning = owner;
            try
            {
                create();
            }
            finally
            {
                LootOwner.Spawning = previous;
            }
        }

        private static void Split(PickupDropletController droplet, Action create)
        {
            DropContext context = droplet.TryGetComponent(out DropTag tag) ? tag.Context : null;
            if (context == null)
            {
                create();
                return;
            }
            if (context.Owner)
            {
                bool gone = !context.Owner.isConnected && Settings.ShareWhenOwnerLeaves.Value;
                As(gone ? null : context.Owner, create);
                return;
            }

            GenericPickupController.CreatePickupInfo original = droplet.createPickupInfo;
            UniquePickup originalState = droplet.pickupState;
            bool first = true;
            taken.Clear();
            foreach (PlayerCharacterMasterController player in Players.Connected())
            {
                bool dead = Players.IsDead(player);
                if (dead && Settings.DeadPlayers.Value == DeadPlayers.GetNothing)
                {
                    continue;
                }
                GenericPickupController.CreatePickupInfo info = original;
                // The first player keeps the game's own roll.
                if (!first)
                {
                    Reroll(ref info, context);
                }
                first = false;
                taken.Add(info.pickup.pickupIndex);
                Log.Debug($"{context.Source}: {info.pickup.pickupIndex} for {player.GetDisplayName()}");

                try
                {
                    if (dead && Settings.DeadPlayers.Value == DeadPlayers.StraightToInventory && GiveDirectly(player, info))
                    {
                        continue;
                    }
                    droplet.createPickupInfo = info;
                    droplet.pickupState = info.pickup;
                    As(player, create);
                }
                catch (Exception e)
                {
                    // The others still get theirs.
                    Log.Output.LogError(e);
                }
            }
            droplet.createPickupInfo = original;
            droplet.pickupState = originalState;
        }

        private static void Reroll(ref GenericPickupController.CreatePickupInfo info, DropContext context)
        {
            if (info.pickerOptions != null && info.pickerOptions.Length > 0)
            {
                if (context.Table && Settings.Rarity.Value != Rarity.SameItem)
                {
                    int count = context.OptionCount > 0 ? context.OptionCount : info.pickerOptions.Length;
                    info.pickerOptions = PickupPickerController.GenerateOptionsFromDropTable(count, context.Table, LootRoll.Rng);
                }
                return;
            }
            info.pickup = LootRoll.For(info.pickup, context.Table, taken);
        }

        private static bool GiveDirectly(PlayerCharacterMasterController player, GenericPickupController.CreatePickupInfo info)
        {
            PickupDef def = PickupCatalog.GetPickupDef(info.pickup.pickupIndex);
            if (info.pickerOptions != null || def == null || def.itemIndex == ItemIndex.None
                // Longstanding Solitude spends their money on experience for their body: without one the game throws, now and at the start of every later stage.
                || def.itemIndex == DLC2Content.Items.OnLevelUpFreeUnlock.itemIndex
                // With an extra life the game no longer takes them for dead, and nobody can bring them back. By name, as Quality has its own versions.
                || ItemCatalog.GetItemDef(def.itemIndex).name.StartsWith("ExtraLife"))
            {
                return false;
            }
            if (info.pickup.isRental)
            {
                player.master.inventory.GiveItemRented(def.itemIndex);
            }
            else if (info.pickup.isTempItem)
            {
                player.master.inventory.GiveItemTemp(def.itemIndex, info.pickup.decayValue);
            }
            else
            {
                player.master.inventory.GiveItemPermanent(def.itemIndex);
            }
            return true;
        }
    }
}
