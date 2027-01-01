using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using RoR2;
using RoR2.Networking;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.SceneManagement;
using Path = System.IO.Path;

namespace PersonalLootLab
{
    /// <summary>
    /// Plays by itself: one copy of the game hosts, the other joins, and the host runs the checks. Never ship it.
    /// LAB_ROLE = host | client, LAB_BUS = folder both can write to, LAB_TESTS = names to run, separated by commas.
    /// </summary>
    [BepInPlugin("bbauti.PersonalLootLab", "PersonalLootLab", "0.1.0")]
    [BepInDependency("bbauti.PersonalLoot", BepInDependency.DependencyFlags.SoftDependency)]
    public sealed class Lab : BaseUnityPlugin
    {
        internal static Lab Instance;
        internal static string Bus;
        private static bool isHost;

        internal static string Env(string name, string otherwise) => Environment.GetEnvironmentVariable(name) is string value && value != "" ? value : otherwise;

        internal static int Hosts => int.Parse(Env("LAB_HOSTS", Env("LAB_TESTS", "") == "three" ? "2" : "1"));

        internal static int Guests => int.Parse(Env("LAB_GUESTS", "1"));

        private void Awake()
        {
            Instance = this;
            isHost = Environment.GetEnvironmentVariable("LAB_ROLE") == "host";
            Bus = Environment.GetEnvironmentVariable("LAB_BUS");
            Application.runInBackground = true;
            Application.logMessageReceived += Watch;

            // Nothing may reach the real Steam profile: no cloud saves and no achievements.
            On.RoR2.SteamworksClientManager.ctor += (orig, self) =>
            {
                orig(self);
                RoR2Application.cloudStorage = RoR2Application.fileSystem;
                Say("cloud storage replaced");
            };
            On.RoR2.AchievementSystemSteam.AddAchievement += (orig, self, achievement) => Say("achievement blocked: " + achievement);
            // On one Steam account both copies own the lobby and would rewrite each other's data forever.
            On.RoR2.SteamworksLobbyDataGenerator.RebuildLobbyData += orig => { };
            // Both copies run on the same Steam account, which the host would reject.
            On.RoR2.Networking.NetworkManagerSystem.ClientSendAuth += (orig, self, conn) =>
            {
                if (isHost)
                {
                    orig(self, conn);
                }
                else if (Env("LAB_TESTS", "") == "lobby")
                {
                    conn.Send(74, new ClientAuthData { platformId = (RoR2.PlatformID)Activator.CreateInstance(typeof(RoR2.PlatformID), 76561197960265730ul), authTicket = new byte[1], entitlements = new string[0], password = "", version = RoR2Application.GetBuildId(), modHash = NetworkModCompatibilityHelper.networkModHash });
                }
            };
            // Steam would not know that second account.
            On.RoR2.SteamworksServerManager.OnAuthDataReceivedFromClient += (orig, self, conn, data) =>
            {
                if (Util.ConnectionIsLocal(conn))
                {
                    orig(self, conn, data);
                }
            };
        }

        /// <summary>Exceptions with the mod in their stack. The others are only written down, once each.</summary>
        internal static int OurErrors;
        private static readonly HashSet<string> seen = new HashSet<string>();

        private static void Watch(string message, string stack, LogType type)
        {
            if (type != LogType.Exception && !(type == LogType.Error && message.Contains("Exception")))
            {
                return;
            }
            // The hooks' own frames name the mod too.
            // The game itself throws this one when it shows the projectile of another player's Drifter.
            bool ours = (message + stack).Replace("PersonalLootLab", "").Contains("PersonalLoot") && !(message + stack).Contains("TinkerableBullseyeSearch.GetResults");
            OurErrors += ours ? 1 : 0;
            string first = string.Join(" < ", (message + "\n" + stack).Split('\n').Select(l => l.Trim()).Where(l => l != "").Take(ours ? 12 : 4));
            if (seen.Add(first))
            {
                Say($"{(ours ? "OUR" : "OTHER")} EXCEPTION {first}");
            }
        }

