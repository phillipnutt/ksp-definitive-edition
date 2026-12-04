// ScanPauseCheck: throwaway in-game check of DETweaks' ScannerPauses (a SCANsat scanner Kerbalism pauses for drive space).
// Not a mod; installed only for a D: test run, with the test core part in ScanCheckTest.cfg. Does nothing unless
// <KSP>/ScanCheck/run.flag exists.
// One launch, sandbox save "zz_ScanPause", one ship "zz Scanner": a test core with a 64 MB drive and no antenna (nothing is
// sent, so only the check frees drive space) and an MS-1 Multispectral Scanner, in a 100 km Kerbin orbit. The scanner is
// given 600 MB of owed data in Kerbalism's ScanCoverageStore, as if it had scanned far more than its drive takes.
//   Flight (loaded):
//     a. Start Scan: the drive fills and Kerbalism pauses the scanner ("Scanner halted"); nothing turns it back on.
//     b. DETweaks off (Kerbalism's own rule), the drive freed 0.5 MB at a time: halted and resumed every time (Phil's flicker).
//     c. DETweaks on, the drive freed 2 MB at a time: no message until the drive is half empty, then one resumed, one halted.
//     d. While paused the part menu offers "Stop Scan (waiting for drive space)". Pressed: the scanner stays off, even with
//        the drive emptied.
//   Space Center (unloaded): still off, nothing turns it back on.
//   Flight again: still off. SCANsat's Start Scan: it runs, fills the drive and is paused as usual; the stop shows again.
//   Space Center (unloaded): b and c again, through Kerbalism's background update.
//   Throughout: nothing owed is lost (data on the drive + still owed + freed by the check never drops below what was given).
// Output: <KSP>/ScanCheck/results.log and *.png. Ends with [SCAN-CHECK-DONE] and quits KSP.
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
public class ScanPauseCheck : MonoBehaviour
{
    const string SaveName = "zz_ScanPause", ShipName = "zz Scanner";
    const string MS1 = "scansat-multi-modis-1", ExpType = "SCANsatBiomeAnomaly", StopName = "DEStopPausedScan";
    const double Owed = 600.0;   // MB given to the scanner at the start
    static string Root => Path.Combine(KSPUtil.ApplicationRootPath, "ScanCheck");
    StreamWriter log;
    int pass, fail;
    readonly List<string> errors = new List<string>();

    // ---- Kerbalism's messages, counted for the test ship ----
    // Only Message.Post(string) is counted: Kerbalism's other overloads join their parts and pass them on to it, so
    // counting those too counted each "halted" message twice (run 2, 12-04).
    static int halted, resumed;
    static void CountPost(string __0)
    {
        string s = __0 ?? "";
        if (s.IndexOf(ShipName, StringComparison.Ordinal) < 0) return;
        if (s.Contains("Scanner halted on")) halted++;
        if (s.Contains("resumed operations on")) resumed++;
    }
    static void ResetCounts() { halted = resumed = 0; }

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
        W("Errors and exceptions logged during the check: " + errors.Count);
        foreach (string e in errors.Take(60)) W("  " + e);
        Check(errors.Count == 0, "no errors or exceptions during the check");
        W($"[SCAN-CHECK-DONE] {pass} pass, {fail} fail");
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

    // ---- The ship's scanner, drives and owed data ----

    static readonly FieldInfo storageDisabled = typeof(KerbalismScansat).GetField("storage_disabled", BindingFlags.NonPublic | BindingFlags.Instance);
    static readonly FieldInfo powerDisabled = typeof(KerbalismScansat).GetField("power_disabled", BindingFlags.NonPublic | BindingFlags.Instance);
    int bodyIndex, sensor;
    double freed;   // MB the check deleted from the drive (stands in for data sent home)

    static Vessel Ship() => FlightGlobals.Vessels.FirstOrDefault(x => x.vesselName == ShipName);
    static KerbalismScansat Scanner(Vessel v) => v?.parts.SelectMany(p => p.Modules.OfType<KerbalismScansat>()).FirstOrDefault();
    static PartModule ScanSat(Vessel v) => v?.parts.SelectMany(p => p.Modules.Cast<PartModule>()).FirstOrDefault(m => m.moduleName == "SCANsat");
    static BaseEvent StopButton(KerbalismScansat k) => k?.Events[StopName];
    static bool Shown(BaseEvent e) => e != null && e.active && e.guiActive;
    static bool StorageDisabled(KerbalismScansat k) => (bool)storageDisabled.GetValue(k);

