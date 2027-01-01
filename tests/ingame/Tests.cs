using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using PersonalLoot;
using RoR2;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.Networking;
using UnityEngine.UI;

namespace PersonalLootLab
{
    /// <summary>Runs on the host. Every check compares what the server has with what the guest's game says it sees.</summary>
    internal sealed partial class Tests
    {
        private PlayerCharacterMasterController host;
        private PlayerCharacterMasterController guest;
        private Vector3 spot;
        private int failed;

        /// <summary>Everybody rich and immortal, in a flat place, at the start of a run.</summary>
        private IEnumerator Prepare()
        {
            host = PlayerCharacterMasterController.instances.First(p => p.netId == Players.Local().netId);
            guest = PlayerCharacterMasterController.instances.First(p => !Players.IsLocal(p.netId));
            foreach (var player in PlayerCharacterMasterController.instances)
            {
                player.master.GetBody().healthComponent.godMode = true;
                player.master.money = 1000000;
            }
            // ShareSuite keeps the money of all players in one place and overwrites theirs.
            AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "ShareSuite")?.GetTypes().First(t => t.Name == "MoneySharingHooks").GetField("SharedMoneyValue").SetValue(null, 1000000);
            foreach (SurvivorPodController pod in UnityEngine.Object.FindObjectsOfType<SurvivorPodController>())
            {
                pod.GetComponent<VehicleSeat>().EjectPassenger();
            }
            yield return new WaitForSeconds(2f);
            Vector3 hostAt = host.master.GetBody().footPosition;
            yield return MoveGuest(hostAt + Vector3.right * 2f);
            spot = Flattest(hostAt);
            Settings.DebugLog.Value = true;
            Settings.Opening.Value = Opening.OnePays;
            yield return new WaitForSeconds(1f);
        }

        public IEnumerator RunAll()
        {
            On.RoR2.Util.GetExpAdjustedDropChancePercent += (orig, chance, body) => 100f;
            yield return Prepare();
            var tests = new Dictionary<string, Func<IEnumerator>>
            {
                ["prefabs"] = Prefabs, ["chest"] = Chest, ["command"] = Command, ["potential"] = Potential, ["shop"] = Shop, ["eachchest"] = EachChest,
                ["sacrifice"] = Sacrifice, ["boss"] = Boss, ["shrine"] = Shrine, ["targets"] = Targets, ["magnet"] = MagnetPull, ["waves"] = Waves, ["dead"] = Dead, ["deaditems"] = DeadItems, ["book"] = Book, ["slopes"] = Slopes, ["broken"] = Broken, ["bare"] = Bare, ["photo"] = Photo, ["three"] = Three, ["openables"] = Openables, ["unhooked"] = () => Array.Empty<object>().GetEnumerator(), ["amount"] = AmountOnStage,
                ["swap"] = Swap, ["rules"] = Rules, ["starstorm"] = Starstorm, ["ledge"] = Ledge, ["ping"] = Ping, ["focus"] = Focus, ["matrix"] = Matrix, ["rolls"] = Rolls, ["gear"] = Gear, ["rejoin"] = Rejoin, ["tour"] = Tour, ["delusion"] = Delusion, ["recycle"] = Recycle, ["mimic"] = Mimic, ["again"] = Again, ["save"] = Save, ["crowd"] = Crowd, ["events"] = Events, ["tower"] = Tower, ["off"] = Off, ["config"] = Config,
                ["perf"] = Perf, ["leave"] = Leave, ["census"] = Census, ["idle"] = () => Measure("idle", null, 0)
            };
            string wanted = Environment.GetEnvironmentVariable("LAB_TESTS");
            foreach (string name in string.IsNullOrEmpty(wanted) ? tests.Keys.ToArray() : wanted.Split(','))
            {
                Lab.Say("== " + name);
                int errors = Lab.OurErrors;
                yield return Clear();
                yield return Guard(name, tests[name]());
                if (name != "leave")
                {
                    yield return Lab.Ask("errors");
                    Check(name + ": no errors", Lab.OurErrors == errors && Lab.Reply == "0", $"host {Lab.OurErrors - errors}, guest {Lab.Reply}");
                }
            }
            Lab.Say($"RESULT {failed} failed");
        }

        /// <summary>Runs a test and those inside it. Unity would leave the outer ones waiting forever for one that throws.</summary>
        private IEnumerator Guard(string name, IEnumerator test)
        {
            var running = new Stack<IEnumerator>();
            running.Push(test);
            while (running.Count > 0)
            {
                bool more;
                try
                {
                    more = running.Peek().MoveNext();
                }
                catch (Exception e)
                {
                    Check(name + " did not throw", false, e.ToString());
                    yield break;
                }
                if (!more)
                {
                    running.Pop();
                }
                else if (running.Peek().Current is IEnumerator inner && !(inner is CustomYieldInstruction))
                {
                    running.Push(inner);
                }
                else
                {
                    yield return running.Peek().Current;
                }
            }
        }

        /// <summary>Each player's game decides where its own character is.</summary>
        private static IEnumerator MoveGuest(Vector3 to) => Lab.Ask(FormattableString.Invariant($"go {to.x} {to.y} {to.z}"));

        private void Check(string what, bool ok, string detail = "")
        {
            failed += ok ? 0 : 1;
            Lab.Say($"{(ok ? "PASS" : "FAIL")} {what} {detail}");
        }

        private static Vector3 Ground(Vector3 near)
        {
            return Physics.Raycast(near + Vector3.up * 30f, Vector3.down, out RaycastHit hit, 200f, LayerIndex.world.mask) ? hit.point : near + Vector3.down * (500f + near.x);
        }

        /// <summary>The most level place a short walk away, so that nothing rolls down a cliff.</summary>
        private static Vector3 Flattest(Vector3 from)
        {
            return Enumerable.Range(0, 72).Select(i => Ground(from + Quaternion.Euler(0f, i * 30f, 0f) * Vector3.forward * (12f + i / 12 * 3f)))
                .OrderBy(p => Enumerable.Range(0, 12).Max(i => Mathf.Abs(Ground(p + Quaternion.Euler(0f, i * 60f, 0f) * Vector3.forward * (i < 6 ? 4f : 8f)).y - p.y)) + Mathf.Abs(p.y - from.y) * 0.2f).First();
        }

        /// <summary>Solid ground that far from the middle, with room for a row of items. Some stages have nothing on one side.</summary>
        private Vector3 Away(float distance)
        {
            return Enumerable.Range(0, 24).Select(i => Ground(spot + Quaternion.Euler(0f, i * 15f, 0f) * Vector3.forward * distance))
                .OrderBy(p => new[] { -6f, -3f, 0f, 3f, 6f, 8f }.Max(x => Mathf.Abs(Ground(p + Vector3.right * x).y - spot.y))).First() + Vector3.up;
        }

        private static IEnumerator Clear()
        {
            foreach (Component pickup in InstanceTracker.GetInstancesList<GenericPickupController>().Cast<Component>()
                .Concat(InstanceTracker.GetInstancesList<PickupPickerController>().Where(p => p.GetComponent<Rigidbody>())).ToArray())
            {
                NetworkServer.Destroy(pickup.gameObject);
            }
            foreach (CharacterBody body in CharacterBody.readOnlyInstancesList.Where(b => !b.isPlayerControlled).ToArray())
            {
                NetworkServer.Destroy(body.gameObject);
            }
            yield return new WaitForSeconds(0.3f);
        }

