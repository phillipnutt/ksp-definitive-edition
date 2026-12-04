// NfeAntCheck: throwaway in-game check of the pack's Near Future antenna speeds (Compat/RemoteTech_NearFutureAntennas.cfg).
// Not a mod; installed only for a D: test run, with the test core part in NfeCheckTest.cfg. Does nothing unless
// <KSP>/NfeCheck/run.flag exists.
// One launch:
//   Loaded part configs: every Near Future antenna's send speed and power per MB match the table, its range and idle
//     power are unchanged, and only the parts meant to be hidden are hidden (NFE_CHECK { hide } in NfeCheckTest.cfg).
//   Sandbox save "zz_NfeAnt"; six ships parked in a keostationary orbit right above KSC, a few hundred metres apart, most
//   of them a test probe core with Near Future parts on its sides:
//     zz DR-1     one DR-1                 zz Two DR-1   two DR-1s
//     zz Feeds    the F-DA and F-RA feeds and an RFL-1 reflector (they stay in the parts list; the ship must load)
//     zz Old      one DR-1; if the saved game turns out to hold send values, its are set back to the old numbers
//     zz Fed DR-1 one DR-1 with its feed looking away from the core     zz Reflector  an RFL-2 on its own
//   Flown once (all six load together), the DR-1s aimed at KSC, then checked loaded: a DR-1 sends at its new speed
//   times signal strength, two add up (DETweaks), and sending costs the new power per MB. Then the RFL-2 is opened and
//   put in front of zz Fed DR-1's feed: the DR-1 must get Near Future's boosted range (13,000 + 0.9 x 20,000 km) and
//   still send at the new speed times strength.
//   Saved, then checked unloaded at the Space Center: the same numbers from the saved ships.
//   The saved game is searched for send values (RemoteTech's or Kerbalism's). If there are any, zz Old's are set to the
//   old numbers in the file, it's flown again, and it must still send at the new speed, loaded and unloaded.
// Output: <KSP>/NfeCheck/results.log and *.png. Ends with [NFE-CHECK-DONE] and quits KSP.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;
using RTApi = RemoteTech.API.API;
using RTAntenna = RemoteTech.Modules.ModuleRTAntenna;

[KSPAddon(KSPAddon.Startup.MainMenu, true)]
public class NfeAntCheck : MonoBehaviour
{
    const string SaveName = "zz_NfeAnt";
    const string DR1 = "nfex-antenna-static-mini-1";
    const string RFL2 = "nfex-antenna-reflector-side-2";   // RFL-2: RemoteTech's patch gives it 20,000 km of added range
    const double DR1Size = 0.0217, DR1Cost = 14.0;
    static string Root => Path.Combine(KSPUtil.ApplicationRootPath, "NfeCheck");
    StreamWriter log;
    int pass, fail;
    readonly List<string> errors = new List<string>();

    // Part, title, PacketSize (MB per 1 s), PacketResourceCost (EC per MB), then two values the patch must leave alone:
    // RemoteTech dish range (m) and idle EC/s, as main's ModuleManager.ConfigCache had them on 12-02.
    struct Ant { public string Part, Title; public double Size, Cost, Range, Idle; }
    static Ant A(string p, string t, double s, double c, double r, double i) => new Ant { Part = p, Title = t, Size = s, Cost = c, Range = r, Idle = i };
    static readonly Ant[] Table =
    {
        A("nfex-antenna-rover-2", "AX-5", 0.0012, 6.0, 90000, 0.002),
        A("nfex-antenna-feeder-direct-1", "F-DA", 0.0012, 6.0, 100000, 0.004),
        A("nfex-antenna-rover-1", "AX-4", 0.0012, 6.0, 200000, 0.006),
        A("nfex-antenna-feeder-relay-1", "F-RA", 0.0012, 6.0, 300000, 0.008),
        A("nfex-antenna-phased-single-1", "PH-1", 0.00195, 7.5, 1200000, 0.03),
        A("nfex-antenna-top-dish-1", "D-2", 0.00236, 8.0, 1600000, 0.15),
        A("nfex-antenna-relay-tiny-1", "RA-00-2", 0.00281, 8.7, 2000000, 0.18),
        A("nfex-antenna-phased-array-1", "RA-X1", 0.00297, 9.2, 2200000, 0.2),
        A("nfex-antenna-phased-single-2", "PH-2", 0.0162, 14.0, 8000000, 0.2),
        A(DR1, "DR-1", DR1Size, DR1Cost, 13000000, 0.2),
        A("nfex-antenna-phased-single-3", "PH-3", 0.0264, 14.0, 18000000, 0.5),
        A("nfex-antenna-rover-3", "AX-30", 0.049, 14.0, 50000000, 0.45),
        A("nfex-antenna-top-dish-2", "D-50", 0.0516, 14.4, 65000000, 0.8),
        A("nfex-antenna-deploy-wv3-1", "DR-3", 0.0523, 14.6, 70000000, 0.4),
        A("nfex-antenna-phased-array-3", "RA-X3", 0.335, 19.0, 20000000000, 1.25),
        A("nfex-antenna-phased-array-2", "RA-X2", 0.419, 19.8, 35000000000, 1.2),
        A("nfex-antenna-relay-tdrs-1", "RA-0-8", 0.513, 22.9, 75000000000, 0.85),
        A("nfex-antenna-relay-tdrs-2", "RA-5B", 0.722, 24.0, 200000000000, 1.7),
    };
    static readonly string[] HideList =
    {
        "nfex-antenna-feeder-direct-1", "nfex-antenna-feeder-relay-1", "nfex-antenna-reflector-giant-1", "nfex-antenna-reflector-huge-1",
        "nfex-antenna-reflector-large-1", "nfex-antenna-reflector-side-1", "nfex-antenna-reflector-side-2", "nfex-antenna-reflector-side-3",
    };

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
        W("Errors and exceptions logged during the check: " + errors.Count);
        foreach (string e in errors.Take(60)) W("  " + e);
        Check(errors.Count == 0, "no errors or exceptions during the check");
        W($"[NFE-CHECK-DONE] {pass} pass, {fail} fail");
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

