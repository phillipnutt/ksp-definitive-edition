// For other mods (Phil's Networks draws the map with these): DETweaks' fastest science routes, in plain types only,
// so a mod can find them by name without referencing DETweaks.dll. The same numbers DETweaks itself uses.
using System;
using System.Collections.Generic;

namespace DETweaks
{
    public static class RoutesApi
    {
        // True while the fastest route is patched and switched on (Settings/FastestRoute.cfg): the two below answer.
        public static bool Available() => FastestRoute.Enabled;

        // The science speed of RemoteTech's link from one ship (or ground station) to another, MB/s, as a hop of a
        // route. False if no route would use that link, or the fastest route is off.
        public static bool LinkSpeed(Guid from, Guid to, out double rate) => FastestRoute.LinkSpeed(from, to, out rate);

        // A ship's science route home: the ids after the ship itself, ending at a ground station, as RemoteTech's
        // API.GetControlPath gives the control route. Null if it has none, or the fastest route is off.
        public static Guid[] SciencePath(Guid ship)
        {
            if (!FastestRoute.Enabled) return null;
            List<FastestRoute.Hop> r = FastestRoute.RouteFor(ship);
            if (r == null || r.Count == 0) return null;
            var path = new Guid[r.Count];
            for (int i = 0; i < r.Count; i++) path[i] = r[i].To;
            return path;
        }
    }
}
