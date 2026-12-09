// RouteCostCheck: throwaway in-game check of DETweaks 1.7.1's lighter fastest-route search. Not a mod; installed only
// for a D: test run, with the test parts in RouteCostTest.cfg. Does nothing unless <KSP>/RouteCostCheck/run.flag exists.
// One launch, sandbox save "zz_RouteCost", RemoteTech as Phil plays it (Root, multiplier 0.5, relay rule off), Kerbalism,
// DETweaks 1.7.1 with the pack's AdditiveAntennas.cfg and FastestRoute.cfg.
// A network about Phil's size, laid out as in Phil's Networks' check and spawned in the Space Center: a keostationary
// ring of four Signals (dishes at both neighbours, one at KSC, the one facing Duna at Duna), three Mun Signals, two
// Kerbin-Mun and two Mun-Kerbin links over the poles, a Duna relay, three Minmus Signals, two Kerbin-Minmus links, a low
// Kerbin ring of three, and two probes (omni only): 22 ships plus Mission Control.
// Checks, in the Tracking Station (every ship unloaded) and in flight (zz Cosmographer loaded):
//   - 1.7.1's search against 1.7's (OldRoutes.cs, copied unchanged), one right after the other in the same frame: every
//     link's speed and every ship's route, hop by hop (ids, names, distance, range, signal, base speed, speed, sending
//     power), exactly equal;
//   - time and garbage per search, the old way and the new, 100 searches each, alternating in blocks of 10 (one block a
//     frame); and what RemoteTech's own calls in one search cost (the part DETweaks can't change);
//   - in flight, each ship's Kerbalism connection (speed, signal, via, direct or relayed) follows its route.
// One ship unreadable: zz Mun Signal II's signal processors taken away in RemoteTech for two seconds (as while KSP makes,
// packs or moves a ship; Phil's error at a debug-menu Set Orbit). 1.7's search throws then; 1.7.1's leaves that ship out
// and keeps the rest, exactly equal to 1.7's with that ship left out; the antennas' link read passes it over for every
// ship; Kerbalism's numbers keep following the routes; no error counted, none logged with a stack, at most one plain
// line each. Then put back: every route back, equal again.
// Output: <KSP>/RouteCostCheck/results.log. Ends with [ROUTE-COST-CHECK-DONE] and quits KSP.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;
using Debug = UnityEngine.Debug;
using Hop = DETweaks.FastestRoute.Hop;
using RTApi = RemoteTech.API.API;

[KSPAddon(KSPAddon.Startup.MainMenu, true)]
public class RouteCostCheck : MonoBehaviour
{
    const string SaveName = "zz_RouteCost";
    static string Root => Path.Combine(KSPUtil.ApplicationRootPath, "RouteCostCheck");
    StreamWriter log;
    int pass, fail;
    readonly List<string> errors = new List<string>();
    readonly List<string> detweaks = new List<string>();
    int brokeFrom = -1, brokeTo = -1;       // the errors logged while a ship had no signal processor (test only)

    void Start()
    {
        if (!File.Exists(Path.Combine(Root, "run.flag"))) { Destroy(this); return; }
        DontDestroyOnLoad(gameObject);
        log = new StreamWriter(Path.Combine(Root, "results.log"), false) { AutoFlush = true };
        Application.logMessageReceived += OnLog;
        StartCoroutine(Guarded(Run()));
    }

    void OnLog(string cond, string stack, LogType type)
    {
        if (cond != null && cond.StartsWith("[DETweaks]")) detweaks.Add(cond);
        if (type != LogType.Exception && type != LogType.Error) return;
        string first = string.IsNullOrEmpty(stack) ? "" : "  @ " + string.Join(" | ", stack.Split('\n').Take(3).Select(l => l.Trim()).ToArray());
        errors.Add("[" + HighLogic.LoadedScene + "] " + type + ": " + cond + first);
    }

    void W(string s) => log.WriteLine("[" + DateTime.Now.ToString("HH:mm:ss") + "] " + s);
    void Check(bool ok, string what) { if (ok) pass++; else fail++; W((ok ? "PASS " : "FAIL ") + what); }

    IEnumerator Guarded(IEnumerator inner)
    {
        while (true)
        {
            object cur;
            try { if (!inner.MoveNext()) break; cur = inner.Current; }
            catch (Exception ex) { W("FATAL CHECK EXCEPTION: " + ex); fail++; break; }
            yield return cur;
        }
        W("DETweaks lines in the log: " + string.Join(" / ", detweaks.Select(l => l.Length > 400 ? l.Substring(0, 400) + "..." : l).ToArray()));
        // While zz Mun Signal II had no signal processor, RemoteTech and Kerbalism threw for it, as on Phil's game: listed
        // apart. None may be DETweaks'.
        int to = brokeTo >= 0 ? brokeTo : errors.Count;
        List<string> broke = brokeFrom >= 0 ? errors.Skip(brokeFrom).Take(to - brokeFrom).ToList() : new List<string>();
        List<string> rest = brokeFrom >= 0 ? errors.Take(brokeFrom).Concat(errors.Skip(to)).ToList() : errors;
        W($"Errors other mods logged while a ship had no signal processor (test only): {broke.Count}");
        foreach (string e in broke.GroupBy(e => e.Length > 200 ? e.Substring(0, 200) : e).Select(gr => $"{gr.Count()}x {gr.Key}").Take(12)) W("  " + e);
        W("Errors and exceptions logged during the rest of the check: " + rest.Count);
        foreach (string e in rest.Take(60)) W("  " + e);
        Check(!errors.Any(e => e.Contains("DETweaks")), "no errors or exceptions from DETweaks during the check");
        Check(rest.Count == 0, "no errors or exceptions at all outside the two seconds a ship had no signal processor");
        Check(!detweaks.Any(l => l.Contains(": an error")) && DETweaks.FastestRoute.Errors == 0 && AntennaErrors() == 0,
            $"DETweaks counted no errors (routes {DETweaks.FastestRoute.Errors}, antennas {AntennaErrors()}) and logged none");
        int routeLines = detweaks.Count(l => l.Contains("Fastest route: RemoteTech couldn't read a ship"));
        int antennaLines = detweaks.Count(l => l.Contains("Antennas: RemoteTech couldn't read a ship"));
        Check(routeLines <= 1 && antennaLines <= 1 && !detweaks.Any(l => l.Contains("couldn't read") && l.Contains(" at ")),
            $"a ship RemoteTech couldn't read: one plain line at most, no stack (routes {routeLines}, antennas {antennaLines})");
        W($"[ROUTE-COST-CHECK-DONE] {pass} pass, {fail} fail");
        yield return new WaitForSeconds(2f);
        Application.Quit();
    }

