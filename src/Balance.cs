using System;

namespace PersonalLoot
{
    /// <summary>Game-independent maths, so it can be tested without Unity.</summary>
    public static class Balance
    {
        /// <summary>
        /// The game multiplies loot sources by (players + 1) / 2. Returns the fraction to keep so that only
        /// extraPercent of that multiplayer bonus remains: 0 = as many as solo, 100 = vanilla.
        /// </summary>
        public static float KeepFraction(int players, float extraPercent)
        {
            if (players <= 1)
            {
                return 1f;
            }
            float bonus = (players - 1) * 0.5f;
            return (1f + bonus * Math.Max(0f, extraPercent) / 100f) / (1f + bonus);
        }

        /// <summary>Whole number of repetitions that averages to factor, for a roll in [0, 1).</summary>
        public static int Times(float factor, float roll)
        {
            int whole = (int)Math.Floor(Math.Max(0f, factor));
            return roll < factor - whole ? whole + 1 : whole;
        }

        /// <summary>Prefab name without the suffixes Unity and the game add to instances.</summary>
        public static string PrefabName(string objectName)
        {
            string name = objectName ?? "";
            int parenthesis = name.IndexOf('(');
            if (parenthesis >= 0)
            {
                name = name.Substring(0, parenthesis);
            }
            name = name.Trim();
            const string variant = " Variant";
            return name.EndsWith(variant, StringComparison.Ordinal) ? name.Substring(0, name.Length - variant.Length) : name;
        }
    }
}