        private void Start()
        {
            // LAB_TESTS=boot only starts the game, with nothing real within reach.
            if (Env("LAB_TESTS", "") == "solo")
            {
                StartCoroutine(Solo.Run());
            }
            else if (Env("LAB_TESTS", "") == "lobby")
            {
                StartCoroutine(Solo.Lobby(isHost));
            }
            else if (Env("LAB_TESTS", "") == "plain")
            {
                StartCoroutine(Solo.Plain(isHost));
            }
            else if (Env("LAB_TESTS", "") != "boot")
            {
                StartCoroutine(isHost ? Host() : Client());
            }
        }

        internal static void Say(string text)
        {
            Instance.Logger.LogMessage("LAB " + text);
            File.AppendAllText(Path.Combine(Bus, isHost ? "host.txt" : "client.txt"), $"{Time.realtimeSinceStartup:0.0} {text}\n");
        }

        internal static IEnumerator Until(string what, Func<bool> done, float seconds)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (!done())
            {
                if (Time.realtimeSinceStartup > end)
                {
                    Say("TIMEOUT " + what);
                    yield break;
                }
                yield return null;
            }
        }

        internal static IEnumerator Login()
        {
            yield return Until("the game to load", () => RoR2Application.loadFinished, 120f);
            // Not sooner: the game and the Quality mod need the splash screen and the intro while they load.
            IntroCutsceneController.shouldSkip = true;
            yield return new WaitForSecondsRealtime(1f);
            if (!LocalUserManager.isAnyUserSignedIn)
            {
                UserProfile profile = PlatformSystems.saveSystem.CreateProfile(RoR2Application.cloudStorage, isHost ? "LabHost" : "LabGuest");
                LocalUserManager.AddUser(LocalUserManager.GetRewiredMainPlayer(), profile);
                // The rest play in split screen.
                Rewired.Player[] others = Rewired.ReInput.players.Players.Where(p => p != LocalUserManager.GetRewiredMainPlayer() && RoR2.UI.MPEventSystem.FindByPlayer(p)).ToArray();
                Say("split screen: " + string.Join(" ", others.Select(p => p.name)));
                for (int i = 2; i <= (isHost ? Hosts : Guests); i++)
                {
                    LocalUserManager.AddUser(others[i - 2], PlatformSystems.saveSystem.CreateProfile(RoR2Application.cloudStorage, (isHost ? "LabHost" : "LabGuest") + i));
                }
            }
            if (Environment.GetEnvironmentVariable("LAB_TESTS") == "photo")
            {
                RoR2.Console.instance.SubmitCmd(null, "language en");
                Run.cvRunSceneOverride.SetString("golemplains");
            }
            if (Env("LAB_STAGE", "") != "")
            {
                Run.cvRunSceneOverride.SetString(Env("LAB_STAGE", ""));
            }
            Say("signed in as " + LocalUserManager.GetFirstLocalUser().userProfile.name);
            RoR2Application.isInLocalMultiPlayer = LocalUserManager.readOnlyLocalUsersList.Count > 1;
            yield return Until("title screen", () => SceneManager.GetActiveScene().name == "title", 60f);
            yield return new WaitForSecondsRealtime(1f);
        }