    IEnumerator Arrive(GameScenes scene, float settle)
    {
        float t0 = Time.realtimeSinceStartup;
        while (HighLogic.LoadedScene != scene && Time.realtimeSinceStartup - t0 < 120) yield return new WaitForSeconds(0.5f);
        W($"Arrived in {HighLogic.LoadedScene} after {Time.realtimeSinceStartup - t0:0}s");
        yield return new WaitForSeconds(settle);
    }

    static int AntennaErrors() => (int)(typeof(DETweaks.AdditiveAntennas).GetField("errors", BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null) ?? -1);

    // ---- Ships (as in Phil's Networks' check) ----

    // A one-part ship saved as a flown ship would have it: a craft file with the part alone, loaded, then the part saved
    // with its modules; antennas written as RemoteTech saves them after flying. Its Guid is chosen here, so dishes can
    // be aimed at ships not spawned yet. dishTargets: one per dish, in order.
    Vessel Spawn(string name, string partName, Orbit orbit, VesselType type, Guid id, params Guid[] dishTargets)
    {
        var craft = new ConfigNode();
        craft.AddValue("ship", name);
        craft.AddValue("version", "1.12.5");
        craft.AddValue("description", "RouteCostCheck test craft");
        craft.AddValue("type", "VAB");
        craft.AddValue("size", "1,1,1");
        var root = new ConfigNode("PART");
        root.AddValue("part", partName + "_4200000000");
        root.AddValue("partName", "Part");
        foreach (string k in new[] { "pos", "attPos", "attPos0" }) root.AddValue(k, "0,0,0");
        foreach (string k in new[] { "rot", "attRot", "attRot0" }) root.AddValue(k, "0,0,0,1");
        root.AddValue("mir", "1,1,1");
        root.AddValue("symMethod", "Radial");
        root.AddValue("autostrutMode", "Off");
        root.AddValue("rigidAttachment", "False");
        root.AddValue("istg", "0"); root.AddValue("resPri", "0"); root.AddValue("dstg", "0"); root.AddValue("sidx", "-1");
        root.AddValue("sqor", "-1"); root.AddValue("sepI", "0"); root.AddValue("attm", "0");
        root.AddValue("sameVesselCollision", "False");
        root.AddValue("modCost", "0"); root.AddValue("modMass", "0"); root.AddValue("modSize", "0,0,0");
        root.AddNode("EVENTS"); root.AddNode("ACTIONS"); root.AddNode("PARTDATA");
        craft.AddNode(root);
        string path = Path.Combine(Root, name.Replace(' ', '_') + ".craft");
        craft.Save(path);

        ConfigNode keep = ShipConstruction.ShipConfig;
        ShipConstruct ship = ShipConstruction.LoadShip(path);
        ShipConstruction.ShipConfig = keep;
        if (ship == null || ship.parts.Count != 1) { W($"Couldn't build {name} from {path}"); return null; }
        Part p0 = ship.parts[0];
        p0.flightID = ShipConstruction.GetUniqueFlightID(HighLogic.CurrentGame.flightState);
        p0.missionID = (uint)Guid.NewGuid().GetHashCode();
        p0.launchID = HighLogic.CurrentGame.launchID++;
        p0.flagURL = HighLogic.CurrentGame.flagURL;
        p0.temperature = 1.0;
        p0.UpdateOrgPosAndRot(p0);
        var dummyProto = new ProtoVessel(new ConfigNode(), null);
        Vessel dummy = new GameObject().AddComponent<Vessel>();
        dummy.parts = ship.parts;
        dummyProto.vesselRef = dummy;
        p0.vessel = dummy;
        var snap = new ProtoPartSnapshot(p0, dummyProto);
        dummyProto.protoPartSnapshots.Add(snap);
        snap.storePartRefs();
        var part = new ConfigNode("PART");
        snap.Save(part);
        Destroy(p0.gameObject);
        Destroy(dummy.gameObject);

        ConfigNode[] modules = part.GetNodes("MODULE");
        PartModuleList prefab = PartLoader.getPartInfoByName(partName).partPrefab.Modules;
        int dish = 0;
        var said = new List<string>();
        for (int i = 0; i < modules.Length; i++)
        {
            string mod = modules[i].GetValue("name");
            if (mod == "ModuleSPU") modules[i].SetValue("IsRTPowered", "True", true);
            if (mod != "ModuleRTAntenna") continue;
            var a = i < prefab.Count ? prefab[i] as RemoteTech.Modules.ModuleRTAntenna : null;
            if (a == null) { W($"{name}: module {i} isn't the part's antenna {i}"); continue; }
            modules[i].SetValue("IsRTActive", "True", true);
            modules[i].SetValue("IsRTPowered", "True", true);
            modules[i].SetValue("RTOmniRange", Math.Max(0f, a.Mode1OmniRange).ToString("R", CultureInfo.InvariantCulture), true);
            modules[i].SetValue("RTDishRange", Math.Max(0f, a.Mode1DishRange).ToString("R", CultureInfo.InvariantCulture), true);
            if (a.DishAngle > 0f)
            {
                modules[i].SetValue("RTDishCosAngle", Math.Cos(a.DishAngle / 2 * Math.PI / 180).ToString("R", CultureInfo.InvariantCulture), true);
                if (dish < dishTargets.Length) modules[i].SetValue("RTAntennaTarget", dishTargets[dish].ToString(), true);
                said.Add("dish > " + (dish < dishTargets.Length ? Label(dishTargets[dish]) : "none"));
                dish++;
            }
            else said.Add($"omni {a.Mode1OmniRange / 1e6:0.#} Mm");
        }
        ConfigNode vn = ProtoVessel.CreateVesselNode(name, type, orbit, 0, new[] { part });
        vn.SetValue("pid", id.ToString("N"), true);
        ProtoVessel pv = HighLogic.CurrentGame.AddVessel(vn);
        W($"Spawned {name} ({partName}, {type}, {pv?.vesselRef?.id}): " + string.Join("; ", said.ToArray()));
        return pv?.vesselRef;
    }

