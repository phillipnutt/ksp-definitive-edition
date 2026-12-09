// OrbitCheck: throwaway in-game check of DETweaks' ContractOrbitButtons (Contract Configurator's orbit buttons also
// show and hide KSP's own contract orbits in the Tracking Station). Not a mod; installed only for a D: test run. Does
// nothing unless <KSP>/OrbitCheck/run.flag exists. One launch, career save "zz_Orbits".
// Set-up (test only): Kerbin orbit reached (KSP's progress milestone) and a probe core, an antenna and a generator
// researched (KSP offers satellite contracts only then; run 1 missed the orbit milestone and got none);
// two of KSP's own satellite contracts made the way KSP makes them (ContractSystem.GenerateContract, Offer), the first
// accepted (active), the second left offered; Contract Configurator's four map buttons all off, as in Phil's save.
// Steps, in the Tracking Station:
//   1. first visit, DETweaks on: both orbits hidden (buttons off);
//   2. back to the Space Center, DETweaks switched off, Tracking Station again: KSP's own rule (both orbits drawn);
//   3. DETweaks back on and the filters "changed": both hidden again;
//   4. CC's own button handlers, in turn: offered on, active on, offered off, active off; each time the orbits shown
//      match CC's two settings, and CC's settings flipped as the buttons say;
//   5. the error test (the tweak's handle on CC's setting taken away): logged once, the orbits stay as they were.
// Screenshots at each state. Output: <KSP>/OrbitCheck/results.log. Ends with [ORBIT-CHECK-DONE] and quits KSP.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;
using Contracts;
using FinePrint.Contracts;
using FinePrint.Contracts.Parameters;
using KSPAchievements;
using ContractConfigurator;
using ContractConfigurator.Util;
using DETweaks;
using Debug = UnityEngine.Debug;

[KSPAddon(KSPAddon.Startup.MainMenu, true)]
public class OrbitCheck : MonoBehaviour
{
    const string SaveName = "zz_Orbits";
    static string Root => Path.Combine(KSPUtil.ApplicationRootPath, "OrbitCheck");
    static readonly BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    StreamWriter log;
    int pass, fail, shots;
    readonly List<string> errors = new List<string>();
    readonly List<string> detweaks = new List<string>();
    Guid activeId, offeredId;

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
        W($"[ORBIT-CHECK-DONE] {pass} pass, {fail} fail");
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

    // ---- Reading what's drawn ----

    static Contract Find(Guid id) => ContractSystem.Instance?.Contracts.FirstOrDefault(c => c.ContractGuid == id);
    static SpecificOrbitParameter OrbitOf(Contract c) => c?.AllParameters.OfType<SpecificOrbitParameter>().FirstOrDefault();

    // KSP keeps the drawn orbit in the parameter's own orbitRenderer (gone a frame after CleanupRenderer).
    static bool Drawn(Contract c)
    {
        SpecificOrbitParameter p = OrbitOf(c);
        if (p == null) return false;
        UnityEngine.Object r = typeof(SpecificOrbitParameter).GetField("orbitRenderer", Any)?.GetValue(p) as UnityEngine.Object;
        return r != null;
    }

    static ContractConfiguratorParameters CC => HighLogic.CurrentGame.Parameters.CustomParams<ContractConfiguratorParameters>();

    string Describe(Contract c)
    {
        SpecificOrbitParameter p = OrbitOf(c);
        if (c == null || p == null) return "(missing)";
        CelestialBody body = typeof(SpecificOrbitParameter).GetField("TargetBody", Any)?.GetValue(p) as CelestialBody;
        return $"\"{c.Title}\" ({c.ContractState}, {body?.bodyName}, sma {p.Orbit.semiMajorAxis / 1000:0} km, inc {p.Orbit.inclination:0.#})";
    }

    IEnumerator State(string name, bool wantOffered, bool wantActive)
    {
        yield return new WaitForSeconds(1f);
        Contract a = Find(activeId), o = Find(offeredId);
        bool da = Drawn(a), dof = Drawn(o);
        W($"{name}: CC's buttons offered {CC.DisplayOfferedOrbits}, active {CC.DisplayActiveOrbits}; drawn: offered {dof}, active {da}; DETweaks applied {ContractOrbitButtons.Applied} times");
        Check(a != null && o != null && dof == wantOffered && da == wantActive,
            $"{name}: offered orbit {(wantOffered ? "shown" : "hidden")}, active orbit {(wantActive ? "shown" : "hidden")}");
        yield return Shot(name);
    }

