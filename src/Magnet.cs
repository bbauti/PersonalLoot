using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using BepInEx.Configuration;
using R2API;
using RoR2;
using UnityEngine;
using UnityEngine.Networking;

namespace PersonalLoot
{
    /// <summary>Equipment that pulls the user's items towards them.</summary>
    internal static class Magnet
    {
        public static ConfigEntry<bool> Enabled;
        public static ConfigEntry<float> Radius;
        public static ConfigEntry<float> Cooldown;
        public static ConfigEntry<float> Duration;
        public static ConfigEntry<float> Speed;
        public static ConfigEntry<float> StopDistance;
        public static ConfigEntry<bool> PullShared;
        public static ConfigEntry<bool> PullChoices;
        public static ConfigEntry<bool> ReplaceStarstorm;

        private const string Token = "PERSONALLOOT_MAGNET_";

        private static EquipmentDef def;
        private static bool replaced;

        public static void Bind(ConfigFile config)
        {
            const string section = "6. Magnet";
            Enabled = config.Bind(section, "Enabled", true, "The magnet can drop. Applies from the next run.");
            Radius = config.Bind(section, "Radius", 150f, new ConfigDescription("How far it reaches, in metres.", new AcceptableValueRange<float>(10f, 1000f)));
            Cooldown = config.Bind(section, "Cooldown", 20f, new ConfigDescription("Seconds between uses.", new AcceptableValueRange<float>(1f, 120f)));
            Duration = config.Bind(section, "Pull time", 3f, new ConfigDescription("Longest time it keeps pulling, in seconds.", new AcceptableValueRange<float>(0.5f, 10f)));
            Speed = config.Bind(section, "Pull speed", 75f, new ConfigDescription("Metres per second.", new AcceptableValueRange<float>(10f, 300f)));
            StopDistance = config.Bind(section, "Stop distance", 8f, new ConfigDescription(
                "Items stop this many metres away, in a circle around you. 0 = right on top of you, so they are picked up.", new AcceptableValueRange<float>(0f, 20f)));
            PullShared = config.Bind(section, "Pull shared items", true, "Also pull items that don't belong to anybody.");
            PullChoices = config.Bind(section, "Pull command cubes and potentials", true, "Also pull command cubes, void potentials and other pick-one drops.");
            ReplaceStarstorm = config.Bind(section, "Replace Starstorm 2 magnet", true,
                "While this magnet can drop, the one from Starstorm 2 doesn't: it also moves the items of the other players. Applies from the next run.");
        }

        public static void Add()
        {
            def = ScriptableObject.CreateInstance<EquipmentDef>();
            def.name = "PersonalLootMagnet";
            def.nameToken = Token + "NAME";
            def.pickupToken = Token + "PICKUP";
            def.descriptionToken = Token + "DESC";
            def.loreToken = Token + "LORE";
            def.pickupIconSprite = LoadIcon();
#pragma warning disable CS0618 // The replacement only takes asset references, and this model is built in code.
            def.pickupModelPrefab = MagnetModel.Create();
#pragma warning restore CS0618
            def.colorIndex = ColorCatalog.ColorIndex.Equipment;
            def.enigmaCompatible = true;
            def.canBeRandomlyTriggered = true;
            def.appearsInSinglePlayer = true;
            def.appearsInMultiPlayer = true;
            // Never depends on the setting: the lobby's list of rules is built from it and has to be the same on every machine.
            def.canDrop = true;
            def.cooldown = Cooldown.Value;
            AddTexts();
            Cooldown.SettingChanged += (_, __) => def.cooldown = Cooldown.Value;
            Run.onServerRunSetRuleBookGlobal += (run, _) =>
            {
                Allow(run, def, Enabled.Value);
                Replace(run, Enabled.Value && ReplaceStarstorm.Value);
            };
            ItemAPI.Add(new CustomEquipment(def, new ItemDisplayRule[0]));

            On.RoR2.EquipmentSlot.PerformEquipmentAction += (orig, self, equipment) =>
                equipment == def ? !self.equipmentDisabled && Use(self.characterBody) : orig(self, equipment);
        }

