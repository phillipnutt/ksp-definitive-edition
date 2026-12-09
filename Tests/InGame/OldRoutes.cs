// OldRoutes: DETweaks 1.7's fastest-route search, copied unchanged from FastestRoute.cs and AdditiveAntennas.cs at
// 23f5379 (Build, Shortest, Add, Transmitter, Get), for RouteCostCheck to time and compare 1.7.1's search against. Not a
// mod. Test-only differences, each marked "test only":
//   - its members are found by name here, as 1.7's Setup finds them, and it reads DETweaks' own record of Kerbalism's
//     speeds (FastestRoute.kerbalismBase), so both searches work from the same numbers;
//   - Build takes a ship to leave out (null for none), and with one, a link RemoteTech can't work out is passed over:
//     so its routes can be compared with 1.7.1's while RemoteTech can't read that ship (1.7's own search throws then);
//   - no half-second refresh: the check calls Build itself.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Hop = DETweaks.FastestRoute.Hop;

public static class OldRoutes
{
    // Kerbalism
    static FieldInfo transmitFactor;
    static PropertyInfo prefsInstance, exponent;
    // RemoteTech
    static PropertyInfo rtInstance, rtNetwork, netGraph, netGround, rtSettings, satGuid, satName, satPowered, satRelay;
    static FieldInfo linkTarget, linkInterfaces, rangeModelType, signalRelay, protoPart, protoModule;
    static MethodInfo rangeRoot, rangeStandard, distanceTo;
    static Dictionary<Guid, double> kerbalismBase;

    // Test only: 1.7's Setup lookups for what the search uses. Null if all found, else what's missing.
    public static string Setup()
    {
        Type prefs = AccessTools.TypeByName("KERBALISM.PreferencesScience");
        Type sim = AccessTools.TypeByName("KERBALISM.Sim");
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
        Type proto = AccessTools.TypeByName("RemoteTech.Modules.ProtoAntenna");

        prefsInstance = prefs == null ? null : AccessTools.Property(prefs, "Instance");
        transmitFactor = prefs == null ? null : AccessTools.Field(prefs, "transmitFactor");
        exponent = sim == null ? null : AccessTools.Property(sim, "DataRateDampingExponentRT");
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
        protoPart = proto == null ? null : AccessTools.Field(proto, "mProtoPart");
        protoModule = proto == null ? null : AccessTools.Field(proto, "mProtoModule");
        kerbalismBase = AccessTools.Field(typeof(DETweaks.FastestRoute), "kerbalismBase")?.GetValue(null) as Dictionary<Guid, double>;

        var missing = new List<string>();
        void Need(object o, string name) { if (o == null) missing.Add(name); }
        Need(prefsInstance, "prefsInstance"); Need(transmitFactor, "transmitFactor"); Need(exponent, "exponent"); Need(rtInstance, "rtInstance");
        Need(rtNetwork, "rtNetwork"); Need(netGraph, "netGraph"); Need(netGround, "netGround"); Need(satGuid, "satGuid"); Need(satName, "satName");
        Need(satPowered, "satPowered"); Need(satRelay, "satRelay"); Need(linkTarget, "linkTarget"); Need(linkInterfaces, "linkInterfaces");
        Need(rtSettings, "rtSettings"); Need(rangeModelType, "rangeModelType"); Need(signalRelay, "signalRelay"); Need(rangeRoot, "rangeRoot");
        Need(rangeStandard, "rangeStandard"); Need(distanceTo, "distanceTo"); Need(protoPart, "protoPart"); Need(protoModule, "protoModule");
        Need(kerbalismBase, "FastestRoute.kerbalismBase");
        return missing.Count == 0 ? null : string.Join(", ", missing.ToArray());
    }

    // ---- Routes (1.7, unchanged apart from the marked lines) ----

    class Edge
    {
        public Guid From, To;
        public object FromSat, ToSat;
        public double Distance, MaxDistance, Strength, Base, Rate, SendEc;
    }

    static readonly HashSet<Guid> ground = new HashSet<Guid>();
    static readonly Dictionary<Guid, List<Edge>> outEdges = new Dictionary<Guid, List<Edge>>();
    static readonly Dictionary<Guid, List<Edge>> inEdges = new Dictionary<Guid, List<Edge>>();
    static readonly Dictionary<Guid, double> best = new Dictionary<Guid, double>();
    static readonly Dictionary<Guid, List<Hop>> routes = new Dictionary<Guid, List<Hop>>();

