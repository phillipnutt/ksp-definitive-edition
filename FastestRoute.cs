// Definitive Edition: with Kerbalism and RemoteTech, science goes home by the fastest route your relays allow.
//
// RemoteTech finds each ship's route home by distance (NetworkManager.FindPath: NetworkPathfinder.Solve with
// DistanceTo as cost), and Kerbalism's science speed follows that route (CommHandlerRemoteTech.UpdateNetwork:
// the first hop's signal strength, then the first relay's own speed as a cap). A direct link home always beats a
// relay detour on distance, however stretched it is, and Kerbalism's signal falls steeply with distance
// ((1 - distance / range) ^ about 2.4), so ships crawl over the shortest route while a faster one sits unused.
//
// After Kerbalism's UpdateNetwork, this sets the ship's science speed from the fastest route through RemoteTech's
// own links (NetworkManager.Graph) to a ground station: the route whose slowest hop is fastest, the shorter one on
// a tie. Each hop runs as Kerbalism would run it as a first hop: the sending ship's antennas in that link added up
// (as AdditiveAntennas does), times Kerbalism's antenna speed setting, times the hop's signal strength with
// Kerbalism's exponent and RemoteTech's range for that link. The ship's signal %, "via" name and direct/relayed
// status follow its first hop on that route, and its sending power is that hop's antennas'. Kerbalism's floor
// (DataRateMinimumBitsPerSecond) still applies. RemoteTech's own route still carries commands and signal delay.
//
// Only links RemoteTech itself would use count, by RemoteTech's own neighbour rule: the sender is powered, the next
// ship is powered (and can relay, when RemoteTech's relay setting is on). A ship in a storm or out of power has no
// links (Kerbalism tells RemoteTech so), so routes go around it.
//
// Kerbalism's connection window (click the signal icon in its ship window) then shows two sections: the science
// route, fastest, hop by hop with each hop's speed and signal and the slowest hop marked; and RemoteTech's control
// route, shortest (Kerbalism's own rows). When both are the same route, one section says so.
//
// One search, backwards from the ground stations, finds every ship's best route speed at once; each ship's route is
// then the shortest among those that fast. It is redone at most every half second (RemoteTech itself refreshes its
// links in rotation, about once a second).
//
// The search is light (DETweaks 1.7.1): it reads RemoteTech and Kerbalism through accessors compiled at the main menu
// (Accessors.cs: no reflection calls, no boxing), reads each ship once per search rather than once per link, and keeps
// its tables, links and hops from one search to the next, so it makes next to no garbage of its own (RemoteTech's own
// range function, which it calls for each antenna in each link, still makes some). Same routes, same speeds.
//
// A ship RemoteTech can't read for a moment (while KSP makes, packs or moves it, RemoteTech has no signal processor for
// it and throws) is left out of that search, with its links, and so is any link RemoteTech can't work out; the rest of
// the network is searched as usual, and the next search tries again. That isn't an error: the first one in a session
// is logged in one line, the rest not at all.
//
// Settings: GameData/zzz_DefinitiveEdition/Settings/FastestRoute.cfg, a DE_FASTEST_ROUTE node, read once at the main
// menu: enabled = True. Without it (or with False), nothing is patched. Needs AdditiveAntennas patched (its antenna
// sums are the hop speeds).
//
// Everything is found by name at the main menu. If anything is missing there, this logs one line and patches nothing
// for the session. Any other error during play leaves Kerbalism's own numbers (or its own window) for that one update,
// and the next update tries again. The first such error is logged with its stack; after that only a count, at 10, 100,
// 1000 and so on.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace DETweaks
{
    [KSPAddon(KSPAddon.Startup.MainMenu, true)]
    public class FastestRoute : MonoBehaviour
    {
        // One hop of a ship's science route, as worked out at the last search.
        public class Hop
        {
            public Guid From, To;
            public string FromName, ToName;
            public double Distance, MaxDistance;   // metres, RemoteTech's: the hop's length and its link's range
            public double Strength;                 // Kerbalism's signal for this hop, 0..1
            public double Base;                     // the sender's antennas in this link, MB/s, with Kerbalism's speed setting
            public double Rate;                     // Base x Strength, MB/s
            public double SendEc;                   // those antennas' sending power, EC/s, before Kerbalism's factor (0 if not summed)
        }

        // Patched and switched on. The in-game check turns it off and on to compare with Kerbalism's own numbers.
        public static bool Enabled;
        // Errors during play this session, and the count at which the next one is logged.
        public static int Errors;
        static int nextLogged = 10;
        // Times the connection window was given its two routes (for the in-game check).
        public static int WindowsShown;
        // Searches this session, and ships or links RemoteTech couldn't read in them (left out of that search; for the check).
        public static int Searches, Unreadable;

        // Kerbalism
        static FieldInfo handlerVd, baseRate, connLinked, connRate, connStrength, connEc, connEcIdle, connTarget, ecFactor, minBits, transmitFactor;
        static PropertyInfo vdVessel, vdConnection, connStatus, prefsInstance, exponent;
        static MethodInfo ellipsis, dataRate, perc, distanceText, italic, kerbalismData, addSection, addContent;
        static FieldInfo panelSections, sectionTitle, controlPathTitle;
        static Type linkStatus;
        // RemoteTech
        static PropertyInfo rtInstance, rtNetwork, netGraph, netGround, rtSettings, satGuid, satName, satPowered, satRelay;
        static FieldInfo linkTarget, linkInterfaces, rangeModelType, signalRelay;
        static MethodInfo rangeRoot, rangeStandard, distanceTo, controlPath;

        // The members the search and each ship's update use, compiled (DETweaks 1.7.1). The connection window keeps the
        // reflection handles above: it's drawn only while open.
        static Func<object, object> getVd, getNetwork, getTarget;
        static Func<object, Vessel> getVessel;
        static Func<object, double> getBaseRate, getEcIdle;
        static Action<object, double> setBaseRate, setRate, setStrength, setEc;
        static Action<object, int> setStatus;
        static Action<object, string> setTarget;
        static Func<object, bool> getLinked, getPowered, getRelay, getSignalRelay;
        static Func<float> getMinBits;
        static Func<double> getEcFactor, getExponent;
        static Func<object> getPrefs, getCore, getRtSettings;
        static Func<object, float> getTransmitFactor;
        static Func<string, uint, string> callEllipsis;
        static Func<object, object> getGraph, getGround;
        static Action<object, List<Guid>, List<IList>> graphEntries;
        static Action<object, HashSet<Guid>> groundIds;
        static Func<object, Guid> getGuid;
        static Func<object, string> getName;
        static Func<object, IList> getInterfaces;
        static Func<object, int> getRangeModel;
        static Func<object, object, object, double> callRangeRoot, callRangeStandard;
        static Func<object, object, double> callDistance;

        void Start() => StartCoroutine(Setup());

        // One frame late, so AdditiveAntennas (also started at the main menu) has patched first.
        IEnumerator Setup()
        {
            yield return null;
            bool on = false;
            foreach (ConfigNode node in GameDatabase.Instance.GetConfigNodes("DE_FASTEST_ROUTE"))
            {
                bool value = false;
                if (node.TryGetValue("enabled", ref value)) on = value;
            }
            if (!on) yield break;
            if (!AdditiveAntennas.Patched)
            {
                Debug.Log("[DETweaks] Fastest route needs the additive antennas (Settings/AdditiveAntennas.cfg); science keeps RemoteTech's shortest route.");
                yield break;
            }

            Type handler = AccessTools.TypeByName("KERBALISM.CommHandlerRemoteTech");
            Type conn = AccessTools.TypeByName("KERBALISM.ConnectionInfo");
            Type kSettings = AccessTools.TypeByName("KERBALISM.Settings");
            Type prefs = AccessTools.TypeByName("KERBALISM.PreferencesScience");
            Type sim = AccessTools.TypeByName("KERBALISM.Sim");
            Type lib = AccessTools.TypeByName("KERBALISM.Lib");
            Type db = AccessTools.TypeByName("KERBALISM.DB");
            Type vesselData = AccessTools.TypeByName("KERBALISM.VesselData");
            Type connManager = AccessTools.TypeByName("KERBALISM.ConnManager");
            Type panel = AccessTools.TypeByName("KERBALISM.Panel");
            Type section = AccessTools.TypeByName("KERBALISM.Panel+Section");
            Type local = AccessTools.TypeByName("KERBALISM.Local");
            Type core = AccessTools.TypeByName("RemoteTech.RTCore");
            Type net = AccessTools.TypeByName("RemoteTech.NetworkManager");
            Type sat = AccessTools.TypeByName("RemoteTech.ISatellite");
            Type antenna = AccessTools.TypeByName("RemoteTech.IAntenna");
            Type link = AccessTools.TypeByName("RemoteTech.SimpleTypes.NetworkLink`1");
            Type rtSettingsType = AccessTools.TypeByName("RemoteTech.RTSettings");
            Type settings = AccessTools.TypeByName("RemoteTech.Settings");
            Type root = AccessTools.TypeByName("RemoteTech.RangeModel.RangeModelRoot");
            Type standard = AccessTools.TypeByName("RemoteTech.RangeModel.RangeModelStandard");
            Type ext = AccessTools.TypeByName("RemoteTech.RangeModel.RangeModelExtensions");
            Type api = AccessTools.TypeByName("RemoteTech.API.API");

            MethodInfo update = handler == null || conn == null ? null : AccessTools.Method(handler, "UpdateNetwork", new[] { conn });
            MethodInfo connMan = connManager == null || panel == null ? null : AccessTools.Method(connManager, "ConnMan", new[] { panel, typeof(Vessel) });
            handlerVd = handler == null ? null : AccessTools.Field(handler, "vd");
            baseRate = handler == null ? null : AccessTools.Field(handler, "baseRate");
            vdVessel = vesselData == null ? null : AccessTools.Property(vesselData, "Vessel");
            vdConnection = vesselData == null ? null : AccessTools.Property(vesselData, "Connection");
            connLinked = conn == null ? null : AccessTools.Field(conn, "linked");
            connRate = conn == null ? null : AccessTools.Field(conn, "rate");
            connStrength = conn == null ? null : AccessTools.Field(conn, "strength");
            connEc = conn == null ? null : AccessTools.Field(conn, "ec");
            connEcIdle = conn == null ? null : AccessTools.Field(conn, "ec_idle");
            connTarget = conn == null ? null : AccessTools.Field(conn, "target_name");
            connStatus = conn == null ? null : AccessTools.Property(conn, "Status");
            linkStatus = connStatus?.PropertyType;
            ecFactor = kSettings == null ? null : AccessTools.Field(kSettings, "TransmitterActiveEcFactorRT");
            minBits = kSettings == null ? null : AccessTools.Field(kSettings, "DataRateMinimumBitsPerSecond");
            prefsInstance = prefs == null ? null : AccessTools.Property(prefs, "Instance");
            transmitFactor = prefs == null ? null : AccessTools.Field(prefs, "transmitFactor");
            exponent = sim == null ? null : AccessTools.Property(sim, "DataRateDampingExponentRT");
            ellipsis = lib == null ? null : AccessTools.Method(lib, "Ellipsis", new[] { typeof(string), typeof(uint) });
            dataRate = lib == null ? null : AccessTools.Method(lib, "HumanReadableDataRate", new[] { typeof(double) });
            perc = lib == null ? null : AccessTools.Method(lib, "HumanReadablePerc", new[] { typeof(double), typeof(string) });
            distanceText = lib == null ? null : AccessTools.Method(lib, "HumanReadableDistance", new[] { typeof(double) });
            italic = lib == null ? null : AccessTools.Method(lib, "Italic", new[] { typeof(string) });
            kerbalismData = db == null ? null : AccessTools.Method(db, "KerbalismData", new[] { typeof(Vessel) });
            addSection = panel == null ? null : AccessTools.Method(panel, "AddSection");
            addContent = panel == null ? null : AccessTools.Method(panel, "AddContent");
            panelSections = panel == null ? null : AccessTools.Field(panel, "sections");
            sectionTitle = section == null ? null : AccessTools.Field(section, "title");
            controlPathTitle = local == null ? null : AccessTools.Field(local, "ConnManager_CONTROLPATH");

            rtInstance = core == null ? null : AccessTools.Property(core, "Instance");
            rtNetwork = core == null ? null : AccessTools.Property(core, "Network");
            netGraph = net == null ? null : AccessTools.Property(net, "Graph");
            netGround = net == null ? null : AccessTools.Property(net, "GroundStations");
            satGuid = sat == null ? null : AccessTools.Property(sat, "Guid");
            satName = sat == null ? null : AccessTools.Property(sat, "Name");
            satPowered = sat == null ? null : AccessTools.Property(sat, "Powered");
            satRelay = sat == null ? null : AccessTools.Property(sat, "CanRelaySignal");
            Type satLink = link == null || sat == null ? null : link.MakeGenericType(sat);
            linkTarget = satLink == null ? null : AccessTools.Field(satLink, "Target");
            linkInterfaces = satLink == null ? null : AccessTools.Field(satLink, "Interfaces");
            rtSettings = rtSettingsType == null ? null : AccessTools.Property(rtSettingsType, "Instance");
            rangeModelType = settings == null ? null : AccessTools.Field(settings, "RangeModelType");
            signalRelay = settings == null ? null : AccessTools.Field(settings, "SignalRelayEnabled");
            Type[] inContext = antenna == null || sat == null ? null : new[] { antenna, sat, sat };
            rangeRoot = root == null || inContext == null ? null : AccessTools.Method(root, "GetRangeInContext", inContext);
            rangeStandard = standard == null || inContext == null ? null : AccessTools.Method(standard, "GetRangeInContext", inContext);
            distanceTo = ext == null || sat == null ? null : AccessTools.Method(ext, "DistanceTo", new[] { sat, sat });
            controlPath = api == null ? null : AccessTools.Method(api, "GetControlPath", new[] { typeof(Guid) });

            object[] needed = { update, connMan, handlerVd, baseRate, vdVessel, vdConnection, connLinked, connRate, connStrength, connEc,
                connEcIdle, connTarget, connStatus, linkStatus, ecFactor, minBits, prefsInstance, transmitFactor, exponent, ellipsis, dataRate,
                perc, distanceText, italic, kerbalismData, addSection, addContent, panelSections, sectionTitle, controlPathTitle,
                rtInstance, rtNetwork, netGraph, netGround, satGuid, satName, satPowered, satRelay, linkTarget, linkInterfaces, rtSettings,
                rangeModelType, signalRelay, rangeRoot, rangeStandard, distanceTo, controlPath };
            if (Array.IndexOf(needed, null) >= 0 || addSection.GetParameters().Length != 7 || addContent.GetParameters().Length != 6)
            {
                Debug.Log("[DETweaks] Kerbalism or RemoteTech not found (or changed); science keeps RemoteTech's shortest route.");
                yield break;
            }
            string changed = Compile();
            if (changed != null)
            {
                Debug.Log("[DETweaks] Kerbalism or RemoteTech changed (" + changed + "); science keeps RemoteTech's shortest route.");
                yield break;
            }
            var harmony = new Harmony("DefinitiveEdition.FastestRoute");
            harmony.Patch(AccessTools.Method(handler, "UpdateTransmitters"),
                postfix: new HarmonyMethod(typeof(FastestRoute), nameof(RecordKerbalismBase)) { priority = Priority.High });
            harmony.Patch(update, postfix: new HarmonyMethod(typeof(FastestRoute), nameof(UseFastestRoute)));
            harmony.Patch(connMan, postfix: new HarmonyMethod(typeof(FastestRoute), nameof(ShowBothRoutes)));
            Enabled = true;
            Debug.Log("[DETweaks] Kerbalism + RemoteTech: science goes home by the fastest route; commands keep RemoteTech's shortest.");
        }

        // The members found above, compiled; null if all compiled, else why not.
        static string Compile()
        {
            try
            {
                getVd = Accessors.Get<object>(handlerVd);
                getVessel = Accessors.Get<Vessel>(vdVessel);
                getBaseRate = Accessors.Get<double>(baseRate);
                setBaseRate = Accessors.Set<double>(baseRate);
                getLinked = Accessors.Get<bool>(connLinked);
                setRate = Accessors.Set<double>(connRate);
                setStrength = Accessors.Set<double>(connStrength);
                setEc = Accessors.Set<double>(connEc);
                getEcIdle = Accessors.Get<double>(connEcIdle);
                setTarget = Accessors.Set<string>(connTarget);
                setStatus = Accessors.Set<int>(connStatus);
                getEcFactor = Accessors.GetStatic<double>(ecFactor);
                getMinBits = Accessors.GetStatic<float>(minBits);
                getPrefs = Accessors.GetStatic<object>(prefsInstance);
                getTransmitFactor = Accessors.Get<float>(transmitFactor);
                getExponent = Accessors.GetStatic<double>(exponent);
                callEllipsis = Accessors.Call<Func<string, uint, string>>(ellipsis);
                getCore = Accessors.GetStatic<object>(rtInstance);
                getNetwork = Accessors.Get<object>(rtNetwork);
                getGraph = Accessors.Get<object>(netGraph);
                getGround = Accessors.Get<object>(netGround);
                graphEntries = Accessors.Entries(netGraph.PropertyType);
                groundIds = Accessors.Keys(netGround.PropertyType);
                getGuid = Accessors.Get<Guid>(satGuid);
                getName = Accessors.Get<string>(satName);
                getPowered = Accessors.Get<bool>(satPowered);
                getRelay = Accessors.Get<bool>(satRelay);
                getTarget = Accessors.Get<object>(linkTarget);
                getInterfaces = Accessors.Get<IList>(linkInterfaces);
                getRtSettings = Accessors.GetStatic<object>(rtSettings);
                getRangeModel = Accessors.Get<int>(rangeModelType);
                getSignalRelay = Accessors.Get<bool>(signalRelay);
                callRangeRoot = Accessors.Call<Func<object, object, object, double>>(rangeRoot);
                callRangeStandard = Accessors.Call<Func<object, object, object, double>>(rangeStandard);
                callDistance = Accessors.Call<Func<object, object, double>>(distanceTo);
            }
            catch (Exception e) { return e.Message; }
            return null;
        }

        // ---- Kerbalism's own base speed for each ship, for links with no active antenna in them ----

        static readonly Dictionary<Guid, double> kerbalismBase = new Dictionary<Guid, double>();

        // Before AdditiveAntennas' postfix (higher priority): Kerbalism's own number, its fastest active antenna.
        static void RecordKerbalismBase(object __instance)
        {
            try
            {
                Vessel v = getVessel(getVd(__instance));
                if (v != null) kerbalismBase[v.id] = getBaseRate(__instance);
            }
            catch (Exception e) { Failed("recording Kerbalism's own speed", e); }
        }

        // ---- Science speed ----

        // After Kerbalism's UpdateNetwork. __0 is the ConnectionInfo it just filled in.
        static void UseFastestRoute(object __instance, object __0)
        {
            if (!Enabled || __0 == null) return;
            try
            {
                if (!getLinked(__0)) return;   // no route home in RemoteTech: Kerbalism's own "no link" stays
                Vessel v = getVessel(getVd(__instance));
                List<Hop> route = v == null ? null : RouteFor(v.id);
                if (route == null) return;   // nothing found this moment: Kerbalism's own numbers stay

                // Everything is worked out before anything is written, so an error leaves Kerbalism's numbers whole.
                Hop first = route[0];
                double rate = double.MaxValue;
                foreach (Hop h in route) rate = Math.Min(rate, h.Rate);
                double floor = getMinBits() / 8388608.0;
                if (rate > 0.0 && rate < floor) rate = floor;
                int status = route.Count == 1 ? 0 : 1;   // direct_link / indirect_link
                string target = callEllipsis(route.Count == 1 ? "DSN: " + first.ToName : first.ToName, 20u);
                double ec = first.SendEc > 0.0 ? (first.SendEc + getEcIdle(__0)) * getEcFactor() : double.NaN;

                setRate(__0, rate);
                setStrength(__0, first.Strength);
                setStatus(__0, status);
                setTarget(__0, target);
                if (!double.IsNaN(ec)) setEc(__0, ec);
                if (first.Base > 0.0) setBaseRate(__instance, first.Base);
            }
            catch (Exception e) { Failed("the science route", e); }
        }

        // ---- Routes ----

        // One RemoteTech link as a hop, as worked out at the last search.
        class Edge
        {
            public Guid From, To;
            public string FromName, ToName;
            public double Distance, MaxDistance, Strength, Base, Rate, SendEc;
        }

        // A ship or ground station as read at the start of a search; Ok false if RemoteTech couldn't read it.
        class Sat
        {
            public object It;
            public Guid Id;
            public string Name;
            public bool Powered, Relay, Ok;
        }

        static float builtAt = -1f;
        static readonly HashSet<Guid> ground = new HashSet<Guid>();
        static readonly Dictionary<Guid, List<Edge>> outEdges = new Dictionary<Guid, List<Edge>>();
        static readonly Dictionary<Guid, List<Edge>> inEdges = new Dictionary<Guid, List<Edge>>();
        static readonly Dictionary<Guid, double> best = new Dictionary<Guid, double>();
        static readonly Dictionary<Guid, List<Hop>> routes = new Dictionary<Guid, List<Hop>>();

        // Kept from one search to the next, so a search makes no garbage of its own: the ships as read, the links and the
        // lists holding them, the routes and their hops, the graph's entries, and the searches' working tables.
        static readonly Dictionary<Guid, Sat> sats = new Dictionary<Guid, Sat>();
        static readonly Dictionary<object, Sat> satsByObject = new Dictionary<object, Sat>(SameObject.Instance);
        static readonly List<Sat> satPool = new List<Sat>();
        static readonly List<Edge> edgePool = new List<Edge>();
        static readonly Stack<List<Edge>> freeEdgeLists = new Stack<List<Edge>>();
        static readonly List<Hop> hopPool = new List<Hop>();
        static readonly List<List<Hop>> routePool = new List<List<Hop>>();
        static readonly List<Guid> senders = new List<Guid>();
        static readonly List<IList> senderLinks = new List<IList>();
        static readonly HashSet<Guid> settled = new HashSet<Guid>();
        static readonly Dictionary<Guid, double> dist = new Dictionary<Guid, double>();
        static readonly Dictionary<Guid, Edge> cameBy = new Dictionary<Guid, Edge>();
        static readonly HashSet<Guid> done = new HashSet<Guid>();
        static int satsUsed, edgesUsed, hopsUsed, routesUsed;

        // A ship's science route home, or null if it has none (or the network couldn't be read this moment). The list and
        // its hops are reused by the next search (at most half a second later): read them right away, copy what you keep.
        public static List<Hop> RouteFor(Guid vessel)
        {
            if (Time.realtimeSinceStartup - builtAt > 0.5f || builtAt < 0f) Build();
            if (routes.TryGetValue(vessel, out List<Hop> r)) return r;
            r = Shortest(vessel);
            routes[vessel] = r;
            return r;
        }

        // For RoutesApi (other mods' maps): the science speed of RemoteTech's link from one ship to another, MB/s, as a hop of a
        // route (from the latest search, redone at most every half second). False if no route would use that link.
        public static bool LinkSpeed(Guid from, Guid to, out double rate)
        {
            rate = 0.0;
            if (!Enabled) return false;
            if (Time.realtimeSinceStartup - builtAt > 0.5f || builtAt < 0f) Build();
            if (!outEdges.TryGetValue(from, out List<Edge> list)) return false;
            foreach (Edge e in list)
                if (e.To == to) { rate = e.Rate; return true; }
            return false;
        }

        // Every link RemoteTech would route over, with its speed as a hop; then the best route speed of every ship.
        static void Build()
        {
            builtAt = Time.realtimeSinceStartup;
            Searches++;
            ground.Clear(); best.Clear(); routes.Clear(); sats.Clear(); satsByObject.Clear();
            Recycle(outEdges);
            Recycle(inEdges);
            for (int i = 0; i < satPool.Count; i++) satPool[i].It = null;
            satsUsed = edgesUsed = hopsUsed = routesUsed = 0;

            object core = getCore();
            object network = core == null ? null : getNetwork(core);
            object graph = network == null ? null : getGraph(network);
            object stations = network == null ? null : getGround(network);
            if (graph == null || stations == null) return;
            groundIds(stations, ground);

            object settings = getRtSettings();
            Func<object, object, object, double> rangeInContext = getRangeModel(settings) == 1 ? callRangeRoot : callRangeStandard;
            bool relayRule = getSignalRelay(settings);
            double exp = getExponent();
            object prefs = getPrefs();
            double factor = prefs == null ? 1.0 : getTransmitFactor(prefs);

            // Each ship and ground station read once.
            foreach (object s in (IEnumerable)network)
                if (s != null) Read(s, relayRule, true);

            graphEntries(graph, senders, senderLinks);
            for (int i = 0; i < senders.Count; i++)
            {
                Guid from = senders[i];
                IList links = senderLinks[i];
                if (ground.Contains(from) || links == null || links.Count == 0) continue;
                // RemoteTech's FindNeighbors: the sender powered...
                if (!sats.TryGetValue(from, out Sat a) || !a.Powered) continue;
                for (int j = 0; j < links.Count; j++)
                {
                    object l = links[j];
                    object it = getTarget(l);
                    if (it == null) continue;
                    if (!satsByObject.TryGetValue(it, out Sat b)) b = Read(it, relayRule, false);
                    if (!b.Ok) continue;   // RemoteTech can't read it this moment: no links to it in this search
                    // ...and the next one powered, and able to relay when RemoteTech's relay rule is on.
                    if (!b.Powered || relayRule && !b.Relay) continue;
                    IList interfaces = getInterfaces(l);
                    if (interfaces == null || interfaces.Count == 0) continue;

                    Edge e = edgesUsed < edgePool.Count ? edgePool[edgesUsed] : null;
                    if (e == null) edgePool.Add(e = new Edge());
                    try { if (!Measure(e, from, a, b, interfaces, rangeInContext, exp, factor)) continue; }
                    catch (Exception x) { CantRead(x); continue; }   // RemoteTech can't work this link out this moment
                    edgesUsed++;
                    Add(outEdges, from, e);
                    Add(inEdges, b.Id, e);
                }
            }

            // Widest route home for every ship: from the ground stations backwards, always settling the ship with the
            // best route speed found so far (a route's speed is its slowest hop).
            foreach (Guid g in ground) best[g] = double.MaxValue;
            settled.Clear();
            while (true)
            {
                Guid node = Guid.Empty;
                double top = 0.0;
                foreach (KeyValuePair<Guid, double> b in best)
                    if (b.Value > top && !settled.Contains(b.Key)) { top = b.Value; node = b.Key; }
                if (top <= 0.0) break;
                settled.Add(node);
                if (!inEdges.TryGetValue(node, out List<Edge> into)) continue;
                foreach (Edge e in into)
                {
                    if (settled.Contains(e.From)) continue;
                    double via = Math.Min(top, e.Rate);
                    if (!best.TryGetValue(e.From, out double had) || via > had) best[e.From] = via;
                }
            }
        }

        // One ship or ground station as RemoteTech has it this moment. If RemoteTech can't read it (no signal processor,
        // while KSP makes, packs or moves it), it's marked so and left out of this search.
        static Sat Read(object it, bool relayRule, bool inNetwork)
        {
            Sat s = satsUsed < satPool.Count ? satPool[satsUsed] : null;
            if (s == null) satPool.Add(s = new Sat());
            satsUsed++;
            s.It = it;
            s.Ok = false;
            try
            {
                s.Id = getGuid(it);
                s.Name = getName(it);
                s.Powered = getPowered(it);
                s.Relay = !relayRule || getRelay(it);
                s.Ok = true;
            }
            catch (Exception e) { CantRead(e); }
            satsByObject[it] = s;
            if (inNetwork && s.Ok) sats[s.Id] = s;
            return s;
        }

        // A link's numbers as a hop; false if it carries nothing.
        static bool Measure(Edge e, Guid from, Sat a, Sat b, IList interfaces, Func<object, object, object, double> rangeInContext, double exp, double factor)
        {
            e.From = from; e.To = b.Id; e.FromName = a.Name; e.ToName = b.Name;
            e.Distance = callDistance(a.It, b.It);
            e.MaxDistance = 0.0;
            for (int k = 0; k < interfaces.Count; k++)
            {
                double range = rangeInContext(interfaces[k], b.It, a.It);
                if (!double.IsNaN(range)) e.MaxDistance = Math.Max(e.MaxDistance, range);
            }
            // Kerbalism's signal strength for a hop, as for a first hop.
            double s = e.MaxDistance > 0.0 ? 1.0 - e.Distance / Math.Max(e.MaxDistance, 1.0) : 0.0;
            e.Strength = Math.Pow(Math.Max(0.0, Math.Min(1.0, s)), exp);

            // The sender's active antennas in this link, added up; if none (or one unknown), Kerbalism's own number.
            double sum = 0.0, sendEc = 0.0;
            bool allKnown = true;
            for (int k = 0; k < interfaces.Count; k++)
            {
                if (AdditiveAntennas.Transmitter(interfaces[k], out float size, out float interval, out float cost, out bool known))
                {
                    double r = size / interval;
                    sum += r;
                    sendEc += r * cost;
                }
                else if (!known) allKnown = false;
            }
            if (AdditiveAntennas.Enabled && allKnown && sum > 0.0) { e.Base = sum * factor; e.SendEc = sendEc; }
            else { e.SendEc = 0.0; kerbalismBase.TryGetValue(from, out e.Base); }
            e.Rate = e.Base * e.Strength;
            return e.Rate > 0.0;
        }

        // The shortest route among those as fast as the ship's best: only hops at least that fast, shortest by distance.
        static List<Hop> Shortest(Guid start)
        {
            if (ground.Contains(start) || !best.TryGetValue(start, out double speed) || speed <= 0.0) return null;
            double cut = speed * (1.0 - 1e-9);
            dist.Clear(); cameBy.Clear(); done.Clear();
            dist.Add(start, 0.0);
            Guid goal = Guid.Empty;
            while (true)
            {
                Guid node = Guid.Empty;
                double near = double.MaxValue;
                foreach (KeyValuePair<Guid, double> d in dist)
                    if (d.Value < near && !done.Contains(d.Key)) { near = d.Value; node = d.Key; }
                if (near == double.MaxValue) return null;
                if (ground.Contains(node)) { goal = node; break; }
                done.Add(node);
                if (!outEdges.TryGetValue(node, out List<Edge> from)) continue;
                foreach (Edge e in from)
                {
                    if (e.Rate < cut || done.Contains(e.To)) continue;
                    double d = near + e.Distance;
                    if (!dist.TryGetValue(e.To, out double had) || d < had) { dist[e.To] = d; cameBy[e.To] = e; }
                }
            }
            List<Hop> hops = routesUsed < routePool.Count ? routePool[routesUsed] : null;
            if (hops == null) routePool.Add(hops = new List<Hop>());
            routesUsed++;
            hops.Clear();
            for (Guid n = goal; n != start; n = cameBy[n].From)
            {
                Edge e = cameBy[n];
                Hop h = hopsUsed < hopPool.Count ? hopPool[hopsUsed] : null;
                if (h == null) hopPool.Add(h = new Hop());
                hopsUsed++;
                h.From = e.From; h.To = e.To; h.FromName = e.FromName; h.ToName = e.ToName;
                h.Distance = e.Distance; h.MaxDistance = e.MaxDistance; h.Strength = e.Strength; h.Base = e.Base; h.Rate = e.Rate; h.SendEc = e.SendEc;
                hops.Insert(0, h);
            }
            return hops;
        }

        static void Add(Dictionary<Guid, List<Edge>> map, Guid key, Edge e)
        {
            if (!map.TryGetValue(key, out List<Edge> list)) map[key] = list = freeEdgeLists.Count > 0 ? freeEdgeLists.Pop() : new List<Edge>();
            list.Add(e);
        }

        // Empties a table of links, keeping its lists for the next search.
        static void Recycle(Dictionary<Guid, List<Edge>> map)
        {
            foreach (List<Edge> list in map.Values)
            {
                list.Clear();
                freeEdgeLists.Push(list);
            }
            map.Clear();
        }

        // A ship or link RemoteTech couldn't read: left out of this search. Not an error; the first in a session is logged.
        static void CantRead(Exception e)
        {
            if (Unreadable++ == 0)
                Debug.Log("[DETweaks] Fastest route: RemoteTech couldn't read a ship this moment (" + e.GetType().Name + ": " + e.Message
                    + "), so the route search left it out; the next search tries again. Not an error; later ones aren't logged.");
        }

        // ---- Kerbalism's connection window: both routes ----

        // After Kerbalism's ConnMan has filled the window with RemoteTech's route (its "CONTROL PATH" section).
        static void ShowBothRoutes(object __0, Vessel __1)
        {
            if (!Enabled || __0 == null || __1 == null) return;
            try
            {
                object vd = kerbalismData.Invoke(null, new object[] { __1 });
                object connection = vd == null ? null : vdConnection.GetValue(vd, null);
                if (connection == null || !(bool)connLinked.GetValue(connection)) return;
                List<Hop> route = RouteFor(__1.id);
                IList sections = panelSections.GetValue(__0) as IList;
                string controlTitle = (string)controlPathTitle.GetValue(null);
                if (route == null || sections == null || sections.Count == 0) return;
                object control = sections[sections.Count - 1];
                if ((string)sectionTitle.GetValue(control) != controlTitle) return;

                // Everything is worked out before the window is changed.
                Guid[] shortest = controlPath.Invoke(null, new object[] { __1.id }) as Guid[];
                bool same = shortest != null && shortest.Length == route.Count;
                for (int i = 0; same && i < route.Count; i++) same = shortest[i] == route[i].To;
                double speed = double.MaxValue;
                int slowest = 0;
                for (int i = 0; i < route.Count; i++) if (route[i].Rate < speed) { speed = route[i].Rate; slowest = i; }
                double shown = (double)connRate.GetValue(connection);
                var rows = new List<string[]>();
                for (int i = 0; i < route.Count; i++)
                {
                    Hop h = route[i];
                    string value = (string)dataRate.Invoke(null, new object[] { h.Rate }) + "  " + (string)perc.Invoke(null, new object[] { h.Strength, "F1" });
                    if (route.Count > 1 && i == slowest) value = "<color=#FFD200>" + value + "</color>";
                    string tooltip = "Distance: " + (string)distanceText.Invoke(null, new object[] { h.Distance })
                        + " (Max: " + (string)distanceText.Invoke(null, new object[] { h.MaxDistance }) + ")";
                    rows.Add(new[] { (string)ellipsis.Invoke(null, new object[] { h.FromName + " \\ " + h.ToName, 50u }), value, tooltip });
                    if (route.Count > 1 && i == slowest) rows.Add(new[] { "<color=#FFD200>  slowest hop: sets the speed</color>", "", "" });
                }
                string title = (same ? "SCIENCE AND CONTROL ROUTE: " : "SCIENCE ROUTE (FASTEST): ") + (string)dataRate.Invoke(null, new object[] { shown });
                string footer = (string)italic.Invoke(null, new object[] { same ? "Science and commands use the same route." : "Science uses the fastest route, commands the shortest." });

                sections.RemoveAt(sections.Count - 1);
                addSection.Invoke(__0, new object[] { title, "", null, null, false, null, false });
                foreach (string[] row in rows) addContent.Invoke(__0, new object[] { row[0], row[1], row[2], null, null, null });
                if (!same)
                {
                    sectionTitle.SetValue(control, "CONTROL ROUTE (SHORTEST)");
                    sections.Add(control);
                }
                addContent.Invoke(__0, new object[] { footer, "", "", null, null, null });
                WindowsShown++;
            }
            catch (Exception e) { Failed("the connection window", e); }
        }

        static void Failed(string what, Exception e)
        {
            // Kerbalism's own numbers (or window) stay for this update; the next update tries again.
            Errors++;
            if (Errors == 1)
                Debug.Log("[DETweaks] Fastest route: an error in " + what + ", so this update keeps Kerbalism's own; the next update tries again. Later errors are only counted. " + e);
            else if (Errors == nextLogged)
            {
                nextLogged = nextLogged > int.MaxValue / 10 ? int.MaxValue : nextLogged * 10;
                Debug.Log("[DETweaks] Fastest route: " + Errors + " errors so far this session; each kept Kerbalism's own for that update.");
            }
        }
    }
}
