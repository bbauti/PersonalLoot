using System;
using RoR2;
using UnityEngine;

namespace PersonalLoot
{
    /// <summary>The Recycler and other abilities that aim at items run on the host, which has everybody's: they only find the user's own.</summary>
    internal static class PickupTargets
    {
        private static PlayerCharacterMasterController searcher;

        public static void Hook()
        {
            // Without a position they are never candidates. The search's own filter leaves gaps in its list that are then taken for the nearest target.
            On.RoR2.DirectionalSearch.PickupSearchSelector.GetTransform += (On.RoR2.DirectionalSearch.PickupSearchSelector.orig_GetTransform orig,
                ref RoR2.DirectionalSearch.PickupSearchSelector self, GenericPickupController pickup) =>
                searcher && !LootOwner.Allows(pickup, searcher) ? null : orig(ref self, pickup);

            On.RoR2.EquipmentSlot.FindPickupController += (orig, self, ray, angle, distance, sight, transmutable) =>
                For(self.characterBody, () => orig(self, ray, angle, distance, sight, transmutable));
            On.EntityStates.Drifter.Recycle.FindPickupController += (orig, self, ray, angle, distance, sight, transmutable) =>
                For(self.characterBody, () => orig(self, ray, angle, distance, sight, transmutable));
            On.RoR2.Items.CursedBookBodyBehavior.FindPickupController += (orig, self, ray, angle, distance, sight, transmutable) =>
                For(self.body, () => orig(self, ray, angle, distance, sight, transmutable));
            On.RoR2.DrifterTracker.SearchForTinkerTarget += (orig, self, ray) =>
                For(self.GetComponent<CharacterBody>(), () =>
                {
                    orig(self, ray);
                    return true;
                });
            On.RoR2.DrifterTracker.SearchAllTinkerables += (orig, self, ray) => For(self.GetComponent<CharacterBody>(), () => orig(self, ray));
            On.RoR2.TinkerableBullseyeSearch.RefreshCandidates += (orig, self, angle) =>
            {
                orig(self, angle);
                if (searcher)
                {
                    self.extendedCandidateEnumberable.RemoveAll(found => !LootOwner.Allows(found.gameObject.transform, searcher));
                }
            };

            // What these two make out of an item is for the same player.
            On.RoR2.Projectile.TinkerProjectile.TransmuteTargetObject += (orig, self, target) =>
            {
                if (target && target.TryGetComponent(out LootOwner loot) && loot.Owner)
                {
                    using (DropContext.Begin(Source.None, null, loot.Owner))
                    {
                        orig(self, target);
                    }
                    return;
                }
                orig(self, target);
            };
            On.EntityStates.CursedBook.Spells.UpgradeItem.OnEnter += (orig, self) =>
            {
                GameObject target = self.targetObject;
                if (Util.HasEffectiveAuthority(self.gameObject))
                {
                    target = self.GetComponent<NetworkedBodyAttachment>().attachedBody.GetComponent<RoR2.Items.CursedBookBodyBehavior>().currentTarget.rootObject;
                }
                Drops.As(target && target.TryGetComponent(out LootOwner loot) ? loot.Owner : null, () => orig(self));
            };

            On.RoR2.PingerController.GeneratePingInfo += (On.RoR2.PingerController.orig_GeneratePingInfo orig, Ray ray, GameObject body, out PingerController.PingInfo result) =>
            {
                PingerController.PingInfo found = default;
                bool any = LootOwner.WithoutHidden(() => orig(ray, body, out found));
                result = found;
                return any;
            };
        }

        private static T For<T>(CharacterBody body, Func<T> search)
        {
            searcher = Players.Of(body);
            try
            {
                return search();
            }
            finally
            {
                searcher = null;
            }
        }
    }
}
