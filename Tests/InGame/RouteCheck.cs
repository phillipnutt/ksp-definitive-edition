// RouteCheck: throwaway in-game check of DETweaks' fastest science route (Kerbalism + RemoteTech). Not a mod; installed
// only for a D: test run, with the test parts in RouteTest.cfg. Does nothing unless <KSP>/RouteCheck/run.flag exists.
// One launch, RemoteTech's Root range model (Phil's: Root, multiple-antenna multiplier 0.5, relay rule off):
//   Sandbox save "zz_FastRoute". A keostationary ring of four relays (each: "EXP" omni 3 Mm, "stub" omni 1.2 Mm, dish
//   100 Mm), at KSC +75, +165, +255 and +345 degrees of longitude. A and D see KSC, their dishes aimed at it, and have
//   their EXP omni OFF (as two of Phil's relays); B's dish is aimed at A, C's at D. Two low polar probes (300 km) on the
//   far side, where KSC is out of sight, crossing the equator northbound a few minutes after the start:
//     zz Probe       one omni, at KSC +110: relay A is nearest (35 deg) but reached only on its stub, so slow; relay B
//                    (55 deg) has its EXP on, so fast. RemoteTech's shortest route is via A; the fastest via B, then A.
//     zz Probe Dish  the same omni plus a dish aimed at relay C, at KSC -55: nearest D is slow, C is fast, and its
//                    sending power must follow the route (omni 10 EC/MB on the route via D; omni + dish via C).
//   Each ship's expected route is worked out here by trying every route through RemoteTech's links (not DETweaks' search),
//   with RemoteTech's own distances and ranges (as Kerbalism reads them) and the test parts' known antenna speeds.
//   In flight (the probe loaded, the rest not): DETweaks off, then on (before/after speeds); the same route stays the
//   same speed; Kerbalism's connection window with both routes (screenshots); a relay out of power is routed around;
//   an error during play keeps Kerbalism's own numbers and the route returns. Then all unloaded, at the Space Center.
// Output: <KSP>/RouteCheck/results.log and *.png. Ends with [ROUTE-CHECK-DONE] and quits KSP.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;
using RTApi = RemoteTech.API.API;

[KSPAddon(KSPAddon.Startup.MainMenu, true)]
public class RouteCheck : MonoBehaviour
{
    const string SaveName = "zz_FastRoute";
    static string Root => Path.Combine(KSPUtil.ApplicationRootPath, "RouteCheck");
    StreamWriter log;
    int pass, fail;
    readonly List<string> errors = new List<string>();
    readonly List<string> detweaks = new List<string>();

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
        W("DETweaks lines in the log: " + string.Join(" / ", detweaks.Select(l => l.Length > 300 ? l.Substring(0, 300) + "..." : l).ToArray()));
        W("Errors and exceptions logged during the check: " + errors.Count);
        foreach (string e in errors.Take(60)) W("  " + e);
        Check(errors.Count == 0, "no errors or exceptions during the check");
        W($"[ROUTE-CHECK-DONE] {pass} pass, {fail} fail");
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

    IEnumerator Shot(string name)
    {
        foreach (AssemblyLoader.LoadedAssembly a in AssemblyLoader.loadedAssemblies)
        {
            Type pop = a.assembly.GetType("ClickThroughFix.OneTimePopup", false);
            if (pop != null) foreach (UnityEngine.Object o in FindObjectsOfType(pop)) { Destroy(o); W("Closed ClickThroughBlocker's question"); }
        }
        yield return new WaitForEndOfFrame();
        ScreenCapture.CaptureScreenshot(Path.Combine(Root, name + ".png"));
        yield return new WaitForSeconds(1f);
        W("Screenshot " + name + ".png");
    }

    // ---- What Kerbalism, RemoteTech and DETweaks say about a ship ----