        private static IEnumerator Host()
        {
            yield return Login();
            RoR2.Console.instance.SubmitCmd(null, "gamemode " + Env("LAB_MODE", "ClassicRun"));
            RoR2.Console.instance.SubmitCmd(null, "host 1");
            yield return Until("lobby", () => PreGameController.instance, 60f);
            CombatDirector.cvDirectorCombatDisable.SetBool(true);
            PersonalLoot.Settings.DebugLog.Value = true;
            if (Env("LAB_JOIN", "") == "late")
            {
                // The base game never lets anybody in halfway. Mods do.
                if (!AppDomain.CurrentDomain.GetAssemblies().Any(x => x.GetName().Name.StartsWith("DropInMultiplayer", StringComparison.OrdinalIgnoreCase)))
                {
                    On.RoR2.Run.ShouldAllowNewParticipant += (orig, self, user) => true;
                }
                RoR2.Console.instance.SubmitCmd(NetworkUser.readOnlyLocalPlayersList[0], "pregame_start_run");
                yield return Until("the host's body", () => Run.instance && PlayerCharacterMasterController.instances.Count == Hosts && Guest.Body, 120f);
                yield return new WaitForSecondsRealtime(6f);
                yield return new Tests().Alone();
                File.WriteAllText(Path.Combine(Bus, "lobby"), "");
                yield return Until("the late guest", () => NetworkUser.readOnlyInstancesList.Count >= Hosts + Guests, 240f);
                yield return new WaitForSecondsRealtime(5f);
                if (PlayerCharacterMasterController.instances.Count < Hosts + Guests)
                {
                    yield return Ask("cmd say \"/join_as Commando\"");
                }
                yield return Until("everybody's bodies", () => PlayerCharacterMasterController.instances.Count >= Hosts + Guests && PlayerCharacterMasterController.instances.All(p => p.master && p.master.GetBody()), 60f);
                yield return new WaitForSecondsRealtime(4f);
                yield return new Tests().RunAll();
                Say("DONE");
                yield break;
            }
            File.WriteAllText(Path.Combine(Bus, "lobby"), "");
            yield return Until("guest", () => NetworkUser.readOnlyInstancesList.Count >= Hosts + Guests, 240f);
            yield return new WaitForSecondsRealtime(2f);
            RoR2.Console.instance.SubmitCmd(NetworkUser.readOnlyLocalPlayersList[0], "pregame_start_run");
            yield return Until("bodies", () => Run.instance && PlayerCharacterMasterController.instances.Count >= Hosts + Guests
                && PlayerCharacterMasterController.instances.All(p => p.master && p.master.GetBody()), 120f);
            yield return new WaitForSecondsRealtime(6f);
            Say($"stage {SceneManager.GetActiveScene().name}, players {Run.instance.participatingPlayerCount}");
            yield return new Tests().RunAll();
            Say("DONE");
        }

        private static IEnumerator Client()
        {
            yield return Login();
            yield return Until("host lobby", () => File.Exists(Path.Combine(Bus, "lobby")), 240f);
            RoR2.Console.instance.SubmitCmd(null, "connect 127.0.0.1:" + Env("LAB_PORT", "7777"));
            for (int next = 0; ; next++)
            {
                string ask = Path.Combine(Bus, $"ask-{next}");
                while (!File.Exists(ask))
                {
                    yield return null;
                }
                string answer;
                try
                {
                    answer = Guest.Answer(File.ReadAllText(ask).Split(' '));
                }
                catch (Exception e)
                {
                    answer = "ERROR " + e;
                }
                File.WriteAllText(Path.Combine(Bus, $"reply-{next}.tmp"), answer);
                File.Move(Path.Combine(Bus, $"reply-{next}.tmp"), Path.Combine(Bus, $"reply-{next}"));
            }
        }

        private static int asked;

        /// <summary>Host only: runs a command in the guest's game and leaves its answer in Reply.</summary>
        internal static IEnumerator Ask(string command)
        {
            Reply = "";
            string reply = Path.Combine(Bus, $"reply-{asked}");
            File.WriteAllText(Path.Combine(Bus, "ask.tmp"), command);
            File.Move(Path.Combine(Bus, "ask.tmp"), Path.Combine(Bus, $"ask-{asked}"));
            asked++;
            yield return Until("answer to " + command, () => File.Exists(reply), 15f);
            if (File.Exists(reply))
            {
                Reply = File.ReadAllText(reply);
            }
        }

