// AddAntCheck: throwaway in-game check of DETweaks' additive antennas (Kerbalism + RemoteTech). Not a mod; installed
// only for a D: test run, with the test parts in AddAntTest.cfg. Does nothing unless <KSP>/AddAntCheck/run.flag exists.
// One launch:
//   Sandbox save "zz_AddAnt"; five one-part probes parked in a keostationary orbit right above KSC (so KSC never sets),
//   a few hundred metres apart along the orbit:
//     zz One    one omni, 2 kB/s                     zz Three  three omnis, 2 kB/s each
//     zz Dish   an omni (2) and a dish (4), the dish aimed at nothing at first
//     zz Relay  one slow omni, 0.5 kB/s              zz Relayed three dishes (4 each) aimed at zz Relay, nothing else
//   Flown once (all five load together, so RemoteTech fills in their antennas), then checked loaded, in flight:
//     three omnis send 3x one; the unaimed dish adds nothing, aimed at KSC it adds its 4; sending power adds up too;
//     the relayed ship is held to the slow relay's speed; with the patch switched off, Kerbalism's own numbers.
//   Then errors during play (fix of 12-03): an error in DETweaks' step (made on purpose) keeps Kerbalism's numbers for
//     each update it lasts, the patch stays on, and the sum is back on the first update after; the first error is logged
//     once in full, later ones only counted.
//   Then checked unloaded, at the Space Center: the same sums from the saved ships.
// Output: <KSP>/AddAntCheck/results.log and *.png. Ends with [ADDANT-CHECK-DONE] and quits KSP.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;
using RTApi = RemoteTech.API.API;

[KSPAddon(KSPAddon.Startup.MainMenu, true)]
public class AddAntCheck : MonoBehaviour
{
    const string SaveName = "zz_AddAnt";
    static string Root => Path.Combine(KSPUtil.ApplicationRootPath, "AddAntCheck");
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
        W("DETweaks lines in the log: " + string.Join(" / ", detweaks.ToArray()));
        W("Errors and exceptions logged during the check: " + errors.Count);
        foreach (string e in errors.Take(60)) W("  " + e);
        Check(errors.Count == 0, "no errors or exceptions during the check");
        W($"[ADDANT-CHECK-DONE] {pass} pass, {fail} fail");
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

    // ---- What Kerbalism and RemoteTech say about a ship ----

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

    // Several readings a moment apart, keeping the last (Kerbalism updates each ship on its own schedule).
    IEnumerator Settle(float seconds) { yield return new WaitForSeconds(seconds); }

    static bool Near(double a, double b, double tol = 0.01) => Math.Abs(a - b) <= tol * Math.Max(Math.Abs(b), 1e-9);

    IEnumerator Telemetry(Vessel v, string shot)
    {
        try { KERBALISM.UI.Open(p => KERBALISM.Telemetry.TelemetryPanel(p, v)); }
        catch (Exception e) { W("Couldn't open Kerbalism's telemetry window: " + e.Message); yield break; }
        yield return new WaitForSeconds(2f);
        yield return Shot(shot);
    }

    // ---- Ships ----

