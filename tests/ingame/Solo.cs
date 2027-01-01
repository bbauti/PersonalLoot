using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using RoR2;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.SceneManagement;

namespace PersonalLootLab
{
    /// <summary>
    /// One player and a fixed seed: writes down everything that three stages have and drop, to compare a game with the mod and one without it.
    /// Nothing here may mention the mod's own types, because one of the games doesn't have them.
    /// </summary>
    internal static class Solo
    {
        private static void Note(string text) => File.AppendAllText(System.IO.Path.Combine(Lab.Bus, "solo.txt"), text + "\n");

        private static string Name(UniquePickup pickup) => PickupCatalog.GetPickupDef(pickup.pickupIndex)?.internalName ?? "none";

        private static string V(Vector3 v) => System.FormattableString.Invariant($"{v.x:0}/{v.y:0}/{v.z:0}");

        public static IEnumerator Run()
        {
            yield return Lab.Login();
            PreGameController.overrideRunSeed.SetString("123456789");
            CombatDirector.cvDirectorCombatDisable.SetBool(true);
            RoR2.Run.cvRunSceneOverride.SetString("golemplains");
            RoR2.Console.instance.SubmitCmd(null, "host 0");
            yield return Lab.Until("lobby", () => PreGameController.instance, 60f);
            yield return new WaitForSecondsRealtime(2f);
            RoR2.Console.instance.SubmitCmd(NetworkUser.readOnlyLocalPlayersList[0], "pregame_start_run");
            foreach (string scene in new[] { "golemplains", "goolake", "frozenwall" })
            {
                yield return Lab.Until(scene, () => RoR2.Run.instance && SceneManager.GetActiveScene().name == scene && Guest.Body, 90f);
                yield return new WaitForSeconds(4f);
                yield return Stage(scene);
                if (scene != "frozenwall")
                {
                    RoR2.Run.instance.AdvanceStage(SceneCatalog.FindSceneDef(scene == "golemplains" ? "goolake" : "frozenwall"));
                }
            }
            Lab.Say("DONE");
        }

        private static IEnumerator Stage(string scene)
        {
            Note($"== {scene}, seed {RoR2.Run.instance.seed}, equipment {RoR2.Run.instance.availableEquipmentDropList.Count}");
            CharacterMaster me = Guest.Body.master;
            Guest.Body.healthComponent.godMode = true;
            PurchaseInteraction[] all = Object.FindObjectsOfType<PurchaseInteraction>().OrderBy(p => p.name).ThenBy(p => p.transform.position.x).ThenBy(p => p.transform.position.z).ToArray();
            foreach (PurchaseInteraction p in all)
            {
                string holds = p.TryGetComponent(out ChestBehavior chest) ? Name(chest.currentPickup) : p.TryGetComponent(out ShopTerminalBehavior shop) ? Name(shop.pickup) : "";
                Note($"{p.name} {V(p.transform.position)} {p.cost} {p.costType} {holds}");
            }
            foreach (PurchaseInteraction p in all.Where(p => p && (p.GetComponent<ChestBehavior>() || p.GetComponent<ShopTerminalBehavior>() || p.GetComponent<OptionChestBehavior>() || p.GetComponent<ShrineChanceBehavior>())))
            {
                me.money = 100000;
                HashSet<NetworkInstanceId> before = Ids();
                Interactability can = p.GetInteractability(Guest.Body.GetComponent<Interactor>());
                Guest.Body.GetComponent<Interactor>().AttemptInteraction(p.gameObject);
                yield return new WaitForSeconds(2.5f);
                string dropped = string.Join(" ", InstanceTracker.GetInstancesList<GenericPickupController>().Where(i => !before.Contains(i.netId)).Select(i => Name(i.pickup)).OrderBy(n => n));
                Note($"{p.name} {V(p.transform.position)} {can} -> {dropped} | open {p.available}");
            }
            foreach (GenericPickupController item in InstanceTracker.GetInstancesList<GenericPickupController>().ToArray())
            {
                NetworkServer.Destroy(item.gameObject);
            }
            RunArtifactManager.instance.SetArtifactEnabledServer(RoR2Content.Artifacts.sacrificeArtifactDef, true);
            for (int i = 0; i < 60; i++)
            {
                CharacterMaster beetle = new MasterSummon { masterPrefab = MasterCatalog.FindMasterPrefab("BeetleMaster"), position = Guest.Body.footPosition + Vector3.up * 6f, rotation = Quaternion.identity, teamIndexOverride = TeamIndex.Monster, ignoreTeamMemberLimit = true, useAmbientLevel = true }.Perform();
                CharacterBody body = beetle.GetBody();
                body.healthComponent.TakeDamage(new DamageInfo { attacker = Guest.Body.gameObject, damage = 1e9f, position = body.corePosition });
            }
            yield return new WaitForSeconds(5f);
            Note("sacrifice " + string.Join(" ", InstanceTracker.GetInstancesList<GenericPickupController>().Select(i => Name(i.pickup)).OrderBy(n => n)));
            RunArtifactManager.instance.SetArtifactEnabledServer(RoR2Content.Artifacts.sacrificeArtifactDef, false);
        }