    IEnumerator Shot(string name)
    {
        try
        {
            // Look at both contract orbits from their body (or from Kerbin if they're around different bodies).
            Contract a = Find(activeId), o = Find(offeredId);
            var ps = new[] { OrbitOf(a), OrbitOf(o) }.Where(p => p != null).ToArray();
            var bodies = ps.Select(p => typeof(SpecificOrbitParameter).GetField("TargetBody", Any)?.GetValue(p) as CelestialBody).Where(b => b != null).Distinct().ToArray();
            CelestialBody look = bodies.Length == 1 ? bodies[0] : FlightGlobals.GetHomeBody();
            double reach = ps.Max(p =>
            {
                CelestialBody b = typeof(SpecificOrbitParameter).GetField("TargetBody", Any)?.GetValue(p) as CelestialBody;
                return (b == look || b == null ? 0 : b.orbit.semiMajorAxis) + p.Orbit.ApR;
            });
            PlanetariumCamera.fetch.SetTarget(look);
            PlanetariumCamera.fetch.SetDistance((float)(reach * 2.6 / ScaledSpace.ScaleFactor));
        }
        catch (Exception e) { W("  (camera not moved: " + e.GetType().Name + ": " + e.Message + ")"); }
        yield return new WaitForSeconds(1.5f);
        string file = Path.Combine(Root, $"{++shots:00}-{name.Replace(' ', '-').Replace(",", "").Replace("'", "").Replace("(", "").Replace(")", "").Replace(":", "")}.png");
        ScreenCapture.CaptureScreenshot(file);
        yield return new WaitForSeconds(1.5f);
        W("  screenshot " + Path.GetFileName(file));
    }

    IEnumerator Click(string method)
    {
        TrackingStationUI ui = FindObjectOfType<TrackingStationUI>();
        MethodInfo m = typeof(TrackingStationUI).GetMethod(method, Any);
        if (ui == null || m == null) { Check(false, "found Contract Configurator's button " + method); yield break; }
        m.Invoke(ui, null);
        W("Clicked (CC's own handler): " + method);
        yield return null;
    }

    // ---- The check ----

    IEnumerator Run()
    {
        yield return new WaitForSeconds(3f);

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
        if (ContractSystem.Instance == null || ResearchAndDevelopment.Instance == null) { Check(false, "the career has contracts and R&D"); yield break; }

        // KSP offers satellite contracts once a probe core, an antenna and a generator are researched (test only).
        var unlock = new List<AvailablePart>();
        unlock.Add(PartLoader.LoadedPartsList.FirstOrDefault(p => p.partPrefab != null && p.partPrefab.isControlSource > Vessel.ControlLevel.NONE
            && p.partPrefab.CrewCapacity == 0 && !string.IsNullOrEmpty(p.TechRequired)));
        foreach (string objective in new[] { "Antenna", "Generator" })
            unlock.Add(PartLoader.LoadedPartsList.FirstOrDefault(p => p.partPrefab != null && p.partPrefab.Modules != null
                && !string.IsNullOrEmpty(p.TechRequired) && p.partPrefab.HasValidContractObjective(objective)));
        foreach (AvailablePart ap in unlock.Where(x => x != null))
        {
            ProtoTechNode n = ResearchAndDevelopment.Instance.GetTechState(ap.TechRequired)
                ?? new ProtoTechNode { techID = ap.TechRequired, partsPurchased = new List<AvailablePart>() };
            n.state = RDTech.State.Available;
            if (n.partsPurchased == null) n.partsPurchased = new List<AvailablePart>();
            if (!n.partsPurchased.Contains(ap)) n.partsPurchased.Add(ap);
            ResearchAndDevelopment.Instance.SetTechState(ap.TechRequired, n);
            W($"Test only: {ap.title} ({ap.name}) researched ({ap.TechRequired}) and bought");
        }

        // KSP's SatelliteContract.MeetRequirements also needs the "reached orbit of Kerbin" milestone (test only;
        // CheatComplete is what KSP's own cheat menu uses, so no flight is faked beyond the milestone itself).
        ProgressNode homeOrbit = ProgressTracking.Instance?.FindNode(Planetarium.fetch.Home.name, "Orbit");
        if (homeOrbit != null && !homeOrbit.IsComplete) homeOrbit.CheatComplete();
        if (homeOrbit != null && !homeOrbit.IsComplete) homeOrbit.Complete();
        W($"Test only: {Planetarium.fetch.Home.name} orbit milestone complete: {ProgressTracking.Instance?.NodeComplete(Planetarium.fetch.Home.name, "Orbit")}");

        // Two of KSP's own satellite contracts with an orbit to reach, made as KSP makes them; the first accepted.
        int tries = 0;
        for (int seed = 1; seed < 3000 && (activeId == Guid.Empty || offeredId == Guid.Empty); seed++)
        {
            Contract c = null;
            tries++;
            try { c = ContractSystem.Instance.GenerateContract(seed, Contract.ContractPrestige.Trivial, typeof(SatelliteContract)); }
            catch (Exception e) { if (tries < 3) W("  generate threw: " + e.GetType().Name + ": " + e.Message); }
            if (c == null || OrbitOf(c) == null) continue;
            c.Offer();
            ContractSystem.Instance.Contracts.Add(c);
            if (activeId == Guid.Empty) { c.Accept(); activeId = c.ContractGuid; }
            else offeredId = c.ContractGuid;
        }
        W($"Test only: satellite contracts tried {tries} seeds; active {Describe(Find(activeId))}; offered {Describe(Find(offeredId))}");
        Check(Find(activeId)?.ContractState == Contract.State.Active && Find(offeredId)?.ContractState == Contract.State.Offered,
            "an active and an offered satellite contract of KSP's own, each with an orbit to reach");
        if (Find(activeId) == null || Find(offeredId) == null) yield break;

        // Contract Configurator's four map buttons off, as in Phil's save.
        ContractConfiguratorParameters cc = CC;
        cc.DisplayOfferedOrbits = cc.DisplayActiveOrbits = cc.DisplayOfferedWaypoints = cc.DisplayActiveWaypoints = false;
        W($"Test only: Contract Configurator's map buttons all off (KSP's own offered-orbit setting: {FinePrint.ContractDefs.DisplayOfferedOrbits})");
        GamePersistence.SaveGame("persistent", SaveName, SaveMode.OVERWRITE);

        // 1. First visit, DETweaks on.
        HighLogic.LoadScene(GameScenes.TRACKSTATION);
        yield return Arrive(GameScenes.TRACKSTATION, 6f);
        W($"DETweaks contract orbits: on {ContractOrbitButtons.Enabled}, failed {ContractOrbitButtons.Failed}, applied {ContractOrbitButtons.Applied} times");
        Check(ContractOrbitButtons.Enabled && !ContractOrbitButtons.Failed && ContractOrbitButtons.Applied > 0, "DETweaks found CC's buttons and applied the rule (ContractOrbits.cfg on)");
        W("1. " + Describe(Find(activeId)) + " / " + Describe(Find(offeredId)));
        yield return State("1 buttons off, DETweaks on", false, false);

        // 2. KSP's own rule: DETweaks off, Tracking Station again.
        HighLogic.LoadScene(GameScenes.SPACECENTER);
        yield return Arrive(GameScenes.SPACECENTER, 4f);
        ContractOrbitButtons.Enabled = false;
        HighLogic.LoadScene(GameScenes.TRACKSTATION);
        yield return Arrive(GameScenes.TRACKSTATION, 6f);
        yield return State("2 BEFORE buttons off, KSP's own rule", true, true);

        // 3. DETweaks back on.
        ContractOrbitButtons.Enabled = true;
        GameEvents.OnMapViewFiltersModified.Fire(MapViewFiltering.VesselTypeFilter.None);
        yield return State("3 AFTER buttons off, DETweaks on", false, false);

        // 4. CC's buttons, in turn.
        yield return Click("OfferedOrbitButtonClick");
        Check(CC.DisplayOfferedOrbits && !CC.DisplayActiveOrbits, "CC's offered-orbits setting is on");
        yield return State("4a offered on", true, false);
        yield return Click("ActiveOrbitButtonClick");
        Check(CC.DisplayOfferedOrbits && CC.DisplayActiveOrbits, "CC's active-orbits setting is on");
        yield return State("4b offered and active on", true, true);
        yield return Click("OfferedOrbitButtonClick");
        yield return State("4c active on", false, true);
        yield return Click("ActiveOrbitButtonClick");
        Check(!CC.DisplayOfferedOrbits && !CC.DisplayActiveOrbits, "CC's two orbit settings are off again");
        yield return State("4d both off", false, false);

        // 5. The error test: the tweak's handle on CC's offered-orbits setting taken away.
        int before = detweaks.Count(l => l.Contains("an error"));
        typeof(ContractOrbitButtons).GetField("offeredOrbits", Any).SetValue(null, null);
        W("5. Test only: took away the tweak's handle on CC's offered-orbits setting");
        yield return Click("OfferedOrbitButtonClick");
        yield return new WaitForSeconds(1f);
        int logged = detweaks.Count(l => l.Contains("an error")) - before;
        W($"5. After the error: failed {ContractOrbitButtons.Failed}; error lines {logged}");
        Check(ContractOrbitButtons.Failed && logged == 1, "an error is logged once and the tweak steps aside");
        yield return State("5 after the error, orbits as they were", false, false);
    }
}