        private GameObject Spawn(string path, Quaternion? rotation = null)
        {
            GameObject spawned = UnityEngine.Object.Instantiate(Addressables.LoadAssetAsync<GameObject>(path).WaitForCompletion(), spot, rotation ?? Quaternion.identity);
            NetworkServer.Spawn(spawned);
            return spawned;
        }

        private static IEnumerator Landed()
        {
            yield return new WaitForSeconds(0.3f);
            float end = Time.time + 6f;
            while (InstanceTracker.GetInstancesList<PickupDropletController>().Count > 0 && Time.time < end)
            {
                yield return null;
            }
            yield return new WaitForSeconds(0.4f);
        }

        private static void Buy(GameObject interactable, PlayerCharacterMasterController player)
        {
            player.master.GetBody().GetComponent<Interactor>().AttemptInteraction(interactable);
        }

        private static ItemTier Tier(string item) => ItemCatalog.GetItemDef(PickupCatalog.GetPickupDef(PickupCatalog.FindPickupIndex(item)).itemIndex)?.tier ?? ItemTier.NoTier;

        /// <summary>One item for each player: the guest gets only theirs, and the host has both but shows one.</summary>
        private IEnumerator OneEach(string what, bool sameTier = true)
        {
            yield return Agree(what);
            string[] here = Guest.Items().ToArray();
            yield return Lab.Ask("items");
            string[] there = Lab.Reply.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
            string detail = $"host=[{string.Join(" ", here)}] guest=[{string.Join(" ", there)}]";
            Check(what + ": two on the server", here.Length == 2, detail);
            Check(what + ": the guest received one", there.Length == 1 && there[0].Contains(":personal:visible"));
            Check(what + ": the host shows only its own", here.Count(i => i.EndsWith("visible")) == 1 && here.Any(i => i.EndsWith("hidden") && there.Length > 0 && i.Split(':')[0] == there[0].Split(':')[0]));
            if (sameTier && here.Length == 2)
            {
                string a = here[0].Split(':')[1], b = here[1].Split(':')[1];
                Check(what + ": same rarity, different item", a != b && Tier(a) == Tier(b), $"{a} / {b}");
            }
        }

        private static IEnumerator Prefabs()
        {
            foreach (string path in new[] { "RoR2/Base/Common/GenericPickup.prefab", "RoR2/Base/Command/CommandCube.prefab", "RoR2/DLC1/OptionPickup/OptionPickup.prefab",
                "RoR2/Base/Common/PickupDroplet.prefab", "RoR2/Base/MultiShopTerminal/MultiShopTerminal.prefab", "RoR2/Base/TripleShop/TripleShop.prefab", "RoR2/Base/Chest1/Chest1.prefab" })
            {
                GameObject prefab = null;
                try
                {
                    prefab = Addressables.LoadAssetAsync<GameObject>(path).WaitForCompletion();
                }
                catch (Exception)
                {
                }
                Lab.Say(prefab ? "PREFAB " + path + Tree(prefab.transform, "\n  ") : "PREFAB missing " + path);
                yield return null;
            }
        }

        private static string Tree(Transform node, string indent)
        {
            string text = $"{indent}{node.name} [layer {LayerMask.LayerToName(node.gameObject.layer)}{(node.gameObject.activeSelf ? "" : ", off")}] "
                + string.Join(", ", node.GetComponents<Component>().Where(c => c && !(c is Transform)).Select(c => c.GetType().Name + (c is Collider col && col.isTrigger ? "(trigger" + (c is SphereCollider sphere ? " radius " + sphere.radius : "") + ")" : "")));
            foreach (Transform child in node)
            {
                text += Tree(child, indent + "  ");
            }
            return text;
        }

        private IEnumerator Chest()
        {
            GameObject chest = Spawn("RoR2/Base/Chest1/Chest1.prefab");
            yield return new WaitForSeconds(0.5f);
            Buy(chest, host);
            yield return new WaitForSeconds(1f);
            yield return Landed();
            yield return OneEach("chest");

            // The host stands on the guest's item, and then the guest on their own.
            GenericPickupController theirs = InstanceTracker.GetInstancesList<GenericPickupController>().FirstOrDefault(p => p.GetComponent<LootOwner>().Owner == guest);
            if (!theirs)
            {
                yield break;
            }
            string item = PickupCatalog.GetPickupDef(theirs.pickup.pickupIndex).internalName;
            GenericPickupController mine = InstanceTracker.GetInstancesList<GenericPickupController>().First(p => p != theirs);
            NetworkServer.Destroy(mine.gameObject);
            Vector3 back = host.master.GetBody().footPosition;
            string had = Guest.Inventory(host.master.inventory);
            TeleportHelper.TeleportBody(host.master.GetBody(), theirs.transform.position);
            yield return new WaitForSeconds(1.5f);
            Check("chest: the host can't take the guest's item", theirs && Guest.Inventory(host.master.inventory) == had, $"{had} -> {Guest.Inventory(host.master.inventory)}");
            Check("chest: nor use it", theirs && theirs.GetInteractability(host.master.GetBody().GetComponent<Interactor>()) == Interactability.Disabled);
            TeleportHelper.TeleportBody(host.master.GetBody(), back);
            Vector3 guestBack = guest.master.GetBody().footPosition;
            if (theirs)
            {
                yield return MoveGuest(theirs.transform.position);
            }
            yield return new WaitForSeconds(1.5f);
            yield return Lab.Ask("me");
            Lab.Say($"item {(theirs ? Guest.V(theirs.transform.position) : "gone")}, guest's body here {Guest.V(guest.master.GetBody().corePosition)}, on their game {Lab.Reply}");
            yield return Lab.Ask("inventory");
            Check("chest: the guest picks up their item", !theirs && Lab.Reply.Length > 0, $"{item} -> {Lab.Reply}");
            Check("chest: and nobody else gets it", Guest.Inventory(host.master.inventory) == had, Guest.Inventory(host.master.inventory));
            yield return MoveGuest(guestBack);
            NetworkServer.Destroy(chest);
        }

        private IEnumerator Command()
        {
            yield return Cube("RoR2/Base/Chest1/Chest1.prefab");
            yield return Clear();
            yield return Cube("RoR2/Base/Chest2/Chest2.prefab");
        }