    // ---- What Kerbalism and RemoteTech say about a ship (as in AddAntCheck) ----

    static readonly FieldInfo baseRateField = typeof(KERBALISM.CommHandlerRemoteTech).GetField("baseRate", BindingFlags.NonPublic | BindingFlags.Instance);
    static double TransmitFactor => KERBALISM.PreferencesScience.Instance?.transmitFactor ?? 1.0;

    class Reading
    {
        public string Name; public bool Loaded, RtKsc, Linked; public string Status, Target, Hop;
        public double Base, Rate, Strength, SendEc, Ec, EcIdle;
        public override string ToString() =>
            $"{Name}: {(Loaded ? "loaded" : "unloaded")}, RemoteTech link to KSC {RtKsc}, first hop '{Hop}'; Kerbalism {Status} to '{Target}', " +
            $"base {Base * 1000:0.###} kB/s, strength {Strength:0.####}, rate {Rate * 1000:0.####} kB/s, sending EC {SendEc:0.#####}/s (ec {Ec:0.#####}, idle {EcIdle:0.#####})";
    }

    Reading Read(Vessel v)
    {
        if (v == null) return new Reading { Name = "missing", Base = double.NaN };
        var r = new Reading { Name = v.vesselName, Loaded = v.loaded };
        try { r.RtKsc = RTApi.HasConnectionToKSC(v.id); Guid[] p = RTApi.GetControlPath(v.id); r.Hop = p != null && p.Length > 0 ? RTApi.GetName(p[0]) : "none"; } catch (Exception e) { r.Hop = "RemoteTech error " + e.Message; }
        KERBALISM.VesselData vd = KERBALISM.DB.KerbalismData(v);
        KERBALISM.ConnectionInfo c = vd?.Connection;
        if (c == null) return r;
        r.Linked = c.linked; r.Status = c.Status.ToString(); r.Target = c.target_name;
        r.Rate = c.rate; r.Strength = c.strength; r.Ec = c.ec; r.EcIdle = c.ec_idle;
        r.SendEc = (c.ec / KERBALISM.Settings.TransmitterActiveEcFactorRT) - c.ec_idle;
        object h = vd.CommHandler;
        r.Base = h is KERBALISM.CommHandlerRemoteTech && baseRateField != null ? (double)baseRateField.GetValue(h) : double.NaN;
        return r;
    }

    static bool Near(double a, double b, double tol = 0.01) => Math.Abs(a - b) <= tol * Math.Max(Math.Abs(b), 1e-9);

    IEnumerator Telemetry(Vessel v, string shot)
    {
        try { KERBALISM.UI.Open(p => KERBALISM.Telemetry.TelemetryPanel(p, v)); }
        catch (Exception e) { W("Couldn't open Kerbalism's telemetry window: " + e.Message); yield break; }
        yield return new WaitForSeconds(2f);
        yield return Shot(shot);
    }

    static Vessel Find(string name) => FlightGlobals.Vessels.FirstOrDefault(x => x.vesselName == name);

    static object Setting(string name)
    {
        object s = RemoteTech.RTSettings.Instance;
        const BindingFlags f = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        for (Type t = s?.GetType(); t != null; t = t.BaseType)
        {
            FieldInfo fi = t.GetField(name, f); if (fi != null) return fi.GetValue(s);
            PropertyInfo pi = t.GetProperty(name, f); if (pi != null) return pi.GetValue(s, null);
        }
        return "?";
    }

    // ---- Ships: a craft built from parts, turned into saved-ship data the way ContractConfigurator spawns ships ----

    const uint CoreId = 4200000000u;
    static readonly Vector3[] Spots = { new Vector3(0.5f, 0f, 0f), new Vector3(-0.5f, 0f, 0f), new Vector3(0f, 0f, 0.5f), new Vector3(0f, 0f, -0.5f) };

    static string V(Vector3 v) => string.Format(CultureInfo.InvariantCulture, "{0},{1},{2}", v.x, v.y, v.z);

    static ConfigNode PartNode(string partRef, Vector3 pos, int attm)
    {
        var n = new ConfigNode("PART");
        n.AddValue("part", partRef);
        n.AddValue("partName", "Part");
        n.AddValue("pos", V(pos));
        n.AddValue("attPos", "0,0,0");
        n.AddValue("attPos0", V(pos));
        n.AddValue("rot", "0,0,0,1");
        n.AddValue("attRot", "0,0,0,1");
        n.AddValue("attRot0", "0,0,0,1");
        n.AddValue("mir", "1,1,1");
        n.AddValue("symMethod", "Radial");
        n.AddValue("autostrutMode", "Off");
        n.AddValue("rigidAttachment", "False");
        n.AddValue("istg", "0");
        n.AddValue("resPri", "0");
        n.AddValue("dstg", "0");
        n.AddValue("sidx", "-1");
        n.AddValue("sqor", "-1");
        n.AddValue("sepI", "0");
        n.AddValue("attm", attm.ToString());
        n.AddValue("sameVesselCollision", "False");
        n.AddValue("modCost", "0");
        n.AddValue("modMass", "0");
        n.AddValue("modSize", "0,0,0");
        n.AddNode("EVENTS");
        n.AddNode("ACTIONS");
        n.AddNode("PARTDATA");
        return n;
    }

