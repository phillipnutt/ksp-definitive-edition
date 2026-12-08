// CoverageCheck: throwaway in-game check of DETweaks' RemoteTech contract coverage fix (CoverageProbe). Not a mod;
// installed only for a D: test run, with the test parts in CoverageTest.cfg. Does nothing unless
// <KSP>/CoverageCheck/run.flag exists. One launch, career save "zz_Coverage" (CC's coverage tracker runs in careers
// only), RemoteTech as Phil plays it (Root, multiplier 0.5, relay rule off) from the save's own RemoteTech_Settings.cfg:
// the runner puts RemoteTechSettingsTest.cfg there before KSP starts (RemoteTech's defaults with Phil's six changes:
// Root, 0.5, map filter Dish, antenna control without connection, flight computer window at 265/121).
// The check never sets RemoteTech's settings. RemoteTech reads that file the first time its settings are asked for
// after a save is loaded; asked at the main menu, it settles on its defaults and later saves them over the file
// (DETweaks 1.6's bug). Settings steps: at the main menu nothing has made RemoteTech settle; in the new career it
// uses the file's values; after a game save, back to the main menu and KSP's own Load (as the Load button), the
// same again; the file stays unchanged through the Tracking Station's map and to the end, apart from Mission
// Control's omni line, which RemoteTech writes for the tracking station's level.
// Ships laid out like Phil's network (CovRelay: omnis 1.5 Mm + 3 Mm, four RA-0-8-like dishes):
//   zz Signal I-IV        keostationary ring; II and IV with their 3 Mm omni off (as Phil's); dishes at both ring
//                         neighbours, Signal I also at KSC
//   zz Mun Signal I-III   Mun, 500 km, 120 degrees apart; 3 Mm omni off; dishes at each other and at Signals I and III
// and, for the later steps, removed in turn in the Tracking Station:
//   zz Minmus Relay I-III Minmus, 500 km, 120 degrees apart; dishes at each other and at Signals I and III
//   zz Wide Dish          keostationary, facing Minmus: a 75 Gm dish with a 5 degree cone aimed at Minmus (the body)
//   zz Minmus Dish        keostationary, facing Minmus: an RA-0-8-like dish (0.03 degrees) aimed at Minmus
//   zz Spare Dish         keostationary: an RA-0-8-like dish aimed at "Active Vessel" (as Phil plans)
// CC's tracker checks one spot per tick (every 20th physics tick); the check sets that to every tick and waits for a
// full round of every body's 20 spots after each change, counted on the tracker's own counter.
// Steps: everything (Minmus relays: Minmus at least 19/20); Minmus relays gone (the two Minmus-aimed dishes);
// the wide dish gone (the RA-0-8 at Minmus alone); that gone too (only the Active Vessel dish: Minmus 0/20, the range
// line reaches Minmus, the Minmus network contract's requirements); the same with the fix off (CC's own numbers);
// the spare dish gone: Phil's layout, fix off (before) and on (after); time per RemoteTech link test, fix on and off;
// the error test (the patch's handle taken away: logged once, CC's own numbers back).
// Output: <KSP>/CoverageCheck/results.log. Ends with [COVERAGE-CHECK-DONE] and quits KSP.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;
using ContractConfigurator;
using ContractConfigurator.RemoteTech;
using RTApi = RemoteTech.API.API;
using DETweaks;
using Debug = UnityEngine.Debug;

[KSPAddon(KSPAddon.Startup.MainMenu, true)]
public class CoverageCheck : MonoBehaviour
{
    const string SaveName = "zz_Coverage";
    static string Root => Path.Combine(KSPUtil.ApplicationRootPath, "CoverageCheck");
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
        W("DETweaks lines in the log: " + string.Join(" / ", detweaks.Select(l => l.Length > 600 ? l.Substring(0, 600) + "..." : l).ToArray()));
        W("Errors and exceptions logged during the check: " + errors.Count);
        foreach (string e in errors.Take(60)) W("  " + e);
        Check(errors.Count == 0, "no errors or exceptions during the check");
        W($"[COVERAGE-CHECK-DONE] {pass} pass, {fail} fail");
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