        private IEnumerator Cube(string from)
        {
            RunArtifactManager.instance.SetArtifactEnabledServer(RoR2Content.Artifacts.commandArtifactDef, true);
            GameObject chest = Spawn(from);
            yield return new WaitForSeconds(0.5f);
            Buy(chest, host);
            yield return new WaitForSeconds(1f);
            yield return Landed();
            yield return OneEach("command", false);
            RunArtifactManager.instance.SetArtifactEnabledServer(RoR2Content.Artifacts.commandArtifactDef, false);

            PickupPickerController cube = InstanceTracker.GetInstancesList<PickupPickerController>().FirstOrDefault(p => p.TryGetComponent(out LootOwner l) && l.Owner == guest);
            if (cube)
            {
                Vector3 guestBack = guest.master.GetBody().footPosition;
                yield return MoveGuest(cube.transform.position + Vector3.right * 2f);
                yield return new WaitForSeconds(0.5f);
                yield return Lab.Ask("use " + cube.netId);
                yield return new WaitForSeconds(0.7f);
                yield return Lab.Ask("inventory");
                string had = Lab.Reply;
                var prompt = cube.GetComponent<NetworkUIPromptController>();
                // The ones that are still locked can't be chosen.
                int option = Array.FindIndex(cube.options, o => o.available);
                Lab.Say($"in use {prompt.inUse}, by {prompt.currentParticipantMaster}, option {option} of {cube.options.Length}, can use {cube.GetInteractability(guest.master.GetBody().GetComponent<Interactor>())}, distance {Vector3.Distance(cube.transform.position, guest.master.GetBody().corePosition)}");
                yield return Lab.Ask($"choose {cube.netId} {option}");
                yield return new WaitForSeconds(0.7f);
                yield return new WaitForSeconds(1f);
                yield return Lab.Ask("items");
                string left = Lab.Reply;
                yield return Lab.Ask("inventory");
                Check("command: the guest's choice is only for them", !left.Contains("choice") && (left.Contains(":personal:visible") || Lab.Reply != had)
                    && !Guest.Items().Any(i => !i.Contains("choice") && !i.EndsWith("hidden")), $"on the ground [{left}], inventory {had} -> {Lab.Reply}");
                yield return MoveGuest(guestBack);
            }
            NetworkServer.Destroy(chest);
        }

        private IEnumerator Potential()
        {
            GameObject chest = Spawn("RoR2/DLC1/VoidTriple/VoidTriple.prefab");
            yield return new WaitForSeconds(0.5f);
            Buy(chest, host);
            yield return new WaitForSeconds(2f);
            yield return Landed();
            yield return OneEach("potential", false);
            string[] choices = Guest.Items().Select(i => i.Split(':')[1]).Distinct().ToArray();
            Check("potential: different choices", choices.Length == 2, string.Join(" / ", choices));
            NetworkServer.Destroy(chest);
        }

        private IEnumerator Shop()
        {
            GameObject shop = Spawn("RoR2/Base/TripleShop/TripleShop.prefab");
            yield return new WaitForSeconds(1f);
            GameObject[] terminals = shop.GetComponent<MultiShopController>().terminalGameObjects;
            string first = terminals[0].GetComponent<NetworkIdentity>().netId.ToString(), second = terminals[1].GetComponent<NetworkIdentity>().netId.ToString();
            PickupIndex sold = terminals[0].GetComponent<ShopTerminalBehavior>().CurrentPickupIndex();
            Buy(terminals[0], host);
            yield return Landed();
            string[] here = Guest.Items().ToArray();
            yield return Lab.Ask("items");
            Check("shop: only the buyer gets the item", here.Length == 1 && here[0].Contains(":personal:visible") && here[0].Contains(PickupCatalog.GetPickupDef(sold).internalName) && Lab.Reply == "", $"host=[{string.Join(" ", here)}] guest=[{Lab.Reply}]");
            var me = host.master.GetBody().GetComponent<Interactor>();
            Check("shop: closed for the buyer", terminals.All(t => t.GetComponent<PurchaseInteraction>().GetInteractability(me) == Interactability.Disabled));
            Check("shop: the buyer sees it closed", terminals.All(t => !t.GetComponent<ShopTerminalBehavior>().pickupDisplay.gameObject.activeInHierarchy)
                && !shop.GetComponent<MultiShopController>().ShouldDisplayHologram(host.master.GetBody().gameObject));
            yield return Lab.Ask("can " + first);
            Check("shop: still open for the guest, bought terminal included", Lab.Reply == "Available hologram=True item=True", Lab.Reply);
            uint money = guest.master.money;
            yield return Lab.Ask("use " + second);
            yield return Landed();
            yield return Lab.Ask("items");
            Check("shop: the guest pays and gets their own", Lab.Reply.Contains(":personal:visible") && guest.master.money < money, $"{Lab.Reply} paid {money - guest.master.money}");
            Check("shop: closed for good after the last one", !shop.GetComponent<MultiShopController>().available && terminals.All(t => !t.GetComponent<PurchaseInteraction>().available));
            yield return Lab.Ask("can " + first);
            Check("shop: the guest sees it closed", Lab.Reply.StartsWith("Disabled hologram=False"), Lab.Reply);
            NetworkServer.Destroy(shop);
        }

        private IEnumerator EachChest()
        {
            Settings.Opening.Value = Opening.EachPays;
            GameObject chest = Spawn("RoR2/Base/Chest1/Chest1.prefab");
            yield return new WaitForSeconds(0.5f);
            Buy(chest, host);
            yield return Landed();
            yield return Lab.Ask("items");
            Check("each pays: the first one opens only theirs", Guest.Items().Count() == 1 && Lab.Reply == "", string.Join(" ", Guest.Items()));
            yield return Lab.Ask("can " + chest.GetComponent<NetworkIdentity>().netId);
            Check("each pays: the chest waits for the guest", Lab.Reply.StartsWith("Available hologram=True"), Lab.Reply);
            yield return Lab.Ask("use " + chest.GetComponent<NetworkIdentity>().netId);
            yield return new WaitForSeconds(1f);
            yield return Landed();
            yield return OneEach("each pays");
            Check("each pays: now it is closed", !chest.GetComponent<PurchaseInteraction>().available);
            Settings.Opening.Value = Opening.OnePays;
            NetworkServer.Destroy(chest);
        }

        private IEnumerator Sacrifice()
        {
            RunArtifactManager.instance.SetArtifactEnabledServer(RoR2Content.Artifacts.sacrificeArtifactDef, true);
            Settings.ExtraSacrifice.Value = 100f;
            // Some mods cap the drop chance, so one enemy may not be enough.
            for (int i = 0; i < 15 && !Guest.Items().Any(); i++)
            {
                yield return Kill(1);
            }
            yield return OneEach("sacrifice");
            yield return Clear();
            Settings.ExtraSacrifice.Value = 0f;
            float average = (float)Enumerable.Range(0, 100000).Average(_ => Amount.SacrificeRolls());
            Check("sacrifice: with 2 players, 2 of every 3 rolls are kept", Mathf.Abs(average - 2f / 3f) < 0.01f, average.ToString("0.000"));
            int without = 0;
            int with = 0;
            for (int i = 0; i < 10; i++)
            {
                Settings.Toggle(Source.Sacrifice).Value = i % 2 == 0;
                yield return Kill(120);
                if (i % 2 == 0)
                {
                    with += Guest.Items().Count() / 2;
                }
                else
                {
                    without += Guest.Items().Count();
                }
                yield return Clear();
            }
            Check("sacrifice: and that is what drops in 600 kills", with > without * 0.55f && with < without * 0.8f, $"{with} for each player, {without} without the mod");
            Settings.Toggle(Source.Sacrifice).Value = false;
            yield return Clear();
            for (int i = 0; i < 15 && !Guest.Items().Any(); i++)
            {
                yield return Kill(1);
            }
            Check("sacrifice: off gives one shared item", Guest.Items().Count() == 1 && Guest.Items().First().Contains(":shared:visible"), string.Join(" ", Guest.Items()));
            Settings.Toggle(Source.Sacrifice).Value = true;
            RunArtifactManager.instance.SetArtifactEnabledServer(RoR2Content.Artifacts.sacrificeArtifactDef, false);
        }

