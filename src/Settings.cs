using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using RoR2;
using UnityEngine;

namespace PersonalLoot
{
    public enum Opening
    {
        OnePays,
        EachPays
    }

    public enum SourceMode
    {
        Default,
        Vanilla,
        OnePays,
        EachPays
    }

    public enum Rarity
    {
        Same,
        Independent,
        SameItem
    }

    public enum DeadPlayers
    {
        GetNothing,
        StraightToInventory,
        WaitOnGround
    }

    public enum Source
    {
        None,
        SmallChest,
        CloakedChest,
        LargeChest,
        LegendaryChest,
        CategoryChest,
        AdaptiveChest,
        ShrineOfChance,
        Multishop,
        LunarPod,
        VoidCradle,
        VoidPotential,
        ScavengerBag,
        EquipmentBarrel,
        EquipmentMultishop,
        Lockbox,
        VoidLockbox,
        ShippingRequest,
        OtherChests,
        Sacrifice,
        Bosses,
        VoidFields,
        Simulacrum
    }

    /// <summary>Only the host's values matter: every decision is taken on the server.</summary>
    internal static class Settings
    {
        public static ConfigEntry<bool> Enabled;
        public static ConfigEntry<bool> DebugLog;

        public static ConfigEntry<Opening> Opening;
        public static ConfigEntry<Rarity> Rarity;
        public static ConfigEntry<bool> AvoidRepeats;
        public static ConfigEntry<DeadPlayers> DeadPlayers;
        public static ConfigEntry<bool> ShareWhenOwnerDies;
        public static ConfigEntry<bool> ShareWhenOwnerLeaves;

        public static ConfigEntry<float> ExtraChests;
        public static ConfigEntry<float> ExtraSacrifice;
        public static ConfigEntry<float> SacrificeChance;
        public static ConfigEntry<bool> OneBossRewardEach;

        public static ConfigEntry<string> ChestNames;
        public static ConfigEntry<string> IgnoredNames;

        private static readonly Dictionary<Source, ConfigEntry<SourceMode>> openables = new Dictionary<Source, ConfigEntry<SourceMode>>();
        private static readonly Dictionary<Source, ConfigEntry<bool>> events = new Dictionary<Source, ConfigEntry<bool>>();
        private static readonly Dictionary<string, Source> sourceByPrefab = new Dictionary<string, Source>(StringComparer.OrdinalIgnoreCase)
        {
            ["Chest1"] = Source.SmallChest,
            ["Chest1StealthedVariant"] = Source.CloakedChest,
            ["Chest2"] = Source.LargeChest,
            ["GoldChest"] = Source.LegendaryChest,
            ["CategoryChestDamage"] = Source.CategoryChest,
            ["CategoryChestHealing"] = Source.CategoryChest,
            ["CategoryChestUtility"] = Source.CategoryChest,
            ["CategoryChest2Damage"] = Source.CategoryChest,
            ["CategoryChest2Healing"] = Source.CategoryChest,
            ["CategoryChest2Utility"] = Source.CategoryChest,
            ["CasinoChest"] = Source.AdaptiveChest,
            ["TripleShop"] = Source.Multishop,
            ["TripleShopLarge"] = Source.Multishop,
            ["TripleShopEquipment"] = Source.EquipmentMultishop,
            ["FreeChestMultiShop"] = Source.ShippingRequest,
            ["LunarChest"] = Source.LunarPod,
            ["VoidChest"] = Source.VoidCradle,
            ["VoidTriple"] = Source.VoidPotential,
            ["LockboxVoid"] = Source.VoidLockbox,
            ["ScavBackpack"] = Source.ScavengerBag,
            ["ScavLunarBackpack"] = Source.ScavengerBag,
            ["EquipmentBarrel"] = Source.EquipmentBarrel,
            ["Lockbox"] = Source.Lockbox,
            // From the Quality mod.
            ["QualityChest1"] = Source.SmallChest,
            ["QualityChest2"] = Source.LargeChest,
            ["Chest2StealthedVariant"] = Source.CloakedChest,
            ["QualityEquipmentBarrel"] = Source.EquipmentBarrel
        };

