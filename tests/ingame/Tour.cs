using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using PersonalLoot;
using RoR2;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.SceneManagement;

namespace PersonalLootLab
{
    /// <summary>Plays through the stages: opens everything, kills everything, picks everything up and moves on.</summary>
    internal sealed partial class Tests
    {
        private IEnumerator Tour()
        {
            string only = Lab.Env("LAB_SCENES", "");
            SceneDef[] scenes = SceneCatalog.allSceneDefs.Where(s => !s.isOfflineScene && Solo.Playable(s) && (s.sceneType == SceneType.Stage || s.sceneType == SceneType.UntimedStage || s.sceneType == SceneType.Intermission || s.sceneType == SceneType.TimedIntermission)
                && (!s.requiredExpansion || Run.instance.IsExpansionEnabled(s.requiredExpansion))).ToArray();
            Lab.Say("scenes: " + string.Join(",", scenes.Select(s => s.cachedName)));
            if (only.Contains("/"))
            {
                // One part of all the scenes: 1/3, 2/3...
                int part = int.Parse(only.Split('/')[0]), parts = int.Parse(only.Split('/')[1]);
                scenes = scenes.Where((_, i) => i % parts == part - 1).ToArray();
            }
            else if (only != "")
            {
                scenes = only.Split(',').Select(SceneCatalog.FindSceneDef).ToArray();
            }
            float until = Time.realtimeSinceStartup + float.Parse(Lab.Env("LAB_MINUTES", "600")) * 60f;
            for (int round = 0; round == 0 || (Lab.Env("LAB_MINUTES", "") != "" && Time.realtimeSinceStartup < until); round++)
            {
                foreach (SceneDef scene in scenes)
                {
                    if (Time.realtimeSinceStartup < until)
                    {
                        yield return Guard("tour: " + scene.cachedName, Visit(scene));
                    }
                }
            }
            CombatDirector.cvDirectorCombatDisable.SetBool(true);
        }

        private static void Toggle(ArtifactDef artifact, bool on)
        {
            if (artifact)
            {
                RunArtifactManager.instance.SetArtifactEnabledServer(artifact, on);
            }
        }

        /// <summary>LAB_KEEP=1: closer to a real game. Items pile up, the guest can die, leave and come back, and settings and artifacts change at random.</summary>
        private static readonly bool Keep = Lab.Env("LAB_KEEP", "") != "";

        private static void Shuffle(int visit)
        {
            var random = new System.Random(visit);
            foreach (ArtifactDef artifact in ArtifactCatalog.artifactDefs)
            {
                // Rebirth only matters before a run.
                if (artifact.cachedName != "Rebirth" && (!artifact.requiredExpansion || Run.instance.IsExpansionEnabled(artifact.requiredExpansion)))
                {
                    Toggle(artifact, random.Next(4) == 0 || (artifact == RoR2Content.Artifacts.sacrificeArtifactDef && random.Next(2) == 0));
                }
            }
            Settings.Opening.Value = (Opening)random.Next(2);
            Settings.Rarity.Value = (Rarity)random.Next(3);
            Settings.DeadPlayers.Value = (DeadPlayers)random.Next(3);
            Settings.ShareWhenOwnerLeaves.Value = random.Next(2) == 0;
            Settings.ShareWhenOwnerDies.Value = random.Next(2) == 0;
            Settings.OneBossRewardEach.Value = random.Next(2) == 0;
            Settings.ExtraChests.Value = random.Next(4) * 50f;
            Settings.ExtraSacrifice.Value = random.Next(4) * 50f;
            foreach (var entry in Modes.Values)
            {
                entry.Value = (SourceMode)random.Next(4);
            }
            foreach (Source source in new[] { Source.VoidFields, Source.Simulacrum })
            {
                Settings.Toggle(source).Value = random.Next(2) == 0;
            }
            Lab.Say($"shuffle {visit}: {Settings.Opening.Value} {Settings.Rarity.Value} dead {Settings.DeadPlayers.Value} share {Settings.ShareWhenOwnerLeaves.Value}/{Settings.ShareWhenOwnerDies.Value} one {Settings.OneBossRewardEach.Value} extra {Settings.ExtraChests.Value}/{Settings.ExtraSacrifice.Value} {string.Join(" ", Modes.Select(m => m.Key + "=" + m.Value.Value))}, artifacts {string.Join(" ", ArtifactCatalog.artifactDefs.Where(RunArtifactManager.instance.IsArtifactEnabled).Select(a => a.cachedName))}");
        }

