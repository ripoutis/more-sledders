using System.Collections.Generic;

namespace MoreSledders
{
    internal static class Compat
    {
        internal sealed class Gap
        {
            public string Feature;
            public string Name;
            public string Effect;
        }

        internal static readonly List<Gap> Gaps = new List<Gap>();

        internal static void Missing(string feature, string name, string effect)
        {
            foreach (var gap in Gaps)
                if (gap.Feature == feature && gap.Name == name) return;
            Gaps.Add(new Gap { Feature = feature, Name = name, Effect = effect });
            Log.Warn("Game version", feature + ": could not find " + name + " in this version of Sledders, so " + effect);
        }

        internal static bool Need(bool found, string feature, string name, string effect)
        {
            if (!found) Missing(feature, name, effect);
            return found;
        }
    }
}