    // Kerbalism's ScanCoverageStore is internal: its owed data per body, experiment and sensor, by reflection.
    static readonly Type store = typeof(KerbalismScansat).Assembly.GetType("KERBALISM.ScanCoverageStore");
    double Pending => (double)store.GetMethod("PendingSize").Invoke(null, new object[] { bodyIndex, ExpType, sensor });
    void AddOwed(double mb) => store.GetMethod("AddPendingSize").Invoke(null, new object[] { bodyIndex, ExpType, sensor, mb });
    static double Stored(Vessel v) => Drive.GetDrives(DB.KerbalismData(v), true).Sum(d => d.FilesSize());
    static void Space(Vessel v, out double free, out double total) => Drive.GetCapacity(DB.KerbalismData(v), out free, out total);

    // Deletes up to mb MB of the ship's files (mb 0: all of them), loaded or not. Returns what it deleted.
    double Free(Vessel v, double mb)
    {
        double done = 0;
        foreach (Drive d in Drive.GetDrives(DB.KerbalismData(v), true))
            foreach (KeyValuePair<SubjectData, KERBALISM.File> f in d.files.ToArray())
            {
                double take = mb <= 0 ? f.Value.size : Math.Min(mb - done, f.Value.size);
                if (take <= 0) continue;
                d.Delete_file(f.Key, take);
                done += take;
            }
        freed += done;
        return done;
    }

    // The saved state of an unloaded ship's scanner: Kerbalism's pause flags and SCANsat's scanning.
    static string Saved(Vessel v, out bool storage, out bool scanning)
    {
        storage = scanning = false;
        ProtoPartSnapshot pp = v?.protoVessel?.protoPartSnapshots.FirstOrDefault(p => p.partName == MS1);
        ProtoPartModuleSnapshot k = pp?.modules.FirstOrDefault(m => m.moduleName == "KerbalismScansat");
        ProtoPartModuleSnapshot s = pp?.modules.FirstOrDefault(m => m.moduleName == "SCANsat");
        if (k == null || s == null) return "scanner not found in the saved ship";
        k.moduleValues.TryGetValue("storage_disabled", ref storage);
        s.moduleValues.TryGetValue("scanning", ref scanning);
        return $"saved: storage_disabled {storage}, power_disabled {k.moduleValues.GetValue("power_disabled")}, SCANsat scanning {scanning}";
    }

    string State(Vessel v)
    {
        Space(v, out double free, out double total);
        string s = $"drive {Stored(v):0.###} MB stored, {free:0.###} of {total:0.###} MB free; owed {Pending:0.###} MB; freed by the check {freed:0.###} MB; " +
                   $"messages: {halted} halted, {resumed} resumed";
        KerbalismScansat k = v != null && v.loaded ? Scanner(v) : null;
        if (k != null) s += $"; scanning {k.IsScanning}, storage_disabled {StorageDisabled(k)}, power_disabled {powerDisabled.GetValue(k)}, stop button shown {Shown(StopButton(k))}";
        else s += "; " + Saved(v, out _, out _);
        return s;
    }

    // Nothing owed is lost: what's on the drive + still owed + what the check freed never drops below what was given.
    double given;
    void Accounted(Vessel v, string when)
    {
        double total = Stored(v) + Pending + freed;
        Check(total >= given - 1e-6, $"{when}: nothing owed is lost: {Stored(v):0.###} on the drive + {Pending:0.###} owed + {freed:0.###} freed = {total:0.###} MB (given {given:0.###}; more is new scanning)");
    }