        /// <summary>A fight with nobody helping. Whoever dies comes back after it.</summary>
        private IEnumerator Fight()
        {
            yield return BackToLife(host);
            yield return BackToLife(guest);
            guest.master.GetBody().healthComponent.godMode = false;
            for (int i = 0; i < 4; i++)
            {
                foreach (CombatDirector director in CombatDirector.instancesList)
                {
                    director.monsterCredit += 400f;
                }
                yield return new WaitForSeconds(6f);
                KillAll();
            }
            yield return Landed();
            bool died = !guest.master.GetBody() || !guest.master.GetBody().healthComponent.alive;
            Lab.Say($"  fight: the guest {(died ? "died" : "survived")}, {guest.master.inventory.itemAcquisitionOrder.Count} kinds of items, " + Count());
            yield return BackToLife(host);
            yield return BackToLife(guest);
        }

        private IEnumerator BackToLife(PlayerCharacterMasterController player)
        {
            if (!player.master.GetBody() || !player.master.GetBody().healthComponent.alive)
            {
                Lab.Say($"  {(player == host ? "the host" : "the guest")} died");
                Stage.instance.RespawnCharacter(player.master);
                yield return new WaitForSeconds(3f);
                foreach (SurvivorPodController pod in UnityEngine.Object.FindObjectsOfType<SurvivorPodController>())
                {
                    pod.GetComponent<VehicleSeat>().EjectPassenger();
                }
                yield return new WaitForSeconds(1f);
            }
            player.master.GetBody().healthComponent.godMode = true;
        }

        private static readonly List<WeakReference> seen = new List<WeakReference>();

        /// <summary>What the mod attached to things of stages already left must not stay in memory.</summary>
        private static string Kept()
        {
            GC.Collect();
            seen.RemoveAll(r => !r.IsAlive);
            int kept = seen.Count;
            seen.AddRange(new[] { typeof(LootOwner), typeof(PersonalUse), typeof(DropTag), typeof(PulledItem) }.SelectMany(UnityEngine.Resources.FindObjectsOfTypeAll).Select(o => new WeakReference(o)));
            return $"{kept} of ours kept from before, {seen.Count - kept} now";
        }

        private int visits = int.Parse(Lab.Env("LAB_FIRST", "0"));