        private static void Replace(Run run, bool replace)
        {
            EquipmentDef starstorms = EquipmentCatalog.equipmentDefs.FirstOrDefault(equipment => equipment.nameToken == "SS2_EQUIP_MAGNET_NAME");
            if (starstorms && (replace || replaced))
            {
                Allow(run, starstorms, !replace);
                replaced = replace;
                Log.Output.LogInfo($"The magnet from Starstorm 2 {(replace ? "doesn't drop: this one takes its place" : "drops again")}");
            }
        }

        private static void Allow(Run run, EquipmentDef equipment, bool allowed)
        {
            if (!allowed)
            {
                run.availableEquipment.Remove(equipment.equipmentIndex);
            }
            foreach (List<EquipmentIndex> randomUses in new[] { EquipmentCatalog.enigmaEquipmentList, EquipmentCatalog.randomTriggerEquipmentList })
            {
                randomUses.Remove(equipment.equipmentIndex);
                if (allowed)
                {
                    randomUses.Add(equipment.equipmentIndex);
                }
            }
        }

        /// <summary>No numbers here: the host's settings decide, and each player only knows their own.</summary>
        private static void AddTexts()
        {
            LanguageAPI.Add(Token + "NAME", "Personal Magnet");
            LanguageAPI.Add(Token + "PICKUP", "Pull your items towards you.");
            LanguageAPI.Add(Token + "DESC", "Pull all of <style=cIsUtility>your items</style> in a <style=cIsUtility>wide radius</style> towards you.");
            LanguageAPI.Add(Token + "LORE", "");
            foreach (string spanish in new[] { "es-419", "es-ES" })
            {
                LanguageAPI.Add(Token + "NAME", "Imán personal", spanish);
                LanguageAPI.Add(Token + "PICKUP", "Atrae tus objetos hacia ti.", spanish);
                LanguageAPI.Add(Token + "DESC", "Atrae hacia ti todos <style=cIsUtility>tus objetos</style> en un <style=cIsUtility>radio amplio</style>.", spanish);
            }
        }

        public static Sprite LoadIcon()
        {
            using Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("PersonalLoot.magnet.png");
            var bytes = new byte[stream.Length];
            stream.Read(bytes, 0, bytes.Length);
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false) { name = "texPersonalMagnetIcon" };
            texture.LoadImage(bytes);
            return Sprite.Create(texture, new Rect(0f, 0f, texture.width, texture.height), new Vector2(0.5f, 0.5f));
        }

        private static bool Use(CharacterBody body)
        {
            if (!body || !NetworkServer.active)
            {
                return false;
            }
            Vector3 centre = body.corePosition;
            var items = new List<LootOwner>();
            LootOwner.FindFor(UserOf(body), centre, Radius.Value, PullShared.Value, PullChoices.Value, items);
            Log.Debug($"Magnet: {items.Count} items for {body.GetUserName()}");
            for (int i = 0; i < items.Count; i++)
            {
                Vector3 direction = Quaternion.AngleAxis(360f * i / items.Count, Vector3.up) * Vector3.forward;
                float distance = StopDistance.Value;
                if (distance > 0f && Physics.SphereCast(centre, 0.5f, direction, out RaycastHit wall, distance, LayerIndex.world.mask, QueryTriggerInteraction.Ignore))
                {
                    distance = wall.distance;
                }
                // Next to a cliff it would fall off the map, and on a steep slope it would roll down.
                if (!Physics.Raycast(centre + direction * distance, Vector3.down, out RaycastHit ground, 15f, LayerIndex.world.mask, QueryTriggerInteraction.Ignore) || ground.normal.y < 0.8f)
                {
                    distance = 0f;
                }
                items[i].Pull(centre + direction * distance, Speed.Value, Duration.Value);
            }
            return true;
        }

        /// <summary>An equipment drone pulls its owner's items.</summary>
        private static PlayerCharacterMasterController UserOf(CharacterBody body)
        {
            PlayerCharacterMasterController player = Players.Of(body);
            if (player || !body.master || !body.master.minionOwnership)
            {
                return player;
            }
            CharacterMaster owner = body.master.minionOwnership.ownerMaster;
            return owner ? owner.playerCharacterMasterController : null;
        }
    }

    /// <summary>Carries one item for a moment and then removes itself.</summary>
    internal sealed class PulledItem : MonoBehaviour
    {
        private Rigidbody body;
        private Vector3 target;
        private float speed;
        private float endTime;

        public static void Begin(GameObject item, Vector3 target, float speed, float seconds)
        {
            if (!item.TryGetComponent(out PulledItem pulled))
            {
                pulled = item.AddComponent<PulledItem>();
            }
            pulled.target = target;
            pulled.speed = speed;
            pulled.endTime = Time.fixedTime + seconds;
            pulled.body = item.GetComponent<Rigidbody>();
            // Without collisions the item crosses walls on its way.
            pulled.body.detectCollisions = false;
        }

        private void FixedUpdate()
        {
            body.velocity = Vector3.zero;
            body.position = Vector3.MoveTowards(body.position, target, speed * Time.fixedDeltaTime);
            if (body.position == target || Time.fixedTime >= endTime)
            {
                body.detectCollisions = true;
                Destroy(this);
            }
        }
    }
}