    readonly Dictionary<Guid, string> labels = new Dictionary<Guid, string>();
    string Label(Guid g) => labels.TryGetValue(g, out string s) ? s : g.ToString();
    readonly List<Guid> shipIds = new List<Guid>();
    readonly HashSet<Guid> groundIds = new HashSet<Guid>();

    static Vessel Find(string name) => FlightGlobals.Vessels.FirstOrDefault(x => x.vesselName == name);
    static double Wrap(double d) { while (d > 180) d -= 360; while (d < -180) d += 360; return d; }

    // ---- 1.7.1's search against 1.7's ----

    static Action newBuild;

    // Both searches, one right after the other in the same frame (nothing has moved between them): every link's speed
    // and every ship's route must be exactly the same. skip: a ship 1.7's search leaves out (test only), or null.
    bool Same(string where, object skip, out int routesFound)
    {
        var sw = Stopwatch.StartNew();
        newBuild();
        OldRoutes.Build(skip);
        var ids = shipIds.Concat(groundIds).ToList();
        int links = 0, linkDiffs = 0, routes = 0, routeDiffs = 0, none = 0;
        var diffs = new List<string>();
        foreach (Guid a in ids)
            foreach (Guid b in ids)
            {
                bool n = DETweaks.FastestRoute.LinkSpeed(a, b, out double rn), o = OldRoutes.LinkSpeed(a, b, out double ro);
                if (n || o) links++;
                if (n == o && rn == ro) continue;
                linkDiffs++;
                if (diffs.Count < 8) diffs.Add($"link {Label(a)} > {Label(b)}: 1.7.1 {(n ? rn.ToString("R") : "none")}, 1.7 {(o ? ro.ToString("R") : "none")}");
            }
        foreach (Guid s in shipIds)
        {
            List<Hop> rn = DETweaks.FastestRoute.RouteFor(s), ro = OldRoutes.RouteFor(s);
            if (rn == null && ro == null) { none++; continue; }
            routes++;
            string why = SameHops(rn, ro);
            if (why == null) continue;
            routeDiffs++;
            if (diffs.Count < 12) diffs.Add($"route of {Label(s)}: {why}");
        }
        sw.Stop();
        routesFound = routes;
        W($"{where}: {links} links and {routes} routes ({none} ships with none) compared in {sw.Elapsed.TotalMilliseconds:0.0} ms; " +
          $"links different {linkDiffs}, routes different {routeDiffs}" + (diffs.Count > 0 ? ": " + string.Join(" | ", diffs.ToArray()) : ""));
        return linkDiffs == 0 && routeDiffs == 0 && links > 0 && sw.Elapsed.TotalSeconds < 0.4;
    }

    static string SameHops(List<Hop> a, List<Hop> b)
    {
        if (a == null || b == null) return $"1.7.1 {(a == null ? "none" : a.Count + " hops")}, 1.7 {(b == null ? "none" : b.Count + " hops")}";
        if (a.Count != b.Count) return $"1.7.1 {a.Count} hops, 1.7 {b.Count}";
        for (int i = 0; i < a.Count; i++)
        {
            Hop x = a[i], y = b[i];
            if (x.From != y.From || x.To != y.To || x.FromName != y.FromName || x.ToName != y.ToName) return $"hop {i}: {x.FromName} > {x.ToName} against {y.FromName} > {y.ToName}";
            if (x.Distance != y.Distance || x.MaxDistance != y.MaxDistance || x.Strength != y.Strength || x.Base != y.Base || x.Rate != y.Rate || x.SendEc != y.SendEc)
                return $"hop {i} ({x.FromName} > {x.ToName}): distance {x.Distance:R}/{y.Distance:R}, range {x.MaxDistance:R}/{y.MaxDistance:R}, " +
                       $"signal {x.Strength:R}/{y.Strength:R}, base {x.Base:R}/{y.Base:R}, speed {x.Rate:R}/{y.Rate:R}, sending {x.SendEc:R}/{y.SendEc:R}";
        }
        return null;
    }

    static string RouteText(Guid ship, List<Hop> r) =>
        r == null ? "none" : string.Join(" > ", new[] { r[0].FromName }.Concat(r.Select(h => h.ToName)).ToArray()) + $" ({r.Min(h => h.Rate) * 1000:0.###} kB/s)";

    // ---- Time and garbage ----

