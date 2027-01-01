using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using UnityEngine.LowLevel;

namespace PersonalLootLab
{
    /// <summary>Time spent in each step of Unity's main loop, to see where a slow frame goes.</summary>
    internal static class Phases
    {
        private static readonly Dictionary<string, long> spent = new Dictionary<string, long>();
        private static readonly Stopwatch watch = Stopwatch.StartNew();

        public static void Install()
        {
            PlayerLoopSystem loop = PlayerLoop.GetCurrentPlayerLoop();
            for (int i = 0; i < loop.subSystemList.Length; i++)
            {
                var wrapped = new List<PlayerLoopSystem>();
                foreach (PlayerLoopSystem step in loop.subSystemList[i].subSystemList ?? new PlayerLoopSystem[0])
                {
                    string name = loop.subSystemList[i].type.Name + "." + step.type.Name;
                    long start = 0;
                    wrapped.Add(new PlayerLoopSystem { type = typeof(Phases), updateDelegate = () => start = watch.ElapsedTicks });
                    wrapped.Add(step);
                    wrapped.Add(new PlayerLoopSystem { type = typeof(Phases), updateDelegate = () => spent[name] = (spent.TryGetValue(name, out long t) ? t : 0) + watch.ElapsedTicks - start });
                }
                if (wrapped.Count > 0)
                {
                    loop.subSystemList[i].subSystemList = wrapped.ToArray();
                }
            }
            PlayerLoop.SetPlayerLoop(loop);
        }

        public static string Report(int frames)
        {
            string text = string.Join(", ", spent.OrderByDescending(s => s.Value).Take(6).Select(s => $"{s.Key} {s.Value * 1000.0 / Stopwatch.Frequency / Math.Max(frames, 1):0.00}"));
            spent.Clear();
            return text;
        }
    }
}
