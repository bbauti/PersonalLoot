using BepInEx;
using R2API;
using R2API.Utils;

[assembly: HG.Reflection.SearchableAttribute.OptIn]

namespace PersonalLoot
{
    [BepInPlugin(Guid, Name, Version)]
    [BepInDependency(ItemAPI.PluginGUID)]
    [BepInDependency(LanguageAPI.PluginGUID)]
    [BepInDependency(OptionsMenu.Guid, BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("com.funkfrog_sipondo.sharesuite", BepInDependency.DependencyFlags.SoftDependency)] // Its boss hook has to run inside ours.
    // The pickups' network layout is different with the mod.
    [NetworkCompatibility(CompatibilityLevel.EveryoneMustHaveMod, VersionStrictness.EveryoneNeedSameModVersion)]
    public sealed class Plugin : BaseUnityPlugin
    {
        public const string Guid = "bbauti.PersonalLoot";
        public const string Name = "PersonalLoot";
        public const string Version = "0.1.1";

        private void Awake()
        {
            Log.Output = Logger;
            Settings.Bind(Config);
            Magnet.Bind(Config);
            OptionsMenu.TryAdd(Config);
            Drops.Hook();
            Sources.Hook();
            EachPays.Hook();
            PickupTargets.Hook();
            Amount.Hook();
            Magnet.Add();
        }
    }
}