    // A scene change says it has arrived as soon as it starts; RemoteTech's core starts with the scene's first frames.
    IEnumerator Core(string where)
    {
        float t0 = Time.realtimeSinceStartup;
        while (RemoteTech.RTCore.Instance == null && Time.realtimeSinceStartup - t0 < 60) yield return new WaitForSeconds(0.5f);
        W($"RemoteTech's core in the {where}: {(RemoteTech.RTCore.Instance != null ? "running" : "MISSING")} after {Time.realtimeSinceStartup - t0:0}s more");
        if (RemoteTech.RTCore.Instance == null) Check(false, $"RemoteTech runs in the {where}");
        else yield return new WaitForSeconds(2f);
    }

    // ---- Ships ----

    // A one-part ship saved as a flown ship would have it (as in MapCheck): a craft file with the part alone, loaded,
    // then the part saved with its modules; antennas written as RemoteTech saves them after flying. omniOn: one per
    // omni, in order (null: all on). dishTargets: one per dish, in order; a dish without one is off, as Phil's spares.
    Vessel Spawn(string name, string partName, Orbit orbit, Guid id, bool[] omniOn, params Guid[] dishTargets)
    {
        var craft = new ConfigNode();
        craft.AddValue("ship", name);
        craft.AddValue("version", "1.12.5");
        craft.AddValue("description", "CoverageCheck test craft");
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
        int dish = 0, omni = 0;
        var said = new List<string>();
        for (int i = 0; i < modules.Length; i++)
        {
            string mod = modules[i].GetValue("name");
            if (mod == "ModuleSPU") modules[i].SetValue("IsRTPowered", "True", true);
            if (mod != "ModuleRTAntenna") continue;
            var a = i < prefab.Count ? prefab[i] as RemoteTech.Modules.ModuleRTAntenna : null;
            if (a == null) { W($"{name}: module {i} isn't the part's antenna {i}"); continue; }
            bool isDish = a.DishAngle > 0f;
            bool on = isDish ? dish < dishTargets.Length && dishTargets[dish] != Guid.Empty : omniOn == null || omni >= omniOn.Length || omniOn[omni];
            modules[i].SetValue("IsRTActive", on ? "True" : "False", true);
            modules[i].SetValue("IsRTPowered", "True", true);
            modules[i].SetValue("RTOmniRange", (on ? Math.Max(0f, a.Mode1OmniRange) : 0f).ToString("R", CultureInfo.InvariantCulture), true);
            modules[i].SetValue("RTDishRange", (on ? Math.Max(0f, a.Mode1DishRange) : 0f).ToString("R", CultureInfo.InvariantCulture), true);
            if (isDish)
            {
                modules[i].SetValue("RTDishCosAngle", Math.Cos(a.DishAngle / 2 * Math.PI / 180).ToString("R", CultureInfo.InvariantCulture), true);
                if (on) { modules[i].SetValue("RTAntennaTarget", dishTargets[dish].ToString(), true); said.Add($"dish {a.DishAngle} deg > {Label(dishTargets[dish])}"); }
                dish++;
            }
            else { said.Add($"omni {a.Mode1OmniRange / 1e6:0.#} Mm {(on ? "on" : "off")}"); omni++; }
        }
        ConfigNode vn = ProtoVessel.CreateVesselNode(name, VesselType.Relay, orbit, 0, new[] { part });
        vn.SetValue("pid", id.ToString("N"), true);
        ProtoVessel pv = HighLogic.CurrentGame.AddVessel(vn);
        W($"Spawned {name} ({partName}): " + string.Join("; ", said.ToArray()));
        return pv?.vesselRef;
    }

    readonly Dictionary<Guid, string> labels = new Dictionary<Guid, string>();
    string Label(Guid g) => labels.TryGetValue(g, out string s) ? s : g.ToString();
    static Vessel Find(string name) => FlightGlobals.Vessels.FirstOrDefault(x => x.vesselName == name);
    static double Wrap(double d) { while (d > 180) d -= 360; while (d < -180) d += 360; return d; }

    // ---- CC's tracker ----

    static readonly BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    // ---- RemoteTech's settings: read from the save, never set by the check ----

    static readonly string[] SettingKeys = { "RangeModelType", "MultipleAntennaMultiplier", "MapFilter", "ControlAntennaWithoutConnection",
        "FCWinPosX", "FCWinPosY", "SignalRelayEnabled", "RangeMultiplier" };
    static string SaveSettingsFile => Path.Combine(Path.Combine(Path.Combine(KSPUtil.ApplicationRootPath, "saves"), SaveName), "RemoteTech_Settings.cfg");
    static string ExpectedFile => Path.Combine(Root, "expected-RemoteTech_Settings.cfg");

