using System.Runtime.CompilerServices;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using RiskOfOptions;
using RiskOfOptions.OptionConfigs;
using RiskOfOptions.Options;

namespace PersonalLoot
{
    /// <summary>In-game settings page. Only touched when Risk Of Options is installed.</summary>
    internal static class OptionsMenu
    {
        public const string Guid = "com.rune580.riskofoptions";

        public static void TryAdd(ConfigFile config)
        {
            if (Chainloader.PluginInfos.ContainsKey(Guid))
            {
                Add(config);
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Add(ConfigFile config)
        {
            ModSettingsManager.SetModDescription("Every player gets their own item from each drop. The host's settings apply to everybody.");
            ModSettingsManager.SetModIcon(Magnet.LoadIcon());
            foreach (var pair in config)
            {
                switch (pair.Value)
                {
                    case ConfigEntry<bool> toggle:
                        ModSettingsManager.AddOption(new CheckBoxOption(toggle));
                        break;
                    case ConfigEntry<string> text:
                        ModSettingsManager.AddOption(new StringInputFieldOption(text));
                        break;
                    case ConfigEntry<float> number:
                        var range = (AcceptableValueRange<float>)number.Description.AcceptableValues;
                        ModSettingsManager.AddOption(new StepSliderOption(number, new StepSliderConfig
                        {
                            min = range.MinValue,
                            max = range.MaxValue,
                            increment = range.MaxValue >= 100f ? 5f : range.MaxValue > 10f ? 1f : 0.1f,
                            FormatString = range.MaxValue > 10f ? "{0:0}" : "{0:0.0}"
                        }));
                        break;
                    default:
                        ModSettingsManager.AddOption(new ChoiceOption(pair.Value));
                        break;
                }
            }
        }
    }
}