    class Tally
    {
        public readonly List<double> Ms = new List<double>(200);
        public long Bytes;
        public int Clean, Blocks;
        public double Median { get { var s = Ms.OrderBy(x => x).ToList(); return s.Count == 0 ? 0 : s[s.Count / 2]; } }
        public double Mean => Ms.Count == 0 ? 0 : Ms.Average();
        public double Slowest => Ms.Count == 0 ? 0 : Ms.Max();
        public double BytesEach => Clean == 0 ? double.NaN : Bytes / (Clean * 10.0);
        public override string ToString() =>
            $"{Ms.Count} searches, median {Median:0.000} ms, mean {Mean:0.000} ms, slowest {Slowest:0.000} ms; " +
            $"{(double.IsNaN(BytesEach) ? "garbage not measured" : $"{BytesEach:#,0} bytes each")} ({Clean} of {Blocks} blocks without a garbage collection)";
    }

    // Ten in a row, each timed; the garbage of the ten together (Mono heap growth; only counted if no collection ran).
    static void Block(Action a, Tally t)
    {
        var sw = new Stopwatch();
        int gc = GC.CollectionCount(0);
        long m0 = GC.GetTotalMemory(false);
        for (int i = 0; i < 10; i++)
        {
            sw.Reset();
            sw.Start();
            a();
            sw.Stop();
            t.Ms.Add(sw.Elapsed.TotalMilliseconds);
        }
        long m1 = GC.GetTotalMemory(false);
        t.Blocks++;
        if (GC.CollectionCount(0) == gc && m1 >= m0) { t.Bytes += m1 - m0; t.Clean++; }
    }

    static void OldBuild() => OldRoutes.Build(null);

    // What the search asks RemoteTech for, called directly: each ship and station once (id, name, powered), and for
    // each link the distance and each antenna's range. DETweaks can't make these lighter.
    static readonly List<RemoteTech.ISatellite> rtSats = new List<RemoteTech.ISatellite>(64);
    static void RemoteTechCalls()
    {
        var net = RemoteTech.RTCore.Instance.Network;
        rtSats.Clear();
        foreach (RemoteTech.ISatellite s in net) rtSats.Add(s);
        foreach (RemoteTech.ISatellite s in rtSats) { Guid g = s.Guid; string n = s.Name; bool p = s.Powered; }
        foreach (KeyValuePair<Guid, List<RemoteTech.SimpleTypes.NetworkLink<RemoteTech.ISatellite>>> e in net.Graph)
        {
            RemoteTech.ISatellite a = null;
            foreach (RemoteTech.ISatellite s in rtSats) if (s.Guid == e.Key) { a = s; break; }
            if (a == null || net.GroundStations.ContainsKey(e.Key)) continue;
            foreach (var l in e.Value)
            {
                RemoteTech.RangeModel.RangeModelExtensions.DistanceTo(a, l.Target);
                foreach (RemoteTech.IAntenna x in l.Interfaces) RemoteTech.RangeModel.RangeModelRoot.GetRangeInContext(x, l.Target, a);
            }
        }
    }

    Tally lastOld, lastNew, lastRt;
    IEnumerator Cost(string where)
    {
        var o = new Tally(); var n = new Tally(); var r = new Tally();
        int s0 = DETweaks.FastestRoute.Searches;
        for (int round = 0; round < 10; round++)
        {
            Block(OldBuild, o);
            yield return null;
            Block(newBuild, n);
            yield return null;
            Block(RemoteTechCalls, r);
            yield return null;
        }
        lastOld = o; lastNew = n; lastRt = r;
        W($"{where}, 1.7's search:   {o}");
        W($"{where}, 1.7.1's search: {n}");
        W($"{where}, RemoteTech's own calls in one search (included in both): {r}");
        W($"{where}: 1.7.1 takes {n.Median / Math.Max(o.Median, 1e-9) * 100:0.#} % of 1.7's time (median), " +
          $"{n.BytesEach / Math.Max(o.BytesEach, 1) * 100:0.#} % of its garbage; searches DETweaks ran by itself meanwhile (Kerbalism, half-second refresh): {DETweaks.FastestRoute.Searches - s0 - n.Ms.Count}");
    }

    // ---- Kerbalism's numbers follow the routes ----

    static double TF => KERBALISM.PreferencesScience.Instance?.transmitFactor ?? 1.0;

    // Each ship's Kerbalism connection against its route now (Kerbalism refreshes unloaded ships about once a second,
    // so the ships have moved a little since: within 2 %). Returns ships checked; mismatches listed.
    int KerbalismFollows(string where, out int wrong, Guid leaveOut)
    {
        int ok = 0;
        wrong = 0;
        var bad = new List<string>();
        foreach (Guid id in shipIds)
        {
            if (id == leaveOut) continue;
            Vessel v = FlightGlobals.Vessels.FirstOrDefault(x => x.id == id);
            KERBALISM.ConnectionInfo c = v == null ? null : KERBALISM.DB.KerbalismData(v)?.Connection;
            List<Hop> r = DETweaks.FastestRoute.RouteFor(id);
            if (c == null || !c.linked || r == null) continue;
            double rate = r.Min(h => h.Rate);
            string target = KERBALISM.Lib.Ellipsis(r.Count == 1 ? "DSN: " + r[0].ToName : r[0].ToName, 20u);
            string status = r.Count == 1 ? "direct_link" : "indirect_link";
            bool same = Math.Abs(c.rate - rate) <= 0.02 * rate && Math.Abs(c.strength - r[0].Strength) <= 0.02 && c.target_name == target && c.Status.ToString() == status;
            if (same) ok++;
            else { wrong++; if (bad.Count < 6) bad.Add($"{v.vesselName}: Kerbalism {c.rate * 1000:0.####} kB/s at {c.strength:0.####} via '{c.target_name}' ({c.Status}), route {rate * 1000:0.####} at {r[0].Strength:0.####} via '{target}' ({status})"); }
        }
        W($"{where}: Kerbalism follows the route for {ok} ships, not for {wrong}" + (bad.Count > 0 ? ": " + string.Join(" | ", bad.ToArray()) : ""));
        return ok;
    }