        private IEnumerator Visit(SceneDef scene)
        {
            string name = scene.cachedName;
            float started = Time.realtimeSinceStartup;
            int visit = visits++;
            Toggle(RoR2Content.Artifacts.sacrificeArtifactDef, visit % 2 == 0);
            Toggle(RoR2Content.Artifacts.commandArtifactDef, visit % 4 == 1);
            Toggle(RoR2Content.Artifacts.swarmsArtifactDef, visit % 4 == 2);
            Toggle(RoR2Content.Artifacts.enigmaArtifactDef, visit % 5 == 3);
            Settings.Opening.Value = visit % 3 == 2 ? Opening.EachPays : Opening.OnePays;
            Modes[Source.OtherChests].Value = visit % 2 == 1 ? SourceMode.Default : SourceMode.Vanilla;
            if (Keep)
            {
                Shuffle(visit);
            }
            Run.instance.AdvanceStage(scene);
            for (float end = Time.realtimeSinceStartup + 90f; Time.realtimeSinceStartup < end && !(SceneManager.GetActiveScene().name == name && Stage.instance && Ready());)
            {
                yield return null;
            }
            if (!Ready())
            {
                Check($"tour: {name} loads with both players", false, $"scene {SceneManager.GetActiveScene().name}, {string.Join(" ", PlayerCharacterMasterController.instances.Select(p => p.master.GetBody() ? "body" : "none"))}");
                yield break;
            }
            yield return new WaitForSeconds(4f);
            foreach (SurvivorPodController pod in UnityEngine.Object.FindObjectsOfType<SurvivorPodController>())
            {
                pod.GetComponent<VehicleSeat>().EjectPassenger();
            }
            CombatDirector.cvDirectorCombatDisable.SetBool(false);
            foreach (PlayerCharacterMasterController player in PlayerCharacterMasterController.instances)
            {
                player.master.GetBody().healthComponent.godMode = true;
            }
            Afford(visit % 4 == 3);
            yield return Lab.Ask("rules");
            Check($"tour: {name}, same run on both games", Lab.Reply == Guest.RulesHere(), $"{Guest.RulesHere()} / {Lab.Reply}");

            PurchaseInteraction[] openables = UnityEngine.Object.FindObjectsOfType<PurchaseInteraction>().Where(p => p.available && (p.GetComponent<ChestBehavior>() || p.GetComponent<OptionChestBehavior>()
                || p.GetComponent<RouletteChestController>() || p.GetComponent<ShopTerminalBehavior>() || p.GetComponent<ShrineChanceBehavior>())).ToArray();
            string kinds = string.Join(" ", openables.GroupBy(p => Balance.PrefabName(p.name)).Select(g => g.Count() + "x" + g.Key));
            for (int i = 0; i < openables.Length; i++)
            {
                if (!openables[i])
                {
                    continue;
                }
                bool both = Settings.Opening.Value == Opening.EachPays;
                if (both || i % 2 == 0)
                {
                    Buy(openables[i].gameObject, host);
                }
                if (both || i % 2 == 1)
                {
                    yield return Lab.Ask("use " + openables[i].netId);
                }
                if (i % 5 == 4)
                {
                    Afford(visit % 4 == 3);
                    yield return new WaitForSeconds(0.3f);
                }
            }
            int killed = 0;
            for (int i = 0; i < 6; i++)
            {
                foreach (CombatDirector director in CombatDirector.instancesList)
                {
                    director.monsterCredit += 200f;
                }
                yield return new WaitForSeconds(1f);
                killed += KillAll();
            }
            yield return new WaitForSeconds(1f);
            yield return Landed();
            string dropped = Count();
            yield return Agree($"tour: {name} after opening");
            if (Keep)
            {
                yield return Fight();
                if (visit % 5 == 4)
                {
                    yield return Lab.Ask("quit");
                    yield return new WaitForSeconds(4f);
                    killed += KillAll();
                    yield return Return();
                    Check($"tour: {name}, the guest is back", guest && guest.isConnected && guest.master.GetBody(), guest ? guest.isConnected.ToString() : "no guest");
                    guest.master.GetBody().healthComponent.godMode = true;
                }
                yield return Agree($"tour: {name} after the fight");
            }
            yield return CollectAll(name);

            // The teleporter, with its boss.
            string boss = "no teleporter";
            TeleporterInteraction teleporter = TeleporterInteraction.instance;
            if (teleporter && teleporter.isActiveAndEnabled)
            {
                teleporter.shrineBonusStacks = 1;
                teleporter.bossGroup.bonusRewardCount += 1;
                teleporter.holdoutZoneController.baseChargeDuration = 5f;
                TeleportHelper.TeleportBody(host.master.GetBody(), teleporter.transform.position + Vector3.up * 3f);
                yield return MoveGuest(teleporter.transform.position + Vector3.up * 3f + Vector3.right * 2f);
                yield return new WaitForSeconds(0.5f);
                Buy(teleporter.gameObject, host);
                for (float end = Time.realtimeSinceStartup + 45f; Time.realtimeSinceStartup < end && !teleporter.isCharged;)
                {
                    yield return new WaitForSeconds(1f);
                    killed += KillAll();
                }
                yield return new WaitForSeconds(2f);
                yield return Landed();
                boss = $"teleporter {teleporter.activationState}, " + Count();
                yield return Agree($"tour: {name} after the boss");
                yield return CollectAll(name);
            }
            CombatDirector.cvDirectorCombatDisable.SetBool(true);
            yield return Lab.Ask("errors");
            Lab.Say($"tour: {name} in {Time.realtimeSinceStartup - started:0} s, {Settings.Opening.Value}, artifacts {string.Join("", new[] { RoR2Content.Artifacts.sacrificeArtifactDef, RoR2Content.Artifacts.commandArtifactDef, RoR2Content.Artifacts.swarmsArtifactDef, RoR2Content.Artifacts.enigmaArtifactDef }.Select(a => RunArtifactManager.instance.IsArtifactEnabled(a) ? 1 : 0))}, opened {openables.Length} [{kinds}], killed {killed}, dropped {dropped}, boss: {boss}, {Kept()}, memory {GC.GetTotalMemory(false) >> 20} MB, frames {Frames.Report().Split('\n')[0]}");
            Check($"tour: {name} without errors on the guest's game", Lab.Reply == "0", Lab.Reply);
        }

        private static bool Ready() => PlayerCharacterMasterController.instances.All(p => p.master && p.master.GetBody());

        private string Count()
        {
            Component[] all = Pickers().ToArray();
            int none = all.Count(p => !p.GetComponent<LootOwner>().IsPersonal), lost = all.Count(p => p.GetComponent<LootOwner>().IsPersonal && !OwnerOf(p));
            Check("tour: every item has a living owner or none", lost == 0, lost + " lost");
            return $"{all.Count(p => OwnerOf(p) == host)}+{all.Count(p => OwnerOf(p) == guest)}+{none} shared [{string.Join(" ", all.Where(p => !p.GetComponent<LootOwner>().IsPersonal).Select(p => p is GenericPickupController item ? PickupCatalog.GetPickupDef(item.pickup.pickupIndex)?.internalName : p.name.Replace("(Clone)", "")))}]";
        }