        private static readonly HashSet<string> ignored = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> extraChests = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public static void Bind(ConfigFile config)
        {
            const string general = "1. General";
            Enabled = config.Bind(general, "Enabled", true, "Master switch. Can be changed mid-run: it applies to loot that drops from then on.");
            DebugLog = config.Bind(general, "Debug log", false, "Write every split, roll and purchase to the BepInEx log.");

            const string loot = "2. Loot";
            Opening = config.Bind(loot, "Opening", PersonalLoot.Opening.OnePays,
                "OnePays: one player opens it and an item drops for each player. EachPays: every player can open it once, with their own money, and only gets their own item.");
            Rarity = config.Bind(loot, "Rarity", PersonalLoot.Rarity.Same,
                "Same: different items of the same rarity. Independent: every player rolls their own rarity too. SameItem: everybody gets the same item.");
            AvoidRepeats = config.Bind(loot, "Avoid repeated items", true, "Try not to give the same item to two players from one drop.");
            DeadPlayers = config.Bind(loot, "Dead players", PersonalLoot.DeadPlayers.GetNothing,
                "What a dead player gets from a drop. GetNothing: like the base game. StraightToInventory: items go to their inventory, while equipment and extra lives wait on the ground. WaitOnGround: it waits for them until the stage ends.");
            ShareWhenOwnerDies = config.Bind(loot, "Share items of players who die", false, "Items a player had not picked up become available to everybody when they die.");
            ShareWhenOwnerLeaves = config.Bind(loot, "Share items of players who leave", true, "Items a player had not picked up become available to everybody when they disconnect.");

            const string amount = "3. Amount";
            ExtraChests = config.Bind(amount, "Multiplayer chests", 0f, new ConfigDescription(
                "The base game adds chests for every extra player. Percentage of those extra chests to keep: 0 = as many as playing solo, 100 = base game.",
                new AcceptableValueRange<float>(0f, 100f)));
            ExtraSacrifice = config.Bind(amount, "Multiplayer Sacrifice drops", 0f, new ConfigDescription(
                "Extra players bring more enemies, so more Sacrifice drops. Percentage of those extra drops to keep: 0 = about as many as playing solo, 100 = base game.",
                new AcceptableValueRange<float>(0f, 100f)));
            SacrificeChance = config.Bind(amount, "Sacrifice chance multiplier", 1f, new ConfigDescription(
                "Multiplies the Sacrifice drop chance, on top of the setting above.", new AcceptableValueRange<float>(0f, 5f)));
            OneBossRewardEach = config.Bind(amount, "One boss reward each", true,
                "The base game already drops one boss reward per player. True: each player gets one (plus Shrines of the Mountain). False: each of those drops gives an item to every player.");

            const string sources = "4. Sources";
            BindOpenable(config, sources, Source.SmallChest, "Small chests", SourceMode.Default);
            BindOpenable(config, sources, Source.CloakedChest, "Cloaked chests", SourceMode.Default);
            BindOpenable(config, sources, Source.LargeChest, "Large chests", SourceMode.Default);
            BindOpenable(config, sources, Source.LegendaryChest, "Legendary chests", SourceMode.Default);
            BindOpenable(config, sources, Source.CategoryChest, "Damage, healing and utility chests", SourceMode.Default);
            BindOpenable(config, sources, Source.AdaptiveChest, "Adaptive chests", SourceMode.Default);
            BindOpenable(config, sources, Source.ShrineOfChance, "Shrines of Chance", SourceMode.Default);
            BindOpenable(config, sources, Source.Multishop, "Multishops", SourceMode.EachPays);
            BindOpenable(config, sources, Source.LunarPod, "Lunar pods", SourceMode.Default);
            BindOpenable(config, sources, Source.VoidCradle, "Void cradles", SourceMode.Default);
            BindOpenable(config, sources, Source.VoidPotential, "Void potentials", SourceMode.Default);
            BindOpenable(config, sources, Source.ScavengerBag, "Scavenger bags", SourceMode.Default);
            BindOpenable(config, sources, Source.EquipmentBarrel, "Equipment barrels", SourceMode.Vanilla);
            BindOpenable(config, sources, Source.EquipmentMultishop, "Equipment multishops", SourceMode.Vanilla);
            BindOpenable(config, sources, Source.Lockbox, "Rusty lockboxes", SourceMode.Vanilla);
            BindOpenable(config, sources, Source.VoidLockbox, "Encrusted lockboxes", SourceMode.Vanilla);
            BindOpenable(config, sources, Source.ShippingRequest, "Shipping request deliveries", SourceMode.Vanilla);
            BindOpenable(config, sources, Source.OtherChests, "Other chests", SourceMode.Vanilla, " These are the chests from other mods, the Concept Reliquaries and the chests inside trials.");
            events[Source.Sacrifice] = config.Bind(sources, "Artifact of Sacrifice", true, "Enemies killed with the Artifact of Sacrifice drop an item for each player.");
            events[Source.Bosses] = config.Bind(sources, "Bosses", true, "Teleporter and special boss rewards are personal.");
            events[Source.VoidFields] = config.Bind(sources, "Void Fields", false, "Void Fields rewards are personal: each player gets their own choice of items.");
            events[Source.Simulacrum] = config.Bind(sources, "Simulacrum", false, "Simulacrum wave rewards are personal: each player gets their own choice of items.");

            const string compatibility = "5. Other mods";
            ChestNames = config.Bind(compatibility, "Extra chests", "",
                "Prefab names of chests from other mods to treat like a small chest, separated by commas. The debug log shows the name of every chest that is opened.");
            IgnoredNames = config.Bind(compatibility, "Ignored objects", "", "Prefab names to always leave as in the base game, separated by commas.");
            ChestNames.SettingChanged += (_, __) => ReadNames();
            IgnoredNames.SettingChanged += (_, __) => ReadNames();
            ReadNames();
        }