    // RemoteTech's settings object as it stands, looked at without asking for it (RTSettings.Instance would settle it).
    void MenuSettings(string when)
    {
        object s = typeof(RemoteTech.RTSettings).GetField("_instance", Any).GetValue(null);
        FieldInfo loaded = s == null ? null : s.GetType().GetField("SettingsLoaded", Any);
        bool settled = loaded != null && (bool)loaded.GetValue(s);
        W($"{when}: RemoteTech's settings {(s == null ? "not made yet" : loaded == null ? "made (no SettingsLoaded field?)" : settled ? "SETTLED already, before any save is loaded" : "made, waiting for a save to be loaded")}; "
            + $"DETweaks coverage fix patched {CoverageProbe.Enabled}");
        Check(s == null || (loaded != null && !settled), $"{when}: nothing made RemoteTech settle on its settings at the main menu");
    }

    static bool Same(Type t, object have, string want)
    {
        if (want == null || have == null) return false;
        try
        {
            want = want.Trim();
            if (t.IsEnum) return Convert.ToInt64(have) == Convert.ToInt64(Enum.Parse(t, want, true));
            if (t == typeof(bool)) return (bool)have == bool.Parse(want);
            if (t == typeof(float) || t == typeof(double) || t == typeof(int)) return Math.Abs(Convert.ToDouble(have) - double.Parse(want, CultureInfo.InvariantCulture)) < 1e-6;
            return Convert.ToString(have, CultureInfo.InvariantCulture) == want;
        }
        catch { return false; }
    }

    // RemoteTech's settings in play against the save's file as the runner wrote it; then the file itself.
    void SettingsMatchSave(string when)
    {
        ConfigNode want = File.Exists(ExpectedFile) ? ConfigNode.Load(ExpectedFile)?.GetNode("RemoteTechSettings") : null;
        object s = RemoteTech.RTSettings.Instance;
        var shown = new List<string>();
        var diffs = new List<string>();
        foreach (string k in SettingKeys)
        {
            FieldInfo f = s.GetType().GetField(k, Any);
            object have = f?.GetValue(s);
            shown.Add(k + " " + Convert.ToString(have, CultureInfo.InvariantCulture));
            if (f == null || !Same(f.FieldType, have, want?.GetValue(k))) diffs.Add($"{k} {Convert.ToString(have, CultureInfo.InvariantCulture)}, the save says {want?.GetValue(k)}");
        }
        W($"{when}: RemoteTech's settings: " + string.Join(", ", shown.ToArray()));
        Check(want != null && diffs.Count == 0, $"{when}: RemoteTech uses the save's own RemoteTech_Settings.cfg"
            + (diffs.Count > 0 ? " (" + string.Join("; ", diffs.ToArray()) + ")" : ""));
        FileUnchanged(when);
    }

    // Line by line, except the ground stations' "Omni = " lines: RemoteTech writes Mission Control's omni for the
    // tracking station's level (UpgradeableOmni), 4 Mm in a new career against the file's 30 Mm (run 3, 12-07).
    static bool LevelLine(string line) => line.Trim().StartsWith("Omni =");

    void FileUnchanged(string when)
    {
        bool there = File.Exists(SaveSettingsFile) && File.Exists(ExpectedFile);
        string[] have = there ? File.ReadAllLines(SaveSettingsFile) : new string[0];
        string[] want = there ? File.ReadAllLines(ExpectedFile) : new string[0];
        var diffs = new List<string>();
        bool omniMoved = false;
        for (int i = 0; i < Math.Max(have.Length, want.Length); i++)
        {
            string h = i < have.Length ? have[i] : "(none)", w = i < want.Length ? want[i] : "(none)";
            if (h == w) continue;
            if (LevelLine(h) && LevelLine(w)) { omniMoved = true; continue; }
            diffs.Add($"line {i + 1}: \"{h.Trim()}\", was \"{w.Trim()}\"");
        }
        bool same = there && diffs.Count == 0;
        W($"{when}: the save's RemoteTech_Settings.cfg {(!there ? "MISSING" : same ? "unchanged" : "CHANGED")}"
            + (omniMoved ? " (apart from Mission Control's omni for the tracking station's level)" : "")
            + (there ? $" (last written {File.GetLastWriteTime(SaveSettingsFile):HH:mm:ss})" : "")
            + (diffs.Count > 0 ? ": " + string.Join("; ", diffs.Take(8).ToArray()) : ""));
        Check(same, $"{when}: the save's RemoteTech_Settings.cfg is unchanged, apart from Mission Control's level-based omni");
    }