    // ---- The check ----

    IEnumerator Run()
    {
        yield return new WaitForSeconds(3f);
        Check(DETweaks.AdditiveAntennas.Enabled && DETweaks.FastestRoute.Enabled,
            $"DETweaks patched Kerbalism: additive antennas {DETweaks.AdditiveAntennas.Enabled}, fastest route {DETweaks.FastestRoute.Enabled}");
        Check(detweaks.Any(l => l.Contains("science goes home by the fastest route")) && !detweaks.Any(l => l.Contains("changed (")),
            "its accessors compiled at the main menu (no \"changed\" line)");
        MethodInfo build = typeof(DETweaks.FastestRoute).GetMethod("Build", BindingFlags.NonPublic | BindingFlags.Static);
        newBuild = build == null ? null : (Action)Delegate.CreateDelegate(typeof(Action), build);
        string missing = OldRoutes.Setup();
        Check(newBuild != null && missing == null, "1.7.1's search and the copy of 1.7's found" + (missing == null ? "" : ": missing " + missing));
        MethodInfo li = typeof(DETweaks.AdditiveAntennas).GetMethod("LinkInterfaces", BindingFlags.NonPublic | BindingFlags.Static);
        var linkInterfaces = li == null ? null : (Func<Guid, IList>)Delegate.CreateDelegate(typeof(Func<Guid, IList>), li);
        Check(linkInterfaces != null, "the antennas' link read found");
        foreach (string p in new[] { "CostProbe", "CostRelay" })
        {
            AvailablePart ap = PartLoader.getPartInfoByName(p);
            int ants = ap == null ? 0 : ap.partPrefab.Modules.Cast<PartModule>().Count(m => m.moduleName == "ModuleRTAntenna");
            Check(ap != null && ants == (p == "CostRelay" ? 5 : 1), $"test part {p} has its test antennas ({ants})");
        }
        if (newBuild == null || missing != null || linkInterfaces == null) yield break;

        // ---- Sandbox save ----
        GameParameters gp = GameParameters.GetDefaultParameters(Game.Modes.SANDBOX, GameParameters.Preset.Normal);
        foreach (AssemblyLoader.LoadedAssembly a in AssemblyLoader.loadedAssemblies)
        {
            Type ctb = a.assembly.GetType("ClickThroughFix.CTB", false);
            if (ctb == null) continue;
            object node = typeof(GameParameters).GetMethod("CustomParams", new[] { typeof(Type) })?.Invoke(gp, new object[] { ctb });
            FieldInfo f = ctb.GetField("showPopup", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (node != null && f != null) { f.SetValue(node, false); W("ClickThroughBlocker's per-save question switched off"); }
        }
        Game g = GamePersistence.CreateNewGame(SaveName, Game.Modes.SANDBOX, gp, "Squad/Flags/default", GameScenes.SPACECENTER, EditorFacility.VAB);
        HighLogic.CurrentGame = g;
        HighLogic.SaveFolder = SaveName;
        g.startScene = GameScenes.SPACECENTER;
        g.Start();
        W("Created sandbox save " + SaveName);
        yield return Arrive(GameScenes.SPACECENTER, 6f);

        var rts = RemoteTech.RTSettings.Instance;
        rts.RangeModelType = RemoteTech.RangeModel.RangeModel.Root;
        rts.MultipleAntennaMultiplier = 0.5;
        rts.SignalRelayEnabled = false;
        rts.Save();
        var gs = RemoteTech.RTCore.Instance.Network.GroundStations;
        Guid ksc = gs.Keys.First();
        RemoteTech.ISatellite mc = gs.Values.First();
        foreach (Guid k in gs.Keys) groundIds.Add(k);
        labels[ksc] = "KSC";
        W($"RemoteTech: {rts.RangeModelType}, multiplier {rts.MultipleAntennaMultiplier}, relay rule {rts.SignalRelayEnabled}; ground stations {gs.Count}, {mc.Name} omni {mc.Antennas.Max(x => x.Omni) / 1e6:0.#} Mm");

        // ---- A network about Phil's size, as in Phil's Networks' check ----
        CelestialBody kerbin = FlightGlobals.GetHomeBody();
        CelestialBody mun = FlightGlobals.Bodies.First(b => b.bodyName == "Mun");
        CelestialBody minmus = FlightGlobals.Bodies.First(b => b.bodyName == "Minmus");
        CelestialBody duna = FlightGlobals.Bodies.First(b => b.bodyName == "Duna");
        double keo = Math.Pow(kerbin.gravParameter * Math.Pow(kerbin.rotationPeriod / (2 * Math.PI), 2), 1.0 / 3.0);
        double kscLon = kerbin.GetLongitude(mc.Position);
        double now = Planetarium.GetUniversalTime();
        Orbit Keo(double lonFromKsc)
        {
            double mEp = 0;
            for (int i = 0; i < 5; i++)
            {
                var o = new Orbit(0, 0, keo, 0, 0, mEp, now, kerbin);
                mEp += Wrap(kscLon + lonFromKsc - kerbin.GetLongitude(o.getPositionAtUT(now))) * Math.PI / 180;
            }
            return new Orbit(0, 0, keo, 0, 0, mEp, now, kerbin);
        }
        string[] names = { "zz Signal I", "zz Signal II", "zz Signal III", "zz Signal IV", "zz Mun Signal I", "zz Mun Signal II", "zz Mun Signal III",
            "zz Kerbin-Mun Link I", "zz Kerbin-Mun Link II", "zz Mun-Kerbin Link I", "zz Mun-Kerbin Link II", "zz Duna Relay",
            "zz Minmus Signal I", "zz Minmus Signal II", "zz Minmus Signal III", "zz Kerbin-Minmus Link I", "zz Kerbin-Minmus Link II",
            "zz Kerbin Low I", "zz Kerbin Low II", "zz Kerbin Low III", "zz Cosmographer", "zz Mun Probe" };
        var id = new Dictionary<string, Guid>();
        foreach (string n in names) { id[n] = Guid.NewGuid(); labels[id[n]] = n; shipIds.Add(id[n]); }
        Guid dunaGuid = RTApi.GetCelestialBodyGuid(duna);
        labels[dunaGuid] = "Duna (planet)";

        double[] sigLon = { -25, 65, 155, 245 };
        Orbit[] sig = sigLon.Select(Keo).ToArray();
        Vector3d toDuna = (duna.position - kerbin.position).normalized;
        int facing = Enumerable.Range(0, 4).OrderByDescending(i => Vector3d.Dot((sig[i].getPositionAtUT(now) - kerbin.position).normalized, toDuna)).First();
        string sDuna = names[facing];
        W($"KSC at longitude {kscLon:0.#}; keostationary radius {keo / 1000:0} km; the Signal facing Duna: {sDuna}");
        for (int i = 0; i < 4; i++)
        {
            var t = new List<Guid> { id[names[(i + 1) % 4]], id[names[(i + 3) % 4]] };
            if (i == 0) t.Add(ksc);
            if (i == facing) t.Add(dunaGuid);
            Spawn(names[i], "CostRelay", sig[i], VesselType.Relay, id[names[i]], t.ToArray());
        }
        for (int i = 0; i < 3; i++)
            Spawn(names[4 + i], "CostRelay", new Orbit(0, 0, mun.Radius + 500000, 0, 0, i * 2 * Math.PI / 3, now, mun), VesselType.Relay, id[names[4 + i]],
                id[names[4 + (i + 1) % 3]], id[names[4 + (i + 2) % 3]]);
        // Over the poles, so each sees the other planet clear of its own.
        Spawn("zz Kerbin-Mun Link I", "CostRelay", new Orbit(90, 0, keo, 0, 0, Math.PI / 2, now, kerbin), VesselType.Relay, id["zz Kerbin-Mun Link I"],
            id["zz Mun-Kerbin Link I"], id["zz Mun-Kerbin Link II"], id["zz Signal II"]);
        Spawn("zz Kerbin-Mun Link II", "CostRelay", new Orbit(90, 0, keo, 0, 0, 3 * Math.PI / 2, now, kerbin), VesselType.Relay, id["zz Kerbin-Mun Link II"],
            id["zz Mun-Kerbin Link I"], id["zz Mun-Kerbin Link II"], id["zz Signal IV"]);
        Spawn("zz Mun-Kerbin Link I", "CostRelay", new Orbit(90, 0, mun.Radius + 1000000, 0, 0, Math.PI / 2, now, mun), VesselType.Relay, id["zz Mun-Kerbin Link I"],
            id["zz Kerbin-Mun Link I"], id["zz Kerbin-Mun Link II"], id["zz Mun Signal I"]);
        Spawn("zz Mun-Kerbin Link II", "CostRelay", new Orbit(90, 0, mun.Radius + 1000000, 0, 0, 3 * Math.PI / 2, now, mun), VesselType.Relay, id["zz Mun-Kerbin Link II"],
            id["zz Kerbin-Mun Link I"], id["zz Kerbin-Mun Link II"], id["zz Mun Signal II"]);
        Orbit dunaOrbit = Enumerable.Range(0, 36).Select(k => new Orbit(0, 0, duna.Radius + 1000000, 0, 0, k * Math.PI / 18, now, duna))
            .OrderByDescending(o => Vector3d.Dot((o.getPositionAtUT(now) - duna.position).normalized, (kerbin.position - duna.position).normalized)).First();
        Spawn("zz Duna Relay", "CostRelay", dunaOrbit, VesselType.Relay, id["zz Duna Relay"], id[sDuna]);
        string[] more = { "zz Minmus Signal I", "zz Minmus Signal II", "zz Minmus Signal III", "zz Kerbin-Minmus Link I", "zz Kerbin-Minmus Link II",
            "zz Kerbin Low I", "zz Kerbin Low II", "zz Kerbin Low III" };
        for (int i = 0; i < 3; i++)
            Spawn(more[i], "CostRelay", new Orbit(0, 0, minmus.Radius + 300000, 0, 0, i * 2 * Math.PI / 3, now, minmus), VesselType.Relay, id[more[i]],
                id[more[(i + 1) % 3]], id[more[(i + 2) % 3]], id[more[3 + i % 2]]);
        for (int i = 0; i < 2; i++)
            Spawn(more[3 + i], "CostRelay", new Orbit(0, 0, 30000000, 0, 0, i * Math.PI, now, kerbin), VesselType.Relay, id[more[3 + i]],
                id[more[0]], id[more[1]], id[names[i * 2]]);
        for (int i = 0; i < 3; i++)
            Spawn(more[5 + i], "CostRelay", new Orbit(0, 0, kerbin.Radius + 600000, 0, 0, i * 2 * Math.PI / 3, now, kerbin), VesselType.Relay, id[more[5 + i]]);
        Spawn("zz Cosmographer", "CostProbe", new Orbit(90, 0, kerbin.Radius + 300000, 30, 0, 1.0, now, kerbin), VesselType.Probe, id["zz Cosmographer"]);
        Spawn("zz Mun Probe", "CostProbe", new Orbit(90, 0, mun.Radius + 300000, 0, 0, 2.0, now, mun), VesselType.Probe, id["zz Mun Probe"]);
        int flags = 0;
        foreach (ScenarioModule m in ScenarioRunner.GetLoadedModules())
            if (m is ScenarioNewGameIntro intro) { intro.kscComplete = intro.editorComplete = intro.tsComplete = true; flags++; }
        foreach (ProtoScenarioModule p in HighLogic.CurrentGame.scenarios)
            if (p.moduleName == "ScenarioNewGameIntro" && p.GetData() != null)
                foreach (string k in new[] { "kscComplete", "editorComplete", "tsComplete" }) { p.GetData().SetValue(k, "True", true); flags++; }
        W($"Test only: stock's welcome boxes marked as seen ({flags})");
        yield return new WaitForSeconds(1f);
        GamePersistence.SaveGame("persistent", SaveName, SaveMode.OVERWRITE);

        // ---- Tracking Station: every ship unloaded ----
        HighLogic.LoadScene(GameScenes.TRACKSTATION);
        yield return Arrive(GameScenes.TRACKSTATION, 4f);
        int Links() => RemoteTech.RTCore.Instance.Network.Graph.Values.Sum(l => l.Count);
        int linksNow = -1, stable = 0;
        float tw = Time.realtimeSinceStartup;
        while (Time.realtimeSinceStartup - tw < 30 && stable < 4)
        {
            yield return new WaitForSeconds(0.5f);
            int l = Links();
            stable = l == linksNow && l > 0 ? stable + 1 : 0;
            linksNow = l;
        }
        int inNetwork = shipIds.Count(s => RemoteTech.RTCore.Instance.Satellites[s] != null);
        int relays = names.Count(n => n.Contains("Signal") || n.Contains("Link") || n.Contains("Relay") || n.Contains("Low"));
        W($"Network: {inNetwork} of {shipIds.Count} test ships in RemoteTech's network ({relays} relays, 2 probes), {groundIds.Count} ground station(s); RemoteTech's links {linksNow} (both ways counted)");
        Check(inNetwork == shipIds.Count && linksNow >= 60, $"a network about Phil's size: {inNetwork} ships + Mission Control, {linksNow} RemoteTech links");

        Check(Same("Tracking Station, all unloaded", null, out int routesTs) && routesTs >= 15,
            $"Tracking Station: 1.7.1's search finds exactly 1.7's links and routes ({routesTs} routes)");
        W("Routes: " + string.Join("; ", shipIds.Select(s => Label(s) + " " + RouteText(s, DETweaks.FastestRoute.RouteFor(s))).ToArray()));
        yield return Cost("Tracking Station");
        Tally tsOld = lastOld, tsNew = lastNew;
        Check(Same("Tracking Station, after the timing", null, out _), "and still exactly the same after 100 searches each (nothing kept wrongly from one search to the next)");

        // ---- Flight: zz Cosmographer loaded, the rest unloaded ----
        GamePersistence.SaveGame("persistent", SaveName, SaveMode.OVERWRITE);
        int idx = HighLogic.CurrentGame.flightState.protoVessels.FindIndex(p => p.vesselName == "zz Cosmographer");
        FlightDriver.StartAndFocusVessel("persistent", idx);
        yield return Arrive(GameScenes.FLIGHT, 6f);
        float t0 = Time.realtimeSinceStartup;
        while ((FlightGlobals.ActiveVessel == null || FlightGlobals.ActiveVessel.packed) && Time.realtimeSinceStartup - t0 < 30) yield return new WaitForSeconds(0.5f);
        yield return new WaitForSeconds(8f);
        Vessel cosmo = FlightGlobals.ActiveVessel;
        Check(cosmo != null && cosmo.vesselName == "zz Cosmographer" && cosmo.loaded && FlightGlobals.Vessels.Count(v => v.loaded) == 1,
            $"in flight: zz Cosmographer loaded ({cosmo?.vesselName}), the other ships unloaded");
        Check(Same("Flight, one ship loaded", null, out int routesFl) && routesFl >= 15, $"flight: 1.7.1's search finds exactly 1.7's links and routes ({routesFl} routes, the loaded ship's antennas read from its parts)");
        yield return Cost("Flight");
        Tally flOld = lastOld, flNew = lastNew;
        bool faster = tsNew.Median <= tsOld.Median / 2 && flNew.Median <= flOld.Median / 2;
        bool lighter = !double.IsNaN(tsNew.BytesEach) && !double.IsNaN(tsOld.BytesEach) && !double.IsNaN(flNew.BytesEach) && !double.IsNaN(flOld.BytesEach)
            && tsNew.BytesEach <= tsOld.BytesEach / 4 && flNew.BytesEach <= flOld.BytesEach / 4;
        Check(faster, $"1.7.1's search takes at most half 1.7's time: Tracking Station {tsNew.Median:0.000} against {tsOld.Median:0.000} ms, flight {flNew.Median:0.000} against {flOld.Median:0.000} ms (medians)");
        Check(lighter, $"and leaves at most a quarter of its garbage: Tracking Station {tsNew.BytesEach:#,0} against {tsOld.BytesEach:#,0} bytes, flight {flNew.BytesEach:#,0} against {flOld.BytesEach:#,0} bytes a search");
        yield return new WaitForSeconds(3f);
        int follows = KerbalismFollows("Flight", out int notFollow, Guid.Empty);
        Check(follows >= 10 && notFollow == 0, $"Kerbalism's connection follows each ship's route: speed, signal, via, direct or relayed ({follows} ships)");

        // ---- One ship RemoteTech can't read for a moment: no signal processor, as while KSP makes, packs or moves it ----
        Vessel ms2 = Find("zz Mun Signal II");
        RemoteTech.VesselSatellite unreadable = ms2 == null ? null : RemoteTech.RTCore.Instance.Satellites[ms2.id];
        List<RemoteTech.ISignalProcessor> keep = unreadable?.SignalProcessors;
        Check(unreadable != null && keep != null && keep.Count > 0, "zz Mun Signal II is in RemoteTech's network, with its signal processor");
        if (unreadable == null || keep == null) yield break;
        List<Hop> cosmoBefore = DETweaks.FastestRoute.RouteFor(cosmo.id);
        int fe0 = DETweaks.FastestRoute.Errors, ae0 = AntennaErrors(), fu0 = DETweaks.FastestRoute.Unreadable, au0 = DETweaks.AdditiveAntennas.Unreadable;
        int s0 = DETweaks.FastestRoute.Searches;
        brokeFrom = errors.Count;
        unreadable.SignalProcessors = new List<RemoteTech.ISignalProcessor>();
        W("Test only: zz Mun Signal II's signal processors taken away in RemoteTech for two seconds");
        string oldThrew = null;
        try { OldRoutes.Build(null); }
        catch (Exception e) { oldThrew = e.GetType().Name + (e.InnerException != null ? " (" + e.InnerException.GetType().Name + ": " + e.InnerException.Message + ")" : ""); }
        Check(oldThrew != null, "1.7's search throws while RemoteTech can't read it, as on Phil's game: " + (oldThrew ?? "it didn't"));
        string newThrew = null;
        try { newBuild(); } catch (Exception e) { newThrew = e.ToString(); }
        Check(newThrew == null && DETweaks.FastestRoute.Unreadable > fu0, $"1.7.1's search doesn't: it leaves the ship out ({DETweaks.FastestRoute.Unreadable - fu0} left out)" + (newThrew == null ? "" : ": " + newThrew));
        bool sameBroken = Same("One ship unreadable (1.7's search with zz Mun Signal II left out, test only)", unreadable, out int routesBroken);
        bool leftOut = DETweaks.FastestRoute.RouteFor(ms2.id) == null && shipIds.Concat(groundIds).All(o => !DETweaks.FastestRoute.LinkSpeed(ms2.id, o, out _) && !DETweaks.FastestRoute.LinkSpeed(o, ms2.id, out _));
        Check(sameBroken && leftOut && routesBroken >= routesFl - 4,
            $"the rest of the network searched as usual: exactly 1.7's routes with that ship left out ({routesBroken} routes, {routesFl} before); the ship itself has no route and no links");
        int threw = 0;
        string threwWhat = null;
        foreach (Guid s in shipIds)
        {
            try { linkInterfaces(s); }
            catch (Exception e) { threw++; threwWhat = threwWhat ?? e.GetType().Name; }
        }
        Check(threw == 0 && DETweaks.AdditiveAntennas.Unreadable > au0,
            $"the antennas' link read passes it over for every ship: no throws ({threw}{(threwWhat == null ? "" : ", " + threwWhat)}), {DETweaks.AdditiveAntennas.Unreadable - au0} reads passed over");
        yield return new WaitForSeconds(2f);
        List<Hop> cosmoDuring = DETweaks.FastestRoute.RouteFor(cosmo.id);
        KERBALISM.ConnectionInfo cc = KERBALISM.DB.KerbalismData(cosmo)?.Connection;
        int searchesDuring = DETweaks.FastestRoute.Searches - s0;
        W($"While RemoteTech can't read it: searches {searchesDuring}, left out {DETweaks.FastestRoute.Unreadable - fu0} times (routes), {DETweaks.AdditiveAntennas.Unreadable - au0} (antennas); " +
          $"errors counted: routes {DETweaks.FastestRoute.Errors - fe0}, antennas {AntennaErrors() - ae0}; zz Cosmographer: route {RouteText(cosmo.id, cosmoDuring)}, " +
          $"Kerbalism {cc?.rate * 1000:0.####} kB/s via '{cc?.target_name}'; errors other mods logged meanwhile {errors.Count - brokeFrom}");
        Check(DETweaks.FastestRoute.Errors == fe0 && AntennaErrors() == ae0, "not an error: none counted, by the routes or the antennas");
        Check(searchesDuring >= 4, $"the searches went on every half second meanwhile ({searchesDuring} in two seconds, Kerbalism asking)");
        Check(cosmoDuring != null && cosmoBefore != null && cc != null && cc.linked && cc.target_name == KERBALISM.Lib.Ellipsis(cosmoDuring.Count == 1 ? "DSN: " + cosmoDuring[0].ToName : cosmoDuring[0].ToName, 20u),
            "zz Cosmographer keeps its fastest route, and Kerbalism follows it");
        KerbalismFollows("While zz Mun Signal II can't be read", out int notFollowBroken, ms2.id);
        unreadable.SignalProcessors = keep;
        W("Its signal processors put back");
        yield return new WaitForSeconds(2.5f);
        brokeTo = errors.Count;
        Check(Same("Put back", null, out int routesBack) && DETweaks.FastestRoute.RouteFor(ms2.id) != null && routesBack == routesFl,
            $"put back: exactly 1.7's routes again, zz Mun Signal II's included ({routesBack} routes)");
        yield return new WaitForSeconds(2f);
        KerbalismFollows("After", out int notFollowAfter, Guid.Empty);
        Check(notFollowAfter == 0, "and Kerbalism follows every ship's route again");
        GamePersistence.SaveGame("persistent", SaveName, SaveMode.OVERWRITE);
    }
}
