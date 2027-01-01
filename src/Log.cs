using BepInEx.Logging;

namespace PersonalLoot
{
    internal static class Log
    {
        public static ManualLogSource Output;

        public static void Debug(string message)
        {
            if (Settings.DebugLog.Value)
            {
                Output.LogInfo(message);
            }
        }
    }
}