    // A Near Future antenna's feed direction in its own part's frame (the AntennaFeedVector transform's forward).
    static Vector3? FeedDir(Part prefab)
    {
        Transform t = prefab?.FindModelTransform("AntennaFeedVector");
        return t == null ? (Vector3?)null : prefab.transform.InverseTransformDirection(t.forward).normalized;
    }

    // rootName: the test core, or a single part flown on its own (no children). feedOut: each antenna sits on the side of
    // the core its feed points to, so the feed looks away from the ship (for the reflector check).
    Vessel Spawn(string name, string[] parts, CelestialBody body, double sma, double mEp, string rootName = "NfeTestCore", bool feedOut = false)
    {
        // The craft: the root, each part surface-attached to one of its sides.
        var craft = new ConfigNode();
        craft.AddValue("ship", name);
        craft.AddValue("version", "1.12.5");
        craft.AddValue("description", "NfeAntCheck test craft");
        craft.AddValue("type", "VAB");
        craft.AddValue("size", "1,1,1");
        string coreRef = rootName + "_" + CoreId;
        ConfigNode root = PartNode(coreRef, Vector3.zero, 0);
        var kids = new List<ConfigNode>();
        for (int i = 0; i < parts.Length; i++)
        {
            Part prefab = PartLoader.getPartInfoByName(parts[i])?.partPrefab;
            string r = parts[i] + "_" + (CoreId + 1 + (uint)i);
            root.AddValue("link", r);
            Vector3 spot = Spots[i];
            if (feedOut && FeedDir(prefab) is Vector3 fd) { spot = fd * 0.6f; W($"{name}: {parts[i]} feed points {fd}; placed at {spot}"); }
            ConfigNode c = PartNode(r, spot - (prefab?.srfAttachNode != null ? prefab.srfAttachNode.position : Vector3.zero), 1);
            c.AddValue("srfN", "srfAttach," + coreRef);
            kids.Add(c);
        }
        craft.AddNode(root);
        foreach (ConfigNode c in kids) craft.AddNode(c);
        string path = Path.Combine(Root, name.Replace(' ', '_') + ".craft");
        craft.Save(path);

        // ContractConfigurator's SpawnVessel: load the craft, snapshot its parts as a saved ship would have them, add it.
        ConfigNode keep = ShipConstruction.ShipConfig;
        ShipConstruct ship = ShipConstruction.LoadShip(path);
        ShipConstruction.ShipConfig = keep;
        if (ship == null || ship.parts.Count != parts.Length + 1) { W($"Couldn't build {name} from {path} ({ship?.parts.Count.ToString() ?? "null"} parts)"); return null; }
        uint missionId = (uint)Guid.NewGuid().GetHashCode();
        uint launchId = HighLogic.CurrentGame.launchID++;
        foreach (Part p in ship.parts)
        {
            p.flightID = ShipConstruction.GetUniqueFlightID(HighLogic.CurrentGame.flightState);
            p.missionID = missionId;
            p.launchID = launchId;
            p.flagURL = HighLogic.CurrentGame.flagURL;
            p.temperature = 1.0;
            p.UpdateOrgPosAndRot(ship.parts[0]);
        }
        var dummyProto = new ProtoVessel(new ConfigNode(), null);
        Vessel dummy = new GameObject().AddComponent<Vessel>();
        dummy.parts = ship.parts;
        dummyProto.vesselRef = dummy;
        foreach (Part p in ship.parts) { p.vessel = dummy; dummyProto.protoPartSnapshots.Add(new ProtoPartSnapshot(p, dummyProto)); }
        foreach (ProtoPartSnapshot s in dummyProto.protoPartSnapshots) s.storePartRefs();
        ConfigNode[] partNodes = dummyProto.protoPartSnapshots.Select(s => { var n = new ConfigNode("PART"); s.Save(n); return n; }).ToArray();
        foreach (Part p in ship.parts) Destroy(p.gameObject);
        Destroy(dummy.gameObject);

        // Every RemoteTech antenna switched on, as a player does before launch.
        foreach (ConfigNode pn in partNodes)
            foreach (ConfigNode m in pn.GetNodes("MODULE"))
                if (m.GetValue("name") == "ModuleRTAntenna") m.SetValue("IsRTActive", "True", true);
        var orbit = new Orbit(0, 0, sma, 0, 0, mEp, Planetarium.GetUniversalTime(), body);
        ProtoVessel pv = HighLogic.CurrentGame.AddVessel(ProtoVessel.CreateVesselNode(name, VesselType.Probe, orbit, 0, partNodes));
        W($"Spawned {name}: {string.Join(", ", partNodes.Select(n => n.GetValue("name")).ToArray())} ({pv?.vesselRef?.id})");
        return pv?.vesselRef;
    }

    IEnumerable<RTAntenna> DR1s(Vessel v) => v == null ? Enumerable.Empty<RTAntenna>() :
        v.parts.Where(p => p.partInfo.name == DR1).SelectMany(p => p.Modules.OfType<RTAntenna>());