    static readonly FieldInfo baseRateField = FieldUp(typeof(KERBALISM.CommHandlerRemoteTech), "baseRate");
    static FieldInfo FieldUp(Type t, string name)
    {
        for (; t != null; t = t.BaseType)
        {
            FieldInfo f = t.GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly);
            if (f != null) return f;
        }
        return null;
    }
    static double TF => KERBALISM.PreferencesScience.Instance?.transmitFactor ?? 1.0;
    static double Exp => KERBALISM.Sim.DataRateDampingExponentRT;

    class Reading
    {
        public string Name; public bool Loaded, Linked; public string Status, Target, Control, Science;
        public double Base, Rate, Strength, SendEc, Ec, EcIdle;
        public List<DETweaks.FastestRoute.Hop> Route;
        public override string ToString() =>
            $"{Name}: {(Loaded ? "loaded" : "unloaded")}; Kerbalism {Status} via '{Target}', base {Base * 1000:0.###} kB/s, strength {Strength:0.#####}, " +
            $"rate {Rate * 1000:0.#####} kB/s, sending EC {SendEc:0.#####}/s; RemoteTech control route {Control}; DETweaks science route {Science}";
    }

    static string Names(Guid start, IEnumerable<Guid> hops) => string.Join(" > ", new[] { start }.Concat(hops).Select(g => SafeName(g)).ToArray());
    static string SafeName(Guid g) { try { return RTApi.GetName(g) ?? g.ToString(); } catch { return g.ToString(); } }

    Reading Read(Vessel v)
    {
        var r = new Reading { Name = v.vesselName, Loaded = v.loaded };
        try { Guid[] p = RTApi.GetControlPath(v.id); r.Control = p == null ? "none" : Names(v.id, p); } catch (Exception e) { r.Control = "RemoteTech error " + e.Message; }
        try
        {
            r.Route = DETweaks.FastestRoute.RouteFor(v.id);
            r.Science = r.Route == null ? "none" : Names(v.id, r.Route.Select(h => h.To)) + " (" + string.Join(", ", r.Route.Select(h => $"{h.Rate * 1000:0.####} kB/s at {h.Strength:0.#####}").ToArray()) + ")";
        }
        catch (Exception e) { r.Science = "error " + e.GetType().Name; }
        KERBALISM.VesselData vd = KERBALISM.DB.KerbalismData(v);
        KERBALISM.ConnectionInfo c = vd?.Connection;
        if (c == null) return r;
        r.Linked = c.linked; r.Status = c.Status.ToString(); r.Target = c.target_name;
        r.Rate = c.rate; r.Strength = c.strength; r.Ec = c.ec; r.EcIdle = c.ec_idle;
        r.SendEc = (c.ec / KERBALISM.Settings.TransmitterActiveEcFactorRT) - c.ec_idle;
        object h2 = vd.CommHandler;
        r.Base = h2 is KERBALISM.CommHandlerRemoteTech && baseRateField != null ? (double)baseRateField.GetValue(h2) : double.NaN;
        return r;
    }

    static bool Near(double a, double b, double tol = 0.01) => Math.Abs(a - b) <= tol * Math.Max(Math.Abs(b), 1e-12);

    // ---- The expected route, worked out here: every route through RemoteTech's links ----

    class Option
    {
        public List<Guid> Nodes = new List<Guid>();
        public List<double> Rates = new List<double>(), Strengths = new List<double>();
        public double Bottleneck = double.MaxValue, Length;
        public Option Then(Guid to, double rate, double strength, double length)
        {
            var o = new Option { Nodes = new List<Guid>(Nodes) { to }, Rates = new List<double>(Rates) { rate }, Strengths = new List<double>(Strengths) { strength } };
            o.Bottleneck = Math.Min(Bottleneck, rate); o.Length = Length + length;
            return o;
        }
        public string Text(Guid start) => Names(start, Nodes) + $": slowest {Bottleneck * 1000:0.####} kB/s, {Length / 1000:0} km (hops " + string.Join(", ", Rates.Select(x => (x * 1000).ToString("0.####")).ToArray()) + ")";
    }

    // The test parts' antenna speeds (MB/s), known from RouteTest.cfg.
    static double KnownRate(RemoteTech.ISatellite from, RemoteTech.IAntenna a)
    {
        bool relay = from.Name.StartsWith("zz Relay");
        if (a.Dish > 0) return relay ? 0.05 : 0.01;
        if (relay) return a.Omni >= 2e6 ? 0.02 : 0.005;
        return 0.01;
    }

    static List<Option> AllRoutes(Guid start)
    {
        var net = RemoteTech.RTCore.Instance.Network;
        var sats = new Dictionary<Guid, RemoteTech.ISatellite>();
        foreach (RemoteTech.ISatellite s in net) if (s != null) sats[s.Guid] = s;
        var ground = new HashSet<Guid>(net.GroundStations.Keys);
        bool relayRule = RemoteTech.RTSettings.Instance.SignalRelayEnabled;
        var found = new List<Option>();
        void Go(Guid at, Option sofar)
        {
            if (ground.Contains(at)) { found.Add(sofar); return; }
            if (sofar.Nodes.Count > 7 || !sats.TryGetValue(at, out RemoteTech.ISatellite sat) || !sat.Powered) return;
            if (!net.Graph.TryGetValue(at, out var links)) return;
            foreach (var l in links)
            {
                var t = l.Target;
                if (t == null || !t.Powered || relayRule && !t.CanRelaySignal || t.Guid == start || sofar.Nodes.Contains(t.Guid)) continue;
                double d = RTApi.GetRangeDistance(at, t.Guid), max = RTApi.GetMaxRangeDistance(at, t.Guid);
                double s = max > 0 ? 1 - d / Math.Max(max, 1) : 0;
                double strength = Math.Pow(Math.Max(0, Math.Min(1, s)), Exp);
                double rate = l.Interfaces.Sum(a => KnownRate(sat, a)) * TF * strength;
                if (rate <= 0) continue;
                Go(t.Guid, sofar.Then(t.Guid, rate, strength, d));
            }
        }
        Go(start, new Option());
        return found;
    }

    static Option Fastest(List<Option> all)
    {
        if (all.Count == 0) return null;
        double top = all.Max(o => o.Bottleneck);
        return all.Where(o => o.Bottleneck >= top * (1 - 1e-6)).OrderBy(o => o.Length).First();
    }
    static Option Shortest(List<Option> all) => all.Count == 0 ? null : all.OrderBy(o => o.Length).First();

    // DETweaks' route matches the expected one: the same ships, each hop within 1% (or tol).
    bool SameRoute(Reading r, Option o, out string why, double tol = 0.01)
    {
        why = "";
        if (r.Route == null || o == null) { why = "a route missing"; return false; }
        if (!r.Route.Select(h => h.To).SequenceEqual(o.Nodes)) { why = "different ships"; return false; }
        for (int i = 0; i < o.Nodes.Count; i++)
            if (!Near(r.Route[i].Rate, o.Rates[i], tol)) { why = $"hop {i + 1}: {r.Route[i].Rate * 1000:0.####} vs {o.Rates[i] * 1000:0.####} kB/s"; return false; }
        return true;
    }

    // ---- Kerbalism's connection window, read back ----

    static List<string> WindowText(Vessel v)
    {
        var lines = new List<string>();
        var p = (KERBALISM.Panel)Activator.CreateInstance(typeof(KERBALISM.Panel), true);
        KERBALISM.ConnManager.ConnMan(p, v);
        const BindingFlags f = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        IList sections = typeof(KERBALISM.Panel).GetField("sections", f).GetValue(p) as IList;
        Type st = typeof(KERBALISM.Panel).GetNestedType("Section", f), et = typeof(KERBALISM.Panel).GetNestedType("Entry", f);
        foreach (object s in sections)
        {
            lines.Add("[" + st.GetField("title", f).GetValue(s) + "]");
            foreach (object e in (IList)st.GetField("entries", f).GetValue(s))
                lines.Add(et.GetField("label", f).GetValue(e) + " | " + et.GetField("value", f).GetValue(e) + " | " + et.GetField("tooltip", f).GetValue(e));
        }
        return lines;
    }

    IEnumerator Window(Vessel v, string shot)
    {
        try { KERBALISM.UI.Open(p => KERBALISM.ConnManager.ConnMan(p, v)); }
        catch (Exception e) { W("Couldn't open Kerbalism's connection window: " + e.Message); yield break; }
        yield return new WaitForSeconds(2f);
        yield return Shot(shot);
    }

    // ---- Ships ----

    // A one-part ship saved as a flown ship would have it (the Near Future check's way, after ContractConfigurator's
    // SpawnVessel): a craft file with the part alone, loaded, then each part saved. KSP's quick CreatePartNode leaves out
    // the part's modules, and RemoteTech reads an unloaded ship's antennas only from them. A part that has never flown
    // saves its antennas as unpowered with no range (RemoteTech fills those in while flying), so they're written here as
    // RemoteTech would have saved them: powered, and each antenna's range for its on/off state. tweak runs first
    // (switching antennas off, aiming dishes). Every antenna is switched on unless tweak switches it off.
    Vessel Spawn(string name, string partName, Orbit orbit, Action<ConfigNode> tweak = null)
    {
        var craft = new ConfigNode();
        craft.AddValue("ship", name);
        craft.AddValue("version", "1.12.5");
        craft.AddValue("description", "RouteCheck test craft");
        craft.AddValue("type", "VAB");
        craft.AddValue("size", "1,1,1");
        var root = new ConfigNode("PART");
        root.AddValue("part", partName + "_4200000000");
        root.AddValue("partName", "Part");
        root.AddValue("pos", "0,0,0");
        root.AddValue("attPos", "0,0,0");
        root.AddValue("attPos0", "0,0,0");
        root.AddValue("rot", "0,0,0,1");
        root.AddValue("attRot", "0,0,0,1");
        root.AddValue("attRot0", "0,0,0,1");
        root.AddValue("mir", "1,1,1");
        root.AddValue("symMethod", "Radial");
        root.AddValue("autostrutMode", "Off");
        root.AddValue("rigidAttachment", "False");
        root.AddValue("istg", "0");
        root.AddValue("resPri", "0");
        root.AddValue("dstg", "0");
        root.AddValue("sidx", "-1");
        root.AddValue("sqor", "-1");
        root.AddValue("sepI", "0");
        root.AddValue("attm", "0");
        root.AddValue("sameVesselCollision", "False");
        root.AddValue("modCost", "0");
        root.AddValue("modMass", "0");
        root.AddValue("modSize", "0,0,0");
        root.AddNode("EVENTS");
        root.AddNode("ACTIONS");
        root.AddNode("PARTDATA");
        craft.AddNode(root);
        string path = Path.Combine(Root, name.Replace(' ', '_') + ".craft");
        craft.Save(path);

        ConfigNode keep = ShipConstruction.ShipConfig;
        ShipConstruct ship = ShipConstruction.LoadShip(path);
        ShipConstruction.ShipConfig = keep;
        if (ship == null || ship.parts.Count != 1) { W($"Couldn't build {name} from {path} ({ship?.parts.Count.ToString() ?? "null"} parts)"); return null; }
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
        foreach (ConfigNode m in modules) if (m.GetValue("name") == "ModuleRTAntenna") m.SetValue("IsRTActive", "True", true);
        tweak?.Invoke(part);
        var said = new List<string>();
        for (int i = 0; i < modules.Length; i++)
        {
            string mod = modules[i].GetValue("name");
            if (mod == "ModuleSPU") modules[i].SetValue("IsRTPowered", "True", true);
            if (mod != "ModuleRTAntenna") continue;
            var a = i < prefab.Count ? prefab[i] as RemoteTech.Modules.ModuleRTAntenna : null;
            if (a == null) { W($"{name}: module {i} isn't the part's antenna {i}"); continue; }
            bool on = modules[i].GetValue("IsRTActive") == "True";
            float omni = on ? a.Mode1OmniRange : a.Mode0OmniRange, dish = on ? a.Mode1DishRange : a.Mode0DishRange;
            modules[i].SetValue("IsRTPowered", "True", true);
            modules[i].SetValue("RTOmniRange", Math.Max(0f, omni).ToString("R", CultureInfo.InvariantCulture), true);
            modules[i].SetValue("RTDishRange", Math.Max(0f, dish).ToString("R", CultureInfo.InvariantCulture), true);
            if (a.DishAngle > 0f) modules[i].SetValue("RTDishCosAngle", Math.Cos(a.DishAngle / 2 * Math.PI / 180).ToString("R", CultureInfo.InvariantCulture), true);
            said.Add($"[{i}] {(on ? "on" : "off")} omni {Math.Max(0f, omni) / 1e6:0.###} Mm dish {Math.Max(0f, dish) / 1e6:0.###} Mm target {modules[i].GetValue("RTAntennaTarget")}");
        }
        ConfigNode vn = ProtoVessel.CreateVesselNode(name, VesselType.Probe, orbit, 0, new[] { part });
        ProtoVessel pv = HighLogic.CurrentGame.AddVessel(vn);
        W($"Spawned {name} ({partName}, {pv?.vesselRef?.id}; {modules.Length} modules): antennas " + string.Join("; ", said.ToArray()));
        return pv?.vesselRef;
    }

    // Relay modules in RouteTest.cfg order: 0 EXP omni, 1 stub omni, 2 dish.
    static Action<ConfigNode> Relay(bool expOn, Guid dishTarget) => p =>
    {
        ConfigNode[] ant = p.GetNodes("MODULE").Where(m => m.GetValue("name") == "ModuleRTAntenna").ToArray();
        if (!expOn) ant[0].SetValue("IsRTActive", "False", true);
        ant[2].SetValue("RTAntennaTarget", dishTarget.ToString(), true);
    };

    static Vessel Find(string name) => FlightGlobals.Vessels.FirstOrDefault(x => x.vesselName == name);

    static double Wrap(double d) { while (d > 180) d -= 360; while (d < -180) d += 360; return d; }

    string Where(Vessel v, CelestialBody k, double kscLon)
    {
        Vector3d pos = v.GetWorldPos3D();
        return $"{v.vesselName} lat {k.GetLatitude(pos):0.0}, KSC{Wrap(k.GetLongitude(pos) - kscLon):+0.0;-0.0}, {(pos - k.position).magnitude / 1000 - k.Radius / 1000:0} km up";
    }

    IEnumerator Run()
    {
        yield return new WaitForSeconds(3f);
        Check(DETweaks.AdditiveAntennas.Enabled && DETweaks.FastestRoute.Enabled, $"DETweaks patched Kerbalism: additive antennas {DETweaks.AdditiveAntennas.Enabled}, fastest route {DETweaks.FastestRoute.Enabled}");
        foreach (string p in new[] { "RouteProbe", "RouteProbeDish", "RouteRelay" })
        {
            AvailablePart ap = PartLoader.getPartInfoByName(p);
            string mods = ap == null ? "MISSING" : string.Join(", ", ap.partPrefab.Modules.Cast<PartModule>().Select(m => m.moduleName).ToArray());
            W($"Test part {p}: {mods}");
            Check(ap != null && !mods.Contains("ModuleRTAntennaPassive") && mods.Contains("ModuleRTAntenna"), $"test part {p} has test antennas and no passive one");
        }

        // ---- Sandbox save, RemoteTech as Phil plays it ----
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
        rts.Save();   // into saves/zz_FastRoute only, so a reload keeps Root
        var gs = RemoteTech.RTCore.Instance.Network.GroundStations;
        Guid ksc = gs.Keys.First();
        RemoteTech.ISatellite mc = gs.Values.First();
        W($"RemoteTech: range model {rts.RangeModelType}, multiple antenna multiplier {rts.MultipleAntennaMultiplier}, relay rule {rts.SignalRelayEnabled}, ignore line of sight {rts.IgnoreLineOfSight}, range multiplier {rts.RangeMultiplier}; ground stations {gs.Count}: {mc.Name} omni {mc.Antennas.Max(x => x.Omni) / 1e6:0.#} Mm (Phil's tracking station: 30 Mm)");
        W($"Kerbalism: antenna speed setting {TF}, sending power factor {KERBALISM.Settings.TransmitterActiveEcFactorRT}, strength exponent {Exp}, floor {KERBALISM.Settings.DataRateMinimumBitsPerSecond} bit/s");
        Check(rts.RangeModelType == RemoteTech.RangeModel.RangeModel.Root && rts.MultipleAntennaMultiplier == 0.5 && !rts.SignalRelayEnabled, "RemoteTech set as Phil plays it: Root range model, multiplier 0.5, relay rule off");

        // ---- The ring and the probes ----
        CelestialBody kerbin = FlightGlobals.GetHomeBody();
        double keo = Math.Pow(kerbin.gravParameter * Math.Pow(kerbin.rotationPeriod / (2 * Math.PI), 2), 1.0 / 3.0);
        double kscLon = kerbin.GetLongitude(mc.Position);
        double now = Planetarium.GetUniversalTime();
        W($"KSC {ksc} at longitude {kscLon:0.###}; keostationary orbit radius {keo / 1000:0} km");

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
        // Polar, 300 km up, crossing the equator northbound at KSC + lonFromKsc, `lead` seconds from now.
        const double lead = 100;
        Orbit Polar(double lonFromKsc)
        {
            double sma = kerbin.Radius + 300000, n = Math.Sqrt(kerbin.gravParameter / (sma * sma * sma));
            double mEp = -n * lead;
            mEp -= Math.Floor(mEp / (2 * Math.PI)) * 2 * Math.PI;
            double turn = 360.0 * lead / kerbin.rotationPeriod, lan = 0;
            for (int i = 0; i < 6; i++)
            {
                var o = new Orbit(90, 0, sma, lan, 0, mEp, now, kerbin);
                double lonThen = kerbin.GetLongitude(o.getPositionAtUT(now + lead)) - turn;
                lan += Wrap(kscLon + lonFromKsc - lonThen);
            }
            return new Orbit(90, 0, sma, lan, 0, mEp, now, kerbin);
        }

        Vessel ra = Spawn("zz Relay A", "RouteRelay", Keo(75), Relay(false, ksc));
        Vessel rd = Spawn("zz Relay D", "RouteRelay", Keo(-15), Relay(false, ksc));
        Vessel rb = Spawn("zz Relay B", "RouteRelay", Keo(165), Relay(true, ra.id));
        Vessel rc = Spawn("zz Relay C", "RouteRelay", Keo(-105), Relay(true, rd.id));
        Guid rcId = rc.id;
        Spawn("zz Probe", "RouteProbe", Polar(110));
        Spawn("zz Probe Dish", "RouteProbeDish", Polar(-55), p =>
        {
            foreach (ConfigNode m in p.GetNodes("MODULE").Where(m => m.GetValue("name") == "ModuleRTAntenna").Skip(1)) m.SetValue("RTAntennaTarget", rcId.ToString(), true);
        });
        GamePersistence.SaveGame("persistent", SaveName, SaveMode.OVERWRITE);

        // ---- Flight: the probe loaded, everything else far away and unloaded ----
        int idx = HighLogic.CurrentGame.flightState.protoVessels.FindIndex(p => p.vesselName == "zz Probe");
        FlightDriver.StartAndFocusVessel("persistent", idx);
        yield return Arrive(GameScenes.FLIGHT, 5f);
        float t0 = Time.realtimeSinceStartup;
        while ((FlightGlobals.ActiveVessel == null || FlightGlobals.ActiveVessel.packed) && Time.realtimeSinceStartup - t0 < 30) yield return new WaitForSeconds(0.5f);
        yield return new WaitForSeconds(10f);
        string[] names = { "zz Probe", "zz Probe Dish", "zz Relay A", "zz Relay B", "zz Relay C", "zz Relay D" };
        Vessel[] ships = names.Select(Find).ToArray();
        Check(ships.All(s => s != null), "all six test ships exist");
        if (ships.Any(s => s == null)) yield break;
        Vessel p1 = ships[0], p3 = ships[1];
        ra = ships[2]; rb = ships[3]; rc = ships[4]; rd = ships[5];
        Check(p1.loaded && !p3.loaded && !rb.loaded, "in flight the probe is loaded, the others unloaded");
        Check(RemoteTech.RTSettings.Instance.RangeModelType == RemoteTech.RangeModel.RangeModel.Root && RemoteTech.RTSettings.Instance.MultipleAntennaMultiplier == 0.5, "in flight RemoteTech still uses the Root range model, multiplier 0.5");
        foreach (Vessel s in ships) W("Where: " + Where(s, kerbin, kscLon));

        // ---- Before (DETweaks' route off) and after ----
        DETweaks.FastestRoute.Enabled = false;
        yield return new WaitForSeconds(6f);
        Reading b1 = Read(p1), b3 = Read(p3), bb = Read(rb), ba = Read(ra);
        foreach (Reading r in new[] { b1, b3, bb, ba }) W("Before (route off): " + r);
        // Worked out at the same moment as the readings: the probe moves about 2 km a second, and its slow hop to relay A
        // (little range to spare) changes speed by about 0.75% per km.
        Option sb1 = Shortest(AllRoutes(p1.id));
        double kerbalismWay = sb1 == null ? 0 : Math.Min(sb1.Rates[0], ba.Rate);
        yield return Window(p1, "kerbalism-window-before-probe");
        DETweaks.FastestRoute.Enabled = true;
        yield return new WaitForSeconds(6f);
        Reading a1 = Read(p1), a3 = Read(p3), ab = Read(rb), aa = Read(ra);
        foreach (Reading r in new[] { a1, a3, ab, aa }) W("After (route on): " + r);
        List<Option> all1 = AllRoutes(p1.id), all3 = AllRoutes(p3.id), allB = AllRoutes(rb.id), allA = AllRoutes(ra.id);
        Option f1 = Fastest(all1), s1 = Shortest(all1), f3 = Fastest(all3), s3 = Shortest(all3), fb = Fastest(allB), fa = Fastest(allA);
        foreach (Option o in all1.OrderByDescending(o => o.Bottleneck)) W("zz Probe can go: " + o.Text(p1.id));
        foreach (Option o in all3.OrderByDescending(o => o.Bottleneck)) W("zz Probe Dish can go: " + o.Text(p3.id));
        W("zz Relay B can go: " + string.Join(" / ", allB.Select(o => o.Text(rb.id)).ToArray()));

        // The probe: shortest via its slow nearest relay, fastest via the farther one.
        Guid[] c1 = RTApi.GetControlPath(p1.id);
        Check(c1 != null && c1.Length > 0 && c1[0] == ra.id && s1 != null && c1.SequenceEqual(s1.Nodes),
            $"set-up: RemoteTech's control route is the shortest, via the nearest relay A: {a1.Control}");
        Check(f1 != null && f1.Nodes[0] == rb.id, "set-up: the fastest route goes via the farther relay B: " + f1?.Text(p1.id));
        Check(SameRoute(a1, f1, out string why1), $"zz Probe: DETweaks' science route is the fastest ({a1.Science}) {why1}");
        Check(f1 != null && Near(a1.Rate, f1.Bottleneck, 0.01), $"zz Probe sends at the fast route's slowest hop: {a1.Rate * 1000:0.####} kB/s (expected {f1?.Bottleneck * 1000:0.####})");
        Check(Near(b1.Rate, kerbalismWay, 0.03), $"zz Probe before: Kerbalism's own speed over the shortest route {b1.Rate * 1000:0.####} kB/s (expected {kerbalismWay * 1000:0.####}: first hop, capped by relay A's own)");
        Check(a1.Rate > 5 * b1.Rate, $"zz Probe: before {b1.Rate * 1000:0.####} kB/s, after {a1.Rate * 1000:0.####} kB/s ({a1.Rate / Math.Max(b1.Rate, 1e-12):0.#}x)");
        Check(a1.Status == "indirect_link" && a1.Target == "zz Relay B" && f1 != null && Near(a1.Strength, f1.Strengths[0], 0.01),
            $"zz Probe's signal and 'via' follow the science route: {a1.Status} via '{a1.Target}', signal {a1.Strength:0.#####}");
        Check(Near(a1.SendEc, 0.1) && Near(b1.SendEc, 0.1), $"zz Probe's sending power is its one omni's either way: {b1.SendEc:0.#####} / {a1.SendEc:0.#####} EC/s");

        // The dish probe: its sending power follows the route.
        Guid[] c3 = RTApi.GetControlPath(p3.id);
        Check(c3 != null && c3.Length > 0 && c3[0] == rd.id && f3 != null && f3.Nodes[0] == rc.id,
            $"set-up: zz Probe Dish's control route via relay D ({a3.Control}), fastest via relay C ({f3?.Text(p3.id)})");
        Check(SameRoute(a3, f3, out string why3) && f3 != null && Near(a3.Rate, f3.Bottleneck, 0.01), $"zz Probe Dish: science route {a3.Science}, {a3.Rate * 1000:0.####} kB/s {why3}");
        Check(Near(b3.Base, 0.01 * TF) && Near(b3.SendEc, 0.1), $"zz Probe Dish before: the omni alone to relay D, base {b3.Base * 1000:0.###} kB/s, sending EC {b3.SendEc:0.#####}");
        Check(Near(a3.Base, 0.02 * TF) && Near(a3.SendEc, 0.3), $"zz Probe Dish after: omni + dish to relay C, base {a3.Base * 1000:0.###} kB/s, sending EC {a3.SendEc:0.#####} (10 + 20 EC per MB)");

        // Relays whose shortest route is also the fastest: nothing changes.
        Guid[] cb = RTApi.GetControlPath(rb.id);
        bool sameB = SameRoute(ab, fb, out string whyB);
        Check(sameB && cb != null && ab.Route.Select(h => h.To).SequenceEqual(cb), $"zz Relay B: science route = control route ({ab.Science}) {whyB}");
        Check(Near(ab.Rate, bb.Rate, 0.01), $"zz Relay B: same speed before and after: {bb.Rate * 1000:0.####} / {ab.Rate * 1000:0.####} kB/s");
        Check(aa.Status == "direct_link" && aa.Target.StartsWith("DSN:") && Near(aa.Rate, ba.Rate, 0.01) && SameRoute(aa, fa, out _),
            $"zz Relay A (direct to KSC): {aa.Status} via '{aa.Target}', {ba.Rate * 1000:0.####} / {aa.Rate * 1000:0.####} kB/s");

        // ---- Kerbalism's connection window ----
        int shown0 = DETweaks.FastestRoute.WindowsShown;
        List<string> w1 = WindowText(p1), wb = WindowText(rb);
        foreach (string l in w1) W("Window zz Probe: " + l);
        foreach (string l in wb) W("Window zz Relay B: " + l);
        Check(w1.Count > 0 && w1[0].StartsWith("[SCIENCE ROUTE (FASTEST)") && w1.Any(l => l == "[CONTROL ROUTE (SHORTEST)]")
            && f1 != null && c1 != null && w1.Count(l => l.Contains(" \\ ")) == f1.Nodes.Count + c1.Length && w1.Any(l => l.Contains("slowest hop")) && w1.Last().Contains("fastest route"),
            "zz Probe's window: the science route (with its slowest hop marked) above the control route, and the note");
        Check(wb.Count > 0 && wb[0].StartsWith("[SCIENCE AND CONTROL ROUTE") && !wb.Any(l => l.StartsWith("[CONTROL")) && wb.Last().Contains("same route"),
            "zz Relay B's window: one route, said to be the same");
        Check(DETweaks.FastestRoute.WindowsShown >= shown0 + 2, "DETweaks filled both windows");
        yield return Window(p1, "viewB-probe-two-routes");
        yield return Window(rb, "viewB-relay-same-route");
        yield return Window(p3, "viewB-dish-probe-two-routes");

        // ---- A relay out of power is routed around ----
        void SetEc(Vessel v, double amount)
        {
            foreach (ProtoPartSnapshot pp in v.protoVessel.protoPartSnapshots)
                foreach (ProtoPartResourceSnapshot r in pp.resources)
                    if (r.resourceName == "ElectricCharge") r.amount = amount;
        }
        bool RtPowered(Vessel v) { foreach (RemoteTech.ISatellite s in RemoteTech.RTCore.Instance.Network) if (s.Guid == v.id) return s.Powered; return false; }
        SetEc(rb, 0);
        W("Relay B's battery emptied (test only)");
        float tp = Time.realtimeSinceStartup;
        while (RtPowered(rb) && Time.realtimeSinceStartup - tp < 45) yield return new WaitForSeconds(1f);
        W($"Relay B powered in RemoteTech: {RtPowered(rb)} after {Time.realtimeSinceStartup - tp:0}s");
        if (!RtPowered(rb))
        {
            yield return new WaitForSeconds(4f);
            Reading o1 = Read(p1);
            Option fo = Fastest(AllRoutes(p1.id));
            W("Relay B out of power: " + o1);
            bool sameO = SameRoute(o1, fo, out string whyO, 0.03);
            Check(sameO && o1.Route.All(h => h.To != rb.id) && Near(o1.Rate, fo.Bottleneck, 0.03),
                $"relay B out of power: zz Probe's science route goes around it ({o1.Science}), {o1.Rate * 1000:0.####} kB/s (expected {fo?.Bottleneck * 1000:0.####}) {whyO}");
        }
        else Check(false, "set-up: relay B never read as out of power in RemoteTech");
        SetEc(rb, 1000000);
        tp = Time.realtimeSinceStartup;
        while (!RtPowered(rb) && Time.realtimeSinceStartup - tp < 45) yield return new WaitForSeconds(1f);
        yield return new WaitForSeconds(4f);
        Reading back = Read(p1);
        W("Relay B powered again: " + back);
        Check(back.Route != null && back.Route.Count > 0 && back.Route[0].To == rb.id, "relay B powered again: the science route goes through it again");

        // ---- An error during play keeps Kerbalism's own numbers, then the route returns ----
        const BindingFlags ps = BindingFlags.NonPublic | BindingFlags.Static;
        FieldInfo handle = typeof(DETweaks.FastestRoute).GetField("distanceTo", ps);
        int e0 = DETweaks.FastestRoute.Errors;
        Check(handle != null && e0 == 0, $"no route errors before the error test ({e0})");
        object saved = handle?.GetValue(null);
        handle?.SetValue(null, null);
        W("Test only: DETweaks' handle on RemoteTech's DistanceTo taken away");
        Reading during = null;
        float te = Time.realtimeSinceStartup;
        while (Time.realtimeSinceStartup - te < 20)
        {
            yield return new WaitForSeconds(1f);
            during = Read(p1);
            if (DETweaks.FastestRoute.Errors > e0 && during.Target == "zz Relay A") break;
        }
        W("During the error: " + during);
        Check(DETweaks.FastestRoute.Errors > e0 && during.Linked && during.Target == "zz Relay A" && during.Rate > 0 && during.Rate < a1.Rate / 5,
            $"during an error, Kerbalism's own numbers: via '{during.Target}', {during.Rate * 1000:0.####} kB/s ({DETweaks.FastestRoute.Errors - e0} errors counted)");
        List<string> wErr = null;
        try { wErr = WindowText(p1); } catch (Exception ex) { W("Window read during the error threw: " + ex.Message); }
        Check(wErr != null && wErr.Count > 0 && wErr[0] == "[" + KERBALISM.Local.ConnManager_CONTROLPATH + "]", "during an error, Kerbalism's own connection window: " + (wErr == null ? "none" : wErr[0]));
        handle?.SetValue(null, saved);
        W("Handle put back");
        Reading after = null;
        te = Time.realtimeSinceStartup;
        while (Time.realtimeSinceStartup - te < 20)
        {
            yield return new WaitForSeconds(1f);
            after = Read(p1);
            if (after.Target == "zz Relay B") break;
        }
        Option fAfter = Fastest(AllRoutes(p1.id));
        W("After the error: " + after);
        Check(after.Target == "zz Relay B" && fAfter != null && Near(after.Rate, fAfter.Bottleneck, 0.01), $"and the fastest route is back right after: {after.Rate * 1000:0.####} kB/s via '{after.Target}'");
        string[] first = detweaks.Where(l => l.Contains("Fastest route: an error")).ToArray();
        string[] counts = detweaks.Where(l => l.Contains("Fastest route:") && l.Contains("errors so far")).ToArray();
        int errs = DETweaks.FastestRoute.Errors, expectCounts = 0;
        for (long n = 10; n <= errs; n *= 10) expectCounts++;
        W($"Route errors counted: {errs}; first-error lines {first.Length}; count lines {counts.Length}");
        if (first.Length > 0) W("First error as logged: " + first[0].Substring(0, Math.Min(first[0].Length, 700)).Replace('\n', '|'));
        Check(first.Length == 1 && first[0].Contains("NullReferenceException") && counts.Length == expectCounts, "the first error is logged once with its stack, later ones only counted");

        // ---- Unloaded, at the Space Center ----
        GamePersistence.SaveGame("persistent", SaveName, SaveMode.OVERWRITE);
        HighLogic.LoadScene(GameScenes.SPACECENTER);
        yield return Arrive(GameScenes.SPACECENTER, 8f);
        p1 = Find("zz Probe"); p3 = Find("zz Probe Dish"); rb = Find("zz Relay B");
        foreach (Vessel s in names.Select(Find)) W("Where: " + Where(s, kerbin, kscLon));
        Reading u1 = null, u3 = null, ub = null;
        Option g1 = null, g3 = null, gb = null;
        float tu = Time.realtimeSinceStartup;
        while (Time.realtimeSinceStartup - tu < 40)
        {
            yield return new WaitForSeconds(2f);
            u1 = Read(p1); u3 = Read(p3); ub = Read(rb);
            g1 = Fastest(AllRoutes(p1.id)); g3 = Fastest(AllRoutes(p3.id)); gb = Fastest(AllRoutes(rb.id));
            if (g1 != null && g3 != null && Near(u1.Rate, g1.Bottleneck) && Near(u3.Rate, g3.Bottleneck)) break;
        }
        foreach (Reading r in new[] { u1, u3, ub }) W("Unloaded: " + r);
        Check(!u1.Loaded && !u3.Loaded, "all test ships unloaded at the Space Center");
        Check(SameRoute(u1, g1, out string whyU1) && Near(u1.Rate, g1.Bottleneck, 0.01), $"unloaded: zz Probe on the fastest route, {u1.Rate * 1000:0.####} kB/s (expected {g1?.Bottleneck * 1000:0.####}) {whyU1}");
        Check(SameRoute(u3, g3, out string whyU3) && Near(u3.Rate, g3.Bottleneck, 0.01), $"unloaded: zz Probe Dish on the fastest route, {u3.Rate * 1000:0.####} kB/s (expected {g3?.Bottleneck * 1000:0.####}) {whyU3}");
        Check(SameRoute(ub, gb, out string whyUB) && Near(ub.Rate, gb.Bottleneck, 0.01), $"unloaded: zz Relay B, {ub.Rate * 1000:0.####} kB/s {whyUB}");
        yield return Window(p1, "viewB-probe-at-space-center");
    }
}