        internal static string Reply;
    }

    /// <summary>What a game sees and does, asked by name so that host and guest report the same way.</summary>
    internal static class Guest
    {
        internal static CharacterBody Body => NetworkUser.readOnlyLocalPlayersList.Count > 0 ? NetworkUser.readOnlyLocalPlayersList[0].GetCurrentBody() : null;

        private static GameObject Find(string id) => ClientScene.FindLocalObject(new NetworkInstanceId(uint.Parse(id)));

        public static string Answer(string[] ask)
        {
            Interactor me = Body ? Body.GetComponent<Interactor>() : null;
            switch (ask[0])
            {
                case "items":
                    return string.Join(",", Items());
                case "inventory":
                    return Inventory(Body.inventory);
                case "use":
                    me.AttemptInteraction(Find(ask[1]));
                    return "ok";
                case "can":
                {
                    var purchase = Find(ask[1]).GetComponent<PurchaseInteraction>();
                    var terminal = Find(ask[1]).GetComponent<ShopTerminalBehavior>();
                    return $"{purchase.GetInteractability(me)} hologram={purchase.ShouldDisplayHologram(Body.gameObject)} item={(terminal ? terminal.pickupDisplay.gameObject.activeInHierarchy.ToString() : "-")}";
                }
                case "choose":
                {
                    // What SubmitChoice sends. Some mods sort the menu and translate the number there.
                    var prompt = Find(ask[1]).GetComponent<NetworkUIPromptController>();
                    NetworkWriter message = prompt.BeginMessageToServer();
                    message.Write((byte)0);
                    message.Write(int.Parse(ask[2]));
                    prompt.FinishMessageToServer(message);
                    return "ok";
                }
                case "equipment":
                    Body.equipmentSlot.CallCmdExecuteIfReady(default);
                    return "ok";
                case "where":
                    return Find(ask[1]) ? V(Find(ask[1]).transform.position) : "missing";
                case "go":
                    TeleportHelper.TeleportBody(Body, new Vector3(Number(ask[1]), Number(ask[2]), Number(ask[3])));
                    return "ok";
                case "me":
                    return V(Body.corePosition);
                case "frames":
                    return Frames.Report();
                case "photo":
                    Picture(new Vector3(Number(ask[1]), Number(ask[2]), Number(ask[3])), new Vector3(Number(ask[4]), Number(ask[5]), Number(ask[6])), ask[7]);
                    return "ok";
                case "cmd":
                    RoR2.Console.instance.SubmitCmd(NetworkUser.readOnlyLocalPlayersList[0], string.Join(" ", ask.Skip(1)));
                    return "ok";
                case "unhook":
                    Unhook();
                    return "ok";
                case "recycle":
                {
                    // The camera only turns for this moment.
                    Transform camera = CameraRigController.readOnlyInstancesList[0].sceneCam.transform;
                    camera.rotation = Quaternion.LookRotation(Find(ask[1]).GetComponent<GenericPickupController>().pickupDisplay.transform.position - camera.position);
                    EquipmentSlot slot = Body.equipmentSlot;
                    slot.UpdateTargets(slot.equipmentIndex, false);
                    slot.CallCmdExecuteIfReady(EquipmentSlot.NetUserTargetInfo.CreateFrom(in slot.currentTarget));
                    return slot.currentTarget.pickupController ? "ok" : "no target";
                }
                case "errors":
                    string errors = Lab.OurErrors.ToString();
                    Lab.OurErrors = 0;
                    return errors;
                case "rules":
                    return RulesHere();
                case "ping":
                {
                    var target = Find(ask[1]).GetComponent<NetworkIdentity>();
                    Body.master.GetComponent<PingerController>().SetCurrentPing(new PingerController.PingInfo { active = true, origin = target.transform.position, normal = Vector3.up, targetNetworkIdentity = target });
                    return "ok";
                }
                case "pings":
                    return string.Join(" ", UnityEngine.Object.FindObjectsOfType<PingerController>().Where(p => p.pingIndicator).Select(p => $"[{p.pingIndicator.pingText.text}, target {(p.currentPing.targetGameObject ? p.currentPing.targetGameObject.name : "none")}]"));
                case "join":
                    RoR2.Console.instance.SubmitCmd(null, "connect 127.0.0.1:" + Lab.Env("LAB_PORT", "7777"));
                    return "ok";
                case "quit":
                    NetworkManagerSystem.singleton.desiredHost = default;
                    return "ok";
            }
            return "?";
        }

        public static string RulesHere() => $"{RuleCatalog.ruleCount} rules {Run.instance.ruleBook.GetHashCode()} artifacts {string.Join("", ArtifactCatalog.artifactDefs.Select(a => RunArtifactManager.instance.IsArtifactEnabled(a) ? 1 : 0))} expansions {string.Join("+", RoR2.ExpansionManagement.ExpansionCatalog.expansionDefs.Where(e => Run.instance.IsExpansionEnabled(e)).Select(e => e.name))} stage {Run.instance.stageClearCount}";

        public static void Picture(Vector3 from, Vector3 at, string file)
        {
            // Steam's lobby data is off, so the guest gets a warning about versions.
            foreach (RoR2.UI.SimpleDialogBox box in RoR2.UI.SimpleDialogBox.instancesList.ToArray())
            {
                UnityEngine.Object.Destroy(box.rootObject);
            }
            CameraRigController rig = CameraRigController.readOnlyInstancesList[0];
            rig.enabled = false;
            rig.transform.SetPositionAndRotation(from, Quaternion.LookRotation(at - from));
            rig.sceneCam.transform.SetPositionAndRotation(from, Quaternion.LookRotation(at - from));
            ScreenCapture.CaptureScreenshot(Path.Combine(Lab.Bus, file));
        }

        /// <summary>From here on this game behaves as if the mod were not installed.</summary>
        public static void Unhook() => MonoMod.RuntimeDetour.HookGen.HookEndpointManager.RemoveAllOwnedBy(typeof(PersonalLoot.Plugin).Assembly);

        private static float Number(string text) => float.Parse(text, System.Globalization.CultureInfo.InvariantCulture);

        public static string V(Vector3 v) => FormattableString.Invariant($"{v.x:0.0}/{v.y:0.0}/{v.z:0.0}");

        public static Vector3 Parse(string v) => v.Split('/').Length == 3 ? new Vector3(Number(v.Split('/')[0]), Number(v.Split('/')[1]), Number(v.Split('/')[2])) : Vector3.zero;

        public static string Inventory(Inventory inventory)
        {
            return string.Join(",", inventory.itemAcquisitionOrder.Select(i => ItemCatalog.GetItemDef(i).name + "x" + inventory.GetItemCountTotal(i)));
        }

        /// <summary>netId:item:owner:visible of everything that can be picked up.</summary>
        public static IEnumerable<string> Items()
        {
            foreach (GenericPickupController pickup in InstanceTracker.GetInstancesList<GenericPickupController>())
            {
                yield return Describe(pickup, PickupCatalog.GetPickupDef(pickup.pickup.pickupIndex)?.internalName);
            }
            foreach (PickupPickerController picker in InstanceTracker.GetInstancesList<PickupPickerController>())
            {
                if (picker.GetComponent<Rigidbody>() && picker.GetComponent<PickupIndexNetworker>() && !picker.GetComponent<GenericPickupController>())
                {
                    yield return Describe(picker, "choice[" + string.Join("|", picker.options.Select(o => PickupCatalog.GetPickupDef(o.pickup.pickupIndex)?.internalName)) + "]");
                }
            }
        }

        private static string Describe(Component pickup, string item)
        {
            var loot = pickup.GetComponent<PersonalLoot.LootOwner>();
            bool visible = pickup.GetComponentsInChildren<Component>().Any(c => c is Renderer || c is Light);
            return $"{pickup.GetComponent<NetworkIdentity>().netId}:{item}:{(loot ? loot.IsPersonal ? "personal" : "shared" : "none")}:{(visible ? "visible" : "hidden")}";
        }
    }

    /// <summary>Frame times since the last report.</summary>
    internal sealed class Frames : MonoBehaviour
    {
        private static readonly List<float> times = new List<float>();

        private void Update() => times.Add(Time.unscaledDeltaTime * 1000f);

        public static void Reset() => times.Clear();

        public static string Report()
        {
            if (!Lab.Instance.GetComponent<Frames>())
            {
                Lab.Instance.gameObject.AddComponent<Frames>();
                Phases.Install();
            }
            float[] sorted = times.OrderBy(t => t).ToArray();
            times.Clear();
            return sorted.Length == 0 ? "no frames" : $"{sorted.Length} frames, median {sorted[sorted.Length / 2]:0.00} ms, p99 {sorted[(int)(sorted.Length * 0.99f)]:0.00} ms, worst {sorted[sorted.Length - 1]:0.00} ms\n    ms per frame: {Phases.Report(sorted.Length)}";
        }
    }
}