        /// <summary>Without the developers' own scenes. The ones of the Simulacrum only work there.</summary>
        public static bool Playable(SceneDef scene) => scene.cachedName.StartsWith("it") == RoR2.Run.instance is InfiniteTowerRun && !new[] { "artreview", "soul_perftest", "testotherbrother" }.Contains(scene.cachedName);

        /// <summary>Who the host lets in, with its real check of the list of mods.</summary>
        public static IEnumerator Lobby(bool isHost)
        {
            yield return Lab.Login();
            Lab.Say("network mods: " + string.Join(" | ", NetworkModCompatibilityHelper.networkModList));
            if (isHost)
            {
                RoR2.Console.instance.SubmitCmd(null, "host 1");
                yield return Lab.Until("lobby", () => PreGameController.instance, 60f);
                File.WriteAllText(System.IO.Path.Combine(Lab.Bus, "lobby"), "");
                yield return new WaitForSecondsRealtime(40f);
                Lab.Say($"players in the lobby: {NetworkUser.readOnlyInstancesList.Count}");
                Lab.Say("DONE");
                yield break;
            }
            yield return Lab.Until("host lobby", () => File.Exists(System.IO.Path.Combine(Lab.Bus, "lobby")), 240f);
            RoR2.Console.instance.SubmitCmd(null, "connect 127.0.0.1:7777");
            yield return new WaitForSecondsRealtime(15f);
            Lab.Say($"scene {SceneManager.GetActiveScene().name}, connected {NetworkClient.active}; on screen: {string.Join(" / ", UnityEngine.Object.FindObjectsOfType<RoR2.UI.SimpleDialogBox>().SelectMany(d => d.GetComponentsInChildren<TMPro.TMP_Text>()).Select(t => t.text.Replace("\n", " ")))}");
        }

        /// <summary>LAB_TESTS=plain: two players go through all the scenes and kill what appears. Shows which errors the game has on its own.</summary>
        public static IEnumerator Plain(bool isHost)
        {
            yield return Lab.Login();
            if (!isHost)
            {
                yield return Lab.Until("host lobby", () => File.Exists(System.IO.Path.Combine(Lab.Bus, "lobby")), 240f);
                RoR2.Console.instance.SubmitCmd(null, "connect 127.0.0.1:7777");
                yield break;
            }
            RoR2.Console.instance.SubmitCmd(null, "host 1");
            yield return Lab.Until("lobby", () => PreGameController.instance, 60f);
            File.WriteAllText(System.IO.Path.Combine(Lab.Bus, "lobby"), "");
            yield return Lab.Until("guest", () => NetworkUser.readOnlyInstancesList.Count >= 2, 240f);
            yield return new WaitForSecondsRealtime(2f);
            RoR2.Console.instance.SubmitCmd(NetworkUser.readOnlyLocalPlayersList[0], "pregame_start_run");
            yield return Lab.Until("bodies", Ready, 120f);
            foreach (SceneDef scene in SceneCatalog.allSceneDefs.Where(s => (Lab.Env("LAB_SCENES", "") == "" || Lab.Env("LAB_SCENES", "").Split(',').Contains(s.cachedName)) && !s.isOfflineScene && Playable(s) && (s.sceneType == SceneType.Stage || s.sceneType == SceneType.UntimedStage || s.sceneType == SceneType.Intermission || s.sceneType == SceneType.TimedIntermission)))
            {
                yield return new WaitForSeconds(2f);
                RoR2.Run.instance.AdvanceStage(scene);
                yield return Lab.Until(scene.cachedName, () => SceneManager.GetActiveScene().name == scene.cachedName && Ready(), 90f);
                Lab.Say("plain: " + scene.cachedName);
                foreach (PlayerCharacterMasterController player in PlayerCharacterMasterController.instances)
                {
                    player.master.GetBody().healthComponent.godMode = true;
                }
                for (int i = 0; i < 6; i++)
                {
                    yield return new WaitForSeconds(1f);
                    foreach (CharacterMaster enemy in CharacterMaster.readOnlyInstancesList.Where(m => m && m.teamIndex != TeamIndex.Player && m.teamIndex != TeamIndex.Neutral && m.GetBody()).ToArray())
                    {
                        enemy.GetBody().healthComponent.TakeDamage(new DamageInfo { damage = 1e9f, position = enemy.GetBody().corePosition, damageType = DamageType.BypassArmor });
                    }
                }
            }
            Lab.Say("DONE");
        }

        private static bool Ready() => RoR2.Run.instance && PlayerCharacterMasterController.instances.Count >= 2 && PlayerCharacterMasterController.instances.All(p => p.master && p.master.GetBody());

        private static HashSet<NetworkInstanceId> Ids() => new HashSet<NetworkInstanceId>(InstanceTracker.GetInstancesList<GenericPickupController>().Select(i => i.netId));
    }
}