    // Every value in a saved node whose name holds one of the words, as "path/name = value".
    static void Scan(ConfigNode n, string path, string[] words, List<KeyValuePair<string, ConfigNode.Value>> found)
    {
        foreach (ConfigNode.Value v in n.values)
            if (words.Any(w => v.name.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0)) found.Add(new KeyValuePair<string, ConfigNode.Value>(path, v));
        foreach (ConfigNode c in n.nodes) Scan(c, path + "/" + c.name + (c.HasValue("name") ? "[" + c.GetValue("name") + "]" : ""), words, found);
    }

    IEnumerator Run()
    {
        yield return new WaitForSeconds(3f);
        W("DETweaks additive antennas patched and on: " + DETweaks.AdditiveAntennas.Enabled);
        Check(DETweaks.AdditiveAntennas.Enabled, "DETweaks found Kerbalism and RemoteTech and patched Kerbalism");

        // ---- 1. Loaded part configs ----
        bool hide = false;
        foreach (ConfigNode n in GameDatabase.Instance.GetConfigNodes("NFE_CHECK")) n.TryGetValue("hide", ref hide);
        int good = 0;
        foreach (Ant a in Table)
        {
            AvailablePart ap = PartLoader.getPartInfoByName(a.Part);
            RTAntenna m = ap?.partPrefab?.Modules.GetModule<RTAntenna>();
            if (m == null) { W($"{a.Title} ({a.Part}): {(ap == null ? "part not loaded" : "no ModuleRTAntenna")}"); continue; }
            bool ok = Near(m.RTPacketSize, a.Size, 1e-4) && Near(m.RTPacketInterval, 1.0, 1e-6) && Near(m.RTPacketResourceCost, a.Cost, 1e-4)
                && Near(m.Mode1DishRange, a.Range, 1e-4) && Near(m.EnergyCost, a.Idle, 1e-4);
            if (ok) good++;
            W($"{(ok ? "  " : "X ")}{a.Title,-8} {a.Part}: PacketSize {m.RTPacketSize.ToString(CultureInfo.InvariantCulture)} (want {a.Size}), interval {m.RTPacketInterval}, " +
              $"EC per MB {m.RTPacketResourceCost.ToString(CultureInfo.InvariantCulture)} (want {a.Cost}); dish range {m.Mode1DishRange:0} m (as before {a.Range:0}), idle {m.EnergyCost} EC/s (as before {a.Idle})");
        }
        Check(good == Table.Length, $"every Near Future antenna has its new send speed and power per MB, range and idle power as before ({good} of {Table.Length})");
        bool Hidden(AvailablePart ap) => ap.category == PartCategories.none || ap.TechHidden;
        AvailablePart[] nfe = PartLoader.LoadedPartsList.Where(p => p.name.StartsWith("nfex-antenna")).ToArray();
        string[] hidden = nfe.Where(Hidden).Select(p => p.name).OrderBy(x => x).ToArray();
        W($"Near Future antenna parts: {nfe.Length}; hidden from the editor (category none or TechHidden): {(hidden.Length == 0 ? "none" : string.Join(", ", hidden))}");
        foreach (string h in HideList) { AvailablePart ap = PartLoader.getPartInfoByName(h); W($"  {h}: {(ap == null ? "not loaded" : $"category {ap.category}, TechHidden {ap.TechHidden}")}"); }
        if (hide)
            Check(hidden.SequenceEqual(HideList.OrderBy(x => x)) && HideList.All(h => { AvailablePart ap = PartLoader.getPartInfoByName(h); return ap != null && ap.category == PartCategories.none && ap.TechHidden; }),
                "exactly the 6 reflectors and 2 feeds are hidden from the editor, and nothing else");
        else
            Check(nfe.Length == 24 && hidden.Length == 0, $"none of the 24 Near Future antenna parts is hidden (no hiding asked for): {nfe.Length} loaded, {hidden.Length} hidden");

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

        W($"RemoteTech settings: range model {Setting("RangeModelType")}, multiple antenna multiplier {Setting("MultipleAntennaMultiplier")}, range multiplier {Setting("RangeMultiplier")}");
        W($"Kerbalism: antenna speed setting {TransmitFactor}, sending power factor {KERBALISM.Settings.TransmitterActiveEcFactorRT}, idle factor {KERBALISM.Settings.TransmitterPassiveEcFactorRT}, strength exponent {KERBALISM.Sim.DataRateDampingExponentRT}");

        // Keostationary, straight above KSC (as in AddAntCheck).
        CelestialBody kerbin = FlightGlobals.GetHomeBody();
        double sma = Math.Pow(kerbin.gravParameter * Math.Pow(kerbin.rotationPeriod / (2 * Math.PI), 2), 1.0 / 3.0);
        double kscLon = -74.5575;
        Guid ksc = Guid.Empty;
        try
        {
            var gs = RemoteTech.RTCore.Instance?.Network?.GroundStations;
            if (gs != null && gs.Count > 0) { ksc = gs.Keys.First(); kscLon = kerbin.GetLongitude(gs.Values.First().Position); }
        }
        catch (Exception e) { W("RemoteTech ground station not read: " + e.Message); }
        W($"KSC ground station {ksc}, longitude {kscLon:0.###}; keostationary orbit radius {sma / 1000:0} km");
        double mEp0 = 0;
        for (int i = 0; i < 4; i++)
        {
            var o = new Orbit(0, 0, sma, 0, 0, mEp0, Planetarium.GetUniversalTime(), kerbin);
            double lon = kerbin.GetLongitude(o.getPositionAtUT(Planetarium.GetUniversalTime()));
            double d = kscLon - lon; while (d > 180) d -= 360; while (d < -180) d += 360;
            mEp0 += d * Math.PI / 180;
        }
        string[] feeds = { "nfex-antenna-feeder-direct-1", "nfex-antenna-feeder-relay-1", "nfex-antenna-reflector-side-1" };
        Spawn("zz Reflector", new string[0], kerbin, sma, mEp0 - 700 / sma, RFL2);   // 100 m from zz Fed DR-1: close enough to unpack with it
        Spawn("zz Fed DR-1", new[] { DR1 }, kerbin, sma, mEp0 - 600 / sma, feedOut: true);
        Spawn("zz Old", new[] { DR1 }, kerbin, sma, mEp0 - 300 / sma);
        Spawn("zz DR-1", new[] { DR1 }, kerbin, sma, mEp0);
        Spawn("zz Two DR-1", new[] { DR1, DR1 }, kerbin, sma, mEp0 + 300 / sma);
        Spawn("zz Feeds", feeds, kerbin, sma, mEp0 + 600 / sma);
        GamePersistence.SaveGame("persistent", SaveName, SaveMode.OVERWRITE);
        string[] names = { "zz Reflector", "zz Fed DR-1", "zz Old", "zz DR-1", "zz Two DR-1", "zz Feeds" };
        Check(names.All(n => HighLogic.CurrentGame.flightState.protoVessels.Any(p => p.vesselName == n)), "all six test ships made and saved");

        // ---- 2. Flown once: all six load together ----
        int idx = HighLogic.CurrentGame.flightState.protoVessels.FindIndex(p => p.vesselName == "zz DR-1");
        FlightDriver.StartAndFocusVessel("persistent", idx);
        yield return Arrive(GameScenes.FLIGHT, 5f);
        float t0 = Time.realtimeSinceStartup;
        while ((FlightGlobals.ActiveVessel == null || FlightGlobals.ActiveVessel.packed) && Time.realtimeSinceStartup - t0 < 30) yield return new WaitForSeconds(0.5f);
        Check(names.All(n => Find(n)?.loaded == true), "all six test ships loaded in flight: " + string.Join(", ", names.Select(n => n + " " + (Find(n)?.loaded.ToString() ?? "missing")).ToArray()));
        Vessel one = Find("zz DR-1"), two = Find("zz Two DR-1"), old = Find("zz Old"), fv = Find("zz Feeds"), fed = Find("zz Fed DR-1"), rv = Find("zz Reflector");
        if (one == null || two == null || old == null || fv == null || fed == null || rv == null) yield break;
        W($"zz DR-1 is {Vector3d.Distance(one.GetWorldPos3D(), kerbin.position) / 1000 - kerbin.Radius / 1000:0} km up at longitude {kerbin.GetLongitude(one.GetWorldPos3D()):0.###}");
        foreach (Vessel v in new[] { one, two, old, fed }) foreach (RTAntenna m in DR1s(v)) m.Target = ksc;
        W("DR-1s aimed at KSC: " + string.Join(", ", new[] { one, two, old, fed }.Select(v => v.vesselName + " " + DR1s(v).Count() + " (" + string.Join("/", DR1s(v).Select(m => m.Target.ToString().Substring(0, 8)).ToArray()) + ")").ToArray()));
        yield return new WaitForSeconds(8f);

        // The DR-1s on the ships carry the new values.
        RTAntenna[] all = new[] { one, two, old, fed }.SelectMany(DR1s).ToArray();
        W("DR-1 modules in flight: " + string.Join("; ", all.Select(m => $"{m.vessel.vesselName}: PacketSize {m.RTPacketSize.ToString(CultureInfo.InvariantCulture)}, interval {m.RTPacketInterval}, EC per MB {m.RTPacketResourceCost}, dish {m.Mode1DishRange:0} m, active {m.IsRTActive}, powered {m.IsRTPowered}").ToArray()));
        Check(all.Length == 5 && all.All(m => Near(m.RTPacketSize, DR1Size, 1e-4) && Near(m.RTPacketInterval, 1.0, 1e-6) && Near(m.RTPacketResourceCost, DR1Cost, 1e-4)),
            $"the {all.Length} DR-1s flying carry the new numbers: 21.7 kB/s, 14 EC per MB");

        double tf = TransmitFactor;
        Reading r1 = Read(one), r2 = Read(two), ro = Read(old);
        foreach (Reading r in new[] { r1, r2, ro }) W("Loaded: " + r);
        Check(r1.Linked && r1.RtKsc && Near(r1.Base, DR1Size * tf), $"a DR-1 aimed at KSC sends at its new speed: base {r1.Base * 1000:0.###} kB/s = 21.7 x Kerbalism's antenna speed setting {tf}");
        Check(r1.Strength > 0 && Near(r1.Rate, r1.Base * r1.Strength), $"times signal strength: rate {r1.Rate * 1000:0.####} kB/s = {r1.Base * 1000:0.###} x {r1.Strength:0.####}");
        Check(Near(r1.SendEc, DR1Size * DR1Cost), $"sending costs the new 14 EC per MB: {r1.SendEc:0.#####} EC/s");
        Check(r2.Linked && Near(r2.Base, 2 * DR1Size * tf) && Near(r2.Rate, 2 * r1.Rate, 0.02) && Near(r2.SendEc, 2 * DR1Size * DR1Cost),
            $"two DR-1s add up: base {r2.Base * 1000:0.###} kB/s, rate {r2.Rate * 1000:0.####} vs one's {r1.Rate * 1000:0.####}, sending EC {r2.SendEc:0.#####}/s");
        Check(ro.Linked && Near(ro.Base, DR1Size * tf), $"zz Old sends at the new speed too: base {ro.Base * 1000:0.###} kB/s");
        yield return Telemetry(one, "flight-telemetry-one-dr1");
        yield return Telemetry(two, "flight-telemetry-two-dr1");

        DETweaks.AdditiveAntennas.Enabled = false;
        yield return new WaitForSeconds(6f);
        Reading off2 = Read(two);
        W("DETweaks switched off: " + off2);
        Check(Near(off2.Base, DR1Size * tf), $"with DETweaks switched off, Kerbalism's own number for zz Two DR-1 is one DR-1's new speed: base {off2.Base * 1000:0.###} kB/s");
        DETweaks.AdditiveAntennas.Enabled = true;
        yield return new WaitForSeconds(6f);
        Check(Near(Read(two).Base, 2 * DR1Size * tf), "back on: two DR-1s add up again");

        // The feeds-and-reflector ship (parts Phil keeps in the parts list) loaded whole. Then, for the record only: the reflector
        // opened, what NFE's feeds report (whether a feed's line happens to hit it depends on how the test parts sit).
        string[] fvParts = fv.parts.Select(p => p.partInfo.name).ToArray();
        W("zz Feeds parts: " + string.Join(", ", fvParts));
        Check(fv.loaded && fvParts.Length == 4 && feeds.All(fvParts.Contains), "a ship carrying the F-DA, the F-RA and an RFL-1 reflector loads with all its parts");
        foreach (PartModule m in fv.parts.SelectMany(p => p.Modules.Cast<PartModule>()).Where(m => m.moduleName == "ModuleDeployableReflector"))
            try { (m as ModuleDeployablePart)?.Extend(); W("RFL-1 opening"); } catch (Exception e) { W("RFL-1 didn't open: " + e.Message); }
        yield return new WaitForSeconds(6f);
        foreach (Part p in fv.parts)
        {
            PartModule feed = p.Modules.Cast<PartModule>().FirstOrDefault(m => m.moduleName == "ModuleAntennaFeed");
            PartModule refl = p.Modules.Cast<PartModule>().FirstOrDefault(m => m.moduleName == "ModuleDeployableReflector");
            RTAntenna rt = p.Modules.OfType<RTAntenna>().FirstOrDefault();
            if (feed != null) W($"  {p.partInfo.title}: dish range {rt?.Mode1DishRange:0} m, feed status '{feed.Fields.GetValue("StatusString")}', target '{feed.Fields.GetValue("TargetString")}'");
            if (refl != null) W($"  {p.partInfo.title}: {(refl as ModuleDeployablePart)?.deployState}");
        }

        // ---- Reflector: a DR-1 whose feed looks into an opened RFL-2 gets RemoteTech range from it (Near Future's own code)
        // and still sends at the new speed. zz Fed DR-1's DR-1 sits on the side of its core that its feed points to; the
        // RFL-2 flies on its own 100 m away. With zz Fed DR-1 the active ship (so both unpack), the RFL-2 is opened, turned
        // to face the feed with each of its sides in turn and moved onto the feed's line, until Near Future's feed reports it.
        Part fedPart = fed.parts.FirstOrDefault(p => p.partInfo.name == DR1);
        RTAntenna fedAnt = fedPart?.Modules.OfType<RTAntenna>().FirstOrDefault();
        PartModule fedFeed = fedPart?.Modules.Cast<PartModule>().FirstOrDefault(m => m.moduleName == "ModuleAntennaFeed");
        Transform feedT = fedPart?.FindModelTransform("AntennaFeedVector");
        Part rp = rv.rootPart;
        var rfl = rp?.Modules.Cast<PartModule>().FirstOrDefault(m => m.moduleName == "ModuleDeployableReflector") as ModuleDeployablePart;
        const double baseRange = 13000000, boosted = 13000000 + 0.9 * 20000000;
        if (fedAnt == null || fedFeed == null || feedT == null || rfl == null || fedPart.Rigidbody == null)
            Check(false, $"reflector check set up (DR-1 {fedAnt != null}, feed {fedFeed != null}, feed transform {feedT != null}, RFL-2 {rfl != null})");
        else
        {
            FlightGlobals.SetActiveVessel(fed);
            float ta = Time.realtimeSinceStartup;
            while ((fed.packed || rv.packed) && Time.realtimeSinceStartup - ta < 30) yield return new WaitForSeconds(0.5f);
            W($"zz Fed DR-1 active; zz Fed DR-1 packed {fed.packed}, zz Reflector packed {rv.packed}, {Vector3.Distance(fed.transform.position, rv.transform.position):0} m apart");
            yield return new WaitForSeconds(3f);
            Reading before = Read(fed);
            W($"zz Fed DR-1 before the reflector: dish {fedAnt.Mode1DishRange:0} m (RemoteTech's live range {fedAnt.Dish:0} m); {before}");
            rfl.Extend();
            float te = Time.realtimeSinceStartup;
            while (rfl.deployState != ModuleDeployablePart.DeployState.EXTENDED && Time.realtimeSinceStartup - te < 30) yield return new WaitForSeconds(0.5f);
            Collider target = (rfl.GetType().GetField("dishColliders")?.GetValue(rfl) as IList)?.Cast<Collider>().FirstOrDefault(c => c != null);
            W($"RFL-2 {rfl.deployState} after {Time.realtimeSinceStartup - te:0.#}s; its target collider '{target?.name ?? "none"}'");
            bool hit = false;
            Vector3[] sides = { Vector3.up, Vector3.down, Vector3.forward, Vector3.back, Vector3.right, Vector3.left };
            foreach (float dist in new[] { 6f, 10f })
            {
                foreach (Vector3 side in sides)
                {
                    if (target == null || rv.packed) break;
                    Vector3 dir = feedT.forward.normalized;
                    rv.SetRotation(Quaternion.FromToRotation(rp.transform.TransformDirection(side), -dir) * rp.transform.rotation);
                    yield return new WaitForFixedUpdate();
                    rv.SetPosition(rp.transform.position + (feedT.position + dir * dist - target.bounds.center));
                    foreach (Part p in rv.parts) if (p.Rigidbody != null) { p.Rigidbody.velocity = fedPart.Rigidbody.velocity; p.Rigidbody.angularVelocity = Vector3.zero; }
                    yield return new WaitForSeconds(0.6f);
                    hit = fedAnt.Mode1DishRange > baseRange * 1.5;
                    W($"  RFL-2 side {side} toward the feed, {dist} m out: DR-1 dish {fedAnt.Mode1DishRange:0} m, feed says '{fedFeed.Fields.GetValue("StatusString")}' '{fedFeed.Fields.GetValue("TargetString")}'");
                    if (hit) break;
                }
                if (hit) break;
            }
            yield return new WaitForSeconds(6f);
            Reading after = Read(fed);
            W($"zz Fed DR-1 with the reflector: dish {fedAnt.Mode1DishRange:0} m (RemoteTech's live range {fedAnt.Dish:0} m); {after}");
            Check(hit && Near(fedAnt.Mode1DishRange, boosted, 1e-3) && Near(fedAnt.Dish, boosted, 1e-3),
                $"a DR-1 aimed into an opened RFL-2 gets the boosted range: {fedAnt.Mode1DishRange / 1000:0} km (13,000 + 0.9 x 20,000 = 31,000), and RemoteTech uses {fedAnt.Dish / 1000:0} km");
            Check(after.Linked && Near(after.Base, DR1Size * tf) && Near(after.Rate, after.Base * after.Strength),
                $"and keeps the new speed: base {after.Base * 1000:0.###} kB/s, rate {after.Rate * 1000:0.####} kB/s = base x strength {after.Strength:0.####} (strength before the reflector {before.Strength:0.####})");
            yield return Shot("flight-dr1-into-rfl2");
            yield return Telemetry(fed, "flight-telemetry-dr1-into-rfl2");
        }

        // ---- Unloaded, at the Space Center ----
        GamePersistence.SaveGame("persistent", SaveName, SaveMode.OVERWRITE);
        HighLogic.LoadScene(GameScenes.SPACECENTER);
        yield return Arrive(GameScenes.SPACECENTER, 6f);
        Reading u1 = null, u2 = null, uo = null;
        float tu = Time.realtimeSinceStartup;
        while (Time.realtimeSinceStartup - tu < 40)
        {
            yield return new WaitForSeconds(2f);
            u1 = Read(Find("zz DR-1")); u2 = Read(Find("zz Two DR-1")); uo = Read(Find("zz Old"));
            if (Near(u1.Base, DR1Size * tf) && Near(u2.Base, 2 * DR1Size * tf) && Near(uo.Base, DR1Size * tf) && u1.Rate > 0 && u2.Rate > 0) break;
        }
        foreach (Reading r in new[] { u1, u2, uo }) W("Unloaded: " + r);
        Check(!u1.Loaded && !u2.Loaded && !uo.Loaded, "the test ships are unloaded at the Space Center");
        Check(u1.Linked && Near(u1.Base, DR1Size * tf) && Near(u1.Rate, u1.Base * u1.Strength) && Near(u1.SendEc, DR1Size * DR1Cost),
            $"unloaded: a DR-1 sends at its new speed times strength: base {u1.Base * 1000:0.###}, rate {u1.Rate * 1000:0.####} kB/s (strength {u1.Strength:0.####}), sending EC {u1.SendEc:0.#####}/s");
        Check(Near(u2.Base, 2 * DR1Size * tf) && Near(u2.Rate, 2 * u1.Rate, 0.02), $"unloaded: two DR-1s add up: base {u2.Base * 1000:0.###}, rate {u2.Rate * 1000:0.####} kB/s");
        Check(Near(uo.Base, DR1Size * tf), $"unloaded: zz Old at the new speed: base {uo.Base * 1000:0.###} kB/s");
        ProtoVessel fpv = HighLogic.CurrentGame.flightState.protoVessels.FirstOrDefault(p => p.vesselName == "zz Feeds");
        Check(fpv != null && fpv.protoPartSnapshots.Count == 4, $"the feeds-and-reflector ship is still in the save with its {fpv?.protoPartSnapshots.Count} parts");
        ProtoPartModuleSnapshot fedSaved = HighLogic.CurrentGame.flightState.protoVessels.FirstOrDefault(p => p.vesselName == "zz Fed DR-1")?
            .protoPartSnapshots.FirstOrDefault(p => p.partName == DR1)?.modules.FirstOrDefault(m => m.moduleName == "ModuleRTAntenna");
        W($"For the record, zz Fed DR-1 unloaded: saved RTDishRange {fedSaved?.moduleValues?.GetValue("RTDishRange")}; {Read(Find("zz Fed DR-1"))}");
        yield return Shot("ksc-unloaded");

        // ---- 3. Does the saved game keep send values? ----
        GamePersistence.SaveGame("persistent", SaveName, SaveMode.OVERWRITE);
        string sfs = Path.Combine(KSPUtil.ApplicationRootPath, "saves", SaveName, "persistent.sfs");
        ConfigNode root = ConfigNode.Load(sfs);
        ConfigNode game = root?.GetNode("GAME");
        ConfigNode[] vessels = game?.GetNode("FLIGHTSTATE")?.GetNodes("VESSEL") ?? new ConfigNode[0];
        ConfigNode savedOne = vessels.FirstOrDefault(n => n.GetValue("name") == "zz DR-1");
        ConfigNode savedOld = vessels.FirstOrDefault(n => n.GetValue("name") == "zz Old");
        if (savedOne == null || savedOld == null) { Check(false, "the test ships found in the saved file " + sfs); yield break; }
        ConfigNode dr1Part = savedOne.GetNodes("PART").FirstOrDefault(p => p.GetValue("name") == DR1);
        W("Saved DR-1 part's modules: " + string.Join(", ", (dr1Part?.GetNodes("MODULE") ?? new ConfigNode[0]).Select(m => m.GetValue("name")).ToArray()));
        ConfigNode rtSaved = dr1Part?.GetNodes("MODULE").FirstOrDefault(m => m.GetValue("name") == "ModuleRTAntenna");
        if (rtSaved != null) W("Saved ModuleRTAntenna: " + string.Join(", ", rtSaved.values.Cast<ConfigNode.Value>().Select(v => v.name + " = " + v.value).ToArray()) + "; nodes: " + string.Join(", ", rtSaved.nodes.Cast<ConfigNode>().Select(n => n.name).ToArray()));
        var found = new List<KeyValuePair<string, ConfigNode.Value>>();
        string[] words = { "packet" };
        Scan(savedOne, "zz DR-1", words, found);
        var kerb = new List<KeyValuePair<string, ConfigNode.Value>>();
        foreach (ConfigNode sc in game.GetNodes("SCENARIO").Where(s => (s.GetValue("name") ?? "").IndexOf("Kerbalism", StringComparison.OrdinalIgnoreCase) >= 0))
            Scan(sc, "SCENARIO[" + sc.GetValue("name") + "]", new[] { "packet", "datarate", "data_rate", "baserate" }, kerb);
        W($"Send values in the saved ship zz DR-1: {found.Count}");
        foreach (var f in found.Take(30)) W($"  {f.Key}/{f.Value.name} = {f.Value.value}");
        W($"Send-like values in Kerbalism's saved data: {kerb.Count}");
        foreach (var f in kerb.Take(30)) W($"  {f.Key}/{f.Value.name} = {f.Value.value}");

        if (found.Count == 0 && kerb.Count == 0)
        {
            Check(true, "the saved game keeps no send values (neither RemoteTech nor Kerbalism): a ship already flying reads them from the part's config, so it gets the new numbers");
            W("Nothing to set back in zz Old: no ship can carry the old numbers in its save.");
            yield break;
        }

        // Some are kept: set zz Old's back to the old placeholder numbers in the file, fly it, and see what it sends.
        var oldVals = new List<KeyValuePair<string, ConfigNode.Value>>();
        Scan(savedOld, "zz Old", words, oldVals);
        foreach (var f in oldVals)
        {
            string n = f.Value.name.ToLowerInvariant();
            f.Value.value = n.Contains("interval") ? "1" : n.Contains("cost") ? "15" : n.Contains("size") ? "0.05" : f.Value.value;
            W($"  set back: {f.Key}/{f.Value.name} = {f.Value.value}");
        }
        root.Save(sfs);
        int oldIdx = Array.IndexOf(vessels, savedOld);
        FlightDriver.StartAndFocusVessel("persistent", oldIdx);
        yield return Arrive(GameScenes.FLIGHT, 5f);
        t0 = Time.realtimeSinceStartup;
        while ((FlightGlobals.ActiveVessel == null || FlightGlobals.ActiveVessel.packed) && Time.realtimeSinceStartup - t0 < 30) yield return new WaitForSeconds(0.5f);
        yield return new WaitForSeconds(8f);
        Vessel ov = Find("zz Old");
        RTAntenna om = DR1s(ov).FirstOrDefault();
        Reading lo = Read(ov);
        W($"zz Old after its save was set back: module PacketSize {om?.RTPacketSize.ToString(CultureInfo.InvariantCulture)}, EC per MB {om?.RTPacketResourceCost}; {lo}");
        Check(om != null && Near(om.RTPacketSize, DR1Size, 1e-4) && Near(lo.Base, DR1Size * tf), $"a ship saved with the old numbers still sends at the new speed, loaded: base {lo.Base * 1000:0.###} kB/s");
        GamePersistence.SaveGame("persistent", SaveName, SaveMode.OVERWRITE);
        HighLogic.LoadScene(GameScenes.SPACECENTER);
        yield return Arrive(GameScenes.SPACECENTER, 6f);
        Reading ul = null;
        tu = Time.realtimeSinceStartup;
        while (Time.realtimeSinceStartup - tu < 40) { yield return new WaitForSeconds(2f); ul = Read(Find("zz Old")); if (Near(ul.Base, DR1Size * tf) && ul.Rate > 0) break; }
        W("Unloaded: " + ul);
        Check(Near(ul.Base, DR1Size * tf), $"and unloaded: base {ul.Base * 1000:0.###} kB/s");
    }
}