        private static void BindOpenable(ConfigFile config, string section, Source source, string name, SourceMode defaultMode, string about = "")
        {
            openables[source] = config.Bind(section, name, defaultMode, "Default follows the Opening setting. Vanilla leaves it as in the base game." + about
                + (source == Source.AdaptiveChest || source == Source.ShrineOfChance || source == Source.ScavengerBag ? " EachPays works like OnePays here." : ""));
        }

        private static void ReadNames()
        {
            Fill(extraChests, ChestNames.Value);
            Fill(ignored, IgnoredNames.Value);
        }

        private static void Fill(HashSet<string> names, string list)
        {
            names.Clear();
            foreach (string name in list.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
            {
                names.Add(Balance.PrefabName(name));
            }
        }

        public static Source SourceOf(string objectName)
        {
            string name = Balance.PrefabName(objectName);
            if (ignored.Contains(name))
            {
                return Source.None;
            }
            if (extraChests.Contains(name))
            {
                return Source.SmallChest;
            }
            return sourceByPrefab.TryGetValue(name, out Source source) ? source : Source.OtherChests;
        }

        public static Source SourceOf(GameObject interactable)
        {
            Source source = SourceOf(interactable.name);
            return source != Source.None && interactable.GetComponent<ShrineChanceBehavior>() ? Source.ShrineOfChance : source;
        }

        internal static ConfigEntry<bool> Toggle(Source source) => events[source];

        /// <summary>Resolved mode: never returns <see cref="SourceMode.Default"/>.</summary>
        public static SourceMode ModeOf(Source source)
        {
            if (events.TryGetValue(source, out ConfigEntry<bool> on))
            {
                return on.Value ? SourceMode.OnePays : SourceMode.Vanilla;
            }
            if (!openables.TryGetValue(source, out ConfigEntry<SourceMode> mode))
            {
                return SourceMode.Vanilla;
            }
            if (mode.Value != SourceMode.Default)
            {
                return mode.Value;
            }
            return Opening.Value == PersonalLoot.Opening.EachPays ? SourceMode.EachPays : SourceMode.OnePays;
        }
    }
}