        private IEnumerator Kill(int count)
        {
            for (int i = 0; i < count; i++)
            {
                CharacterMaster beetle = new MasterSummon
                {
                    masterPrefab = MasterCatalog.FindMasterPrefab("BeetleMaster"), position = spot + Vector3.up * 2f + Quaternion.Euler(0f, i * 6f, 0f) * Vector3.forward * (i % 5),
                    rotation = Quaternion.identity, teamIndexOverride = TeamIndex.Monster, ignoreTeamMemberLimit = true, useAmbientLevel = true
                }.Perform();
                CharacterBody body = beetle ? beetle.GetBody() : null;
                if (body)
                {
                    body.healthComponent.TakeDamage(new DamageInfo { attacker = host.master.GetBody().gameObject, damage = 1e9f, position = body.corePosition });
                }
                if (i % 10 == 9)
                {
                    yield return null;
                }
            }
            yield return Landed();
        }

        private static string Layers(Func<int, bool> which) => string.Join(", ", Enumerable.Range(0, 32).Where(which).Select(l => LayerMask.LayerToName(l) + l));

        private static IEnumerator Census()
        {
            Lab.Say("rigidbodies: " + string.Join(", ", UnityEngine.Object.FindObjectsOfType<Rigidbody>().GroupBy(b => b.name).OrderByDescending(g => g.Count()).Take(12).Select(g => $"{g.Count()} {g.Key}")));
            Lab.Say("scripts: " + string.Join(", ", UnityEngine.Object.FindObjectsOfType<MonoBehaviour>().GroupBy(b => b.GetType().Name).OrderByDescending(g => g.Count()).Take(25).Select(g => $"{g.Count()} {g.Key}")));
            Lab.Say("interactable mask: " + Layers(l => (LayerIndex.CommonMasks.interactable.value & (1 << l)) != 0));
            for (int a = 0; a < 32; a++)
            {
                Lab.Say($"layer {a} {LayerMask.LayerToName(a)} touches {Layers(l => !Physics.GetIgnoreLayerCollision(a, l))}");
            }
            yield break;
        }

        /// <summary>Everything in the game and its mods that gives loot, with the source it counts as, and one of each chest from other mods.</summary>
        private IEnumerator Openables()
        {
            GameObject[] all = ClientScene.prefabs.Values.Where(p => p && (p.GetComponent<ChestBehavior>() || p.GetComponent<OptionChestBehavior>()
                || p.GetComponent<RouletteChestController>() || p.GetComponent<MultiShopController>() || p.GetComponent<ShrineChanceBehavior>())).OrderBy(p => p.name).ToArray();
            if (Environment.GetEnvironmentVariable("LAB_TESTS").Contains("unhooked"))
            {
                Guest.Unhook();
            }
            Lab.Say("openables: " + string.Join(", ", all.Select(p => $"{p.name}={Settings.SourceOf(p.name)}")));
            foreach (string name in new[] { "Chest1", "Chest2", "QualityChest1", "QualityChest2" })
            {
                GameObject prefab = all.FirstOrDefault(p => p.name == name);
                if (!prefab)
                {
                    continue;
                }
                GameObject chest = UnityEngine.Object.Instantiate(prefab, spot, Quaternion.identity);
                NetworkServer.Spawn(chest);
                yield return new WaitForSeconds(0.5f);
                var purchase = chest.GetComponent<PurchaseInteraction>();
                Lab.Say($"{name} costs {purchase.cost} {CostTypeCatalog.GetCostTypeDef(purchase.costType)?.name}, table {chest.GetComponent<ChestBehavior>().dropTable}");
                float opened = Time.time;
                Buy(chest, host);
                while (InstanceTracker.GetInstancesList<PickupDropletController>().Count == 0 && Time.time < opened + 8f)
                {
                    yield return null;
                }
                Animator animator = chest.GetComponentInChildren<Animator>();
                Lab.Say($"dropped after {Time.time - opened:0.0} s, opened {chest.GetComponent<ChestBehavior>().isChestOpened}, state {chest.GetComponent<EntityStateMachine>().state}, rolled {chest.GetComponent<ChestBehavior>().currentPickup.pickupIndex}, animator {animator} {(animator ? animator.cullingMode.ToString() : "")}");
                yield return Landed();
                yield return OneEach(name);
                Lab.Say(string.Join(" ", InstanceTracker.GetInstancesList<GenericPickupController>().Select(p => PickupCatalog.GetPickupDef(p.pickup.pickupIndex).internalName)));
                NetworkServer.Destroy(chest);
                yield return Clear();
            }
        }

        private IEnumerator Boss()
        {
            var group = new GameObject("LabBoss").AddComponent<NetworkIdentity>().gameObject.AddComponent<CombatSquad>().gameObject.AddComponent<BossGroup>();
            yield return null;
            group.dropPosition = new GameObject("LabBossDrop").transform;
            group.dropPosition.position = spot + Vector3.up * 2f;
            group.dropTable = Addressables.LoadAssetAsync<PickupDropTable>("RoR2/Base/Common/dtTier2Item.asset").WaitForCompletion();
            group.bossDropChance = 0f;
            group.rng ??= new Xoroshiro128Plus(1);
            group.DropRewards();
            yield return Landed();
            yield return OneEach("boss");
            yield return Clear();
            group.bonusRewardCount = 1;
            group.DropRewards();
            yield return Landed();
            Check("boss: a Shrine of the Mountain gives one more each", Guest.Items().Count() == 4, Guest.Items().Count() + " on the server");
            UnityEngine.Object.Destroy(group.gameObject);
        }

        private IEnumerator Shrine()
        {
            GameObject shrine = Spawn("RoR2/Base/ShrineChance/ShrineChance.prefab");
            yield return new WaitForSeconds(0.5f);
            shrine.GetComponent<ShrineChanceBehavior>().failureChance = 0f;
            Buy(shrine, host);
            yield return Landed();
            yield return OneEach("shrine");
            NetworkServer.Destroy(shrine);
        }

