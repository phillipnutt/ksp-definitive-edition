// ScanPowerCheck: throwaway in-game check of DETweaks' ScannerPower (at high warp, Kerbalism no longer switches a
// well-powered SCANsat scanner off and on). Not a mod; installed only for a D: test run, with the test parts in
// ScanPowerTest.cfg. Does nothing unless <KSP>/ScanPower/run.flag exists.
// One launch, sandbox save "zz_ScanPower", two ships in an 800 km Kerbin orbit on opposite sides, each a test core with a
// 1,000 charge battery and an MS-1 Multispectral Scanner (0.75 charge/s), drives unlimited (so no pauses for space):
//   "zz Powered": its core also makes 4 charge/s (Kerbalism's radioisotope process), far more than it uses.
//   "zz Starved": no power at all.
// Each step counts Kerbalism's scanner notes per ship, and Kerbalism's warp stops.
//   Flight, zz Powered flown, 100,000x:  e. DETweaks off: "disabled" and "resumed" over and over (Phil's bug).
//                                        f. DETweaks on: scanning the whole time, no notes.
//   Space Center, both unloaded, 100,000x:
//                                        a. DETweaks off, zz Powered scanning: the flicker again, and no warp stop from it.
//                                        b. DETweaks on: scanning the whole time, no notes, batteries up.
//                                        c. DETweaks on, zz Starved scanning: its batteries run dry, then one "disabled"
//                                           note and the scanner stays off.
//                                        d. One 100 s background step of zz Starved, DETweaks off and on: the same charge
//                                           is used (DETweaks charges the scanner exactly as Kerbalism does).
// Output: <KSP>/ScanPower/results.log and *.png. Ends with [SCAN-POWER-DONE] and quits KSP.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using KERBALISM;

[KSPAddon(KSPAddon.Startup.MainMenu, true)]
public class ScanPowerCheck : MonoBehaviour
{
    const string SaveName = "zz_ScanPower", Powered = "zz Powered", Starved = "zz Starved";
    const string MS1 = "scansat-multi-modis-1";
    const double Altitude = 800000;
    static string Root => Path.Combine(KSPUtil.ApplicationRootPath, "ScanPower");
    StreamWriter log;
    int pass, fail;
    readonly List<string> errors = new List<string>();

    // ---- Kerbalism's scanner notes per ship, and its warp stops ----
    // Only Message.Post(string) is counted: Kerbalism's other overloads pass their text on to it.
    static readonly Dictionary<string, int> disabled = new Dictionary<string, int>(), resumed = new Dictionary<string, int>();
    static int stopWarps;
    static readonly List<string> otherNotes = new List<string>();
    static void CountPost(string __0)
    {
        string s = __0 ?? "";
        foreach (string n in new[] { Powered, Starved })
        {
            if (s.IndexOf(n, StringComparison.Ordinal) < 0) continue;
            if (s.Contains("SCANsat sensor was disabled on")) disabled[n] = Count(disabled, n) + 1;
            else if (s.Contains("SCANsat sensor resumed operations on")) resumed[n] = Count(resumed, n) + 1;
            else if (otherNotes.Count < 40) otherNotes.Add(s.Replace("\n", " / "));
        }
    }
    static void CountStopWarp() => stopWarps++;
    static int Count(Dictionary<string, int> d, string n) => d.TryGetValue(n, out int c) ? c : 0;
    static void ResetCounts() { disabled.Clear(); resumed.Clear(); stopWarps = 0; otherNotes.Clear(); }
    static string Counts(string n) => $"{Count(disabled, n)} disabled, {Count(resumed, n)} resumed";

