// Definitive Edition: RemoteTech's map lines, drawn as your networks.
//
// RemoteTech draws every link between ships as a line of the same width (NetworkRenderer: one NetworkLine per link,
// coloured omni or dish), so a few relays fill the map with a tangle of lines.
//
// With this on, RemoteTech's link lines are hidden and DETweaks draws the map instead, in map view and the Tracking
// Station:
//   - Networks you make in the Networks window (a toolbar button in map view and the Tracking Station): a name, a
//     colour and its ships. Each network's own links and its ships' orbit rings are always shown, in its colour, with
//     its name above them.
//   - Between two networks (or a network and the ground stations): one line, their strongest link right now (fastest
//     for science, from DETweaks' fastest route; without it, the one with most range to spare), shaded from one
//     network's colour to the other's.
//   - The ship in focus: its science route home (cyan, DETweaks' fastest route) and its control route (coral, dashed,
//     RemoteTech's own).
//   - "All links" in the window: every link, faint, weighted by its speed.
//   Everything else stays quiet. A new save starts with no networks; the window suggests some from the ships marked
//   Relay (dishes aimed at each other, a shared orbit, a shared name).
// Networks are kept in the save (a DENetworks scenario), each ship by its persistent id: renaming keeps it in; a ship
// that's destroyed, recovered or docked into another drops out. They change only what the map draws: never links,
// routes or speeds. Zoomed far out, a network smaller than a thumbnail on screen draws nothing, so the solar system
// view keeps only the long links.
//
// Untouched: which links RemoteTech makes and every rule behind them, its control route, signal delay, flight
// computer, ground station marks, dish cones and its map buttons (its line buttons have nothing to show while this is
// on; the cone button still works).
//
// Settings: GameData/zzz_DefinitiveEdition/Settings/MapLines.cfg, a DE_MAP_LINES node, read once at the main menu:
// enabled = True. Without it (or with False), nothing is patched: RemoteTech draws its own lines exactly as before.
// The window's "Networks look" box switches back to RemoteTech's lines in one save, to compare.
//
// Everything is found by name at the main menu; if anything is missing, this logs one line and patches nothing. An
// error while drawing puts RemoteTech's own lines back at once for two seconds, then DETweaks tries again; after ten
// errors in a session RemoteTech's lines stay until KSP restarts. The first error is logged with its stack, later
// ones only counted.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace DETweaks
{
    [KSPAddon(KSPAddon.Startup.MainMenu, true)]
    public class MapNetworks : MonoBehaviour
    {
        // Patched this session (setting on, RemoteTech found).
        public static bool Patched;
        // True while DETweaks draws the map this frame; RemoteTech's own link lines are hidden only then.
        public static bool Drawing;
        // Errors while drawing this session, the count at which the next one is logged, and the pause after one.
        public static int Errors;
        public static bool GaveUp;
        static int nextLogged = 10;
        static float holdUntil = -1f;

        void Start() => StartCoroutine(Setup());

        IEnumerator Setup()
        {
            yield return null;
            bool on = false;
            foreach (ConfigNode node in GameDatabase.Instance.GetConfigNodes("DE_MAP_LINES"))
            {
                bool value = false;
                if (node.TryGetValue("enabled", ref value)) on = value;
            }
            if (!on) yield break;

            Type renderer = AccessTools.TypeByName("RemoteTech.NetworkRenderer");
            MethodInfo visibility = renderer == null ? null : AccessTools.Method(renderer, "CheckVisibility");
            if (visibility == null || visibility.ReturnType != typeof(bool) || visibility.GetParameters().Length != 1 || !RemoteTechNet.Find())
            {
                Debug.Log("[DETweaks] RemoteTech not found (or changed); the map keeps RemoteTech's own lines.");
                yield break;
            }
            new Harmony("DefinitiveEdition.MapNetworks").Patch(visibility, prefix: new HarmonyMethod(typeof(MapNetworks), nameof(HideRemoteTechLine)));
            Patched = true;
            Debug.Log("[DETweaks] RemoteTech's map lines are drawn as networks, in map view and the Tracking Station.");
        }

        // Before RemoteTech's NetworkRenderer.CheckVisibility: while DETweaks draws the map, none of RemoteTech's link
        // lines is visible, so RemoteTech frees its own line objects, and makes them again as soon as this stops.
        static bool HideRemoteTechLine(ref bool __result)
        {
            if (!Drawing) return true;
            __result = false;
            return false;
        }

        // Paused after an error (or given up for the session): RemoteTech's own lines show.
        public static bool Holding => GaveUp || Time.realtimeSinceStartup < holdUntil;

        public static void Failed(string what, Exception e)
        {
            Drawing = false;
            Errors++;
            holdUntil = Time.realtimeSinceStartup + 2f;
            if (Errors == 1)
                Debug.Log("[DETweaks] Map networks: an error in " + what + ", so RemoteTech's own lines are back for two seconds; then DETweaks tries again. Later errors are only counted. " + e);
            else if (Errors == nextLogged)
            {
                nextLogged = nextLogged > int.MaxValue / 10 ? int.MaxValue : nextLogged * 10;
                Debug.Log("[DETweaks] Map networks: " + Errors + " errors so far this session; each put RemoteTech's own lines back for two seconds.");
            }
            if (Errors >= 10 && !GaveUp)
            {
                GaveUp = true;
                Debug.Log("[DETweaks] Map networks: 10 errors this session, so RemoteTech's own lines stay until KSP restarts.");
            }
        }
    }

    // RemoteTech's network as the map needs it, read by name: its ships and ground stations, and the links between them.
    public static class RemoteTechNet
    {
        public class Node
        {
            public Guid Id;
            public object Sat;
            public string Name;
            public bool Ground, Visible, Relay;
            public Vessel Vessel;
            public uint Pid;
            // This ship's switched-on dishes: what each is aimed at.
            public readonly List<Guid> DishTargets = new List<Guid>();
            // Worked out by the map each frame.
            public Vector3d Pos;
            public Vector3 Screen;
            public bool Shown;      // in front of the camera, not behind a planet
            public int Group;       // a network's index, Home for the ground stations, None
        }

        public class Link
        {
            public Node A, B;
            public bool Dish;
            public double Speed = -1.0;   // kB/s, the faster way, from DETweaks' fastest route; -1 if not known
            public double Weight;         // 0..1: the speed on a log scale (0.01 to 1000 kB/s), or the range to spare
            public double Distance;
        }

        public const int None = -1, Home = -2;

        static PropertyInfo coreInstance, coreNetwork, netGraph, netGround, satGuid, satName, satPosition, satVisible, satIsVessel,
            satVessel, satAntennas, antDish, antCanTarget, antTarget;
        static FieldInfo linkTarget, linkPort;
        static MethodInfo controlPath, maxRange;

        public static bool Find()
        {
            Type core = AccessTools.TypeByName("RemoteTech.RTCore");
            Type net = AccessTools.TypeByName("RemoteTech.NetworkManager");
            Type sat = AccessTools.TypeByName("RemoteTech.ISatellite");
            Type antenna = AccessTools.TypeByName("RemoteTech.IAntenna");
            Type link = AccessTools.TypeByName("RemoteTech.SimpleTypes.NetworkLink`1");
            Type api = AccessTools.TypeByName("RemoteTech.API.API");
            coreInstance = core == null ? null : AccessTools.Property(core, "Instance");
            coreNetwork = core == null ? null : AccessTools.Property(core, "Network");
            netGraph = net == null ? null : AccessTools.Property(net, "Graph");
            netGround = net == null ? null : AccessTools.Property(net, "GroundStations");
            satGuid = sat == null ? null : AccessTools.Property(sat, "Guid");
            satName = sat == null ? null : AccessTools.Property(sat, "Name");
            satPosition = sat == null ? null : AccessTools.Property(sat, "Position");
            satVisible = sat == null ? null : AccessTools.Property(sat, "Visible");
            satIsVessel = sat == null ? null : AccessTools.Property(sat, "isVessel");
            satVessel = sat == null ? null : AccessTools.Property(sat, "parentVessel");
            satAntennas = sat == null ? null : AccessTools.Property(sat, "Antennas");
            antDish = antenna == null ? null : AccessTools.Property(antenna, "Dish");
            antCanTarget = antenna == null ? null : AccessTools.Property(antenna, "CanTarget");
            antTarget = antenna == null ? null : AccessTools.Property(antenna, "Target");
            Type satLink = link == null || sat == null ? null : link.MakeGenericType(sat);
            linkTarget = satLink == null ? null : AccessTools.Field(satLink, "Target");
            linkPort = satLink == null ? null : AccessTools.Field(satLink, "Port");
            controlPath = api == null ? null : AccessTools.Method(api, "GetControlPath", new[] { typeof(Guid) });
            maxRange = api == null ? null : AccessTools.Method(api, "GetMaxRangeDistance", new[] { typeof(Guid), typeof(Guid) });
            object[] needed = { coreInstance, coreNetwork, netGraph, netGround, satGuid, satName, satPosition, satVisible, satIsVessel, satVessel,
                satAntennas, antDish, antCanTarget, antTarget, linkTarget, linkPort, controlPath, maxRange };
            return Array.IndexOf(needed, null) < 0 && satPosition.PropertyType == typeof(Vector3d);
        }

        public static readonly Dictionary<Guid, Node> Nodes = new Dictionary<Guid, Node>();
        public static readonly List<Link> Links = new List<Link>();
        public static float ReadAt = -1f;
        static bool speedsWarned;

        // Re-read at most every half second (RemoteTech refreshes its links in rotation, about once a second).
        public static void Refresh()
        {
            if (ReadAt >= 0f && Time.realtimeSinceStartup - ReadAt < 0.5f) return;
            ReadAt = Time.realtimeSinceStartup;
            Nodes.Clear();
            Links.Clear();
            object core = coreInstance.GetValue(null, null);
            object network = core == null ? null : coreNetwork.GetValue(core, null);
            IDictionary graph = network == null ? null : netGraph.GetValue(network, null) as IDictionary;
            IDictionary stations = network == null ? null : netGround.GetValue(network, null) as IDictionary;
            if (graph == null) return;

            foreach (object s in (IEnumerable)network)
            {
                if (s == null) continue;
                var n = new Node { Id = (Guid)satGuid.GetValue(s, null), Sat = s, Name = (string)satName.GetValue(s, null) };
                n.Ground = stations != null && stations.Contains(n.Id);
                n.Visible = (bool)satVisible.GetValue(s, null);
                if (!n.Ground && (bool)satIsVessel.GetValue(s, null))
                {
                    n.Vessel = satVessel.GetValue(s, null) as Vessel;
                    if (n.Vessel == null) continue;
                    n.Pid = n.Vessel.persistentId;
                    n.Name = n.Vessel.vesselName;
                    n.Relay = n.Vessel.vesselType == VesselType.Relay;
                }
                if (satAntennas.GetValue(s, null) is IEnumerable antennas)
                    foreach (object a in antennas)
                        if (a != null && (bool)antCanTarget.GetValue(a, null) && (float)antDish.GetValue(a, null) > 0f)
                            n.DishTargets.Add((Guid)antTarget.GetValue(a, null));
                Nodes[n.Id] = n;
            }

            var pairs = new Dictionary<Guid, Dictionary<Guid, Link>>();
            bool speeds = FastestRoute.Enabled;
            foreach (DictionaryEntry entry in graph)
            {
                if (!Nodes.TryGetValue((Guid)entry.Key, out Node a) || !(entry.Value is IList links)) continue;
                foreach (object l in links)
                {
                    object t = linkTarget.GetValue(l);
                    if (t == null || !Nodes.TryGetValue((Guid)satGuid.GetValue(t, null), out Node b) || b == a) continue;
                    Node lo = a.Id.CompareTo(b.Id) < 0 ? a : b, hi = lo == a ? b : a;
                    if (!pairs.TryGetValue(lo.Id, out Dictionary<Guid, Link> row)) pairs[lo.Id] = row = new Dictionary<Guid, Link>();
                    if (!row.TryGetValue(hi.Id, out Link k))
                    {
                        row[hi.Id] = k = new Link { A = lo, B = hi };
                        Links.Add(k);
                    }
                    if (linkPort.GetValue(l)?.ToString() == "Dish") k.Dish = true;
                    if (!speeds) continue;
                    try
                    {
                        if (FastestRoute.LinkSpeed(a.Id, b.Id, out double rate)) k.Speed = Math.Max(k.Speed, rate * 1024.0);
                        else k.Speed = Math.Max(k.Speed, 0.0);
                    }
                    catch (Exception e)
                    {
                        speeds = false;
                        if (!speedsWarned) Debug.Log("[DETweaks] Map networks: link speeds unavailable (" + e.GetType().Name + "), so lines are weighted by range to spare.");
                        speedsWarned = true;
                    }
                }
            }
            foreach (Link k in Links)
            {
                k.Distance = (Position(k.A) - Position(k.B)).magnitude;
                if (speeds && k.Speed >= 0.0) k.Weight = Shade(k.Speed);
                else
                {
                    double max = Math.Max((double)maxRange.Invoke(null, new object[] { k.A.Id, k.B.Id }), (double)maxRange.Invoke(null, new object[] { k.B.Id, k.A.Id }));
                    k.Speed = -1.0;
                    k.Weight = max > 0.0 ? Math.Max(0.0, Math.Min(1.0, 1.0 - k.Distance / max)) : 0.0;
                }
            }
        }

        // A speed in kB/s on the map's scale: 0.01 kB/s and slower = 0, 1000 kB/s and faster = 1.
        public static double Shade(double kBs) => Math.Max(0.0, Math.Min(1.0, (Math.Log10(Math.Max(kBs, 1e-4)) + 2.0) / 5.0));

        public static Vector3d Position(Node n) => (Vector3d)satPosition.GetValue(n.Sat, null);

        // RemoteTech's control route for a ship: the ships (and ground station) it goes through, or null.
        public static Guid[] ControlPath(Guid id) => controlPath.Invoke(null, new object[] { id }) as Guid[];

    }
}