        private IEnumerator Waves()
        {
            PickupDropTable table = Addressables.LoadAssetAsync<PickupDropTable>("RoR2/Base/Common/dtTier2Item.asset").WaitForCompletion();
            GameObject option = Addressables.LoadAssetAsync<GameObject>("RoR2/DLC1/OptionPickup/OptionPickup.prefab").WaitForCompletion();
            var target = new GameObject("LabTarget");
            target.transform.position = spot + Vector3.up * 2f;

            var holder = new GameObject("LabWave");
            holder.SetActive(false);
            var wave = holder.AddComponent<InfiniteTowerWaveController>();
            wave.spawnTarget = target;
            wave.rewardDropTable = table;
            wave.rewardOptionCount = 3;
            wave.rewardPickupPrefab = option;
            wave.rng = new Xoroshiro128Plus(1);
            wave.DropRewards();
            yield return Landed();
            Check("simulacrum: off, one for each player and all shared", Guest.Items().Count() == 2 && Guest.Items().All(i => i.EndsWith(":shared:visible")), string.Join(" ", Guest.Items()));
            yield return Clear();
            Settings.Toggle(Source.Simulacrum).Value = true;
            wave.DropRewards();
            yield return Landed();
            yield return OneEach("simulacrum", false);
            yield return Clear();

            Settings.Toggle(Source.VoidFields).Value = true;
            On.RoR2.ArenaMissionController.hook_ReadyNextNullWard skip = (orig, self) => { };
            On.RoR2.ArenaMissionController.ReadyNextNullWard += skip;
            var arena = holder.AddComponent<ArenaMissionController>();
            arena.combatDirectors = new CombatDirector[0];
            arena.playerRewardOrder = new[] { table };
            arena.currentRound = 1;
            arena.totalRoundsMax = 9;
            arena.numRewardOptions = 3;
            arena.pickupPrefab = option;
            arena.rewardSpawnPosition = target;
            arena.rng = new Xoroshiro128Plus(1);
            arena.EndRound();
            yield return Landed();
            yield return OneEach("void fields", false);
            On.RoR2.ArenaMissionController.ReadyNextNullWard -= skip;
            Settings.Toggle(Source.VoidFields).Value = Settings.Toggle(Source.Simulacrum).Value = false;
            UnityEngine.Object.Destroy(holder);
            UnityEngine.Object.Destroy(target);
        }

        private IEnumerator Dead()
        {
            LootOwner.Spawning = guest;
            GenericPickupController theirs = Drop(spot + Vector3.up);
            LootOwner.Spawning = null;
            Settings.ShareWhenOwnerDies.Value = true;
            guest.master.GetBody().healthComponent.godMode = false;
            guest.master.TrueKill();
            yield return new WaitForSeconds(1f);
            Check("dead: the guest is out", Players.IsDead(guest));
            Check("dead: with the option on, their item is for everybody", theirs && !theirs.GetComponent<LootOwner>().IsPersonal && Guest.Items().First().EndsWith(":shared:visible"), string.Join(" ", Guest.Items()));
            Settings.ShareWhenOwnerDies.Value = false;
            yield return Clear();
            GameObject chest = Spawn("RoR2/Base/Chest1/Chest1.prefab");
            yield return new WaitForSeconds(0.5f);
            Buy(chest, host);
            yield return new WaitForSeconds(1f);
            yield return Landed();
            Check("dead: they get nothing from a chest", Guest.Items().Count() == 1 && Guest.Items().First().EndsWith(":personal:visible"), string.Join(" ", Guest.Items()));
            NetworkServer.Destroy(chest);

            Settings.DeadPlayers.Value = DeadPlayers.StraightToInventory;
            Inventory theirItems = guest.master.inventory;
            foreach (ItemStorageType kind in new[] { ItemStorageType.Permanent, ItemStorageType.Temporary, ItemStorageType.Rental })
            {
                int[] Now() => Enumerable.Range(0, ItemCatalog.itemCount).Select(i => kind == ItemStorageType.Rental ? theirItems.GetItemCountRented((ItemIndex)i)
                    : kind == ItemStorageType.Temporary ? theirItems.GetItemCountTemp((ItemIndex)i) : theirItems.GetItemCountPermanent((ItemIndex)i)).ToArray();
                int total = Enumerable.Range(0, ItemCatalog.itemCount).Sum(i => theirItems.GetItemCountTotal((ItemIndex)i));
                int had = Now().Sum();
                yield return Clear();
                chest = Spawn("RoR2/Base/Chest1/Chest1.prefab");
                yield return new WaitForSeconds(0.5f);
                chest.GetComponent<ChestBehavior>().storageType = kind;
                chest.GetComponent<ChestBehavior>().Roll();
                Buy(chest, host);
                yield return new WaitForSeconds(1f);
                yield return Landed();
                int got = Now().Sum() - had, all = Enumerable.Range(0, ItemCatalog.itemCount).Sum(i => theirItems.GetItemCountTotal((ItemIndex)i)) - total;
                Check($"dead: straight to their inventory, {kind}", got == 1 && all == 1 && Guest.Items().Count() == 1 && Guest.Items().First().EndsWith(":personal:visible"), $"got {got} of that kind, {all} in total; {string.Join(" ", Guest.Items())}");
                NetworkServer.Destroy(chest);
            }

            Settings.DeadPlayers.Value = DeadPlayers.WaitOnGround;
            yield return Clear();
            chest = Spawn("RoR2/Base/Chest1/Chest1.prefab");
            yield return new WaitForSeconds(0.5f);
            Buy(chest, host);
            yield return new WaitForSeconds(1f);
            yield return Landed();
            Check("dead: their item waits for them", Guest.Items().Count() == 2 && Guest.Items().Count(i => i.EndsWith(":personal:hidden")) == 1, string.Join(" ", Guest.Items()));
            NetworkServer.Destroy(chest);
            Settings.DeadPlayers.Value = DeadPlayers.GetNothing;
            guest.master.Respawn(host.master.GetBody().footPosition, Quaternion.identity);
            yield return new WaitForSeconds(2f);
            guest.master.GetBody().healthComponent.godMode = true;
            yield return Lab.Ask("items");
            Check("dead: and they see it once they are back", Lab.Reply.EndsWith(":personal:visible") && !Lab.Reply.Contains(","), $"{Lab.Reply}, on the host {string.Join(" ", Guest.Items())}");
        }

        private IEnumerator Targets()
        {
            GameObject chest = Spawn("RoR2/Base/Chest1/Chest1.prefab");
            yield return new WaitForSeconds(0.5f);
            Buy(chest, host);
            yield return new WaitForSeconds(1f);
            yield return Landed();
            GenericPickupController theirs = InstanceTracker.GetInstancesList<GenericPickupController>().First(p => p.GetComponent<LootOwner>().Owner == guest);
            GenericPickupController mine = InstanceTracker.GetInstancesList<GenericPickupController>().First(p => p.GetComponent<LootOwner>().Owner == host);
            EquipmentSlot slot = host.master.GetBody().equipmentSlot, guestSlot = guest.master.GetBody().equipmentSlot;
            Ray At(EquipmentSlot from, GenericPickupController to) => new Ray(from.characterBody.corePosition, to.transform.position - from.characterBody.corePosition);
            Check("recycler: the host aims at its own item", slot.FindPickupController(At(slot, theirs), 180f, 100f, false, true) == mine);
            Check("recycler: the guest at theirs", guestSlot.FindPickupController(At(guestSlot, mine), 180f, 100f, false, true) == theirs);
            // In every order and from every side, with more of them around.
            int notTheirs = 0, hostNothing = 0, guestNothing = 0;
            for (int i = 0; i < 60; i++)
            {
                Vector3 near = spot + Quaternion.Euler(0f, i * 40f, 0f) * Vector3.forward * (i % 7) * 0.5f + Vector3.up;
                if (i % 5 == 0)
                {
                    Drop(RoR2.PickupCatalog.FindPickupIndex(RoR2Content.Items.Syringe.itemIndex), near, i % 2 == 0 ? host : guest);
                }
                Ray ray = new Ray(near + new Vector3(3f, 1f, i % 3), new Vector3(-3f, -1f, -(i % 3)));
                // The game swaps the host's ray for their camera's, wherever it looks.
                GenericPickupController hosts = slot.FindPickupController(ray, 180f, 200f, false, true), guests = guestSlot.FindPickupController(ray, 60f, 30f, false, true);
                hostNothing += hosts ? 0 : 1;
                guestNothing += guests ? 0 : 1;
                notTheirs += (hosts && hosts.GetComponent<LootOwner>().Owner != host ? 1 : 0) + (guests && guests.GetComponent<LootOwner>().Owner != guest ? 1 : 0);
            }
            Check("recycler: never finds somebody else's", notTheirs == 0, notTheirs + " of 120 searches");
            Check("recycler: always finds one of the user's", hostNothing + guestNothing == 0, $"nothing for the host {hostNothing}, for the guest {guestNothing}, of 60 each");
            Transform camera = CameraRigController.readOnlyInstancesList[0].sceneCam.transform;
            Lab.Say($"  the host's camera at {Guest.V(camera.position)} looks to {Guest.V(camera.forward)}, {Vector3.Angle(camera.forward, spot + Vector3.up - camera.position):0} degrees off the items; within 60 it finds {(slot.FindPickupController(new Ray(spot, Vector3.down), 60f, 30f, false, true) ? "one" : "nothing")}");
            Check("ping and scanner: hidden items are left out on the host", !theirs.GetComponent<NetworkIdentity>().isPingable && !theirs.ShouldShowOnScanner() && mine.ShouldShowOnScanner());
            NetworkServer.Destroy(chest);
        }