    void Start()
    {
        if (!System.IO.File.Exists(Path.Combine(Root, "run.flag"))) { Destroy(this); return; }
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
        TimeWarp.SetRate(0, true);
        W("Errors and exceptions logged during the check: " + errors.Count);
        foreach (string e in errors.Take(60)) W("  " + e);
        W("(errors are listed for reading; known noise from the borrowed mods is not a DETweaks fault)");
        bool ours = errors.Any(e => e.Contains("DETweaks") || e.Contains("ScannerPower"));
        Check(!ours, "no error or exception mentions DETweaks");
        W($"[SCAN-POWER-DONE] {pass} pass, {fail} fail");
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

    // ---- The ships' scanners and power ----

    static readonly FieldInfo powerDisabled = typeof(KerbalismScansat).GetField("power_disabled", BindingFlags.NonPublic | BindingFlags.Instance);
    static Vessel Ship(string name) => FlightGlobals.Vessels.FirstOrDefault(x => x.vesselName == name);
    static KerbalismScansat Scanner(Vessel v) => v?.parts.SelectMany(p => p.Modules.OfType<KerbalismScansat>()).FirstOrDefault();
    static PartModule ScanSat(Vessel v) => v?.parts.SelectMany(p => p.Modules.Cast<PartModule>()).FirstOrDefault(m => m.moduleName == "SCANsat");
    static ProtoPartModuleSnapshot Proto(Vessel v, string module) =>
        v?.protoVessel?.protoPartSnapshots.FirstOrDefault(p => p.partName == MS1)?.modules.FirstOrDefault(m => m.moduleName == module);
    static bool ProtoBool(ProtoPartModuleSnapshot m, string key) { bool b = false; m?.moduleValues.TryGetValue(key, ref b); return b; }

    static bool Scanning(Vessel v) => v.loaded ? (bool)ScanSat(v).Fields.GetValue("scanning") : ProtoBool(Proto(v, "SCANsat"), "scanning");
    static bool PowerOff(Vessel v) => v.loaded ? (bool)powerDisabled.GetValue(Scanner(v)) : ProtoBool(Proto(v, "KerbalismScansat"), "power_disabled");

    static double Charge(Vessel v, out double max)
    {
        double amount = 0; max = 0;
        if (v.loaded)
            foreach (Part p in v.parts) { PartResource r = p.Resources["ElectricCharge"]; if (r != null) { amount += r.amount; max += r.maxAmount; } }
        else
            foreach (ProtoPartSnapshot p in v.protoVessel.protoPartSnapshots)
                foreach (ProtoPartResourceSnapshot r in p.resources) if (r.resourceName == "ElectricCharge") { amount += r.amount; max += r.maxAmount; }
        return amount;
    }

    static void Refill(Vessel v)
    {
        if (v.loaded)
            foreach (Part p in v.parts) { PartResource r = p.Resources["ElectricCharge"]; if (r != null) r.amount = r.maxAmount; }
        else
            foreach (ProtoPartSnapshot p in v.protoVessel.protoPartSnapshots)
                foreach (ProtoPartResourceSnapshot r in p.resources) if (r.resourceName == "ElectricCharge") r.amount = r.maxAmount;
    }

    string State(Vessel v)
    {
        double c = Charge(v, out double max);
        return $"{v.vesselName}: scanning {Scanning(v)}, power_disabled {PowerOff(v)}, charge {c:0.#} of {max:0}; notes {Counts(v.vesselName)}";
    }

    // Kerbalism's messages: only the ship under test gets power notes; no other kind of note, for either ship.
    void Notes(Vessel testing, Vessel other)
    {
        foreach (Vessel v in new[] { testing, other })
        {
            if (v == null) continue;
            VesselData vd = DB.KerbalismData(v);
            vd.cfg_ec = v == testing;
            vd.cfg_supply = vd.cfg_signal = vd.cfg_malfunction = vd.cfg_storm = vd.cfg_script = false;
        }
    }

    // Warp at the top stock rate for `seconds` real seconds, sampling a ship's scanner every frame.
    int samples, offSamples;
    double minLevel;
    readonly List<double> steps = new List<double>();
    IEnumerator Warp(Vessel watch, float seconds, string where, bool stopAtDisabled = false)
    {
        samples = offSamples = 0; minLevel = 1.0; steps.Clear();
        TimeWarp.SetRate(TimeWarp.fetch.warpRates.Length - 1, true);
        yield return new WaitForSeconds(0.5f);
        double ut0 = Planetarium.GetUniversalTime();
        W($"{where}: warp {TimeWarp.CurrentRate:0}x (step {TimeWarp.fixedDeltaTime:0.##} s)");
        float t0 = Time.realtimeSinceStartup;
        float rateDropped = -1;
        while (Time.realtimeSinceStartup - t0 < seconds)
        {
            yield return new WaitForFixedUpdate();
            samples++;
            if (!Scanning(watch)) offSamples++;
            double c = Charge(watch, out double max);
            if (max > 0) minLevel = Math.Min(minLevel, c / max);
            if (steps.Count < 2000) steps.Add(KERBALISM.Kerbalism.elapsed_s);
            if (rateDropped < 0 && TimeWarp.CurrentRateIndex == 0) { rateDropped = Time.realtimeSinceStartup - t0; W($"{where}: the warp dropped to 1x after {rateDropped:0.0} s"); }
            if (stopAtDisabled && Count(disabled, watch.vesselName) > 0) { yield return new WaitForSeconds(1f); break; }
        }
        double gameSeconds = Planetarium.GetUniversalTime() - ut0;
        TimeWarp.SetRate(0, true);
        yield return new WaitForSeconds(1f);
        W($"{where}: {gameSeconds / 3600:0.#} game hours in {Time.realtimeSinceStartup - t0:0.0} s; Kerbalism's step {(steps.Count > 0 ? steps.Max() : 0):0.#} s at most; " +
          $"{samples} samples, scanner off in {offSamples}; lowest charge {minLevel:P0}; Kerbalism warp stops {stopWarps}; {Counts(watch.vesselName)}");
        foreach (string n in otherNotes) W("  other note: " + n);
    }

    // Wait at 1x until Kerbalism has a power-disabled scanner back on (batteries a quarter full), up to 10 s.
    IEnumerator BackOn(Vessel v, string where)
    {
        float t0 = Time.realtimeSinceStartup;
        while (!Scanning(v) && Time.realtimeSinceStartup - t0 < 10) yield return new WaitForSeconds(0.25f);
        W($"{where}: {State(v)}");
    }

    // ---- The ships: a craft built from parts, turned into saved-ship data the way ContractConfigurator spawns ships ----

    static uint nextId = 4200000000u;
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

    Vessel Spawn(string name, string core, CelestialBody body, double sma, double meanAnomaly)
    {
        var craft = new ConfigNode();
        craft.AddValue("ship", name);
        craft.AddValue("version", "1.12.5");
        craft.AddValue("description", "ScanPowerCheck test craft");
        craft.AddValue("type", "VAB");
        craft.AddValue("size", "1,1,1");
        string coreRef = core + "_" + nextId++;
        ConfigNode root = PartNode(coreRef, Vector3.zero, 0);
        Part prefab = PartLoader.getPartInfoByName(MS1)?.partPrefab;
        string r = MS1 + "_" + nextId++;
        root.AddValue("link", r);
        ConfigNode c = PartNode(r, new Vector3(0.5f, 0f, 0f) - (prefab?.srfAttachNode != null ? prefab.srfAttachNode.position : Vector3.zero), 1);
        c.AddValue("srfN", "srfAttach," + coreRef);
        craft.AddNode(root);
        craft.AddNode(c);
        string path = Path.Combine(Root, name.Replace(' ', '_') + ".craft");
        craft.Save(path);

        ConfigNode keep = ShipConstruction.ShipConfig;
        ShipConstruct ship = ShipConstruction.LoadShip(path);
        ShipConstruction.ShipConfig = keep;
        if (ship == null || ship.parts.Count != 2) { W($"Couldn't build {name} from {path} ({ship?.parts.Count.ToString() ?? "null"} parts)"); return null; }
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

        var orbit = new Orbit(0, 0, sma, 0, 0, meanAnomaly, Planetarium.GetUniversalTime(), body);
        ProtoVessel pv = HighLogic.CurrentGame.AddVessel(ProtoVessel.CreateVesselNode(name, VesselType.Probe, orbit, 0, partNodes));
        W($"Spawned {name}: {string.Join(", ", partNodes.Select(n => n.GetValue("name")).ToArray())} ({pv?.vesselRef?.id})");
        return pv?.vesselRef;
    }

    IEnumerator Fly(string name)
    {
        GamePersistence.SaveGame("persistent", SaveName, SaveMode.OVERWRITE);
        int idx = HighLogic.CurrentGame.flightState.protoVessels.FindIndex(p => p.vesselName == name);
        FlightDriver.StartAndFocusVessel("persistent", idx);
        yield return Arrive(GameScenes.FLIGHT, 4f);
        float t0 = Time.realtimeSinceStartup;
        while ((FlightGlobals.ActiveVessel == null || FlightGlobals.ActiveVessel.packed) && Time.realtimeSinceStartup - t0 < 30) yield return new WaitForSeconds(0.5f);
        yield return new WaitForSeconds(3f);
    }

    IEnumerator ToSpaceCenter()
    {
        GamePersistence.SaveGame("persistent", SaveName, SaveMode.OVERWRITE);
        HighLogic.LoadScene(GameScenes.SPACECENTER);
        yield return Arrive(GameScenes.SPACECENTER, 6f);
    }

    // Fly a ship and press SCANsat's Start Scan on it.
    IEnumerator StartScan(string name)
    {
        yield return Fly(name);
        Vessel v = Ship(name);
        PartModule sc = ScanSat(v);
        if (v == null || !v.loaded || sc == null || Scanner(v) == null) { Check(false, $"{name} flying with its scanner"); yield break; }
        sc.Events["startScan"].Invoke();
        yield return new WaitForSeconds(2f);
        Check(Scanning(v), $"{name}: Start Scan pressed, scanning ({State(v)})");
    }

    IEnumerator Run()
    {
        yield return new WaitForSeconds(3f);
        W($"DETweaks ScannerPower patched and on: {DETweaks.ScannerPower.Enabled}; ScannerPauses {DETweaks.ScannerPauses.Enabled}; Kerbalism science feature {Features.Science}");
        Check(DETweaks.ScannerPower.Enabled && Features.Science, "DETweaks found Kerbalism's SCANsat scanner power and patched it");
        var harmony = new Harmony("ScanPowerCheck");
        harmony.Patch(typeof(Message).GetMethod("Post", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(string) }, null),
            prefix: new HarmonyMethod(typeof(ScanPowerCheck).GetMethod(nameof(CountPost), BindingFlags.NonPublic | BindingFlags.Static)));
        harmony.Patch(typeof(Lib).GetMethod("StopWarp", BindingFlags.Public | BindingFlags.Static),
            prefix: new HarmonyMethod(typeof(ScanPowerCheck).GetMethod(nameof(CountStopWarp), BindingFlags.NonPublic | BindingFlags.Static)));
        AvailablePart ms1 = PartLoader.getPartInfoByName(MS1);
        KerbalismScansat pk = ms1?.partPrefab?.Modules.GetModule<KerbalismScansat>();
        W($"MS-1 ({MS1}): {(ms1 == null ? "not loaded" : ms1.title)}; Kerbalism module {(pk == null ? "missing" : $"experiment {pk.experimentType}, {pk.ec_rate} charge/s")}");
        foreach (string p in new[] { "ScanPowerCore", "ScanPowerCoreRTG" })
            W($"Test part {p}: {(PartLoader.getPartInfoByName(p) == null ? "NOT LOADED" : "loaded")}");

        // ---- Sandbox save and the ships ----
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
        CelestialBody kerbin = FlightGlobals.GetHomeBody();
        Spawn(Powered, "ScanPowerCoreRTG", kerbin, kerbin.Radius + Altitude, 0);
        Spawn(Starved, "ScanPowerCore", kerbin, kerbin.Radius + Altitude, Math.PI);
        GamePersistence.SaveGame("persistent", SaveName, SaveMode.OVERWRITE);
        Check(new[] { Powered, Starved }.All(n => HighLogic.CurrentGame.flightState.protoVessels.Any(p => p.vesselName == n)), "both test ships made and saved");

        // ---- Flight: zz Powered flown ----
        yield return StartScan(Powered);
        Vessel v = Ship(Powered);
        if (v == null || !Scanning(v)) yield break;
        Notes(v, Ship(Starved));

        // e. Kerbalism's own rule, loaded.
        DETweaks.ScannerPower.Enabled = false;
        ResetCounts();
        yield return Warp(v, 6f, "e. flown, DETweaks off");
        Check(Count(disabled, Powered) >= 2 && Count(resumed, Powered) >= 1,
            $"e. flown at top warp, Kerbalism's own rule switches the well-powered scanner off and on: {Counts(Powered)} (the bug)");
        yield return BackOn(v, "e. back at 1x");

        // f. DETweaks on, loaded.
        DETweaks.ScannerPower.Enabled = true;
        ResetCounts();
        yield return Warp(v, 6f, "f. flown, DETweaks on");
        Check(Count(disabled, Powered) == 0 && Count(resumed, Powered) == 0 && offSamples == 0 && samples > 20,
            $"f. flown at top warp with DETweaks: scanning in all {samples} samples, {Counts(Powered)}");
        Check(minLevel > 0.5, $"f. its batteries stay up: lowest {minLevel:P0}");
        yield return Shot("flown-after-fix");

        // ---- Space Center: both unloaded ----
        yield return ToSpaceCenter();
        v = Ship(Powered);
        Vessel s = Ship(Starved);
        Notes(v, s);
        W("Space Center: " + State(v) + " | " + State(s));
        Check(!v.loaded && Scanning(v) && !Scanning(s), "unloaded: zz Powered scanning, zz Starved not yet");

        // a. Kerbalism's own rule, unloaded.
        DETweaks.ScannerPower.Enabled = false;
        ResetCounts();
        yield return Warp(v, 8f, "a. unloaded, DETweaks off");
        Check(Count(disabled, Powered) >= 2 && Count(resumed, Powered) >= 1,
            $"a. unloaded at top warp, Kerbalism's own rule switches the well-powered scanner off and on: {Counts(Powered)} (Phil's bug)");
        Check(stopWarps == 0, $"a. those notes don't stop the warp: Kerbalism stopped it {stopWarps} times");
        yield return BackOn(v, "a. back at 1x");

        // b. DETweaks on, unloaded.
        DETweaks.ScannerPower.Enabled = true;
        ResetCounts();
        yield return Warp(v, 8f, "b. unloaded, DETweaks on");
        Check(Count(disabled, Powered) == 0 && Count(resumed, Powered) == 0 && offSamples == 0 && samples > 20,
            $"b. unloaded at top warp with DETweaks: scanning in all {samples} samples, {Counts(Powered)}");
        Check(minLevel > 0.5, $"b. its batteries stay up: lowest {minLevel:P0}");

        // c. DETweaks on, a ship with no power: its scanner still goes off, once, when the batteries run dry.
        yield return StartScan(Starved);
        yield return ToSpaceCenter();
        v = Ship(Powered);
        s = Ship(Starved);
        Notes(s, v);
        Refill(s);
        W("c. before: " + State(s));
        Check(!s.loaded && Scanning(s) && !PowerOff(s), "c. zz Starved unloaded, scanning, full batteries");
        ResetCounts();
        yield return Warp(s, 8f, "c. unloaded, DETweaks on", stopAtDisabled: true);
        yield return new WaitForSeconds(2f);
        W("c. after: " + State(s));
        Check(Count(disabled, Starved) == 1 && Count(resumed, Starved) == 0 && !Scanning(s) && PowerOff(s),
            $"c. with no power, the scanner is switched off once its batteries ran dry, with one note: {Counts(Starved)}, scanning {Scanning(s)}");
        Check(minLevel < 0.001, $"c. its batteries did run dry first: lowest {minLevel:P1}");

        // d. One 100 s background step, DETweaks off and on: the same charge used.
        double[] used = new double[2];
        for (int i = 0; i < 2; i++)
        {
            bool on = i == 1;
            Refill(s);
            ProtoPartModuleSnapshot k = Proto(s, "KerbalismScansat");
            yield return BackOn(s, $"d. ({(on ? "on" : "off")}) after refill");
            if (!Scanning(s)) { Check(false, "d. zz Starved scanning again after its refill"); break; }
            DETweaks.ScannerPower.Enabled = on;
            VesselData vd = DB.KerbalismData(s);
            VesselResources res = KERBALISM.ResourceCache.Get(s);   // KSP has its own ResourceCache too
            res.Sync(s, vd, 0.0001);   // settle Kerbalism's books first
            double before = Charge(s, out _);
            Background.Update(s, vd, res, 100.0);
            res.Sync(s, vd, 100.0);
            used[i] = before - Charge(s, out _);
            W($"d. one 100 s step with DETweaks {(on ? "on" : "off")}: {used[i]:0.###} charge used; {State(s)}; power_disabled {ProtoBool(k, "power_disabled")}");
        }
        DETweaks.ScannerPower.Enabled = true;
        double expected = (pk?.ec_rate ?? 0) * 100.0;
        Check(used[0] >= expected && Math.Abs(used[0] - used[1]) < 1e-6 + used[0] * 1e-6,
            $"d. the same charge with DETweaks off and on: {used[0]:0.######} and {used[1]:0.######} (the scanner alone {expected:0.###})");
        yield return Shot("ksc-end");
    }
}