    // A ship's science route home after the last Build (test only: no half-second refresh).
    public static List<Hop> RouteFor(Guid vessel)
    {
        if (routes.TryGetValue(vessel, out List<Hop> r)) return r;
        r = Shortest(vessel);
        routes[vessel] = r;
        return r;
    }

    // A link's speed after the last Build (test only: no half-second refresh).
    public static bool LinkSpeed(Guid from, Guid to, out double rate)
    {
        rate = 0.0;
        if (!outEdges.TryGetValue(from, out List<Edge> list)) return false;
        foreach (Edge e in list)
            if (e.To == to) { rate = e.Rate; return true; }
        return false;
    }

    // Every link RemoteTech would route over, with its speed as a hop; then the best route speed of every ship.
    public static void Build(object skip)   // test only: skip
    {
        ground.Clear(); outEdges.Clear(); inEdges.Clear(); best.Clear(); routes.Clear();

        object core = rtInstance.GetValue(null, null);
        object network = core == null ? null : rtNetwork.GetValue(core, null);
        IDictionary graph = network == null ? null : netGraph.GetValue(network, null) as IDictionary;
        IDictionary stations = network == null ? null : netGround.GetValue(network, null) as IDictionary;
        if (graph == null || stations == null) return;
        foreach (object g in stations.Keys) ground.Add((Guid)g);

        object settings = rtSettings.GetValue(null, null);
        MethodInfo rangeInContext = Convert.ToInt32(rangeModelType.GetValue(settings)) == 1 ? rangeRoot : rangeStandard;
        bool relayRule = (bool)signalRelay.GetValue(settings);
        double exp = (double)exponent.GetValue(null, null);
        object prefs = prefsInstance.GetValue(null, null);
        double factor = prefs == null ? 1.0 : (float)transmitFactor.GetValue(prefs);

        var sats = new Dictionary<Guid, object>();
        foreach (object s in (IEnumerable)network)
            if (s != null && !ReferenceEquals(s, skip)) sats[(Guid)satGuid.GetValue(s, null)] = s;   // test only: && !skip

        foreach (DictionaryEntry entry in graph)
        {
            Guid from = (Guid)entry.Key;
            if (ground.Contains(from) || !(entry.Value is IList links) || links.Count == 0) continue;
            // RemoteTech's FindNeighbors: the sender powered...
            if (!sats.TryGetValue(from, out object fromSat) || !(bool)satPowered.GetValue(fromSat, null)) continue;
            foreach (object l in links)
            {
                try   // test only: with a ship left out, a link RemoteTech can't work out is passed over
                {
                    object toSat = linkTarget.GetValue(l);
                    if (toSat == null || ReferenceEquals(toSat, skip)) continue;   // test only: || skip
                    Guid to = (Guid)satGuid.GetValue(toSat, null);
                    // ...and the next one powered, and able to relay when RemoteTech's relay rule is on.
                    if (!(bool)satPowered.GetValue(toSat, null) || relayRule && !(bool)satRelay.GetValue(toSat, null)) continue;
                    IList interfaces = linkInterfaces.GetValue(l) as IList;
                    if (interfaces == null || interfaces.Count == 0) continue;

                    var e = new Edge { From = from, To = to, FromSat = fromSat, ToSat = toSat };
                    e.Distance = (double)distanceTo.Invoke(null, new[] { fromSat, toSat });
                    foreach (object a in interfaces)
                    {
                        double range = (double)rangeInContext.Invoke(null, new[] { a, toSat, fromSat });
                        if (!double.IsNaN(range)) e.MaxDistance = Math.Max(e.MaxDistance, range);
                    }
                    // Kerbalism's signal strength for a hop, as for a first hop.
                    double s = e.MaxDistance > 0.0 ? 1.0 - e.Distance / Math.Max(e.MaxDistance, 1.0) : 0.0;
                    e.Strength = Math.Pow(Math.Max(0.0, Math.Min(1.0, s)), exp);

                    // The sender's active antennas in this link, added up; if none (or one unknown), Kerbalism's own number.
                    double sum = 0.0, sendEc = 0.0;
                    bool allKnown = true;
                    foreach (object a in interfaces)
                    {
                        if (Transmitter(a, out float size, out float interval, out float cost, out bool known))
                        {
                            double r = size / interval;
                            sum += r;
                            sendEc += r * cost;
                        }
                        else if (!known) allKnown = false;
                    }
                    if (DETweaks.AdditiveAntennas.Enabled && allKnown && sum > 0.0) { e.Base = sum * factor; e.SendEc = sendEc; }
                    else kerbalismBase.TryGetValue(from, out e.Base);
                    e.Rate = e.Base * e.Strength;
                    if (e.Rate <= 0.0) continue;

                    Add(outEdges, from, e);
                    Add(inEdges, to, e);
                }
                catch (Exception) when (skip != null) { }   // test only
            }
        }

        // Widest route home for every ship: from the ground stations backwards, always settling the ship with the
        // best route speed found so far (a route's speed is its slowest hop).
        foreach (Guid g in ground) best[g] = double.MaxValue;
        var settled = new HashSet<Guid>();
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

    // The shortest route among those as fast as the ship's best: only hops at least that fast, shortest by distance.
    static List<Hop> Shortest(Guid start)
    {
        if (ground.Contains(start) || !best.TryGetValue(start, out double speed) || speed <= 0.0) return null;
        double cut = speed * (1.0 - 1e-9);
        var dist = new Dictionary<Guid, double> { { start, 0.0 } };
        var via = new Dictionary<Guid, Edge>();
        var done = new HashSet<Guid>();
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
                if (!dist.TryGetValue(e.To, out double had) || d < had) { dist[e.To] = d; via[e.To] = e; }
            }
        }
        var hops = new List<Hop>();
        for (Guid n = goal; n != start; n = via[n].From)
        {
            Edge e = via[n];
            hops.Insert(0, new Hop
            {
                From = e.From, To = e.To,
                FromName = (string)satName.GetValue(e.FromSat, null), ToName = (string)satName.GetValue(e.ToSat, null),
                Distance = e.Distance, MaxDistance = e.MaxDistance, Strength = e.Strength, Base = e.Base, Rate = e.Rate, SendEc = e.SendEc
            });
        }
        return hops;
    }

    static void Add(Dictionary<Guid, List<Edge>> map, Guid key, Edge e)
    {
        if (!map.TryGetValue(key, out List<Edge> list)) map[key] = list = new List<Edge>();
        list.Add(e);
    }

    // ---- AdditiveAntennas.Transmitter (1.7, unchanged) ----

    // An active (non-passive) RemoteTech antenna's packet size, interval and cost, as Kerbalism reads them:
    // a loaded ship's own module, or an unloaded ship's saved state with its part's prefab values.
    // known is false for an antenna type this doesn't recognise.
    internal static bool Transmitter(object antenna, out float size, out float interval, out float cost, out bool known)
    {
        size = interval = cost = 0f;
        known = true;
        PartModule module = antenna as PartModule;
        if (module != null)
        {
            if (module.moduleName != "ModuleRTAntenna" || !Get<bool>(module, "IsRTActive")) return false;
        }
        else if (protoModule.DeclaringType.IsInstanceOfType(antenna))
        {
            ProtoPartModuleSnapshot saved = protoModule.GetValue(antenna) as ProtoPartModuleSnapshot;
            ProtoPartSnapshot part = protoPart.GetValue(antenna) as ProtoPartSnapshot;
            if (saved == null || part?.partInfo?.partPrefab == null || saved.moduleName != "ModuleRTAntenna") return false;
            bool active = false;
            if (saved.moduleValues == null || !saved.moduleValues.TryGetValue("IsRTActive", ref active) || !active) return false;
            PartModuleList prefab = part.partInfo.partPrefab.Modules;
            int i = part.modules.IndexOf(saved);
            module = i >= 0 && i < prefab.Count && prefab[i].moduleName == "ModuleRTAntenna" ? prefab[i] : prefab["ModuleRTAntenna"];
            if (module == null) return false;
        }
        else
        {
            known = false;
            return false;
        }
        size = Get<float>(module, "RTPacketSize");
        interval = Get<float>(module, "RTPacketInterval");
        cost = Get<float>(module, "RTPacketResourceCost");
        return size > 0f && interval > 0f;
    }

    static T Get<T>(object o, string field) => (T)AccessTools.Field(o.GetType(), field).GetValue(o);
}