    Vessel Spawn(string name, string partName, CelestialBody body, double sma, double mEp, Action<ConfigNode> tweak = null)
    {
        uint id = ShipConstruction.GetUniqueFlightID(HighLogic.CurrentGame.flightState);
        ConfigNode part = ProtoVessel.CreatePartNode(partName, id);
        foreach (ConfigNode m in part.GetNodes("MODULE"))
            if (m.GetValue("name") == "ModuleRTAntenna") m.SetValue("IsRTActive", "True", true);
        tweak?.Invoke(part);
        var orbit = new Orbit(0, 0, sma, 0, 0, mEp, Planetarium.GetUniversalTime(), body);
        ConfigNode vn = ProtoVessel.CreateVesselNode(name, VesselType.Probe, orbit, 0, new[] { part });
        ProtoVessel pv = HighLogic.CurrentGame.AddVessel(vn);
        W($"Spawned {name} ({partName}, {pv.vesselRef?.id})");
        return pv.vesselRef;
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

    IEnumerator Run()
    {
        yield return new WaitForSeconds(3f);
        W("DETweaks additive antennas patched and on: " + DETweaks.AdditiveAntennas.Enabled);
        Check(DETweaks.AdditiveAntennas.Enabled, "DETweaks found Kerbalism and RemoteTech and patched Kerbalism");
        foreach (string p in new[] { "AddAntOne", "AddAntThree", "AddAntDish", "AddAntRelayed", "AddAntRelay" })
        {
            AvailablePart ap = PartLoader.getPartInfoByName(p);
            string mods = ap == null ? "MISSING" : string.Join(", ", ap.partPrefab.Modules.Cast<PartModule>().Select(m => m.moduleName).ToArray());
            W($"Test part {p}: {mods}");
            Check(ap != null && !mods.Contains("ModuleRTAntennaPassive") && mods.Contains("ModuleRTAntenna"), $"test part {p} has test antennas and no passive one");
        }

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

        W($"RemoteTech settings: range model {Setting("RangeModelType")}, multiple antenna multiplier {Setting("MultipleAntennaMultiplier")}, range multiplier {Setting("RangeMultiplier")}, relay rule {Setting("SignalRelayEnabled")}, ignore line of sight {Setting("IgnoreLineOfSight")}");
        W($"Kerbalism: antenna speed setting {TransmitFactor}, sending power factor {KERBALISM.Settings.TransmitterActiveEcFactorRT}, idle factor {KERBALISM.Settings.TransmitterPassiveEcFactorRT}, strength exponent {KERBALISM.Sim.DataRateDampingExponentRT}");

        // Keostationary, straight above KSC: KSC's longitude from RemoteTech's own ground station, else stock KSC's.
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
        // Along the orbit (metres): Relay -600, Relayed -300, One 0, Three +300, Dish +600. Seen from Relayed, its relay is
        // behind it and every other ship ahead, so only the relay is in its dishes' 1-degree cone.
        Vessel relay = Spawn("zz Relay", "AddAntRelay", kerbin, sma, mEp0 - 600 / sma);
        Guid relayId = relay.id;
        Spawn("zz Relayed", "AddAntRelayed", kerbin, sma, mEp0 - 300 / sma, p =>
        {
            foreach (ConfigNode m in p.GetNodes("MODULE"))
                if (m.GetValue("name") == "ModuleRTAntenna") m.SetValue("RTAntennaTarget", relayId.ToString(), true);
        });
        Spawn("zz One", "AddAntOne", kerbin, sma, mEp0);
        Spawn("zz Three", "AddAntThree", kerbin, sma, mEp0 + 300 / sma);
        Spawn("zz Dish", "AddAntDish", kerbin, sma, mEp0 + 600 / sma);
        GamePersistence.SaveGame("persistent", SaveName, SaveMode.OVERWRITE);

        // ---- Flown once: all five load together ----
        int idx = HighLogic.CurrentGame.flightState.protoVessels.FindIndex(p => p.vesselName == "zz One");
        FlightDriver.StartAndFocusVessel("persistent", idx);
        yield return Arrive(GameScenes.FLIGHT, 5f);
        float t0 = Time.realtimeSinceStartup;
        while ((FlightGlobals.ActiveVessel == null || FlightGlobals.ActiveVessel.packed) && Time.realtimeSinceStartup - t0 < 30) yield return new WaitForSeconds(0.5f);
        string[] names = { "zz One", "zz Three", "zz Dish", "zz Relay", "zz Relayed" };
        Check(names.All(n => Find(n)?.loaded == true), "all five test ships loaded in flight: " + string.Join(", ", names.Select(n => n + " " + (Find(n)?.loaded.ToString() ?? "missing")).ToArray()));
        Vessel one = Find("zz One"), three = Find("zz Three"), dish = Find("zz Dish"), relayV = Find("zz Relay"), relayed = Find("zz Relayed");
        if (new[] { one, three, dish, relayV, relayed }.Any(x => x == null)) yield break;
        W($"zz One is {Vector3d.Distance(one.GetWorldPos3D(), kerbin.position) / 1000 - kerbin.Radius / 1000:0} km up at longitude {kerbin.GetLongitude(one.GetWorldPos3D()):0.###}");

        PartModule DishModule(Vessel v) => v.parts[0].Modules.Cast<PartModule>().FirstOrDefault(m => m.moduleName == "ModuleRTAntenna" && ((RemoteTech.Modules.ModuleRTAntenna)m).Mode1DishRange > 0);
        var relayedDish = (RemoteTech.Modules.ModuleRTAntenna)DishModule(relayed);
        W($"zz Relayed's dishes aimed at {relayedDish?.Target} (zz Relay is {relayId})");
        if (relayedDish != null && relayedDish.Target != relayId)
            foreach (var m in relayed.parts[0].Modules.OfType<RemoteTech.Modules.ModuleRTAntenna>()) m.Target = relayId;
        yield return new WaitForSeconds(8f);

        double tf = TransmitFactor;
        Reading r1 = Read(one), r3 = Read(three), rd = Read(dish), rr = Read(relayV), rs = Read(relayed);
        foreach (Reading r in new[] { r1, r3, rd, rr, rs }) W("Loaded: " + r);

        // 1 vs 3 omnis
        Check(Near(r1.Base, 0.002 * tf), $"one omni sends at its own 2 kB/s: base {r1.Base * 1000:0.###}");
        Check(Near(r3.Base, 0.006 * tf), $"three omnis add up to 6 kB/s: base {r3.Base * 1000:0.###}");
        Check(r1.Linked && r3.Linked && Near(r3.Rate, 3 * r1.Rate, 0.02), $"so the ship with three sends 3x as fast: {r3.Rate * 1000:0.####} vs {r1.Rate * 1000:0.####} kB/s (strength {r3.Strength:0.####} vs {r1.Strength:0.####})");
        Check(Near(r1.SendEc, 0.02) && Near(r3.SendEc, 0.06), $"sending power adds up too: {r1.SendEc:0.#####} vs {r3.SendEc:0.#####} EC/s (each omni 2 kB/s x 10 EC/MB)");
        yield return Telemetry(one, "flight-telemetry-one-omni");
        yield return Telemetry(three, "flight-telemetry-three-omnis");

        // Dish aimed at nothing, then at KSC
        Check(Near(rd.Base, 0.002 * tf), $"a dish aimed at nothing adds nothing: base {rd.Base * 1000:0.###} kB/s (Kerbalism alone: the dish's 4)");
        yield return Telemetry(dish, "flight-telemetry-dish-unaimed");
        var dm = (RemoteTech.Modules.ModuleRTAntenna)DishModule(dish);
        if (dm != null) dm.Target = ksc;
        W($"zz Dish's dish aimed at KSC ({dm?.Target})");
        yield return new WaitForSeconds(6f);
        Reading rd2 = Read(dish);
        W("Loaded: " + rd2);
        Check(Near(rd2.Base, 0.006 * tf) && Near(rd2.SendEc, 0.06), $"aimed at KSC, the dish adds its 4: base {rd2.Base * 1000:0.###} kB/s, sending EC {rd2.SendEc:0.#####}");
        yield return Telemetry(dish, "flight-telemetry-dish-aimed");

        // Relay: the relayed ship's own antennas add to 12 kB/s, but the slow relay holds it back
        Check(rs.Hop == "zz Relay" && rs.Status == "indirect_link", $"zz Relayed reaches KSC through zz Relay: hop '{rs.Hop}', {rs.Status}");
        Check(Near(rs.Base, 0.012 * tf), $"its three dishes aimed at the relay add up to 12 kB/s: base {rs.Base * 1000:0.###}");
        Check(rr.Rate > 0 && rs.Rate <= rr.Rate * 1.0001 && rs.Rate > 0, $"the slow relay still caps it: zz Relayed {rs.Rate * 1000:0.####} kB/s, zz Relay {rr.Rate * 1000:0.####} kB/s");
        yield return Telemetry(relayed, "flight-telemetry-relayed");

        // Switched off: Kerbalism's own fastest-antenna numbers
        DETweaks.AdditiveAntennas.Enabled = false;
        yield return new WaitForSeconds(6f);
        Reading o1 = Read(one), o3 = Read(three), od = Read(dish), os = Read(relayed);
        foreach (Reading r in new[] { o1, o3, od, os }) W("Switched off: " + r);
        Check(Near(o3.Base, 0.002 * tf) && Near(o3.SendEc, 0.02), $"off: three omnis count as one again: base {o3.Base * 1000:0.###} kB/s, sending EC {o3.SendEc:0.#####}");
        Check(Near(od.Base, 0.004 * tf), $"off: the omni-and-dish ship uses only the dish: base {od.Base * 1000:0.###}");
        Check(Near(os.Base, 0.004 * tf), $"off: the relayed ship uses one dish: base {os.Base * 1000:0.###}");
        yield return Telemetry(three, "flight-telemetry-three-omnis-switched-off");
        DETweaks.AdditiveAntennas.Enabled = true;
        yield return new WaitForSeconds(6f);
        Check(Near(Read(three).Base, 0.006 * tf), "back on: three omnis add up again");

        // ---- Errors during play (fix of 12-03): an update that errors keeps Kerbalism's own numbers, the next adds up ----
        // (Before the fix, one error switched the sums off until KSP restarted.) Kerbalism works out a ship's base speed
        // afresh every update, so reading the sums again after an error proves the later updates were summed.
        const BindingFlags ps = BindingFlags.NonPublic | BindingFlags.Static;
        FieldInfo errField = typeof(DETweaks.AdditiveAntennas).GetField("errors", ps);
        FieldInfo pathField = typeof(DETweaks.AdditiveAntennas).GetField("controlPath", ps);
        int Errs() => errField == null ? -1 : (int)errField.GetValue(null);
        Check(errField != null && pathField != null && Errs() == 0, $"no antenna errors before the error test ({Errs()})");

        // An error in DETweaks' step (test only: its handle on RemoteTech's GetControlPath taken away), while Kerbalism's
        // own work is fine: every update during it must show Kerbalism's own number, and the sum must come back on the first
        // update after. (Making RemoteTech itself fail, as on Phil's game, was tried on 12-03 and doesn't work: an emptied
        // RemoteTech record makes Kerbalism's own UpdateTransmitters throw first, so DETweaks' step never runs.)
        object savedPath = pathField?.GetValue(null);
        int e2 = Errs();
        pathField?.SetValue(null, null);
        W("Test only: DETweaks' handle on RemoteTech's GetControlPath taken away");
        Reading c3 = null;
        float tc = Time.realtimeSinceStartup;
        while (Time.realtimeSinceStartup - tc < 30)
        {
            yield return new WaitForSeconds(1f);
            c3 = Read(three);
            if (Near(c3.Base, 0.002 * tf) && Errs() > e2) break;
        }
        W("During the error: " + c3);
        Check(Errs() > e2 && Near(c3.Base, 0.002 * tf) && c3.Linked && c3.Rate > 0 && DETweaks.AdditiveAntennas.Enabled,
            $"during an error each update keeps Kerbalism's own number: zz Three base {c3.Base * 1000:0.###} kB/s, rate {c3.Rate * 1000:0.####} ({Errs() - e2} errors counted)");
        yield return Telemetry(three, "flight-telemetry-three-omnis-during-error");
        pathField?.SetValue(null, savedPath);
        W("Handle put back");
        Reading d3 = null;
        float td = Time.realtimeSinceStartup;
        while (Time.realtimeSinceStartup - td < 30)
        {
            yield return new WaitForSeconds(0.5f);
            d3 = Read(three);
            if (Near(d3.Base, 0.006 * tf)) break;
        }
        W($"After the error, {Time.realtimeSinceStartup - td:0.#}s: " + d3);
        Check(Near(d3.Base, 0.006 * tf) && Near(d3.Rate, 3 * Read(one).Rate, 0.02), $"and adds up again right after: zz Three base {d3.Base * 1000:0.###}, rate {d3.Rate * 1000:0.####} kB/s");
        yield return Telemetry(three, "flight-telemetry-three-omnis-after-error");

        // The log: the first error in full, once; after that only the count at 10, 100, 1000...; never "off for the session".
        string[] first = detweaks.Where(l => l.Contains("Later errors are only counted")).ToArray();
        string[] counts = detweaks.Where(l => l.Contains("errors so far this session")).ToArray();
        int expectCounts = 0;
        for (long n = 10; n <= Errs(); n *= 10) expectCounts++;
        W($"DETweaks errors counted: {Errs()}; first-error lines {first.Length}; count lines {counts.Length} ({string.Join(" / ", counts)})");
        if (first.Length > 0) W("First error as logged: " + first[0].Substring(0, Math.Min(first[0].Length, 900)).Replace('\n', '|'));
        Check(first.Length == 1 && first[0].Contains("NullReferenceException") && first[0].Contains("AdditiveAntennas.LinkInterfaces"),
            "the first error is logged once, with its stack (the NullReferenceException made above, in AdditiveAntennas.LinkInterfaces)");
        Check(counts.Length == expectCounts && !detweaks.Any(l => l.Contains("any more this session")),
            $"later errors only as a count ({counts.Length} count lines for {Errs()} errors), and the sums never switched off for the session");

        // ---- Unloaded, at the Space Center ----
        GamePersistence.SaveGame("persistent", SaveName, SaveMode.OVERWRITE);
        HighLogic.LoadScene(GameScenes.SPACECENTER);
        yield return Arrive(GameScenes.SPACECENTER, 6f);
        Reading u1 = null, u3 = null, ud = null, ur = null, us = null;
        float tu = Time.realtimeSinceStartup;
        while (Time.realtimeSinceStartup - tu < 40)
        {
            yield return new WaitForSeconds(2f);
            u1 = Read(Find("zz One")); u3 = Read(Find("zz Three")); ud = Read(Find("zz Dish")); ur = Read(Find("zz Relay")); us = Read(Find("zz Relayed"));
            if (Near(u1.Base, 0.002 * tf) && Near(u3.Base, 0.006 * tf) && Near(ud.Base, 0.006 * tf) && Near(us.Base, 0.012 * tf) && u1.Rate > 0 && u3.Rate > 0) break;
        }
        foreach (Reading r in new[] { u1, u3, ud, ur, us }) W("Unloaded: " + r);
        Check(!u1.Loaded && !u3.Loaded && !ud.Loaded && !us.Loaded, "all test ships unloaded at the Space Center");
        Check(Near(u1.Base, 0.002 * tf) && Near(u3.Base, 0.006 * tf) && u1.Rate > 0 && Near(u3.Rate, 3 * u1.Rate, 0.02), $"unloaded: three omnis still add up: base {u3.Base * 1000:0.###} vs {u1.Base * 1000:0.###}, rate {u3.Rate * 1000:0.####} vs {u1.Rate * 1000:0.####} kB/s");
        Check(Near(u1.SendEc, 0.02) && Near(u3.SendEc, 0.06), $"unloaded: sending power adds up: {u1.SendEc:0.#####} vs {u3.SendEc:0.#####}");
        Check(Near(ud.Base, 0.006 * tf), $"unloaded: the dish saved aimed at KSC still adds: base {ud.Base * 1000:0.###}");
        Check(Near(us.Base, 0.012 * tf) && us.Rate > 0 && us.Rate <= ur.Rate * 1.0001, $"unloaded: relayed ship 12 kB/s of its own, held to the relay's {ur.Rate * 1000:0.####}: {us.Rate * 1000:0.####} kB/s");
        yield return Shot("ksc-end");
    }
}