    // Kerbalism's own rule (DETweaks off): freeing a little at a time, the scanner comes back on and pauses again each time.
    IEnumerator Flicker(Vessel v, string where)
    {
        DETweaks.ScannerPauses.Enabled = false;
        ResetCounts();
        for (int i = 0; i < 10; i++) { Free(v, 0.5); yield return new WaitForSeconds(0.5f); }
        yield return new WaitForSeconds(1f);
        W($"{where}, DETweaks off, 10 x 0.5 MB freed: {State(v)}");
        Check(halted >= 3 && resumed >= 3, $"{where}, DETweaks off: Kerbalism's own rule flickers: {resumed} resumed and {halted} halted for 10 small frees (the bug)");
        DETweaks.ScannerPauses.Enabled = true;
    }

    // DETweaks on: freeing 2 MB at a time from a full drive, the scanner comes back on once, when the drive is half empty.
    IEnumerator HalfEmpty(Vessel v, string where)
    {
        DETweaks.ScannerPauses.Enabled = true;
        ResetCounts();
        int firstStep = -1; double freeThen = -1, earliest = double.MaxValue;
        for (int i = 1; i <= 22; i++)
        {
            Free(v, 2.0);
            Space(v, out double free, out double total);
            yield return new WaitForSeconds(0.5f);
            if (resumed > 0 && firstStep < 0) { firstStep = i; freeThen = free; }
            if (resumed > 0) earliest = Math.Min(earliest, free / total);
            W($"  {where} step {i}: freed 2 MB, {free:0.###} of {total:0.###} MB free; {halted} halted, {resumed} resumed");
        }
        yield return new WaitForSeconds(1f);
        Space(v, out double f2, out double t2);
        W($"{where}, DETweaks on: {State(v)}");
        Check(resumed == 1 && halted == 1, $"{where}, DETweaks on: one resumed and one halted for 22 frees of 2 MB (got {resumed} and {halted})");
        Check(firstStep > 0 && freeThen >= 0.5 * t2 - 1e-6,
            $"{where}: it came back on only once the drive was half empty: at step {firstStep}, {freeThen:0.###} of {t2:0.###} MB free (half from step 16)");
    }

    // ---- The ship: a craft built from parts, turned into saved-ship data the way ContractConfigurator spawns ships ----

    const uint CoreId = 4200000000u;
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

    Vessel Spawn(string name, string part, CelestialBody body, double sma)
    {
        var craft = new ConfigNode();
        craft.AddValue("ship", name);
        craft.AddValue("version", "1.12.5");
        craft.AddValue("description", "ScanPauseCheck test craft");
        craft.AddValue("type", "VAB");
        craft.AddValue("size", "1,1,1");
        string coreRef = "ScanTestCore_" + CoreId;
        ConfigNode root = PartNode(coreRef, Vector3.zero, 0);
        Part prefab = PartLoader.getPartInfoByName(part)?.partPrefab;
        string r = part + "_" + (CoreId + 1);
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

        // The drive's size, as the editor sets it: in flight Kerbalism sizes a drive from effectiveDataCapacity, which only
        // the editor fills in (left at -1, the drive would be unlimited).
        foreach (ConfigNode pn in partNodes)
            foreach (ConfigNode m in pn.GetNodes("MODULE"))
                if (m.GetValue("name") == "HardDrive") { m.SetValue("effectiveDataCapacity", "64", true); m.SetValue("effectiveSampleCapacity", "0", true); }
        var orbit = new Orbit(0, 0, sma, 0, 0, 0, Planetarium.GetUniversalTime(), body);
        ProtoVessel pv = HighLogic.CurrentGame.AddVessel(ProtoVessel.CreateVesselNode(name, VesselType.Probe, orbit, 0, partNodes));
        W($"Spawned {name}: {string.Join(", ", partNodes.Select(n => n.GetValue("name")).ToArray())} ({pv?.vesselRef?.id})");
        return pv?.vesselRef;
    }

