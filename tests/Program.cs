using System;
using PersonalLoot;

static void Check(bool ok, string what)
{
    if (!ok)
    {
        throw new Exception("FAILED: " + what);
    }
}

Check(Balance.KeepFraction(1, 0) == 1f, "solo keeps everything");
Check(Math.Abs(Balance.KeepFraction(4, 0) - 0.4f) < 1e-6, "4 players, solo amount: 1 / 2.5");
Check(Balance.KeepFraction(4, 100) == 1f, "100% is vanilla");
Check(Math.Abs(Balance.KeepFraction(3, 50) - 0.75f) < 1e-6, "3 players, half the bonus: 1.5 / 2");
Check(Balance.KeepFraction(4, 200) > 1f, "over 100% gives more than vanilla");

Check(Balance.Times(0.4f, 0.39f) == 1, "40% happens below 0.4");
Check(Balance.Times(0.4f, 0.41f) == 0, "and not above");
Check(Balance.Times(1f, 0.999f) == 1, "100% always once");
Check(Balance.Times(2.5f, 0.49f) == 3 && Balance.Times(2.5f, 0.5f) == 2, "250% is two or three");
Check(Balance.Times(-1f, 0f) == 0, "never negative");

Check(Balance.PrefabName("Chest1(Clone)") == "Chest1", "clone");
Check(Balance.PrefabName("CategoryChest2Damage Variant(Clone)") == "CategoryChest2Damage", "variant");
Check(Balance.PrefabName("GoldChest (1)") == "GoldChest", "scene copy");
Console.WriteLine("Balance: ok");