    static object TrackerField(string name) => typeof(RemoteTechProgressTracker).GetField(name, Any).GetValue(RemoteTechProgressTracker.Instance);
    static int Count(CelestialBody b) => (int)Math.Round(RemoteTechProgressTracker.GetCoverage(b) * 20);

    // Waits until CC has checked every spot on every body again (one full round after now), on its own counter.
    IEnumerator Round(string why)
    {
        int need = FlightGlobals.Bodies.Count * 20 + 20;
        int start = (int)TrackerField("nextCheck");
        float t0 = Time.realtimeSinceStartup;
        while ((int)TrackerField("nextCheck") - start < need && Time.realtimeSinceStartup - t0 < 90) yield return new WaitForSeconds(0.5f);
        int done = (int)TrackerField("nextCheck") - start;
        W($"  ({why}: {done} spot checks in {Time.realtimeSinceStartup - t0:0.0}s{(done < need ? ", SHORT of a full round " + need : "")})");
    }

    string Numbers(CelestialBody k, CelestialBody m, CelestialBody mi) => $"Kerbin {Count(k)}/20, Mun {Count(m)}/20, Minmus {Count(mi)}/20";

    void Remove(params string[] names)
    {
        foreach (string n in names)
        {
            Vessel v = Find(n);
            if (v == null) { W("  (no " + n + " to remove)"); continue; }
            HighLogic.CurrentGame.flightState.protoVessels.Remove(v.protoVessel);
            v.Die();
        }
        W("Removed " + string.Join(", ", names));
    }

    // The Minmus network contract's requirements, as CC itself checks them.
    void Requirements(string when, bool expectAll)
    {
        ContractType ct = ContractType.GetContractType("RT_MoonRelay.Minmus");
        if (ct == null)
        {
            W("No contract type RT_MoonRelay.Minmus; known RT_MoonRelay types: " + string.Join(", ", ContractType.AllValidContractTypeNames.Where(n => n.StartsWith("RT_MoonRelay")).ToArray()));
            Check(false, $"{when}: found the Minmus network contract");
            return;
        }
        var cc = new ConfiguredContract();
        var results = new List<string>();
        bool all = true;
        foreach (ContractRequirement r in ct.Requirements)
        {
            bool ok;
            try { ok = r.CheckRequirement(cc); }
            catch (Exception e) { ok = false; results.Add(r.Name + " threw " + e.GetType().Name + ": " + e.Message); }
            results.Add($"{r.Name} ({r.GetType().Name}) {(ok ? "met" : "NOT met")}");
            all &= ok;
        }
        W($"{when}: the Minmus network contract's requirements: " + string.Join("; ", results.ToArray()));
        Check(all == expectAll, $"{when}: all the Minmus network contract's requirements {(expectAll ? "met" : "not all met")}");
    }

    // ---- The check ----