    IEnumerator Fly()
    {
        GamePersistence.SaveGame("persistent", SaveName, SaveMode.OVERWRITE);
        int idx = HighLogic.CurrentGame.flightState.protoVessels.FindIndex(p => p.vesselName == ShipName);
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

    IEnumerator PartMenu(Part p, string shot)
    {
        try { UIPartActionController.Instance?.SpawnPartActionWindow(p); }
        catch (Exception e) { W("Couldn't open the part menu: " + e.Message); yield break; }
        yield return new WaitForSeconds(1.5f);
        yield return Shot(shot);
        try { UIPartActionController.Instance?.Deselect(true); } catch { }
    }

    IEnumerator Run()
    {
        yield return new WaitForSeconds(3f);
        W("DETweaks ScannerPauses patched and on: " + DETweaks.ScannerPauses.Enabled + "; Kerbalism science feature " + Features.Science);
        Check(DETweaks.ScannerPauses.Enabled && Features.Science, "DETweaks found Kerbalism's SCANsat scanner and patched it");
        var harmony = new Harmony("ScanPauseCheck");
        harmony.Patch(typeof(Message).GetMethod("Post", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(string) }, null),
            prefix: new HarmonyMethod(typeof(ScanPauseCheck).GetMethod(nameof(CountPost), BindingFlags.NonPublic | BindingFlags.Static)));
        AvailablePart ms1 = PartLoader.getPartInfoByName(MS1);
        KerbalismScansat pk = ms1?.partPrefab?.Modules.GetModule<KerbalismScansat>();
        W($"MS-1 ({MS1}): {(ms1 == null ? "not loaded" : ms1.title)}; Kerbalism module {(pk == null ? "missing" : $"experiment {pk.experimentType}, sensor {pk.sensorType}, EC {pk.ec_rate}/s")}");

        // ---- Sandbox save and the ship ----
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
        bodyIndex = kerbin.flightGlobalsIndex;
        Spawn(ShipName, MS1, kerbin, kerbin.Radius + 100000);
        GamePersistence.SaveGame("persistent", SaveName, SaveMode.OVERWRITE);
        Check(HighLogic.CurrentGame.flightState.protoVessels.Any(p => p.vesselName == ShipName), "test ship made and saved");

        // ---- Flight ----
        yield return Fly();
        Vessel v = Ship();
        KerbalismScansat k = Scanner(v);
        PartModule sc = ScanSat(v);
        if (v == null || !v.loaded || k == null || sc == null) { Check(false, $"test ship flying with its scanner (ship {v != null}, loaded {v?.loaded}, Kerbalism module {k != null}, SCANsat module {sc != null})"); yield break; }
        VesselData vd = DB.KerbalismData(v);
        W($"Ship's drives: {string.Join("; ", Drive.GetDrives(vd, true).Select(d => $"{d.name} {d.dataCapacity} MB, private {d.is_private}").ToArray())}; Kerbalism messages for the ship {vd.cfg_ec}; link {vd.Connection?.linked}");
        if (!vd.cfg_ec) { vd.cfg_ec = true; W("Switched the ship's Kerbalism power/scanner messages on (they were off)"); }
        Space(v, out double free0, out double total0);
        Check(Math.Abs(total0 - 64) < 1e-6 && free0 > 63.9, $"the ship has 64 MB of drive space, empty: {free0:0.###} of {total0:0.###} MB free");
        Check(!k.IsScanning && !StorageDisabled(k) && !Shown(StopButton(k)) && StopButton(k) != null,
            $"the scanner starts off, not paused, and the stop button exists but is hidden (button {(StopButton(k) == null ? "missing" : "present")})");
        sensor = k.sensorType;   // Kerbalism's key for the owed data: it sets the MS-1's sensor type from its experiment at start
        W($"The flying scanner's sensor type (Kerbalism's key for its owed data): {sensor}; the part config's: {pk?.sensorType}");
        double before = Pending;
        AddOwed(Owed);
        given = before + Owed;
        W($"Gave the scanner {Owed} MB of owed data: owed now {Pending:0.###} MB (was {before:0.###})");

        // a. Start Scan: fills the drive, is paused, stays paused.
        ResetCounts();
        sc.Events["startScan"].Invoke();
        yield return new WaitForSeconds(3f);
        W("a. After Start Scan: " + State(v));
        Space(v, out double fa, out _);
        Check(halted == 1 && resumed == 0 && !k.IsScanning && StorageDisabled(k) && fa < 1e-6,
            $"a. Start Scan fills the drive and Kerbalism pauses the scanner once: {halted} halted, {resumed} resumed, {fa:0.###} MB free");
        Check(Shown(StopButton(k)), "a. while paused, the part menu offers \"Stop Scan (waiting for drive space)\"");
        Accounted(v, "a");
        yield return PartMenu(k.part, "flight-paused-part-menu");

        // b. Kerbalism's own rule: the flicker.
        yield return Flicker(v, "b. loaded");
        Accounted(v, "b");

        // c. DETweaks: back on only at half empty.
        yield return HalfEmpty(v, "c. loaded");
        Accounted(v, "c");

        // d. The player's stop holds.
        Check(StorageDisabled(k) && !k.IsScanning && Shown(StopButton(k)), "d. paused again, and the stop button shows");
        double owedBefore = Pending;
        ResetCounts();
        StopButton(k).Invoke();
        yield return new WaitForSeconds(1f);
        W("d. After Stop Scan: " + State(v));
        Check(!k.IsScanning && !StorageDisabled(k) && !Shown(StopButton(k)) && !(bool)sc.Fields.GetValue("scanning"),
            "d. Stop Scan: the scanner is off, Kerbalism no longer has it paused, and the stop button is gone");
        Free(v, 0);
        yield return new WaitForSeconds(4f);
        W("d. Drive emptied, 4 s later: " + State(v));
        Check(resumed == 0 && !k.IsScanning && Stored(v) < 1e-6, $"d. with the drive emptied, the stopped scanner stays off: {resumed} resumed");
        Check(Math.Abs(Pending - owedBefore) < 1e-6, $"d. what it owes is kept: {Pending:0.###} MB (was {owedBefore:0.###})");
        Accounted(v, "d");
        yield return PartMenu(k.part, "flight-stopped-part-menu");

        // e. Unloaded: still off.
        yield return ToSpaceCenter();
        v = Ship();
        yield return new WaitForSeconds(8f);
        string se = Saved(v, out bool eStorage, out bool eScanning);
        W($"e. Space Center: {State(v)}");
        Check(v != null && !v.loaded && resumed == 0 && !eStorage && !eScanning, $"e. unloaded, the stopped scanner stays off: {se}; {resumed} resumed");

        // f. Flying again: still off; Start Scan brings back normal pausing.
        yield return Fly();
        v = Ship(); k = Scanner(v); sc = ScanSat(v);
        if (v == null || k == null || sc == null) { Check(false, "test ship flying again with its scanner"); yield break; }
        W("f. Flying again: " + State(v));
        Check(!k.IsScanning && !StorageDisabled(k) && !Shown(StopButton(k)) && resumed == 0, "f. flying again, the scanner is still off and the stop button hidden");
        double owedF = Pending;
        ResetCounts();
        sc.Events["startScan"].Invoke();
        yield return new WaitForSeconds(3f);
        W("f. After Start Scan: " + State(v));
        Space(v, out double ff, out _);
        Check(halted == 1 && resumed == 0 && !k.IsScanning && StorageDisabled(k) && ff < 1e-6 && Shown(StopButton(k)),
            $"f. Start Scan: it fills the drive and is paused as usual ({halted} halted), and the stop button shows again");
        Check(Pending <= owedF - 64 + 1.0, $"f. the drive was filled from what it owed: owed {owedF:0.###} -> {Pending:0.###} MB");
        Accounted(v, "f");

        // g. Unloaded: Kerbalism's own rule flickers, DETweaks waits for half empty.
        yield return ToSpaceCenter();
        v = Ship();
        yield return new WaitForSeconds(4f);
        string sg = Saved(v, out bool gStorage, out bool gScanning);
        W("g. Space Center: " + State(v));
        Check(v != null && !v.loaded && gStorage && !gScanning, "g. unloaded, the scanner is still paused for space: " + sg);
        yield return Flicker(v, "g. unloaded");
        Accounted(v, "g (b)");
        yield return HalfEmpty(v, "g. unloaded");
        Saved(v, out bool hStorage, out bool hScanning);
        Check(hStorage && !hScanning, "g. unloaded, after its one resume it is paused again");
        Accounted(v, "g (c)");
        yield return Shot("ksc-unloaded");
    }
}