        private IEnumerator MagnetPull()
        {
            EquipmentIndex magnet = EquipmentCatalog.FindEquipmentIndex("PersonalLootMagnet");
            Check("magnet: in the catalog", magnet != EquipmentIndex.None);
            guest.master.inventory.SetEquipmentIndex(magnet, false);
            // The Recycler's cooldown, if it was used before.
            yield return Charged(guest);
            Vector3 away = Away(25f);
            Vector3 centre = guest.master.GetBody().corePosition;
            LootOwner.Spawning = guest;
            var theirs = Enumerable.Range(0, 5).Select(i => Drop(away + Vector3.right * i * 2f)).ToArray();
            LootOwner.Spawning = host;
            GenericPickupController notTheirs = Drop(away + Vector3.left * 3f);
            LootOwner.Spawning = null;
            GenericPickupController shared = Drop(away + Vector3.left * 6f);
            yield return new WaitForSeconds(2f);
            Vector3 stayed = notTheirs.transform.position;
            yield return Lab.Ask("equipment");
            NetworkInstanceId watched = theirs[0].netId;
            for (int i = 0; i < 6; i++)
            {
                yield return new WaitForSeconds(0.1f);
                yield return Lab.Ask("where " + watched);
                Lab.Say($"  {i}: server {(theirs[0] ? Guest.V(theirs[0].transform.position) : "taken")} guest {Lab.Reply}");
            }
            yield return new WaitForSeconds(1.5f);
            float[] distances = theirs.Append(shared).Select(p => p ? Vector3.Distance(p.transform.position, centre) : 0f).ToArray();
            Check("magnet: brings the user's items and the shared one", distances.All(d => d < 13f), string.Join(" ", distances.Select(d => d.ToString("0.0"))));
            Check("magnet: leaves the host's item", notTheirs && Vector3.Distance(stayed, notTheirs.transform.position) < 0.5f);
            host.master.inventory.SetEquipmentIndex(magnet, false);
            yield return new WaitForSeconds(0.2f);
            yield return Charged(host);
            Vector3 hostCentre = host.master.GetBody().corePosition;
            host.master.GetBody().equipmentSlot.ExecuteIfReady();
            yield return new WaitForSeconds(2f);
            Check("magnet: the host's brings the host's", !notTheirs || Vector3.Distance(notTheirs.transform.position, hostCentre) < 13f);
            foreach (GenericPickupController item in theirs.Append(shared).Where(p => p))
            {
                yield return Lab.Ask("where " + item.netId);
                Vector3 there = Guest.Parse(Lab.Reply);
                Check("magnet: ends in the same place on the guest's game", (there - item.transform.position).magnitude < 1f, $"server {Guest.V(item.transform.position)} guest {Lab.Reply}");
            }
        }

        private static GenericPickupController Drop(Vector3 position)
        {
            return GenericPickupController.CreatePickup(new GenericPickupController.CreatePickupInfo
            {
                position = position, rotation = Quaternion.identity, pickup = new UniquePickup(PickupCatalog.FindPickupIndex(RoR2Content.Items.Hoof.itemIndex))
            });
        }

        private static IEnumerator AmountOnStage()
        {
            Lab.Say("stage has " + string.Join(", ", UnityEngine.Object.FindObjectsOfType<PurchaseInteraction>().GroupBy(p => p.name.Replace("(Clone)", "")).Select(g => g.Count() + " " + g.Key)));
            yield break;
        }

        private IEnumerator Perf()
        {
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            Settings.DebugLog.Value = false;
            yield return Measure("nothing on the ground", null, 0);
            yield return Measure("200 drops with the mod, 200 for each player", host, 200);
            yield return Clear();
            yield return Measure("200 shared drops with the mod", null, 200);
            yield return Clear();
            Settings.DebugLog.Value = true;
        }

        private IEnumerator Bare()
        {
            Guest.Unhook();
            yield return Lab.Ask("unhook");
            yield return Measure("200 drops without any of the mod's hooks", null, 200);
        }

        private IEnumerator Measure(string what, PlayerCharacterMasterController owned, int count)
        {
            for (int i = 0; i < count; i++)
            {
                Vector3 position = spot + Quaternion.Euler(0f, i * 37f, 0f) * Vector3.forward * (2f + i * 0.05f) + Vector3.up * 2f;
                LootOwner.Spawning = owned;
                Drop(position);
                if (owned)
                {
                    LootOwner.Spawning = guest;
                    Drop(position);
                }
                LootOwner.Spawning = null;
                if (i % 20 == 19)
                {
                    yield return null;
                }
            }
            yield return new WaitForSeconds(4f);
            Frames.Report();
            yield return Lab.Ask("frames");
            yield return new WaitForSeconds(5f);
            string here = Frames.Report();
            yield return Lab.Ask("frames");
            Lab.Say($"PERF {what}: host {here} | guest {Lab.Reply}");
        }

        /// <summary>The same view on both screens: name-host.png and name-guest.png.</summary>
        private static IEnumerator Both(Vector3 from, Vector3 at, string name)
        {
            yield return Lab.Ask(FormattableString.Invariant($"photo {from.x} {from.y} {from.z} {at.x} {at.y} {at.z} {name}-guest.png"));
            Guest.Picture(from, at, name + "-host.png");
            yield return new WaitForSecondsRealtime(1f);
        }

        private static IEnumerator Say(string command)
        {
            RoR2.Console.instance.SubmitCmd(NetworkUser.readOnlyLocalPlayersList[0], command);
            yield return Lab.Ask("cmd " + command);
        }