        private int KillAll()
        {
            CharacterMaster[] enemies = CharacterMaster.readOnlyInstancesList.Where(m => m && m.teamIndex != TeamIndex.Player && m.teamIndex != TeamIndex.Neutral && m.GetBody()).ToArray();
            foreach (CharacterMaster enemy in enemies)
            {
                CharacterBody body = enemy.GetBody();
                body.healthComponent.TakeDamage(new DamageInfo { attacker = host.master.GetBodyObject(), damage = 1e9f, position = body.corePosition, damageType = DamageType.BypassArmor });
            }
            return enemies.Length;
        }

        /// <summary>Both magnets bring everything on top of their users, who pick it up; cubes and potentials are opened one by one.</summary>
        private IEnumerator CollectAll(string name)
        {
            EquipmentIndex magnet = EquipmentCatalog.FindEquipmentIndex("PersonalLootMagnet");
            float radius = Magnet.Radius.Value, stop = Magnet.StopDistance.Value, speed = Magnet.Speed.Value;
            Magnet.Radius.Value = 1000f;
            Magnet.StopDistance.Value = 0f;
            Magnet.Speed.Value = 300f;
            foreach (GenericPickupController equipment in Pickups.Where(p => (PickupCatalog.GetPickupDef(p.pickup.pickupIndex)?.equipmentIndex ?? 0) != EquipmentIndex.None).ToArray())
            {
                NetworkServer.Destroy(equipment.gameObject);
            }
            int before = Pickups.Count();
            foreach (PlayerCharacterMasterController player in new[] { host, guest })
            {
                // Out and in again, so that it has no cooldown left.
                player.master.inventory.SetEquipmentIndex(EquipmentIndex.None, false);
                player.master.inventory.SetEquipmentIndex(magnet, false);
                yield return new WaitForSeconds(0.2f);
                player.master.GetBody().equipmentSlot.ExecuteIfReady();
            }
            for (float end = Time.time + 6f; Time.time < end && Pickups.Any();)
            {
                yield return null;
            }
            // Lunar and void items need the key. Something may still be landing from the last fight.
            for (int i = 0; i < 3 && Pickups.Any(p => p.GetComponent<LootOwner>().IsPersonal); i++)
            {
                foreach (GenericPickupController item in Pickups.ToArray())
                {
                    // A mod that shares coins throws after giving them.
                    if (item && !item.GetComponent<LootOwner>().IsPersonal && PickupCatalog.GetPickupDef(item.pickup.pickupIndex)?.coinValue > 0)
                    {
                        continue;
                    }
                    if (item && OwnerOf(item) != guest)
                    {
                        Buy(item.gameObject, host);
                    }
                    else if (item)
                    {
                        yield return Lab.Ask("use " + item.netId);
                    }
                }
                yield return new WaitForSeconds(0.5f);
            }
            int left = Pickups.Count();
            Check($"tour: {name}, everything was picked up", !Pickups.Any(p => p.GetComponent<LootOwner>().IsPersonal));
            string stuck = string.Join(" ", Pickups.Take(6).Select(p => $"{(OwnerOf(p) == host ? "host's" : OwnerOf(p) ? "guest's" : "shared")} {PickupCatalog.GetPickupDef(p.pickup.pickupIndex)?.internalName} at {Guest.V(p.transform.position)}{(p.GetComponent<Rigidbody>() ? "" : " fixed")}"));
            foreach (PickupPickerController picker in Pickers().OfType<PickupPickerController>().ToArray())
            {
                PlayerCharacterMasterController owner = OwnerOf(picker) ? OwnerOf(picker) : host;
                int option = Array.FindIndex(picker.options, o => o.available);
                if (option >= 0)
                {
                    picker.CreatePickup(option);
                }
                NetworkServer.Destroy(picker.gameObject);
            }
            yield return new WaitForSeconds(1.5f);
            Lab.Say($"  {name}: {before} on the ground, {left} left after both magnets {stuck}; host at {Guest.V(host.master.GetBody().corePosition)}, guest at {Guest.V(guest.master.GetBody().corePosition)}");
            Magnet.Radius.Value = radius;
            Magnet.StopDistance.Value = stop;
            Magnet.Speed.Value = speed;
            yield return Clear();
            foreach (PlayerCharacterMasterController player in Keep ? new PlayerCharacterMasterController[0] : new[] { host, guest })
            {
                // Hundreds of items would slow everything else down.
                Inventory inventory = player.master.inventory;
                foreach (ItemIndex item in inventory.itemAcquisitionOrder.ToArray())
                {
                    inventory.ResetItemPermanent(item);
                }
            }
            yield return Agree($"tour: {name} after picking up");
        }
    }
}
