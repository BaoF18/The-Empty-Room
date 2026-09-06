using System.Collections.Generic;

namespace TER.Radar
{
    public static class RadarRegistry
    {
        private static readonly List<RadarPing> pings = new List<RadarPing>();

        public static IReadOnlyList<RadarPing> Pings => pings;

        public static void Register(RadarPing ping)
        {
            if (ping == null || pings.Contains(ping))
                return;

            pings.Add(ping);
        }

        public static void Unregister(RadarPing ping)
        {
            pings.Remove(ping);
        }
    }
}