        /// <summary>Pictures of a chest, some drops and a shop on both screens, of the magnet at work and of every page of the settings.</summary>
        private IEnumerator Photo()
        {
            foreach (SurvivorPodController pod in UnityEngine.Object.FindObjectsOfType<SurvivorPodController>())
            {
                NetworkServer.Destroy(pod.gameObject);
            }
            Settings.DebugLog.Value = false;
            yield return Say("hud_enable 0");
            CharacterBody me = host.master.GetBody();
            Vector3 ahead = Vector3.ProjectOnPlane(spot - me.corePosition, Vector3.up).normalized;
            Vector3 side = Vector3.Cross(Vector3.up, ahead);
            Quaternion facing = Quaternion.LookRotation(-ahead);
            Vector3 low = spot - ahead * 7f + Vector3.up * 2.6f, high = spot - ahead * 9f + Vector3.up * 4f, middle = spot + Vector3.up * 1.2f;
            TeleportHelper.TeleportBody(me, Ground(spot - side * 3.4f + ahead * 2f));
            yield return MoveGuest(Ground(spot + side * 3.4f + ahead * 2f));
            yield return new WaitForSeconds(1.5f);

            for (int i = 0; i < 3; i++)
            {
                GameObject chest = Spawn("RoR2/Base/Chest2/Chest2.prefab", facing);
                yield return new WaitForSeconds(1f);
                Buy(chest, host);
                yield return new WaitForSeconds(1.5f);
                yield return Landed();
                yield return Both(low, middle, "chest-" + i);
                Lab.Say(string.Join(" ", Guest.Items()));
                if (i == 2)
                {
                    foreach (string[] pair in new[] { new[] { "ChainLightning", "Feather" }, new[] { "Clover", "Behemoth" }, new[] { "Hoof", "Syringe" } })
                    {
                        yield return Clear();
                        for (int owner = 0; owner < 2; owner++)
                        {
                            LootOwner.Spawning = owner == 0 ? host : guest;
                            GenericPickupController.CreatePickup(new GenericPickupController.CreatePickupInfo { position = spot - ahead * 1.2f + Vector3.up, rotation = Quaternion.identity, pickup = new UniquePickup(PickupCatalog.FindPickupIndex(ItemCatalog.FindItemIndex(pair[owner]))) });
                        }
                        LootOwner.Spawning = null;
                        for (int turn = 0; turn < 3; turn++)
                        {
                            yield return new WaitForSeconds(0.7f);
                            yield return Both(spot - ahead * 5f + Vector3.up * 2f, spot - ahead * 1.2f + Vector3.up * 1.3f, $"icon-{pair[0]}-{turn}");
                        }
                    }
                }
                NetworkServer.Destroy(chest);
                yield return Clear();
            }

            string[] rarities = { "dtTier1Item", "dtTier2Item", "dtTier3Item", "dtEquipment" };
            PickupDropTable[] tables = rarities.Select(t => Addressables.LoadAssetAsync<PickupDropTable>($"RoR2/Base/Common/{t}.asset").WaitForCompletion()).ToArray();
            TeleportHelper.TeleportBody(me, Ground(spot - side * 2f + ahead * 5f));
            yield return MoveGuest(Ground(spot + side * 2f + ahead * 5f));
            for (int i = -2; i <= 2; i++)
            {
                using (DropContext.Begin(Source.SmallChest, tables[1]))
                {
                    PickupDropletController.CreatePickupDroplet(tables[1].GeneratePickup(LootRoll.Rng), Ground(spot + side * i * 2f) + Vector3.up, Vector3.up);
                }
            }
            LootOwner.Spawning = null;
            yield return Landed();
            yield return new WaitForSeconds(1f);
            yield return Both(low, middle, "drops");
            yield return Clear();

            GameObject shop = Spawn("RoR2/Base/TripleShop/TripleShop.prefab", facing);
            TeleportHelper.TeleportBody(me, Ground(spot - side * 3.4f + ahead * 1f));
            yield return MoveGuest(Ground(spot + side * 3.4f + ahead * 1f));
            yield return new WaitForSeconds(1.5f);
            Buy(shop.GetComponent<MultiShopController>().terminalGameObjects[0], host);
            yield return Landed();
            yield return new WaitForSeconds(1f);
            yield return Both(high, middle, "shop");
            yield return Both(spot + ahead * 9f + Vector3.up * 4f, middle, "shop-back");
            NetworkServer.Destroy(shop);
            yield return Clear();

            EquipmentIndex magnet = EquipmentCatalog.FindEquipmentIndex("PersonalLootMagnet");
            GenericPickupController.CreatePickup(new GenericPickupController.CreatePickupInfo { position = Ground(spot) + Vector3.up, rotation = Quaternion.identity, pickup = new UniquePickup(PickupCatalog.FindPickupIndex(magnet)) });
            yield return new WaitForSeconds(1.5f);
            yield return Both(spot - ahead * 3.5f + Vector3.up * 1.8f, spot + Vector3.up * 0.9f, "magnet");
            yield return Clear();
            TeleportHelper.TeleportBody(me, Ground(spot));
            yield return MoveGuest(Ground(spot - side * 40f));
            LootOwner.Spawning = host;
            for (int i = 0; i < 40; i++)
            {
                Vector3 at = Ground(spot + Quaternion.Euler(0f, i * 137.5f, 0f) * ahead * (13f + i));
                if (Mathf.Abs(at.y - spot.y) < 12f)
                {
                    GenericPickupController.CreatePickup(new GenericPickupController.CreatePickupInfo { position = at + Vector3.up, rotation = Quaternion.identity, pickup = tables[i % tables.Length].GeneratePickup(LootRoll.Rng) });
                }
            }
            LootOwner.Spawning = null;

            // As it is while playing, with the note the game shows on picking the magnet up.
            var profile = LocalUserManager.GetFirstLocalUser().userProfile;
            profile.tutorialDifficulty.shouldShow = profile.tutorialSprint.shouldShow = profile.tutorialEquipment.shouldShow = false;
            Chat.Clear();
            host.master.money = 245;
            me.master.inventory.SetEquipmentIndex(magnet, false);
            yield return Say("hud_enable 1");
            CameraRigController.readOnlyInstancesList[0].enabled = true;
            CharacterMasterNotificationQueue.PushEquipmentNotification(host.master, magnet);
            yield return new WaitForSeconds(2f);
            ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(Lab.Bus, "hud.png"));
            yield return new WaitForSecondsRealtime(1f);
            yield return Say("hud_enable 0");