    IEnumerator Run()
    {
        yield return new WaitForSeconds(3f);
        W($"DETweaks coverage fix: patched {CoverageProbe.Enabled}, failed {CoverageProbe.Failed}, reference {CoverageProbe.ReferenceFrom} {CoverageProbe.ReferenceOmni / 1e6:0.###} Mm");
        Check(CoverageProbe.Enabled && !CoverageProbe.Failed, "DETweaks patched CC's test probe and RemoteTech's dish test (CoverageProbe.cfg on)");
        Check(CoverageProbe.ReferenceFrom == "Communotron 16" && Math.Abs(CoverageProbe.ReferenceOmni - 2.5e6) < 1, "the test probe's antenna is read from the Communotron 16: 2.5 Mm");
        foreach (string p in new[] { "CovRelay", "CovWideDish" })
        {
            AvailablePart ap = PartLoader.getPartInfoByName(p);
            int ants = ap == null ? 0 : ap.partPrefab.Modules.Cast<PartModule>().Count(m => m.moduleName == "ModuleRTAntenna");
            Check(ap != null && ants == (p == "CovRelay" ? 6 : 2), $"test part {p} has its test antennas ({ants})");
        }

        // RemoteTech runs in the Space Center only when a mod asks (API.EnableInSPC); in the pack Kerbalism does. Test only.
        RTApi.EnableInSPC(true);
        W("Test only: RemoteTech switched on in the Space Center, as Kerbalism does in the pack");
        W($"Test settings file: {(File.Exists(SaveSettingsFile) ? "in the save folder" : "MISSING from the save folder")}, expected copy {(File.Exists(ExpectedFile) ? "there" : "MISSING")}");
        MenuSettings("1st main menu (after every mod's start)");

        // ---- Career save ----
        GameParameters gp = GameParameters.GetDefaultParameters(Game.Modes.CAREER, GameParameters.Preset.Normal);
        foreach (AssemblyLoader.LoadedAssembly a in AssemblyLoader.loadedAssemblies)
        {
            Type ctb = a.assembly.GetType("ClickThroughFix.CTB", false);
            if (ctb == null) continue;
            object node = typeof(GameParameters).GetMethod("CustomParams", new[] { typeof(Type) })?.Invoke(gp, new object[] { ctb });
            FieldInfo f = ctb.GetField("showPopup", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (node != null && f != null) { f.SetValue(node, false); W("ClickThroughBlocker's per-save question switched off"); }
        }
        Game g = GamePersistence.CreateNewGame(SaveName, Game.Modes.CAREER, gp, "Squad/Flags/default", GameScenes.SPACECENTER, EditorFacility.VAB);
        HighLogic.CurrentGame = g;
        HighLogic.SaveFolder = SaveName;
        g.startScene = GameScenes.SPACECENTER;
        g.Start();
        W("Created career save " + SaveName);
        yield return Arrive(GameScenes.SPACECENTER, 6f);
        yield return Core("Space Center");
        if (RemoteTech.RTCore.Instance == null) yield break;

        SettingsMatchSave("New career, Space Center");
        var rts = RemoteTech.RTSettings.Instance;
        var gs = RemoteTech.RTCore.Instance.Network.GroundStations;
        Guid ksc = gs.Keys.First();
        labels[ksc] = "KSC";
        W($"RemoteTech: {rts.RangeModelType}, multiplier {rts.MultipleAntennaMultiplier}, range multiplier {rts.RangeMultiplier}, relay rule {rts.SignalRelayEnabled} (the save's own; the check sets none); {gs.Values.First().Name} omni {gs.Values.First().Antennas.Max(x => x.Omni) / 1e6:0.#} Mm");

        // The contract's "antenna and generator unlocked" lines: one part of each, researched and bought (test only).
        foreach (string objective in new[] { "Antenna", "Generator" })
            try
            {
                if (ResearchAndDevelopment.Instance == null) { W("Test only: no R&D in this save yet; nothing researched"); break; }
                AvailablePart ap = PartLoader.LoadedPartsList.FirstOrDefault(p => p.partPrefab != null && p.partPrefab.Modules != null
                    && !string.IsNullOrEmpty(p.TechRequired) && p.partPrefab.HasValidContractObjective(objective));
                if (ap == null) { W("Test only: no part counts as " + objective); continue; }
                ProtoTechNode n = ResearchAndDevelopment.Instance.GetTechState(ap.TechRequired)
                    ?? new ProtoTechNode { techID = ap.TechRequired, partsPurchased = new List<AvailablePart>() };
                n.state = RDTech.State.Available;
                if (n.partsPurchased == null) n.partsPurchased = new List<AvailablePart>();
                if (!n.partsPurchased.Contains(ap)) n.partsPurchased.Add(ap);
                ResearchAndDevelopment.Instance.SetTechState(ap.TechRequired, n);
                W($"Test only: {objective}: {ap.title} ({ap.name}) researched ({ap.TechRequired}) and bought");
            }
            catch (Exception e) { W($"Test only: couldn't research a part for {objective}: {e.GetType().Name}: {e.Message}"); }

        // ---- Phil's network, roughly, and the extra ships ----
        CelestialBody kerbin = FlightGlobals.GetHomeBody();
        CelestialBody mun = FlightGlobals.Bodies.First(b => b.bodyName == "Mun");
        CelestialBody minmus = FlightGlobals.Bodies.First(b => b.bodyName == "Minmus");
        double keo = Math.Pow(kerbin.gravParameter * Math.Pow(kerbin.rotationPeriod / (2 * Math.PI), 2), 1.0 / 3.0);
        double kscLon = kerbin.GetLongitude(gs.Values.First().Position);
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
        string[] sig = { "zz Signal I", "zz Signal II", "zz Signal III", "zz Signal IV" };
        string[] munSig = { "zz Mun Signal I", "zz Mun Signal II", "zz Mun Signal III" };
        string[] minRel = { "zz Minmus Relay I", "zz Minmus Relay II", "zz Minmus Relay III" };
        var id = new Dictionary<string, Guid>();
        foreach (string n in sig.Concat(munSig).Concat(minRel).Concat(new[] { "zz Wide Dish", "zz Minmus Dish", "zz Spare Dish" })) { id[n] = Guid.NewGuid(); labels[id[n]] = n; }
        Guid av = (Guid)typeof(RemoteTech.NetworkManager).GetField("ActiveVesselGuid", Any).GetValue(null);
        Guid minmusGuid = RTApi.GetCelestialBodyGuid(minmus);
        labels[av] = "Active Vessel";
        labels[minmusGuid] = "Minmus (the body)";

        double[] sigLon = { -25, 65, 155, 245 };
        for (int i = 0; i < 4; i++)
        {
            var t = new List<Guid> { id[sig[(i + 1) % 4]], id[sig[(i + 3) % 4]] };
            if (i == 0) t.Add(ksc);
            Spawn(sig[i], "CovRelay", Keo(sigLon[i]), id[sig[i]], new[] { true, i % 2 == 0 }, t.ToArray());
        }
        for (int i = 0; i < 3; i++)
            Spawn(munSig[i], "CovRelay", new Orbit(0, 0, mun.Radius + 500000, 0, 0, i * 2 * Math.PI / 3, now, mun), id[munSig[i]], new[] { true, false },
                id[munSig[(i + 1) % 3]], id[munSig[(i + 2) % 3]], id[sig[0]], id[sig[2]]);
        for (int i = 0; i < 3; i++)
            Spawn(minRel[i], "CovRelay", new Orbit(0, 0, minmus.Radius + 500000, 0, 0, i * 2 * Math.PI / 3, now, minmus), id[minRel[i]], new[] { true, false },
                id[minRel[(i + 1) % 3]], id[minRel[(i + 2) % 3]], id[sig[0]], id[sig[2]]);
        Vector3d toMinmus = (minmus.position - kerbin.position).normalized;
        double facing = Enumerable.Range(0, 72).Select(k => k * 5.0 - 180)
            .OrderByDescending(l => Vector3d.Dot((Keo(l).getPositionAtUT(now) - kerbin.position).normalized, toMinmus)).First();
        W($"KSC at longitude {kscLon:0.#}; keostationary radius {keo / 1000:0} km; facing Minmus: {facing:0} degrees from KSC");
        Spawn("zz Wide Dish", "CovWideDish", Keo(facing - 4), id["zz Wide Dish"], null, minmusGuid);
        Spawn("zz Minmus Dish", "CovRelay", Keo(facing + 4), id["zz Minmus Dish"], new[] { true, false }, minmusGuid);
        Spawn("zz Spare Dish", "CovRelay", Keo(110), id["zz Spare Dish"], new[] { true, false }, av);
        int flags = 0;
        foreach (ScenarioModule m in ScenarioRunner.GetLoadedModules())
            if (m is ScenarioNewGameIntro intro) { intro.kscComplete = intro.editorComplete = intro.tsComplete = true; flags++; }
        foreach (ProtoScenarioModule p in HighLogic.CurrentGame.scenarios)
            if (p.moduleName == "ScenarioNewGameIntro" && p.GetData() != null)
                foreach (string k in new[] { "kscComplete", "editorComplete", "tsComplete" }) { p.GetData().SetValue(k, "True", true); flags++; }
        W($"Test only: stock's welcome boxes marked as seen ({flags})");
        GamePersistence.SaveGame("persistent", SaveName, SaveMode.OVERWRITE);
        FileUnchanged("After a game save in the Space Center");

        // ---- Back to the main menu, then KSP's own Load, as the Load button does ----
        HighLogic.LoadScene(GameScenes.MAINMENU);
        yield return Arrive(GameScenes.MAINMENU, 4f);
        MenuSettings("2nd main menu");
        MainMenu menu = FindObjectOfType<MainMenu>();
        MethodInfo load = typeof(MainMenu).GetMethod("OnLoadDialogFinished", Any, null, new[] { typeof(string) }, null);
        Check(menu != null && load != null, "found KSP's own Load (MainMenu.OnLoadDialogFinished)");
        if (menu == null || load == null) yield break;
        load.Invoke(menu, new object[] { SaveName });
        W("Loading " + SaveName + " through KSP's own Load");
        yield return Arrive(GameScenes.SPACECENTER, 6f);
        yield return Core("Space Center after Load");
        if (RemoteTech.RTCore.Instance == null) yield break;
        SettingsMatchSave("After KSP's Load, Space Center");

        // ---- Tracking Station ----
        HighLogic.LoadScene(GameScenes.TRACKSTATION);
        yield return Arrive(GameScenes.TRACKSTATION, 8f);
        yield return Core("Tracking Station");
        if (RemoteTech.RTCore.Instance == null) yield break;
        FileUnchanged("Tracking Station, map up");
        RemoteTechProgressTracker tr = RemoteTechProgressTracker.Instance;
        Check(tr != null, "CC's coverage tracker runs in the career's Tracking Station");
        if (tr == null) yield break;
        int sats = RemoteTech.RTCore.Instance.Satellites.Count();
        var connected = id.Keys.Where(n => Find(n) != null && RTApi.HasConnectionToKSC(Find(n).id)).ToList();
        W($"RemoteTech: {sats} ships; connected home: {connected.Count} ({string.Join(", ", id.Keys.Except(connected).Select(n => "not " + n).ToArray())})");
        Check(connected.Count == id.Count, $"all {id.Count} test ships are in RemoteTech's network and linked home");
        typeof(RemoteTechProgressTracker).GetField("UPDATE_INTERVAL", Any).SetValue(tr, 1);
        W($"Test only: CC checks a spot every physics tick (was every 20th); {FlightGlobals.Bodies.Count} bodies x 20 spots a round");
        yield return Round("first round");

        // 1. Everything: three Minmus relays.
        W("1. All ships, fix on: " + Numbers(kerbin, mun, minmus));
        Check(Count(minmus) >= 19, $"three relays around Minmus: Minmus at least 19/20, the contract's 95% ({Count(minmus)}/20)");

        // 2. Minmus relays gone: the two dishes aimed at Minmus.
        Remove(minRel);
        yield return new WaitForSeconds(2f);
        yield return Round("Minmus relays gone");
        int both = Count(minmus);
        W("2. No Minmus relays; a wide dish and an RA-0-8 aimed at Minmus, fix on: " + Numbers(kerbin, mun, minmus));
        Check(both >= 4 && both <= 18, $"a long dish aimed at Minmus (the body) still covers the spots it sees: Minmus {both}/20");

        // 3. The wide dish gone: the RA-0-8 aimed at Minmus alone.
        Remove("zz Wide Dish");
        yield return new WaitForSeconds(2f);
        yield return Round("wide dish gone");
        int ra08 = Count(minmus);
        W("3. Only the RA-0-8 aimed at Minmus, fix on: " + Numbers(kerbin, mun, minmus));
        Check(ra08 <= 2, $"an RA-0-8 aimed at Minmus covers at most a spot or two (its cone is 0.03 degrees, about 25 km wide there): Minmus {ra08}/20");

        // 4. Only the dish aimed at Active Vessel.
        Remove("zz Minmus Dish");
        yield return new WaitForSeconds(2f);
        yield return Round("Minmus dish gone");
        double range = tr.ActiveRange(kerbin);
        if (range < minmus.orbit.semiMajorAxis)
        {
            // CC works this out on RemoteTech's updates (RemoteTechAssistant); if none came in the Tracking Station, run
            // CC's own update once for each ship, as those updates would.
            try
            {
                MethodInfo upd = typeof(RemoteTechProgressTracker).GetMethod("OnRemoteTechUpdate", Any);
                int n = 0;
                foreach (RemoteTech.VesselSatellite vs in RemoteTech.RTCore.Instance.Satellites) { upd.Invoke(tr, new object[] { vs }); n++; }
                W($"  (CC's active vessel range was {range / 1e6:0.###} Mm in the Tracking Station; ran CC's own update for {n} ships)");
                range = tr.ActiveRange(kerbin);
            }
            catch (Exception e) { W("  (couldn't run CC's own range update: " + e.GetType().Name + ": " + e.Message + ")"); }
        }
        W($"4. A spare RA-0-8 aimed at Active Vessel, fix on: {Numbers(kerbin, mun, minmus)}; CC's active vessel range for Kerbin {range / 1e6:0.###} Mm (Minmus orbit {minmus.orbit.semiMajorAxis / 1e6:0.#} Mm)");
        Check(Count(minmus) == 0, $"the dish aimed at Active Vessel doesn't cover Minmus: Minmus {Count(minmus)}/20");
        Check(range >= minmus.orbit.semiMajorAxis, "the contract's other line: CC's active vessel range for Kerbin reaches Minmus's distance");
        Check(Count(kerbin) == 20 && Count(mun) == 20, "Kerbin and Mun stay 20/20");
        Requirements("4. fix on", true);
        CoverageProbe.Enabled = false;
        yield return Round("fix off");
        W("4b. The same, fix off (CC's own numbers): " + Numbers(kerbin, mun, minmus));
        Check(Count(minmus) >= 12, $"fix off: CC's own test probe counts Minmus as mostly covered, with no ship there ({Count(minmus)}/20)");
        Requirements("4b. fix off", Count(minmus) <= 14);

        // 5. Phil's layout: before and after.
        Remove("zz Spare Dish");
        yield return new WaitForSeconds(2f);
        yield return Round("spare dish gone, fix off");
        int bk = Count(kerbin), bm = Count(mun), bmi = Count(minmus);
        W("5. BEFORE (fix off, Phil's layout): " + Numbers(kerbin, mun, minmus));
        CoverageProbe.Enabled = true;
        yield return Round("fix on");
        W("5. AFTER (fix on, Phil's layout): " + Numbers(kerbin, mun, minmus));
        Check(bk == 20 && bm == 20 && bmi >= 8, $"before: Kerbin 20, Mun 20, Minmus inflated ({bk}, {bm}, {bmi})");
        Check(Count(kerbin) == 20 && Count(mun) == 20 && Count(minmus) == 0, $"after: Kerbin 20/20, Mun 20/20, Minmus 0/20 ({Count(kerbin)}, {Count(mun)}, {Count(minmus)})");

        // Time per RemoteTech link test, fix on and off (the patch is in place either way; off returns at once).
        var all = RemoteTech.RTCore.Instance.Network.ToList();
        object fake = TrackerField("fakeSatellite");
        double PerTest(bool on, bool withFake, int reps)
        {
            CoverageProbe.Enabled = on;
            int tests = 0;
            var sw = Stopwatch.StartNew();
            for (int r = 0; r < reps; r++)
                foreach (RemoteTech.ISatellite a in all)
                {
                    if (withFake) { RemoteTech.NetworkManager.GetLink((RemoteTech.ISatellite)fake, a); tests++; continue; }
                    foreach (RemoteTech.ISatellite b in all) if (a != b) { RemoteTech.NetworkManager.GetLink(a, b); tests++; }
                }
            sw.Stop();
            CoverageProbe.Enabled = true;
            return sw.Elapsed.TotalMilliseconds * 1000.0 / tests;
        }
        try
        {
            PerTest(true, false, 20); PerTest(false, false, 20);
            double on1 = PerTest(true, false, 300), off1 = PerTest(false, false, 300), on2 = PerTest(true, false, 300), off2 = PerTest(false, false, 300);
            double fon = PerTest(true, true, 2000), foff = PerTest(false, true, 2000);
            W($"Time per RemoteTech link test between ships ({all.Count} nodes): fix on {on1:0.00}/{on2:0.00} us, off {off1:0.00}/{off2:0.00} us; " +
              $"with CC's test probe: on {fon:0.00} us, off {foff:0.00} us");
        }
        catch (Exception e) { CoverageProbe.Enabled = true; W("Timing skipped: " + e.GetType().Name + ": " + e.Message); }

        // 6. The error test: the patch's handle taken away.
        int before = detweaks.Count(l => l.Contains("an error in"));
        typeof(CoverageProbe).GetField("antennaTarget", Any).SetValue(null, null);
        W("6. Test only: took away the patch's handle on RemoteTech's antenna target");
        yield return Round("after the error");
        yield return Round("one more round");
        int logged = detweaks.Count(l => l.Contains("an error in")) - before;
        W("6. After the error: " + Numbers(kerbin, mun, minmus) + $"; failed {CoverageProbe.Failed}; error lines {logged}");
        Check(CoverageProbe.Failed && logged == 1, "an error is logged once and the fix steps aside");
        Check(Count(kerbin) == bk && Count(mun) == bm && Math.Abs(Count(minmus) - bmi) <= 1, $"after the error CC's own numbers are back (Minmus {Count(minmus)}/20, before {bmi}/20)");

        // The save's settings at the end: still the file's, and the file unchanged after another game save.
        GamePersistence.SaveGame("persistent", SaveName, SaveMode.OVERWRITE);
        yield return new WaitForSeconds(1f);
        SettingsMatchSave("End, after another game save");
    }
}
