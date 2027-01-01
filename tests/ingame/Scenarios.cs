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
    /// <summary>Less common situations: swaps, cliffs, pings, every openable in every mode, whole runs.</summary>
    internal sealed partial class Tests
    {
        private static PickupIndex Pickup(string item) => PickupCatalog.FindPickupIndex(item);

        private static GenericPickupController Drop(PickupIndex pickup, Vector3 position, PlayerCharacterMasterController owner)
        {
            LootOwner.Spawning = owner;
            var info = new GenericPickupController.CreatePickupInfo { position = position, rotation = Quaternion.identity, pickup = new UniquePickup(pickup) };
            GenericPickupController dropped = GenericPickupController.CreatePickup(info);
            LootOwner.Spawning = null;
            return dropped;
        }

        private static IEnumerable<GenericPickupController> Pickups => InstanceTracker.GetInstancesList<GenericPickupController>();

        private static Interactor Hands(PlayerCharacterMasterController player) => player.master.GetBody().GetComponent<Interactor>();

        private static PlayerCharacterMasterController OwnerOf(Component pickup) => pickup.GetComponent<LootOwner>().Owner;

        private IEnumerator Swap()
        {
            EquipmentIndex blast = RoR2Content.Equipment.CommandMissile.equipmentIndex, saw = RoR2Content.Equipment.Saw.equipmentIndex;
            guest.master.inventory.SetEquipmentIndex(blast, false);
            host.master.inventory.SetEquipmentIndex(EquipmentIndex.None, false);
            GenericPickupController item = Drop(PickupCatalog.FindPickupIndex(saw), spot + Vector3.up, guest);
            yield return new WaitForSeconds(2f);
            yield return Lab.Ask("use " + item.netId);
            yield return new WaitForSeconds(1.5f);
            Check("swap: the guest has the new equipment", guest.master.inventory.currentEquipmentIndex == saw);
            Check("swap: the old one is on the ground for everybody", item && item.pickup.pickupIndex == PickupCatalog.FindPickupIndex(blast) && !item.GetComponent<LootOwner>().IsPersonal
                && Guest.Items().Single().EndsWith(":shared:visible"), string.Join(" ", Guest.Items()));
            yield return Lab.Ask("items");
            Check("swap: on the guest's game too", Lab.Reply.EndsWith("CommandMissile:shared:visible"), Lab.Reply);
            Vector3 back = host.master.GetBody().footPosition;
            TeleportHelper.TeleportBody(host.master.GetBody(), item.transform.position);
            yield return new WaitForSeconds(2.5f);
            Check("swap: the host can take it", !item && host.master.inventory.currentEquipmentIndex == blast, "has " + host.master.inventory.currentEquipmentIndex);
            yield return Lab.Ask("items");
            Check("swap: and nothing is left", Lab.Reply == "" && !Guest.Items().Any(), Lab.Reply);
            TeleportHelper.TeleportBody(host.master.GetBody(), back);
            host.master.inventory.SetEquipmentIndex(EquipmentIndex.None, false);
            guest.master.inventory.SetEquipmentIndex(EquipmentIndex.None, false);
        }

        /// <summary>What the magnet's setting does to the run, and that both games agree on the rules whatever the guest's settings say.</summary>
        private IEnumerator Rules()
        {
            string here = Guest.RulesHere();
            yield return Lab.Ask("rules");
            Check("rules: the same on both games", here == Lab.Reply, $"host {here}, guest {Lab.Reply}");
            PickupIndex magnet = PickupCatalog.FindPickupIndex(EquipmentCatalog.FindEquipmentIndex("PersonalLootMagnet"));
            foreach (bool on in new[] { false, true })
            {
                Magnet.Enabled.Value = on;
                NewRules();
                Check($"rules: magnet {(on ? "on" : "off")}", Places(magnet).All(p => p == on), string.Join(" ", Places(magnet)));
            }
        }

        private static void NewRules()
        {
            Run run = Run.instance;
            run.OnRuleBookUpdated(run.networkRuleBookComponent);
            run.BuildDropTable();
            PickupTransmutationManager.RebuildAvailablePickupGroups(run);
        }

        /// <summary>Everywhere a piece of equipment can come from.</summary>
        private static bool[] Places(PickupIndex equipment) => new[]
        {
            Run.instance.IsPickupAvailable(equipment), Run.instance.availableEquipmentDropList.Contains(equipment),
            PickupTransmutationManager.GetAvailableGroupFromPickupIndex(PickupCatalog.FindPickupIndex(RoR2Content.Equipment.Saw.equipmentIndex)).Contains(equipment),
            EquipmentCatalog.enigmaEquipmentList.Contains(equipment.equipmentIndex), EquipmentCatalog.randomTriggerEquipmentList.Contains(equipment.equipmentIndex)
        };

        /// <summary>Only with Starstorm 2 installed: which of the two magnets can drop, and what theirs does to personal items.</summary>
        private IEnumerator Starstorm()
        {
            EquipmentDef simple = EquipmentCatalog.equipmentDefs.FirstOrDefault(e => e.nameToken == "SS2_EQUIP_MAGNET_NAME");
            Check("starstorm: its magnet is in the catalog", simple);
            if (!simple)
            {
                yield break;
            }
            PickupIndex ours = PickupCatalog.FindPickupIndex(EquipmentCatalog.FindEquipmentIndex("PersonalLootMagnet"));
            PickupIndex theirs = PickupCatalog.FindPickupIndex(simple.equipmentIndex);
            Check("starstorm: replaced since the start of the run", Places(ours).All(p => p) && !Places(theirs).Any(p => p), $"ours {string.Join(" ", Places(ours))}, theirs {string.Join(" ", Places(theirs))}");
            foreach ((bool on, bool replace) in new[] { (true, false), (false, true), (false, false), (true, true) })
            {
                Magnet.Enabled.Value = on;
                Magnet.ReplaceStarstorm.Value = replace;
                NewRules();
                bool drops = !(on && replace);
                Check($"starstorm: magnet {(on ? "on" : "off")}, replace {(replace ? "on" : "off")}", Places(ours).All(p => p == on) && Places(theirs).All(p => p == drops), $"ours {string.Join(" ", Places(ours))}, theirs {string.Join(" ", Places(theirs))}");
            }
            Check("starstorm: in the random lists only once", EquipmentCatalog.randomTriggerEquipmentList.Distinct().Count() == EquipmentCatalog.randomTriggerEquipmentList.Count && EquipmentCatalog.enigmaEquipmentList.Distinct().Count() == EquipmentCatalog.enigmaEquipmentList.Count);

            // The reason to replace it. Written down and not checked, as it is the other mod's.
            Vector3 away = Away(25f);
            var guests = Enumerable.Range(0, 5).Select(i => Drop(Pickup("ItemIndex.Hoof"), away + Vector3.right * i * 2f, guest)).ToArray();
            var hosts = Enumerable.Range(0, 3).Select(i => Drop(Pickup("ItemIndex.Hoof"), away + Vector3.left * (i + 1) * 2f, host)).ToArray();
            yield return new WaitForSeconds(2f);
            Vector3[] before = guests.Select(p => p.transform.position).ToArray();
            host.master.inventory.SetEquipmentIndex(simple.equipmentIndex, false);
            yield return new WaitForSeconds(0.2f);
            yield return Charged(host);
            host.master.GetBody().equipmentSlot.ExecuteIfReady();
            yield return new WaitForSeconds(5f);
            for (int i = 0; i < guests.Length; i++)
            {
                if (!guests[i])
                {
                    Lab.Say($"  starstorm's own magnet, used by the host: item {i} of the guest was taken");
                    continue;
                }
                yield return Lab.Ask("where " + guests[i].netId);
                Vector3 now = guests[i].transform.position;
                Lab.Say($"  starstorm's own magnet, used by the host: item {i} of the guest moved {Vector3.Distance(before[i], now):0.0} m, and the guest sees it {(Lab.Reply == "missing" ? "nowhere" : Vector3.Distance(Guest.Parse(Lab.Reply), now).ToString("0.0") + " m away from there")}");
            }
            host.master.inventory.SetEquipmentIndex(EquipmentIndex.None, false);
        }

        /// <summary>Nothing under the circle where items would stop: they can't be left to fall off the map.</summary>
        private IEnumerator Ledge()
        {
            EquipmentIndex magnet = EquipmentCatalog.FindEquipmentIndex("PersonalLootMagnet");
            GameObject rock = GameObject.CreatePrimitive(PrimitiveType.Cube);
            rock.layer = LayerIndex.world.intVal;
            rock.transform.position = spot + Vector3.up * 45f;
            rock.transform.localScale = new Vector3(5f, 2f, 5f);
            CharacterBody me = host.master.GetBody();
            Vector3 back = me.footPosition;
            TeleportHelper.TeleportBody(me, rock.transform.position + Vector3.up * 1.2f);
            yield return new WaitForSeconds(1f);
            host.master.inventory.SetEquipmentIndex(magnet, false);
            yield return Charged(host);
            var items = Enumerable.Range(0, 8).Select(i => Drop(Pickup("ItemIndex.Hoof"), spot + Vector3.up * 2f + Vector3.right * i, host)).ToArray();
            yield return new WaitForSeconds(1f);
            int had = host.master.inventory.GetItemCountPermanent(RoR2Content.Items.Hoof);
            me.equipmentSlot.ExecuteIfReady();
            yield return new WaitForSeconds(5f);
            int got = host.master.inventory.GetItemCountPermanent(RoR2Content.Items.Hoof) - had;
            bool came = got > 0 || items.Any(i => i && i.transform.position.y > spot.y + 20f);
            // On the rock, or on real ground that happens to be below and where it can be picked up.
            Check("ledge: no item is lost over the edge", came && got + items.Count(i => i && Physics.Raycast(i.transform.position, Vector3.down, 3f, LayerIndex.world.mask)) == 8,
                $"{got} picked up, left at {string.Join(" ", items.Where(i => i).Select(i => Guest.V(i.transform.position)))}, rock {Guest.V(rock.transform.position)}");
            host.master.inventory.SetEquipmentIndex(EquipmentIndex.None, false);
            host.master.inventory.RemoveItemPermanent(RoR2Content.Items.Hoof, got);
            TeleportHelper.TeleportBody(me, back);
            UnityEngine.Object.Destroy(rock);
            yield return new WaitForSeconds(1f);
        }

        /// <summary>The magnet all over the map: where the items end up, when nobody walks over them.</summary>
        private IEnumerator Slopes()
        {
            var use = typeof(Magnet).GetMethod("Use", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
            int total = 0, far = 0, lost = 0;
            float worst = 0f;
            foreach (string stage in new[] { "village", "golemplains", "blackbeach" })
            {
                Run.instance.AdvanceStage(SceneCatalog.FindSceneDef(stage));
                yield return Lab.Until(stage, () => SceneManager.GetActiveScene().name == stage && Stage.instance && Ready(), 60f);
                yield return new WaitForSeconds(6f);
                CharacterBody me = host.master.GetBody();
                me.healthComponent.godMode = true;
                var places = SceneInfo.instance.groundNodes.nodes;
                var random = new System.Random(7);
                for (int i = 0; i < 16; i++)
                {
                    TeleportHelper.TeleportBody(me, places[random.Next(places.Length)].position + Vector3.up);
                    yield return new WaitForSeconds(0.7f);
                    Vector3 centre = me.corePosition;
                    // Lunar items need the key.
                    var items = Enumerable.Range(0, 8).Select(n => Drop(Pickup("ItemIndex.RepeatHeal"), centre + Vector3.up * 3f + Vector3.right * (n - 4), host)).ToArray();
                    yield return new WaitForSeconds(0.3f);
                    use.Invoke(null, new object[] { me });
                    yield return new WaitForSeconds(4f);
                    float[] distances = items.Select(p => p ? Vector3.Distance(p.transform.position, centre) : float.MaxValue).ToArray();
                    total += 8;
                    lost += distances.Count(d => d == float.MaxValue);
                    far += distances.Count(d => d > 15f);
                    worst = Mathf.Max(worst, distances.Where(d => d < float.MaxValue).DefaultIfEmpty(0f).Max());
                    if (distances.Any(d => d > 15f))
                    {
                        Lab.Say($"  {stage} at {Guest.V(centre)}: {string.Join(" ", distances.Select(d => d.ToString("0")))}");
                    }
                    yield return Clear();
                }
            }
            Check("slopes: items stay close", far <= total / 50, $"{far} of {total} ended more than 15 m away, {lost} gone, worst {worst:0} m");
            spot = Flattest(host.master.GetBody().footPosition);
        }

        /// <summary>A new equipment keeps the cooldown of the one before.</summary>
        private static IEnumerator Charged(PlayerCharacterMasterController player)
        {
            for (float end = Time.time + 60f; Time.time < end && player.master.GetBody().equipmentSlot.stock == 0;)
            {
                yield return null;
            }
        }

        /// <summary>Every item there is goes straight to somebody dead who has money, and then the next stage has to start as always.</summary>
        private IEnumerator DeadItems()
        {
            // As while they are still loading the stage.
            guest.master.DestroyBody();
            yield return new WaitForSeconds(0.5f);
            GameObject chest = Spawn("RoR2/Base/Chest1/Chest1.prefab");
            yield return new WaitForSeconds(0.5f);
            Buy(chest, host);
            yield return Dropped();
            Check("deaditems: without a body but not dead, they get their item", !guest.master.hasBody && !Players.IsDead(guest) && Pickers().Count(p => OwnerOf(p) == guest) == 1, string.Join(" ", Guest.Items()));
            NetworkServer.Destroy(chest);
            yield return Clear();
            guest.master.Respawn(host.master.GetBody().footPosition, Quaternion.identity);
            yield return new WaitForSeconds(2f);

            Settings.DeadPlayers.Value = DeadPlayers.StraightToInventory;
            guest.master.GetBody().healthComponent.godMode = false;
            guest.master.TrueKill();
            yield return Lab.Until("no body", () => !guest.master.hasBody, 20f);
            Check("deaditems: the guest is out", Players.IsDead(guest) && !guest.master.hasBody);
            var give = typeof(Drops).GetMethod("GiveDirectly", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
            Inventory theirs = guest.master.inventory;
            var wrong = new List<string>();
            var waiting = new List<string>();
            int given = 0;
            foreach (ItemDef item in ItemCatalog.allItems.Select(ItemCatalog.GetItemDef).Where(i => i.tier != ItemTier.NoTier && !i.hidden && PickupCatalog.FindPickupIndex(i.itemIndex) != RoR2.PickupIndex.none).ToArray())
            {
                guest.master.money = 1000;
                int had = theirs.GetItemCountTotal(item.itemIndex);
                try
                {
                    if (!(bool)give.Invoke(null, new object[] { guest, new GenericPickupController.CreatePickupInfo { pickup = new UniquePickup(PickupCatalog.FindPickupIndex(item.itemIndex)) } }))
                    {
                        waiting.Add(item.name);
                    }
                    else if (theirs.GetItemCountTotal(item.itemIndex) == had + 1)
                    {
                        given++;
                    }
                    else
                    {
                        wrong.Add(item.name + " not given");
                    }
                }
                catch (Exception e)
                {
                    wrong.Add(item.name + " " + (e.InnerException ?? e).GetType().Name);
                }
                if (!Players.IsDead(guest))
                {
                    wrong.Add(item.name + " no longer dead");
                    break;
                }
                yield return null;
            }
            Check("deaditems: all given or waiting for them", wrong.Count == 0 && given > 100, $"{given} given, waiting: {string.Join(" ", waiting)}, wrong: {string.Join(" ", wrong)}");
            Settings.DeadPlayers.Value = DeadPlayers.GetNothing;
            foreach (string next in new[] { "blackbeach", "foggyswamp" })
            {
                Run.instance.AdvanceStage(SceneCatalog.FindSceneDef(next));
                yield return Lab.Until(next, () => SceneManager.GetActiveScene().name == next && Stage.instance && Ready(), 60f);
                yield return new WaitForSeconds(6f);
                Check($"deaditems: both are in {next} and it has started", Ready() && TeleporterInteraction.instance && guest.master.GetBody().healthComponent.alive,
                    $"{string.Join(" ", PlayerCharacterMasterController.instances.Select(p => p.master.GetBody() ? p.master.GetBody().name : "none"))}, {theirs.itemAcquisitionOrder.Count} kinds of items");
            }
            // For the tests that come after this one.
            spot = Flattest(host.master.GetBody().footPosition);
        }

        private IEnumerator Ping()
        {
            GenericPickupController theirs = Drop(Pickup("ItemIndex.Hoof"), spot + Vector3.up, guest), mine = Drop(Pickup("ItemIndex.Syringe"), spot + Vector3.up, host);
            yield return new WaitForSeconds(1.5f);
            yield return Lab.Ask("ping " + theirs.netId);
            yield return new WaitForSeconds(1f);
            PingerController pinger = guest.GetComponent<PingerController>();
            Lab.Say($"guest pings theirs: on the host active {pinger.currentPing.active}, target {(pinger.currentPing.targetGameObject ? pinger.currentPing.targetGameObject.name : "none")}, indicator {(pinger.pingIndicator ? pinger.pingIndicator.pingText.text : "none")}");
            Check("ping: the host still doesn't see the guest's item", Guest.Items().Count(i => i.EndsWith(":visible")) == 1, string.Join(" ", Guest.Items()));
            Guest.Answer(new[] { "ping", mine.netId.ToString() });
            yield return new WaitForSeconds(1f);
            yield return Lab.Ask("pings");
            Lab.Say("host pings its own: on the guest's game " + Lab.Reply);

            // In the middle of the host's screen, with the guest's item a little closer.
            Transform camera = CameraRigController.readOnlyInstancesList[0].sceneCam.transform;
            foreach ((GenericPickupController item, float distance) in new[] { (mine, 4f), (theirs, 3.8f) })
            {
                item.GetComponent<Rigidbody>().isKinematic = true;
                item.transform.position = camera.position + camera.forward * distance;
            }
            yield return new WaitForSeconds(0.5f);
            var ray = new Ray(camera.position, camera.forward);
            bool behind = Physics.Raycast(ray, out RaycastHit first, 50f, LayerIndex.pickups.mask, QueryTriggerInteraction.Collide) && first.collider.transform.IsChildOf(theirs.transform);
            bool found = PingerController.GeneratePingInfo(ray, host.master.GetBodyObject(), out PingerController.PingInfo ping);
            bool same = Physics.Raycast(ray, out RaycastHit again, 50f, LayerIndex.pickups.mask, QueryTriggerInteraction.Collide) && again.collider == first.collider;
            Check("ping: the host's reaches its own item behind the guest's", found && behind && same && ping.targetNetworkIdentity == mine.GetComponent<NetworkIdentity>(),
                $"the guest's in front {behind}, still a trigger {same}, pinged {(ping.targetNetworkIdentity ? ping.targetNetworkIdentity.name : "nothing")} at {Guest.V(ping.origin)}");
            NetworkServer.Destroy(theirs.gameObject);
            NetworkServer.Destroy(mine.gameObject);
            yield return new WaitForSeconds(1f);
        }

        /// <summary>Two pieces of equipment in the same place: each player's key finds their own.</summary>
        private IEnumerator Focus()
        {
            PickupIndex saw = PickupCatalog.FindPickupIndex(RoR2Content.Equipment.Saw.equipmentIndex), blast = PickupCatalog.FindPickupIndex(RoR2Content.Equipment.CommandMissile.equipmentIndex);
            foreach (bool hostFirst in new[] { true, false })
            {
                GenericPickupController a = Drop(saw, spot + Vector3.up, hostFirst ? host : guest), b = Drop(blast, spot + Vector3.up, hostFirst ? guest : host);
                yield return new WaitForSeconds(2f);
                GenericPickupController mine = hostFirst ? a : b;
                Vector3 from = mine.transform.position + new Vector3(2f, 1f, 0f);
                var ray = new Ray(from, mine.transform.position - from);
                GameObject found = Hands(host).FindBestInteractableObject(ray, 5f, from, 3f);
                Check("focus: the host finds its own", found == mine.gameObject, found ? found.name + " of " + OwnerOf(found.transform) : "nothing");
                yield return Clear();
            }
        }

        private static Dictionary<Source, BepInEx.Configuration.ConfigEntry<SourceMode>> Modes =>
            (Dictionary<Source, BepInEx.Configuration.ConfigEntry<SourceMode>>)typeof(Settings).GetField("openables", (System.Reflection.BindingFlags)(-1)).GetValue(null);

        private static void SetAll(SourceMode mode)
        {
            foreach (var entry in Modes.Values)
            {
                entry.Value = mode == SourceMode.Default ? (SourceMode)entry.DefaultValue : mode;
            }
        }

        /// <summary>Every chest and shop of the game and its mods, in every mode, paid for real by both players.</summary>
        private IEnumerator Matrix()
        {
            string only = Lab.Env("LAB_ONLY", "");
            GameObject[] all = ClientScene.prefabs.Values.Where(p => p && (p.GetComponent<ChestBehavior>() || p.GetComponent<OptionChestBehavior>()
                || p.GetComponent<RouletteChestController>() || p.GetComponent<MultiShopController>()) && (only == "" ? !p.GetComponent<CharacterBody>() && !p.name.StartsWith("FW_HumanFan") : only.Split(',').Contains(p.name))).OrderBy(p => p.name).ToArray();
            foreach (SourceMode mode in new[] { SourceMode.OnePays, SourceMode.EachPays, SourceMode.Vanilla })
            {
                SetAll(mode);
                foreach (GameObject prefab in all)
                {
                    yield return Open(prefab, mode);
                    yield return Clear();
                }
            }
            SetAll(SourceMode.Default);
        }

        /// <summary>One kind of key at a time: the void ones corrupt the others.</summary>
        private void Afford(bool voidKeys)
        {
            ItemDef key = voidKeys ? DLC1Content.Items.TreasureCacheVoid : RoR2Content.Items.TreasureCache;
            foreach (PlayerCharacterMasterController player in new[] { host, guest })
            {
                player.master.money = 1000000;
                player.networkUser.AwardLunarCoins(20);
                player.master.GetBody().healthComponent.Networkhealth = player.master.GetBody().healthComponent.fullHealth;
                player.master.inventory.ResetItemPermanent(DLC1Content.Items.TreasureCacheVoid);
                player.master.inventory.GiveItemPermanent(key, 3 - player.master.inventory.GetItemCountPermanent(key));
            }
        }

        private IEnumerator Open(GameObject prefab, SourceMode mode)
        {
            string name = prefab.name;
            Source source = Settings.SourceOf(name);
            bool shared = mode == SourceMode.Vanilla;
            GameObject opened = UnityEngine.Object.Instantiate(prefab, spot, Quaternion.identity);
            NetworkServer.Spawn(opened);
            Afford(source == Source.VoidLockbox);
            yield return new WaitForSeconds(1f);
            var shop = opened.GetComponent<MultiShopController>();
            GameObject[] doors = shop ? shop.terminalGameObjects : new[] { opened, opened };
            if (doors.Length == 0 || !doors[0].GetComponent<PurchaseInteraction>())
            {
                Lab.Say($"SKIP {name}: nothing to pay");
                NetworkServer.Destroy(opened);
                yield break;
            }
            bool roulette = opened.GetComponent<RouletteChestController>();
            // The shutters and the capsule take a while.
            for (float end = Time.time + 6f; Time.time < end && doors[0].GetComponent<PurchaseInteraction>().GetInteractability(Hands(host)) != Interactability.Available;)
            {
                yield return null;
            }
            Interactability before = doors[0].GetComponent<PurchaseInteraction>().GetInteractability(Hands(host));
            Buy(doors[0], host);
            if (roulette)
            {
                yield return new WaitForSeconds(2.5f);
                Buy(doors[0], host);
            }
            yield return Dropped();
            int first = Guest.Items().Count();
            string firstItems = string.Join(" ", Guest.Items());
            var purchase = doors[doors.Length - 1].GetComponent<PurchaseInteraction>();
            bool open = purchase.GetInteractability(Hands(guest)) == Interactability.Available;
            bool openForHost = purchase.GetInteractability(Hands(host)) == Interactability.Available;
            if (open)
            {
                yield return Lab.Ask("use " + purchase.netId);
                yield return Dropped();
            }
            string[] here = Guest.Items().ToArray();
            yield return Agree(name + " " + mode);
            int hosts = Pickers().Count(p => OwnerOf(p) == host), guests = Pickers().Count(p => OwnerOf(p) == guest), everybodys = here.Length - hosts - guests;
            bool each = mode == SourceMode.EachPays && !roulette && source != Source.ScavengerBag;
            bool ok = shared ? hosts + guests == 0 && everybodys >= 1 && !open
                : each ? everybodys == 0 && open && !openForHost && hosts == first && guests == hosts && hosts > 0
                : everybodys == 0 && !open && hosts == guests && hosts > 0;
            Check($"matrix: {name} ({source}) {mode}", ok, $"{before}, first [{firstItems}], open for the guest {open}, for the host {openForHost}, then [{string.Join(" ", here)}]");
            NetworkServer.Destroy(opened);
        }

        private static IEnumerable<Component> Pickers() => Pickups.Cast<Component>()
            .Concat(InstanceTracker.GetInstancesList<PickupPickerController>().Where(p => p.GetComponent<Rigidbody>() && p.GetComponent<PickupIndexNetworker>() && !p.GetComponent<GenericPickupController>()));

        /// <summary>Until something falls, at most as long as the slowest chest takes to open.</summary>
        private static IEnumerator Dropped()
        {
            int before = Pickers().Count();
            for (float end = Time.time + 7f; Time.time < end && Pickers().Count() == before;)
            {
                yield return null;
            }
            yield return Landed();
        }

        /// <summary>The guest's game holds exactly their items and the shared ones.</summary>
        private IEnumerator Agree(string what)
        {
            string wanted = "", there = "";
            for (float end = Time.realtimeSinceStartup + 6f; Time.realtimeSinceStartup < end;)
            {
                wanted = string.Join(" ", Pickers().Where(p => !p.GetComponent<LootOwner>().IsPersonal || (OwnerOf(p) && !Players.IsLocal(OwnerOf(p).netId))).Select(p => p.GetComponent<NetworkIdentity>().netId.Value).OrderBy(i => i));
                yield return Lab.Ask("items");
                there = string.Join(" ", Lab.Reply.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).Select(i => uint.Parse(i.Split(':')[0])).OrderBy(i => i));
                if (wanted == there)
                {
                    yield break;
                }
                yield return new WaitForSeconds(0.3f);
            }
            Check(what + ": both games have the same items", false, $"server [{wanted}] guest [{there}]");
        }

        /// <summary>Thousands of rerolls of everything that can drop.</summary>
        private IEnumerator Rolls()
        {
            Run run = Run.instance;
            var taken = new List<PickupIndex>();
            foreach (Rarity rarity in new[] { Rarity.Same, Rarity.Independent, Rarity.SameItem })
            {
                Settings.Rarity.Value = rarity;
                foreach (string path in new[] { "RoR2/Base/Chest1/dtChest1.asset", "RoR2/Base/Chest2/dtChest2.asset", "RoR2/Base/GoldChest/dtGoldChest.asset", "RoR2/Base/CategoryChest/dtSmallChestDamage.asset",
                    "RoR2/Base/CategoryChest/dtSmallChestHealing.asset", "RoR2/Base/CategoryChest/dtSmallChestUtility.asset", "RoR2/Base/LunarChest/dtLunarChest.asset", "RoR2/Base/EquipmentBarrel/dtEquipment.asset", "RoR2/Base/Common/dtEquipment.asset",
                    "RoR2/DLC1/VoidChest/dtVoidChest.asset", "RoR2/Base/Sacrifice/dtSacrificeArtifact.asset", "RoR2/Base/ShrineChance/dtShrineChance.asset", "RoR2/DLC4/HollowChest/dtHollowChest.asset" })
                {
                    PickupDropTable table = null;
                    try
                    {
                        table = UnityEngine.AddressableAssets.Addressables.LoadAssetAsync<PickupDropTable>(path).WaitForCompletion();
                    }
                    catch (Exception)
                    {
                    }
                    if (!table)
                    {
                        Lab.Say("no table " + path);
                        continue;
                    }
                    int repeated = 0, wrongTier = 0, unavailable = 0, wrongTag = 0, changed = 0, count = 3000;
                    var tiers = new Dictionary<ItemTier, int[]>();
                    for (int i = 0; i < count; i++)
                    {
                        UniquePickup original = table.GeneratePickup(run.treasureRng);
                        taken.Clear();
                        taken.Add(original.pickupIndex);
                        UniquePickup rolled = LootRoll.For(original, table, taken);
                        PickupDef a = PickupCatalog.GetPickupDef(original.pickupIndex), b = PickupCatalog.GetPickupDef(rolled.pickupIndex);
                        repeated += original.pickupIndex == rolled.pickupIndex ? 1 : 0;
                        changed += original.pickupIndex != rolled.pickupIndex ? 1 : 0;
                        wrongTier += a.itemTier != b.itemTier ? 1 : 0;
                        unavailable += run.IsPickupAvailable(rolled.pickupIndex) ? 0 : 1;
                        ItemDef item = ItemCatalog.GetItemDef(b.itemIndex);
                        if (table is BasicPickupDropTable basic && item && basic.requiredItemTags.Any(t => item.DoesNotContainTag(t)))
                        {
                            wrongTag++;
                        }
                        foreach (var (def, column) in new[] { (a, 0), (b, 1) })
                        {
                            if (!tiers.TryGetValue(def.itemTier, out int[] seen))
                            {
                                tiers[def.itemTier] = seen = new int[2];
                            }
                            seen[column]++;
                        }
                    }
                    bool alike = tiers.Values.All(t => Mathf.Abs(t[0] - t[1]) < count * 0.06f);
                    bool ok = unavailable == 0 && wrongTag == 0 && (rarity == Rarity.SameItem ? changed == 0 : rarity == Rarity.Same ? wrongTier == 0 && repeated == 0 : alike && repeated < count * 0.02f);
                    Check($"rolls: {rarity} {table.name}", ok, $"repeated {repeated}, other rarity {wrongTier}, not available {unavailable}, wrong kind {wrongTag}, {string.Join(" ", tiers.Select(t => $"{t.Key}:{t.Value[0]}/{t.Value[1]}"))}");
                    yield return null;
                }
            }
            Settings.Rarity.Value = Rarity.Same;
            Settings.AvoidRepeats.Value = false;
            PickupDropTable white = UnityEngine.AddressableAssets.Addressables.LoadAssetAsync<PickupDropTable>("RoR2/Base/Common/dtTier3Item.asset").WaitForCompletion();
            int same = Enumerable.Range(0, 3000).Count(_ =>
            {
                UniquePickup original = white.GeneratePickup(run.treasureRng);
                return LootRoll.For(original, white, new List<PickupIndex> { original.pickupIndex }).pickupIndex == original.pickupIndex;
            });
            Check("rolls: repeats are possible with that setting off", same > 0 && same < 1000, same + " of 3000");
            Settings.AvoidRepeats.Value = true;
        }

        /// <summary>Items that change how chests, shops and equipment work.</summary>
        private IEnumerator Gear()
        {
            ItemDef star = DLC2Content.Items.LowerPricedChests;
            foreach (Opening opening in new[] { Opening.OnePays, Opening.EachPays })
            {
                Settings.Opening.Value = opening;
                host.master.inventory.GiveItemPermanent(star);
                GameObject chest = Spawn("RoR2/Base/Chest1/Chest1.prefab");
                yield return new WaitForSeconds(0.5f);
                Buy(chest, host);
                yield return Dropped();
                yield return new WaitForSeconds(1f);
                int hosts = Pickers().Count(p => OwnerOf(p) == host);
                if (opening == Opening.EachPays)
                {
                    yield return Lab.Ask("use " + chest.GetComponent<NetworkIdentity>().netId);
                    yield return Dropped();
                }
                int guests = Pickers().Count(p => OwnerOf(p) == guest);
                Check($"gear: Sale Star, {opening}", hosts >= 2 && (opening == Opening.OnePays ? guests == hosts : guests == 1) && Pickers().Count() == hosts + guests, $"{hosts} for the host, {guests} for the guest");
                host.master.inventory.RemoveItemPermanent(star, host.master.inventory.GetItemCountPermanent(star));
                NetworkServer.Destroy(chest);
                yield return Clear();
            }
            Settings.Opening.Value = Opening.OnePays;

            host.master.inventory.SetEquipmentIndex(DLC1Content.Equipment.MultiShopCard.equipmentIndex, false);
            GameObject shop = Spawn("RoR2/Base/TripleShop/TripleShop.prefab");
            yield return new WaitForSeconds(1f);
            GameObject[] terminals = shop.GetComponent<MultiShopController>().terminalGameObjects;
            string State(PlayerCharacterMasterController player) => string.Join(" ", terminals.Select(t => t.GetComponent<PurchaseInteraction>().GetInteractability(Hands(player))));
            yield return Charged(host);
            Buy(terminals[0], host);
            yield return Landed();
            Check("gear: the Executive Card leaves the other two open", State(host) == "Disabled Available Available" && State(guest) == "Available Available Available", $"host {State(host)}, guest {State(guest)}");
            Buy(terminals[1], host);
            yield return Landed();
            int Had() => guest.master.inventory.itemAcquisitionOrder.Sum(i => guest.master.inventory.GetItemCountTotal(i));
            int before = Had();
            yield return Lab.Ask("use " + terminals[0].GetComponent<NetworkIdentity>().netId);
            yield return Landed();
            Check("gear: the guest, without it, only gets one", State(host) == "Disabled Disabled Available" && State(guest) == "Disabled Disabled Disabled", $"host {State(host)}, guest {State(guest)}");
            Buy(terminals[2], host);
            yield return Landed();
            Check("gear: three for the host and one for the guest", Pickers().Count(p => OwnerOf(p) == host) == 3 && Pickers().Count(p => OwnerOf(p) == guest) + Had() - before == 1 && !shop.GetComponent<MultiShopController>().available,
                $"{string.Join(" ", Guest.Items())}, the guest already picked up {Had() - before}");
            NetworkServer.Destroy(shop);
            yield return Clear();

            EquipmentIndex magnet = EquipmentCatalog.FindEquipmentIndex("PersonalLootMagnet");
            Vector3 far = Away(20f);
            GenericPickupController theirs = Drop(Pickup("ItemIndex.Hoof"), far, guest), mine = Drop(Pickup("ItemIndex.Hoof"), far, host);
            yield return new WaitForSeconds(2f);
            Vector3 stays = mine.transform.position;
            CharacterMaster drone = new MasterSummon
            {
                masterPrefab = MasterCatalog.FindMasterPrefab("EquipmentDroneMaster"), position = spot + Vector3.up * 3f, rotation = Quaternion.identity,
                summonerBodyObject = guest.master.GetBodyObject(), ignoreTeamMemberLimit = true, useAmbientLevel = true
            }.Perform();
            yield return new WaitForSeconds(1f);
            drone.inventory.SetEquipmentIndex(magnet, false);
            yield return new WaitForSeconds(0.3f);
            Vector3 centre = drone.GetBody().corePosition;
            int had = guest.master.inventory.GetItemCountPermanent(RoR2Content.Items.Hoof);
            drone.GetBody().equipmentSlot.ExecuteIfReady();
            yield return new WaitForSeconds(2f);
            // On its way the guest may pick it up.
            Check("gear: an equipment drone pulls its owner's items", (theirs ? Vector3.Distance(theirs.transform.position, centre) < 14f : guest.master.inventory.GetItemCountPermanent(RoR2Content.Items.Hoof) == had + 1) && Vector3.Distance(mine.transform.position, stays) < 0.5f, $"{(theirs ? Guest.V(theirs.transform.position) : "taken")} drone {Guest.V(centre)}");
            drone.TrueKill();
            yield return Clear();

            // Used again and again while the items are still on their way.
            host.master.inventory.SetEquipmentIndex(magnet, false);
            host.master.inventory.GiveItemPermanent(RoR2Content.Items.AutoCastEquipment, 5);
            host.master.inventory.GiveItemPermanent(RoR2Content.Items.EquipmentMagazine, 10);
            var pulled = Enumerable.Range(0, 12).Select(i => Drop(Pickup("ItemIndex.Syringe"), Solid(spot + Quaternion.Euler(0f, i * 30f, 0f) * Vector3.forward * 30f) + Vector3.up, i % 2 == 0 ? host : guest)).ToArray();
            Vector3[] starts = pulled.Select(p => p.transform.position).ToArray();
            foreach (GenericPickupController still in pulled.Where((_, i) => i % 2 == 1))
            {
                // Otherwise they roll downhill, maybe towards the host.
                still.GetComponent<Rigidbody>().drag = 100f;
            }
            yield return new WaitForSeconds(8f);
            Vector3 at = host.master.GetBody().corePosition;
            Check("gear: Gesture of the Drowned keeps pulling", pulled.Where((_, i) => i % 2 == 0).All(p => !p || Vector3.Distance(p.transform.position, at) < 14f) && pulled.Where((_, i) => i % 2 == 1).All(p => p && Vector3.Distance(p.transform.position, starts[System.Array.IndexOf(pulled, p)]) < 3f),
                string.Join(" ", pulled.Select(p => p ? Vector3.Distance(p.transform.position, at).ToString("0") : "taken")));
            host.master.inventory.RemoveItemPermanent(RoR2Content.Items.AutoCastEquipment, 5);
            host.master.inventory.RemoveItemPermanent(RoR2Content.Items.EquipmentMagazine, 10);
            host.master.inventory.SetEquipmentIndex(EquipmentIndex.None, false);
        }

        /// <summary>The ground there, or a place that surely has some when it is a cliff.</summary>
        private Vector3 Solid(Vector3 near)
        {
            Vector3 ground = Ground(near);
            return ground.y > spot.y - 30f ? ground : spot + (near - spot).normalized * 3f;
        }

        /// <summary>The guest leaves with items waiting and comes back to the same run.</summary>
        private IEnumerator Rejoin()
        {
            foreach (bool share in new[] { false, true })
            {
                Settings.ShareWhenOwnerLeaves.Value = share;
                GenericPickupController waiting = Drop(Pickup("ItemIndex.Hoof"), spot + Vector3.up, guest);
                yield return new WaitForSeconds(1f);
                yield return Lab.Ask("quit");
                yield return new WaitForSeconds(4f);
                Check($"rejoin: without the guest, share {share}", waiting && waiting.GetComponent<LootOwner>().IsPersonal != share && Guest.Items().First().EndsWith(share ? ":shared:visible" : ":personal:hidden"), string.Join(" ", Guest.Items()));
                GameObject alone = Spawn("RoR2/Base/Chest1/Chest1.prefab");
                yield return new WaitForSeconds(0.5f);
                Buy(alone, host);
                yield return Dropped();
                Check("rejoin: a chest gives one item to the one who stayed", Guest.Items().Count() == 2, string.Join(" ", Guest.Items()));
                NetworkServer.Destroy(alone);
                yield return Return();
                Check("rejoin: the guest is back with the same character", guest && guest.isConnected && guest.master.GetBody() && PlayerCharacterMasterController.instances.Count == 2, PlayerCharacterMasterController.instances.Count + " players");
                yield return Agree("rejoin");
                yield return Lab.Ask("items");
                // Or they came back so close that they already have it.
                string waited = Lab.Reply;
                yield return Lab.Ask("inventory");
                Check("rejoin: and sees what was waiting", waited.Contains($"Hoof:{(share ? "shared" : "personal")}:visible") || Lab.Reply.Contains("Hoofx"), $"{waited} [{Lab.Reply}]");
                guest.master.inventory.ResetItemPermanent(RoR2Content.Items.Hoof);
                yield return Clear();
                if (guest.master.GetBody())
                {
                    guest.master.GetBody().healthComponent.godMode = true;
                }
                yield return MoveGuest(host.master.GetBody().footPosition + Vector3.right * 2f);
                yield return new WaitForSeconds(1f);
                yield return Chest();
                yield return Clear();
            }
        }

        /// <summary>The guest, who left, connects again.</summary>
        private IEnumerator Return()
        {
            yield return Lab.Ask("join");
            for (float end = Time.realtimeSinceStartup + 60f; Time.realtimeSinceStartup < end && !(guest && guest.isConnected && guest.master.GetBody());)
            {
                yield return null;
            }
            yield return new WaitForSeconds(6f);
            // They come back inside a pod, like at the start of a run.
            foreach (SurvivorPodController pod in UnityEngine.Object.FindObjectsOfType<SurvivorPodController>())
            {
                pod.GetComponent<VehicleSeat>().EjectPassenger();
            }
            yield return new WaitForSeconds(2f);
        }

        /// <summary>After the teleporter, chests ask what they gave: each player is asked about their own item.</summary>
        private IEnumerator Delusion()
        {
            Toggle(CU8Content.Artifacts.Delusion, true);
            // The choice is closed for a player who is far.
            yield return MoveGuest(spot + Vector3.right * 3f);
            // The game fails to make up the wrong answers for a player with few items.
            foreach (ItemDef item in new[] { RoR2Content.Items.Hoof, RoR2Content.Items.Syringe, RoR2Content.Items.Mushroom, RoR2Content.Items.BleedOnHit })
            {
                guest.master.inventory.GiveItemPermanent(item);
            }
            foreach (bool right in new[] { true, false })
            {
                GameObject chest = Spawn("RoR2/Base/Chest1/Chest1.prefab");
                yield return new WaitForSeconds(0.5f);
                Buy(chest, host);
                yield return Dropped();
                GenericPickupController theirs = Pickups.First(p => OwnerOf(p) == guest), mine = Pickups.First(p => OwnerOf(p) == host);
                PickupIndex guests = theirs.pickup.pickupIndex, hosts = mine.pickup.pickupIndex;
                yield return Lab.Ask("use " + theirs.netId);
                yield return new WaitForSeconds(0.5f);
                Buy(mine.gameObject, host);
                yield return new WaitForSeconds(0.5f);
                int had = guest.master.inventory.GetItemCountPermanent(guests.itemIndex);
                chest.GetComponent<ChestBehavior>().CallRpcResetChests();
                yield return new WaitForSeconds(2f);
                yield return Lab.Ask("use " + chest.GetComponent<NetworkIdentity>().netId);
                yield return new WaitForSeconds(1f);
                var question = chest.GetComponent<DelusionChestController>();
                var picker = chest.GetComponent<PickupPickerController>();
                Check("delusion: the guest is asked about their own item", question.DelusionPickupIndex == guests && picker.options.Any(o => o.pickup.pickupIndex == guests),
                    $"answer {question.DelusionPickupIndex}, guest took {guests}, host took {hosts}, options {string.Join(" ", picker.options.Select(o => o.pickup.pickupIndex))}");
                int option = Array.FindIndex(picker.options, o => o.pickup.pickupIndex == guests == right);
                yield return Lab.Ask($"choose {picker.netId} {option}");
                yield return new WaitForSeconds(2f);
                yield return Landed();
                string[] here = Guest.Items().ToArray();
                Lab.Say($"selected {question.SelectedPickupIndex}, answer {question.DelusionPickupIndex}, asked {question.interactor}, state {chest.GetComponent<EntityStateMachine>().state}");
                Check($"delusion: {(right ? "the right answer gives them another one" : "a wrong answer gives nothing")}", right
                    ? here.Length == 1 && here[0].EndsWith(":personal:hidden") && Pickups.First().pickup.pickupIndex == guests && guest.master.inventory.GetItemCountPermanent(guests.itemIndex) == had
                    : here.Length == 0 && guest.master.inventory.GetItemCountPermanent(guests.itemIndex) == had, $"[{string.Join(" ", here)}] had {had}, has {guest.master.inventory.GetItemCountPermanent(guests.itemIndex)}");
                NetworkServer.Destroy(chest);
                yield return Clear();
            }
            yield return DelusionTurns(true);
            yield return DelusionTurns(false);

            // A chest left as in the base game: one item, and anybody can answer.
            SetAll(SourceMode.Vanilla);
            GameObject plain = Spawn("RoR2/Base/Chest1/Chest1.prefab");
            yield return new WaitForSeconds(0.5f);
            Buy(plain, host);
            yield return Dropped();
            GenericPickupController only = Pickups.Single();
            PickupIndex was = only.pickup.pickupIndex;
            Buy(only.gameObject, host);
            yield return new WaitForSeconds(0.5f);
            plain.GetComponent<ChestBehavior>().CallRpcResetChests();
            yield return new WaitForSeconds(2f);
            var asks = plain.GetComponent<PickupPickerController>();
            bool can = asks.GetInteractability(Hands(guest)) == Interactability.Available;
            asks.SetDelusionOptionsFromInteractor(Hands(guest));
            Check("delusion: a shared chest asks anybody", can && asks.options.Any(o => o.pickup.pickupIndex == was), $"can {can}, was {was}, options {string.Join(" ", asks.options.Select(o => o.pickup.pickupIndex))}");
            SetAll(SourceMode.Default);
            NetworkServer.Destroy(plain);
            yield return Clear();
            Toggle(CU8Content.Artifacts.Delusion, false);
        }

        /// <summary>The guest looks at the question, the host does too, and the guest comes back to it. Or the guest never took their item.</summary>
        private IEnumerator DelusionTurns(bool guestTook)
        {
            foreach (ItemDef item in new[] { RoR2Content.Items.Hoof, RoR2Content.Items.Syringe, RoR2Content.Items.Mushroom, RoR2Content.Items.BleedOnHit })
            {
                host.master.inventory.GiveItemPermanent(item);
            }
            GameObject chest = Spawn("RoR2/Base/Chest1/Chest1.prefab");
            yield return new WaitForSeconds(0.5f);
            Buy(chest, host);
            yield return Dropped();
            GenericPickupController theirs = Pickups.First(p => OwnerOf(p) == guest), mine = Pickups.First(p => OwnerOf(p) == host);
            PickupIndex guests = theirs.pickup.pickupIndex, hosts = mine.pickup.pickupIndex;
            if (guestTook)
            {
                yield return Lab.Ask("use " + theirs.netId);
                yield return new WaitForSeconds(0.5f);
            }
            Buy(mine.gameObject, host);
            yield return new WaitForSeconds(0.5f);
            chest.GetComponent<ChestBehavior>().CallRpcResetChests();
            yield return new WaitForSeconds(2f);
            var question = chest.GetComponent<DelusionChestController>();
            var picker = chest.GetComponent<PickupPickerController>();
            Check($"delusion: who can answer, guest took theirs {guestTook}", picker.GetInteractability(Hands(host)) == Interactability.Available && picker.GetInteractability(Hands(guest)) == (guestTook ? Interactability.Available : Interactability.Disabled),
                $"host {picker.GetInteractability(Hands(host))}, guest {picker.GetInteractability(Hands(guest))}");
            if (guestTook)
            {
                foreach (PlayerCharacterMasterController player in new[] { guest, host, guest })
                {
                    picker.SetDelusionOptionsFromInteractor(Hands(player));
                    PickupIndex own = player == guest ? guests : hosts;
                    Check($"delusion: everything is about {(player == guest ? "the guest" : "the host")}", question.DelusionPickupIndex == own && Players.Of(question.interactor) == player
                        && question.interactorInventory == player.master.inventory && picker.options.Any(o => o.pickup.pickupIndex == own), $"answer {question.DelusionPickupIndex}, asked {question.interactor}");
                }
            }
            NetworkServer.Destroy(chest);
            yield return Clear();
        }

        /// <summary>The Cursed Book turns an item on the ground into two better ones.</summary>
        private IEnumerator Book()
        {
            Vector3 back = host.master.GetBody().footPosition;
            TeleportHelper.TeleportBody(host.master.GetBody(), spot + Vector3.left * 8f);
            yield return MoveGuest(spot + Vector3.left * 9f);
            foreach (PlayerCharacterMasterController player in new[] { host, guest })
            {
                player.master.inventory.SetKeyItem(DLC4Content.KeyItems.CursedBook.keyItemIndex);
                player.master.inventory.GiveItemPermanent(DLC4Content.CursedBookSpells.UpgradeItem.itemDef);
            }
            GenericPickupController[] items = { Drop(Pickup("ItemIndex.Missile"), spot + Vector3.up, host), Drop(Pickup("ItemIndex.Missile"), spot + Vector3.up, guest) };
            yield return new WaitForSeconds(3f);
            foreach (PlayerCharacterMasterController player in new[] { host, guest })
            {
                var book = player.master.GetBody().GetComponent<RoR2.Items.CursedBookBodyBehavior>();
                if (!book || !book.currentAttachment.isValid)
                {
                    Lab.Say($"book: not available here, key item {player.master.inventory.GetKeyItemIndex()}, behaviour {(bool)book}");
                    yield break;
                }
                GenericPickupController target = items.First(i => OwnerOf(i) == player);
                book.currentTarget = new RoR2.Items.CursedBookBodyBehavior.PickupTargetInfo(target);
                Lab.Say($"book: can upgrade {book.CanUpgradePickup(target)}, {string.Join(" ", ItemTierCatalog.allItemTierDefs.Select(t => t.name + "<-" + (t.previousTier ? t.previousTier.name : "none")))}");
                // The guest's game tells the host what they aimed at.
                book.currentAttachment.stateMachine.SetState(new EntityStates.CursedBook.Spells.UpgradeItem { targetObject = target.gameObject });
                yield return new WaitForSeconds(2f);
                GenericPickupController[] now = Pickups.ToArray();
                Check($"book: two better ones for {(player == host ? "the host" : "the guest")}", now.Count(i => OwnerOf(i) == player) == 2 && now.Count(i => OwnerOf(i) && OwnerOf(i) != player) == (player == host ? 1 : 2)
                    && now.Where(i => OwnerOf(i) == player).All(i => PickupCatalog.GetPickupDef(i.pickup.pickupIndex).itemTier != ItemTier.Tier2), string.Join(" ", Guest.Items()));
            }
            yield return Lab.Ask("items");
            Check("book: the guest's game has their two", Lab.Reply.Split(',').Length == 2 && !Lab.Reply.Contains("shared"), Lab.Reply);
            foreach (PlayerCharacterMasterController player in new[] { host, guest })
            {
                player.master.inventory.SetKeyItem(KeyItemIndex.None);
            }
            TeleportHelper.TeleportBody(host.master.GetBody(), back);
            yield return Clear();
        }

        /// <summary>Another mod fails while the first player's item is being created.</summary>
        private IEnumerator Broken()
        {
            int errors = Lab.OurErrors;
            On.RoR2.GenericPickupController.hook_CreatePickup fail = (On.RoR2.GenericPickupController.orig_CreatePickup orig, ref GenericPickupController.CreatePickupInfo info) =>
                LootOwner.Spawning == host ? throw new InvalidOperationException("made up by the test") : orig(ref info);
            On.RoR2.GenericPickupController.CreatePickup += fail;
            GameObject chest = Spawn("RoR2/Base/Chest1/Chest1.prefab");
            yield return new WaitForSeconds(0.5f);
            Buy(chest, host);
            yield return Dropped();
            yield return new WaitForSeconds(1f);
            On.RoR2.GenericPickupController.CreatePickup -= fail;
            Check("broken: the guest still gets theirs", Pickups.Count() == 1 && OwnerOf(Pickups.First()) == guest && !InstanceTracker.GetInstancesList<PickupDropletController>().Any(), string.Join(" ", Guest.Items()));
            Lab.OurErrors = errors;
            NetworkServer.Destroy(chest);
            yield return Clear();
        }

        private IEnumerator Mimic()
        {
            foreach (Opening opening in new[] { Opening.OnePays, Opening.EachPays })
            {
                Settings.Opening.Value = opening;
                Modes[Source.OtherChests].Value = opening == Opening.EachPays ? SourceMode.EachPays : SourceMode.Vanilla;
                yield return OpenMimic(opening);
                yield return Clear();
            }
            SetAll(SourceMode.Default);
            Settings.Opening.Value = Opening.OnePays;
        }

        private IEnumerator OpenMimic(Opening opening)
        {
            GameObject master = MasterCatalog.allMasters.First(m => m.name.Contains("Mimic")).gameObject;
            CharacterMaster mimic = new MasterSummon { masterPrefab = master, position = spot + Vector3.up, rotation = Quaternion.identity, teamIndexOverride = TeamIndex.Monster, ignoreTeamMemberLimit = true, useAmbientLevel = true }.Perform();
            yield return new WaitForSeconds(2f);
            ChestBehavior inside = mimic.GetBody().GetComponent<ChestBehavior>();
            Lab.Say($"mimic {mimic.GetBody().name}, chest {inside}, table {(inside ? inside.dropTable : null)}, storage {(inside ? inside.storageType.ToString() : "")}, state {string.Join(" ", mimic.GetBody().GetComponents<EntityStateMachine>().Select(m => m.customName + "=" + m.state))}, death {mimic.GetBody().GetComponent<CharacterDeathBehavior>().deathState.stateType}");
            int[] before = Enumerable.Range(0, ItemCatalog.itemCount).Select(i => host.master.inventory.GetItemCountTotal((ItemIndex)i)).ToArray();
            Buy(mimic.GetBodyObject(), host);
            yield return new WaitForSeconds(2f);
            Check($"mimic: nothing until it dies, {opening}", !Pickers().Any(), string.Join(" ", Guest.Items()));
            for (int i = 0; i < 20 && mimic && mimic.GetBody() && mimic.GetBody().healthComponent.alive; i++)
            {
                KillAll();
                yield return new WaitForSeconds(0.5f);
            }
            Lab.Say($"mimic {(mimic && mimic.GetBody() ? mimic.GetBody().healthComponent.health + " health, " + mimic.GetBody().GetComponent<EntityStateMachine>().state : "gone")}");
            yield return Landed();
            // It dies next to the host, who often picks up their item right away.
            string got = string.Join(" ", host.master.inventory.itemAcquisitionOrder.Where(i => host.master.inventory.GetItemCountTotal(i) > before[(int)i]));
            if (got == "")
            {
                yield return OneEach($"mimic {master.name}, {opening}");
                yield break;
            }
            string left = string.Join(" ", Guest.Items());
            Check($"mimic {master.name}, {opening}: the host took one and the guest's is still there", !got.Contains(" ") && Pickups.Count() == 1 && OwnerOf(Pickups.First()) == guest, $"took {got}, left {left}");
        }

        /// <summary>LAB_MODE=InfiniteTowerRun: real waves of the Simulacrum, with their rewards off and on.</summary>
        private IEnumerator Tower()
        {
            var run = (InfiniteTowerRun)Run.instance;
            var chests = UnityEngine.Object.FindObjectsOfType<PurchaseInteraction>().Where(p => p.GetComponent<PersonalUse>()).GroupBy(p => Balance.PrefabName(p.name)).Select(g => g.Count() + "x" + g.Key);
            Lab.Say("tower: " + string.Join(" ", chests));
            CombatDirector.cvDirectorCombatDisable.SetBool(false);
            Vector3 ward = run.safeWardController.transform.position;
            TeleportHelper.TeleportBody(host.master.GetBody(), ward + Vector3.up);
            yield return MoveGuest(ward + Vector3.up + Vector3.right);
            yield return new WaitForSeconds(1f);
            Buy(run.safeWardController.gameObject, host);
            for (int wave = 0; wave < 5; wave++)
            {
                Settings.Toggle(Source.Simulacrum).Value = wave % 2 == 1;
                for (float end = Time.time + 20f; Time.time < end && (!run.waveController || run.waveIndex != wave + 1);)
                {
                    yield return null;
                }
                InfiniteTowerWaveController current = run.waveController;
                for (float end = Time.time + 90f; Time.time < end && current && current.isActiveAndEnabled && !Pickers().Any() && InstanceTracker.GetInstancesList<PickupDropletController>().Count == 0;)
                {
                    yield return new WaitForSeconds(0.5f);
                    KillAll();
                }
                yield return Landed();
                yield return Agree("tower: wave " + (wave + 1));
                string items = string.Join(" ", Guest.Items());
                bool personal = wave % 2 == 1;
                Check($"tower: wave {run.waveIndex} rewards, personal {personal}", Pickers().Count() == 2 && Pickers().All(p => p.GetComponent<LootOwner>().IsPersonal == personal), $"{current} {items}");
                yield return Clear();
            }
            Settings.Toggle(Source.Simulacrum).Value = false;
            CombatDirector.cvDirectorCombatDisable.SetBool(true);
            // No more enemies from the last wave while the next tests run.
            KillAll();
        }

        /// <summary>Both players use the Recycler for real, one after the other, with their items in the same place. Then Drifter looks for things to tinker with.</summary>
        private IEnumerator Recycle()
        {
            EquipmentIndex recycler = RoR2Content.Equipment.Recycle.equipmentIndex;
            GenericPickupController mine = Drop(Pickup("ItemIndex.Hoof"), spot + Vector3.up, host), theirs = Drop(Pickup("ItemIndex.Hoof"), spot + Vector3.up, guest);
            yield return MoveGuest(spot + Vector3.right * 5f);
            Vector3 from = host.master.GetBody().footPosition;
            TeleportHelper.TeleportBody(host.master.GetBody(), spot + Vector3.left * 5f);
            yield return new WaitForSeconds(1.5f);
            PickupIndex hoof = mine.pickup.pickupIndex;
            foreach (PlayerCharacterMasterController player in new[] { host, guest })
            {
                player.master.inventory.SetEquipmentIndex(recycler, false);
                yield return new WaitForSeconds(0.5f);
                string ask = "recycle " + (player == host ? mine : theirs).netId;
                if (player == host)
                {
                    Lab.Reply = Guest.Answer(ask.Split(' '));
                }
                else
                {
                    yield return Lab.Ask(ask);
                }
                string aim = Lab.Reply;
                yield return new WaitForSeconds(1f);
                Check($"recycle: {(player == host ? "the host's changes the host's" : "the guest's changes the guest's")}", (mine.pickup.pickupIndex != hoof, theirs.pickup.pickupIndex != hoof) == (true, player == guest), $"{aim}, {mine.pickup.pickupIndex} / {theirs.pickup.pickupIndex}");
                player.master.inventory.SetEquipmentIndex(EquipmentIndex.None, false);
            }
            yield return Lab.Ask("items");
            Check("recycle: the guest's game shows the new item", Lab.Reply.Contains(PickupCatalog.GetPickupDef(theirs.pickup.pickupIndex).internalName + ":personal:visible"), Lab.Reply);

            GameObject commando = host.master.bodyPrefab;
            host.master.bodyPrefab = BodyCatalog.FindBodyPrefab("DrifterBody");
            host.master.Respawn(host.master.GetBody().footPosition, Quaternion.identity);
            yield return new WaitForSeconds(2f);
            CharacterBody drifter = host.master.GetBody();
            drifter.healthComponent.godMode = true;
            var tracker = drifter.GetComponent<DrifterTracker>();
            if (tracker)
            {
                TeleportHelper.TeleportBody(drifter, spot + Vector3.right * 4f);
                yield return new WaitForSeconds(1f);
                var ray = new Ray(drifter.corePosition, mine.transform.position - drifter.corePosition);
                tracker.SearchForTinkerTarget(ray);
                List<GameObject> found = tracker.SearchAllTinkerables(ray);
                Check("recycle: Drifter only tinkers with its own", found.Contains(mine.gameObject) && !found.Contains(theirs.gameObject), string.Join(" ", found.Select(f => f ? f.name : "null")));

                var choices = new List<GameObject>();
                foreach (string path in new[] { "RoR2/DLC1/OptionPickup/OptionPickup.prefab", "RoR2/Base/Command/CommandCube.prefab" })
                {
                    foreach (PlayerCharacterMasterController player in new[] { host, guest })
                    {
                        LootOwner.Spawning = player;
                        choices.Add(Spawn(path));
                        LootOwner.Spawning = null;
                    }
                }
                yield return new WaitForSeconds(1f);
                ray = new Ray(drifter.corePosition, mine.transform.position - drifter.corePosition);
                tracker.SearchForTinkerTarget(ray);
                found = tracker.SearchAllTinkerables(ray);
                Check("recycle: nor rerolls somebody else's choices", found.All(f => f && LootOwner.Allows(f.transform, host)),
                    $"{string.Join(" ", found.Select(f => f ? f.name : "null"))}, tinkerable {string.Join(" ", choices.Select(c => (bool)c.GetComponent<TinkerableObjectAttributes>()))}");
                choices.ForEach(NetworkServer.Destroy);
                yield return new WaitForSeconds(0.5f);

                GameObject shot = ProjectileCatalog.projectilePrefabs.First(p => p.GetComponent<RoR2.Projectile.TinkerProjectile>());
                tracker.SearchForTinkerTarget(ray);
                RoR2.Projectile.ProjectileManager.instance.FireProjectile(shot, drifter.corePosition, Quaternion.LookRotation(ray.direction), drifter.gameObject, 0f, 0f, false);
                yield return new WaitForSeconds(2f);
                yield return Landed();
                GenericPickupController[] left = Pickups.ToArray();
                Check("recycle: what Drifter makes out of its item is its own", !mine && theirs && left.Length == 3 && left.All(p => OwnerOf(p) == (p == theirs ? guest : host)), string.Join(" ", Guest.Items()));
            }
            else
            {
                Lab.Say("no DrifterTracker on " + drifter.name);
            }
            host.master.bodyPrefab = commando;
            host.master.Respawn(from, Quaternion.identity);
            yield return new WaitForSeconds(2f);
            host.master.GetBody().healthComponent.godMode = true;
        }

        /// <summary>Only the host so far, in a lobby that others can join later: nothing changes.</summary>
        public IEnumerator Alone()
        {
            host = Players.Local();
            host.master.money = 100000;
            spot = Flattest(host.master.GetBody().footPosition);
            yield return new WaitForSeconds(2f);
            GameObject chest = Spawn("RoR2/Base/Chest1/Chest1.prefab");
            yield return new WaitForSeconds(0.5f);
            Buy(chest, host);
            yield return Dropped();
            Check("alone: a chest gives one shared item", !Drops.Active && Guest.Items().Count() == 1 && Guest.Items().First().EndsWith(":shared:visible"), string.Join(" ", Guest.Items()));
        }

        /// <summary>Two more runs without leaving the lobby.</summary>
        private IEnumerator Again()
        {
            for (int i = 0; i < 2; i++)
            {
                yield return EndRun();
                RoR2.Console.instance.SubmitCmd(NetworkUser.readOnlyLocalPlayersList[0], "pregame_start_run");
                yield return NextRun($"again {i}");
                yield return Chest();
                yield return Clear();
                yield return Shop();
                yield return Clear();
            }
        }

        private IEnumerator EndRun()
        {
            RoR2.Console.instance.SubmitCmd(NetworkUser.readOnlyLocalPlayersList[0], "run_end");
            for (float end = Time.realtimeSinceStartup + 40f; Time.realtimeSinceStartup < end && (Run.instance || !PreGameController.instance);)
            {
                yield return null;
            }
            yield return new WaitForSecondsRealtime(5f);
        }

        private IEnumerator NextRun(string what)
        {
            for (float end = Time.realtimeSinceStartup + 90f; Time.realtimeSinceStartup < end && !(Run.instance && PlayerCharacterMasterController.instances.Count >= 2 && Ready());)
            {
                yield return null;
            }
            yield return new WaitForSecondsRealtime(6f);
            Check(what + ": a new run with both players", Run.instance && PlayerCharacterMasterController.instances.Count >= 2 && Ready());
            yield return Prepare();
        }

        /// <summary>With the ProperSave mod: leave a run at the second stage and load it.</summary>
        private IEnumerator Save()
        {
            Type loading = AppDomain.CurrentDomain.GetAssemblies().First(a => a.GetName().Name == "ProperSave").GetTypes().First(t => t.Name == "Loading");
            host.master.inventory.GiveItemPermanent(RoR2Content.Items.Hoof, 3);
            guest.master.inventory.GiveItemPermanent(RoR2Content.Items.Syringe, 4);
            guest.master.inventory.SetEquipmentIndex(EquipmentCatalog.FindEquipmentIndex("PersonalLootMagnet"), false);
            Run.instance.AdvanceStage(SceneCatalog.FindSceneDef("goolake"));
            for (float end = Time.realtimeSinceStartup + 60f; Time.realtimeSinceStartup < end && !(SceneManager.GetActiveScene().name == "goolake" && Ready());)
            {
                yield return null;
            }
            yield return new WaitForSeconds(5f);
            string hosts = Guest.Inventory(host.master.inventory), guests = Guest.Inventory(guest.master.inventory), chests = ChestsHere();
            yield return EndRun();
            Lab.Instance.StartCoroutine((IEnumerator)loading.GetMethod("LoadLobby", (System.Reflection.BindingFlags)(-1)).Invoke(null, null));
            yield return NextRun("save");
            Check("save: same stage and same inventories", SceneManager.GetActiveScene().name == "goolake" && Guest.Inventory(host.master.inventory) == hosts && Guest.Inventory(guest.master.inventory) == guests, $"{hosts} / {guests} -> {Guest.Inventory(host.master.inventory)} / {Guest.Inventory(guest.master.inventory)}");
            Check("save: the guest keeps the magnet", guest.master.inventory.currentEquipmentIndex == EquipmentCatalog.FindEquipmentIndex("PersonalLootMagnet"));
            Check("save: the same chests are there", ChestsHere() == chests, $"[{chests}] -> [{ChestsHere()}]");
            foreach (PlayerCharacterMasterController player in new[] { host, guest })
            {
                foreach (ItemIndex item in player.master.inventory.itemAcquisitionOrder.ToArray())
                {
                    player.master.inventory.ResetItemPermanent(item);
                }
                player.master.inventory.SetEquipmentIndex(EquipmentIndex.None, false);
            }
            yield return Clear();
            yield return Chest();
            yield return Clear();
            yield return Shop();
        }

        private static string ChestsHere() => string.Join(" ", UnityEngine.Object.FindObjectsOfType<PersonalUse>().GroupBy(p => Balance.PrefabName(p.name)).OrderBy(g => g.Key).Select(g => g.Count() + "x" + g.Key));

        /// <summary>Any number of players, on two machines.</summary>
        private IEnumerator Crowd()
        {
            var all = PlayerCharacterMasterController.instances.ToArray();
            int players = all.Length, here = Lab.Hosts, there = Lab.Guests;
            Lab.Say($"crowd: {players} players, {here} on the host and {there} on the guest");
            Settings.DebugLog.Value = false;
            foreach (PlayerCharacterMasterController player in all)
            {
                player.master.money = 1000000;
                player.master.GetBody().healthComponent.godMode = true;
                player.master.inventory.SetEquipmentIndex(EquipmentIndex.None, false);
            }

            GameObject chest = Spawn("RoR2/Base/Chest1/Chest1.prefab");
            yield return new WaitForSeconds(0.5f);
            Buy(chest, all[players - 1]);
            yield return Dropped();
            yield return Everybody("chest", players, here, there);
            // Each one takes theirs, and nobody can take another's.
            int stolen = 0;
            foreach (GenericPickupController item in Pickups.ToArray())
            {
                PlayerCharacterMasterController owner = OwnerOf(item);
                foreach (PlayerCharacterMasterController other in all.Where(p => p != owner))
                {
                    stolen += item.GetInteractability(Hands(other)) == Interactability.Disabled ? 0 : 1;
                    Buy(item.gameObject, other);
                }
                stolen += item && !item.consumed ? 0 : 1;
                Buy(item.gameObject, owner);
            }
            yield return new WaitForSeconds(1f);
            Check("crowd: each one picks up their own", stolen == 0 && !Pickups.Any(), $"{stolen} stolen, {Pickups.Count()} left");
            NetworkServer.Destroy(chest);

            GameObject shop = Spawn("RoR2/Base/TripleShop/TripleShop.prefab");
            yield return new WaitForSeconds(1f);
            GameObject[] terminals = shop.GetComponent<MultiShopController>().terminalGameObjects;
            for (int i = 0; i < players; i++)
            {
                Check($"crowd: the shop is open for player {i + 1}", shop.GetComponent<MultiShopController>().available && terminals[i % 3].GetComponent<PurchaseInteraction>().GetInteractability(Hands(all[i])) == Interactability.Available);
                Buy(terminals[i % 3], all[i]);
                Buy(terminals[(i + 1) % 3], all[i]);
            }
            yield return Landed();
            yield return Everybody("shop", players, here, there, false);
            Check("crowd: and closes after the last one", !shop.GetComponent<MultiShopController>().available);
            NetworkServer.Destroy(shop);
            yield return Clear();

            Settings.Opening.Value = Opening.EachPays;
            chest = Spawn("RoR2/Base/Chest2/Chest2.prefab");
            yield return new WaitForSeconds(0.5f);
            foreach (PlayerCharacterMasterController player in all)
            {
                Buy(chest, player);
                Buy(chest, player);
            }
            yield return new WaitForSeconds(1.5f);
            yield return Landed();
            yield return Everybody("each pays, all in the same frame", players, here, there);
            Check("crowd: and the chest closes", !chest.GetComponent<PurchaseInteraction>().available);
            NetworkServer.Destroy(chest);
            Settings.Opening.Value = Opening.OnePays;
            yield return Clear();

            Toggle(RoR2Content.Artifacts.sacrificeArtifactDef, true);
            Settings.ExtraSacrifice.Value = 100f;
            for (int i = 0; i < 15 && !Pickers().Any(); i++)
            {
                yield return Kill(1);
            }
            yield return Everybody("sacrifice", players, here, there);
            Settings.ExtraSacrifice.Value = 0f;
            float average = (float)Enumerable.Range(0, 100000).Average(_ => Amount.SacrificeRolls());
            Check("crowd: Sacrifice as if playing solo", Mathf.Abs(average - 2f / (players + 1)) < 0.01f, $"{average:0.000} for {players} players");
            Toggle(RoR2Content.Artifacts.sacrificeArtifactDef, false);
            yield return Clear();

            // The last player's magnet, on the guest's machine.
            PlayerCharacterMasterController last = all.Last(p => !Players.IsLocal(p.netId));
            last.master.inventory.SetEquipmentIndex(EquipmentCatalog.FindEquipmentIndex("PersonalLootMagnet"), false);
            Vector3 away = Away(20f);
            var items = all.Select((p, i) => Drop(Pickup("ItemIndex.Hoof"), away + Vector3.right * i, p)).ToArray();
            yield return new WaitForSeconds(2f);
            Vector3[] before = items.Select(i => i.transform.position).ToArray();
            Vector3 centre = last.master.GetBody().corePosition;
            last.master.GetBody().equipmentSlot.ExecuteIfReady();
            yield return new WaitForSeconds(2f);
            Check("crowd: a magnet only moves its user's item", items.Select((item, i) => !item || Vector3.Distance(item.transform.position, before[i]) > 1f).Select((moved, i) => moved == (all[i] == last)).All(ok => ok),
                string.Join(" ", items.Select((item, i) => item ? Vector3.Distance(item.transform.position, before[i]).ToString("0.0") : "taken")));
            Settings.DebugLog.Value = true;
        }

        private IEnumerator Everybody(string what, int players, int here, int there, bool alike = true)
        {
            yield return Agree("crowd: " + what);
            Component[] all = Pickers().ToArray();
            string[] seen = Guest.Items().ToArray();
            yield return Lab.Ask("items");
            string[] names = seen.Select(i => i.Split(':')[1]).ToArray();
            Check($"crowd: {what}, one for each of {players}", all.Length == players && all.Select(OwnerOf).Distinct().Count() == players && (!alike || (names.Distinct().Count() == players && names.Select(Tier).Distinct().Count() == 1)), string.Join(" ", seen));
            Check($"crowd: {what}, {here} on the host's screen and {there} on the guest's", seen.Count(i => i.EndsWith(":visible")) == here && Lab.Reply.Split(',').Length == there, Lab.Reply);
        }

        /// <summary>The master switch, also with a chest that only one player has used so far.</summary>
        private IEnumerator Off()
        {
            Settings.Opening.Value = Opening.EachPays;
            GameObject half = Spawn("RoR2/Base/Chest1/Chest1.prefab");
            yield return new WaitForSeconds(0.5f);
            Buy(half, host);
            yield return Dropped();
            yield return Clear();
            Settings.Opening.Value = Opening.OnePays;
            Settings.Enabled.Value = false;
            yield return Lab.Ask("use " + half.GetComponent<NetworkIdentity>().netId);
            yield return Dropped();
            Check("off: a chest that the host had already used", Guest.Items().Count() == 1 && Guest.Items().First().EndsWith(":shared:visible") && !half.GetComponent<PurchaseInteraction>().available, string.Join(" ", Guest.Items()));
            NetworkServer.Destroy(half);
            yield return Clear();

            foreach (Opening opening in new[] { Opening.OnePays, Opening.EachPays })
            {
                Settings.Opening.Value = opening;
                GameObject chest = Spawn("RoR2/Base/Chest1/Chest1.prefab"), shop = Spawn("RoR2/Base/TripleShop/TripleShop.prefab");
                yield return new WaitForSeconds(1f);
                Buy(chest, host);
                yield return Dropped();
                yield return Agree("off: " + opening);
                Check($"off: a chest gives one for everybody, {opening}", Guest.Items().Count() == 1 && Guest.Items().First().EndsWith(":shared:visible") && !chest.GetComponent<PurchaseInteraction>().available, string.Join(" ", Guest.Items()));
                Buy(shop.GetComponent<MultiShopController>().terminalGameObjects[0], host);
                yield return Dropped();
                Check($"off: a shop closes for everybody, {opening}", Guest.Items().Count() == 2 && !shop.GetComponent<MultiShopController>().available && shop.GetComponent<MultiShopController>().terminalGameObjects.All(t => !t.GetComponent<PurchaseInteraction>().available), string.Join(" ", Guest.Items()));
                NetworkServer.Destroy(chest);
                NetworkServer.Destroy(shop);
                yield return Clear();
            }
            Settings.Opening.Value = Opening.OnePays;
            Check("off: Sacrifice as in the base game", !Drops.Active);
            Settings.Enabled.Value = true;
            yield return Chest();
        }

        /// <summary>The settings that are left after reading a file with impossible values.</summary>
        private IEnumerator Config()
        {
            Lab.Say("config: " + string.Join(", ", System.IO.File.ReadAllLines(System.IO.Path.Combine(BepInEx.Paths.ConfigPath, "bbauti.PersonalLoot.cfg")).Where(l => l != "" && l[0] != '#')));
            yield break;
        }

        /// <summary>What every object that costs something calls when it is paid, to find ways of getting an item that the mod doesn't know.</summary>
        private IEnumerator Events()
        {
            foreach (var group in ClientScene.prefabs.Values.Where(p => p && p.GetComponent<PurchaseInteraction>()).Select(p =>
            {
                var purchase = p.GetComponent<PurchaseInteraction>();
                var calls = new List<string>();
                foreach (UnityEngine.Events.UnityEventBase e in new UnityEngine.Events.UnityEventBase[] { purchase.onPurchase, purchase.onDetailedPurchaseServer })
                {
                    for (int i = 0; e != null && i < e.GetPersistentEventCount(); i++)
                    {
                        calls.Add((e.GetPersistentTarget(i) ? e.GetPersistentTarget(i).GetType().Name : "?") + "." + e.GetPersistentMethodName(i));
                    }
                }
                return (name: p.name, calls: string.Join(", ", calls));
            }).GroupBy(p => p.calls))
            {
                Lab.Say($"{group.Key}: {string.Join(", ", group.Select(g => g.name))}");
            }
            yield break;
        }
    }
}