            // The magnet at work, one picture per step of a thirtieth of a second.
            Vector3 wide = spot - ahead * 15f + Vector3.up * 8f, centre = spot + ahead * 4f + Vector3.up;
            Time.captureFramerate = 30;
            for (int i = 0; i < 70; i++)
            {
                if (i == 10)
                {
                    me.equipmentSlot.ExecuteIfReady();
                }
                Guest.Picture(wide, centre, $"pull-{i:00}.png");
                yield return null;
            }
            Time.captureFramerate = 0;
            CameraRigController.readOnlyInstancesList[0].enabled = true;
            yield return new WaitForSecondsRealtime(1f);
            ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(Lab.Bus, "magnet-after.png"));
            yield return new WaitForSecondsRealtime(1f);
            yield return Say("hud_enable 1");
            yield return Clear();
            yield return SettingsPages();
        }

        private static IEnumerator SettingsPages()
        {
            RoR2.Console.instance.SubmitCmd(NetworkUser.readOnlyLocalPlayersList[0], "pause");
            yield return new WaitForSecondsRealtime(1f);
            UnityEngine.Object.FindObjectOfType<RoR2.UI.PauseScreenController>().OpenSettingsMenu();
            // Without the mouse, which would highlight whatever is under it.
            foreach (RoR2.UI.MPEventSystem events in RoR2.UI.MPEventSystem.readOnlyInstancesList)
            {
                foreach (UnityEngine.EventSystems.BaseInputModule input in events.GetComponents<UnityEngine.EventSystems.BaseInputModule>())
                {
                    input.enabled = false;
                }
            }
            On.RoR2.UI.CursorIndicatorController.SetCursor += (orig, self, set, image, color) => self.gameObject.SetActive(false);
            yield return new WaitForSecondsRealtime(1f);
            var tabs = UnityEngine.Object.FindObjectsOfType<RoR2.UI.HGHeaderNavigationController>().First(h => h.headers.Any(t => t.headerName.Contains("Mod")));
            tabs.ChooseHeader(tabs.headers.First(h => h.headerName.Contains("Mod")).headerName);
            yield return new WaitForSecondsRealtime(1f);
            Buttons("ModListButton (PersonalLoot)").First().onClick.Invoke();
            yield return new WaitForSecondsRealtime(1f);
            string[] pages = Buttons("Category Button, ").Select(b => b.name).ToArray();
            Lab.Say("pages: " + string.Join(" | ", pages));
            for (int i = 0; i < pages.Length; i++)
            {
                Component strip = UnityEngine.Object.FindObjectsOfType<ScrollRect>().First(s => s.GetType().Name == "CategoryScrollRect");
                strip.GetType().GetMethod("SetPage", (System.Reflection.BindingFlags)(-1)).Invoke(strip, new object[] { i / 4, true });
                Buttons(pages[i]).First().onClick.Invoke();
                yield return new WaitForSecondsRealtime(1f);
                yield return Shoot(i + 1);
            }
        }

        private static IEnumerator Shoot(int page)
        {
            RoR2.UI.HGButton[] options = Buttons("").Where(b => (b.hoverToken ?? "").StartsWith("RISK_OF_OPTIONS")).OrderByDescending(b => b.transform.position.y).ToArray();
            ScrollRect scroll = options[0].GetComponentInParent<ScrollRect>();
            bool two = scroll.content.rect.height > scroll.viewport.rect.height + 5f;
            Lab.Say($"page {page}: {options.Length} options, {scroll.content.rect.height:0} of {scroll.viewport.rect.height:0}");
            for (int part = 0; part < (two ? 3 : 1); part++)
            {
                scroll.verticalNormalizedPosition = 1f - part / 2f;
                RoR2.UI.HGButton shown = options[part == 0 ? 0 : part == 1 ? options.Length / 2 : options.Length - 1];
                shown.Select();
                yield return new WaitForSecondsRealtime(0.5f);
                shown.onSelect.Invoke();
                scroll.verticalNormalizedPosition = 1f - part / 2f;
                yield return new WaitForSecondsRealtime(0.5f);
                ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(Lab.Bus, $"settings-{page}{"abc"[part]}.png"));
                yield return new WaitForSecondsRealtime(0.7f);
            }
        }

        private static IEnumerable<RoR2.UI.HGButton> Buttons(string name) => UnityEngine.Object.FindObjectsOfType<RoR2.UI.HGButton>().Where(b => b.name.StartsWith(name)).OrderBy(b => b.transform.GetSiblingIndex());

        /// <summary>Two players on the host's screen and the guest.</summary>
        private IEnumerator Three()
        {
            PlayerCharacterMasterController second = PlayerCharacterMasterController.instances.First(p => p != host && p != guest);
            second.master.money = 1000000;
            Check("three: players", Run.instance.participatingPlayerCount == 3 && Players.IsLocal(second.netId));

            GameObject chest = Spawn("RoR2/Base/Chest1/Chest1.prefab");
            yield return new WaitForSeconds(0.5f);
            Buy(chest, second);
            yield return new WaitForSeconds(1f);
            yield return Landed();
            string[] here = Guest.Items().ToArray();
            yield return Lab.Ask("items");
            var owners = InstanceTracker.GetInstancesList<GenericPickupController>().Select(p => p.GetComponent<LootOwner>().Owner).ToArray();
            Check("three: a chest gives one different item to each", here.Length == 3 && owners.Distinct().Count() == 3 && here.Select(i => i.Split(':')[1]).Distinct().Count() == 3, string.Join(" ", here));
            Check("three: both players on the host's screen see theirs", here.Count(i => i.EndsWith(":visible")) == 2);
            Check("three: the guest receives one", Lab.Reply.Split(',').Length == 1 && Lab.Reply.EndsWith(":personal:visible"), Lab.Reply);
            NetworkServer.Destroy(chest);
            yield return Clear();

            GameObject shop = Spawn("RoR2/Base/TripleShop/TripleShop.prefab");
            yield return new WaitForSeconds(1f);
            GameObject[] terminals = shop.GetComponent<MultiShopController>().terminalGameObjects;
            Interactability Can(PlayerCharacterMasterController player, int terminal) => terminals[terminal].GetComponent<PurchaseInteraction>().GetInteractability(player.master.GetBody().GetComponent<Interactor>());
            Buy(terminals[0], host);
            yield return Landed();
            Check("three: after the first buyer, the other two can", Can(host, 1) == Interactability.Disabled && Can(second, 0) == Interactability.Available && Can(guest, 1) == Interactability.Available);
            Buy(terminals[0], second);
            yield return Landed();
            Check("three: after the second, only the guest", Can(second, 1) == Interactability.Disabled && Can(guest, 0) == Interactability.Available && shop.GetComponent<MultiShopController>().available);
            yield return Lab.Ask("use " + terminals[2].GetComponent<NetworkIdentity>().netId);
            yield return Landed();
            here = Guest.Items().ToArray();
            Check("three: one item each and the shop closes", here.Length == 3 && !shop.GetComponent<MultiShopController>().available, string.Join(" ", here));
            NetworkServer.Destroy(shop);
            yield return Clear();

            Settings.Opening.Value = Opening.EachPays;
            chest = Spawn("RoR2/Base/Chest1/Chest1.prefab");
            yield return new WaitForSeconds(0.5f);
            Buy(chest, host);
            yield return new WaitForSeconds(1f);
            Buy(chest, second);
            yield return new WaitForSeconds(1f);
            yield return Lab.Ask("use " + chest.GetComponent<NetworkIdentity>().netId);
            yield return new WaitForSeconds(1.5f);
            yield return Landed();
            here = Guest.Items().ToArray();
            Check("three: each opens the chest once", here.Length == 3 && here.Select(i => i.Split(':')[1]).Distinct().Count() == 3 && !chest.GetComponent<PurchaseInteraction>().available, string.Join(" ", here));
            Settings.Opening.Value = Opening.OnePays;
            NetworkServer.Destroy(chest);
        }

        private IEnumerator Leave()
        {
            LootOwner.Spawning = guest;
            GenericPickupController left = Drop(spot + Vector3.up);
            LootOwner.Spawning = null;
            yield return new WaitForSeconds(0.5f);
            yield return Lab.Ask("quit");
            yield return new WaitForSeconds(3f);
            Check("leave: the guest's item is now for everybody", left && !left.GetComponent<LootOwner>().IsPersonal && Guest.Items().First().EndsWith(":shared:visible"), string.Join(" ", Guest.Items()));
        }
    }
}
