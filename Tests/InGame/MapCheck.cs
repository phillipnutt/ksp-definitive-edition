// MapCheck: throwaway in-game check of DETweaks' map networks (RemoteTech's map lines drawn as networks). Not a mod;
// installed only for a D: test run, with the test parts in MapTest.cfg. Does nothing unless <KSP>/MapCheck/run.flag
// exists. One launch, sandbox save "zz_MapNet", RemoteTech as Phil plays it (Root, multiplier 0.5, relay rule off).
// Ships laid out like Phil's network (all marked Relay unless said):
//   zz Signal I-IV          keostationary ring, each dish aimed at both ring neighbours; Signal I also at KSC, and the
//                           one facing Duna at Duna (the planet)
//   zz Mun Signal I-III     Mun, 500 km equatorial, 120 degrees apart, dishes aimed at each other
//   zz Kerbin-Mun Link I/II Kerbin polar at keostationary height (over the poles); dishes at both Mun-Kerbin links,
//                           and one at a Signal (one way)
//   zz Mun-Kerbin Link I/II Mun polar, 1,000 km up (over the poles); dishes at both Kerbin-Mun links, and one at a Mun
//                           Signal (one way)
//   zz Duna Relay           Duna, its dish aimed at the Signal facing it (one way)
//   zz Cosmographer         probe, Kerbin polar 300 km, omni; zz Mun Probe: probe, Mun polar 300 km, omni
// Checks: a new save has no networks and RemoteTech's lines are hidden; the suggestions are the three groups of dishes
// aimed at each other (as on Phil's network) plus shared orbits; networks made from them draw their own links, rings
// and one line per pair of networks (worked out here from RemoteTech's links); the window opens from its toolbar
// button; "All links"; "Networks look" off puts RemoteTech's own lines back; the focused ship's two routes; zoomed out
// to the solar system the Kerbin networks draw nothing and the long Duna line stays; an error puts RemoteTech's lines
// back, logged once, and the networks return; saved and loaded (a renamed ship stays in, a destroyed one drops out);
// flight map view. Screenshots of each look.
// Output: <KSP>/MapCheck/results.log and *.png. Ends with [MAP-CHECK-DONE] and quits KSP.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;
using RTApi = RemoteTech.API.API;
using DETweaks;

[KSPAddon(KSPAddon.Startup.MainMenu, true)]
public class MapCheck : MonoBehaviour
{
    const string SaveName = "zz_MapNet";
    static string Root => Path.Combine(KSPUtil.ApplicationRootPath, "MapCheck");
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
        W("DETweaks lines in the log: " + string.Join(" / ", detweaks.Select(l => l.Length > 400 ? l.Substring(0, 400) + "..." : l).ToArray()));
        W("Errors and exceptions logged during the check: " + errors.Count);
        foreach (string e in errors.Take(60)) W("  " + e);
        Check(errors.Count == 0, "no errors or exceptions during the check");
        W($"[MAP-CHECK-DONE] {pass} pass, {fail} fail");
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
        foreach (PopupDialog p in FindObjectsOfType<PopupDialog>())
        {
            W("Closed a stock popup: " + p.name);
            try { p.Dismiss(); } catch (Exception e) { W("  (couldn't: " + e.Message + ")"); }
        }
        yield return new WaitForSeconds(0.5f);
        yield return new WaitForEndOfFrame();
        ScreenCapture.CaptureScreenshot(Path.Combine(Root, name + ".png"));
        yield return new WaitForSeconds(1f);
        W($"Screenshot {name}.png (drawn: {Stats()})");
    }

    static string Stats() =>
        $"inside {MapNetworksView.ShownInside}/{MapNetworksView.PairsInside}, between {MapNetworksView.ShownBetween}/{MapNetworksView.PairsBetween}, rings {MapNetworksView.ShownRings}, " +
        $"marks {MapNetworksView.ShownMarks}, science {MapNetworksView.ShownScience}, control {MapNetworksView.ShownControl}, web {MapNetworksView.ShownWeb}, " +
        $"big networks {MapNetworksView.BigNetworks}, labels [{string.Join(", ", MapNetworksView.ShownLabels.ToArray())}], RemoteTech lines {RtLines()}, frames {MapNetworksView.Frames}";

    // RemoteTech's own line objects right now (NetworkRenderer.mLines).
    static int RtLines()
    {
        object r = RemoteTech.RTCore.Instance?.Renderer;
        if (r == null) return -1;
        FieldInfo f = typeof(RemoteTech.NetworkRenderer).GetField("mLines", BindingFlags.NonPublic | BindingFlags.Instance);
        return (f?.GetValue(r) as IList)?.Count ?? -1;
    }

    // ---- Ships ----

    // A one-part ship saved as a flown ship would have it (as in RouteCheck): a craft file with the part alone, loaded,
    // then the part saved with its modules; antennas written as RemoteTech saves them after flying. Its Guid is chosen
    // here, so dishes can be aimed at ships not spawned yet. dishTargets: one per dish, in order.
    Vessel Spawn(string name, string partName, Orbit orbit, VesselType type, Guid id, params Guid[] dishTargets)
    {
        var craft = new ConfigNode();
        craft.AddValue("ship", name);
        craft.AddValue("version", "1.12.5");
        craft.AddValue("description", "MapCheck test craft");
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

    static Vessel Find(string name) => FlightGlobals.Vessels.FirstOrDefault(x => x.vesselName == name);
    static double Wrap(double d) { while (d > 180) d -= 360; while (d < -180) d += 360; return d; }

    // ---- The check ----

    IEnumerator Run()
    {
        yield return new WaitForSeconds(3f);
        Check(MapNetworks.Patched, "DETweaks patched RemoteTech's map lines (MapLines.cfg on)");
        Check(FastestRoute.Enabled && AdditiveAntennas.Enabled, $"fastest route {FastestRoute.Enabled}, additive antennas {AdditiveAntennas.Enabled} (line speeds)");
        foreach (string p in new[] { "NetProbe", "NetRelay" })
        {
            AvailablePart ap = PartLoader.getPartInfoByName(p);
            int ants = ap == null ? 0 : ap.partPrefab.Modules.Cast<PartModule>().Count(m => m.moduleName == "ModuleRTAntenna");
            W($"Test part {p}: {(ap == null ? "MISSING" : ants + " RemoteTech antennas")}");
            Check(ap != null && ants == (p == "NetRelay" ? 5 : 1), $"test part {p} has its test antennas");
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

        var rts = RemoteTech.RTSettings.Instance;
        rts.RangeModelType = RemoteTech.RangeModel.RangeModel.Root;
        rts.MultipleAntennaMultiplier = 0.5;
        rts.SignalRelayEnabled = false;
        rts.MapFilter = RemoteTech.MapFilter.Omni | RemoteTech.MapFilter.Dish | RemoteTech.MapFilter.Path;
        rts.Save();
        var gs = RemoteTech.RTCore.Instance.Network.GroundStations;
        Guid ksc = gs.Keys.First();
        RemoteTech.ISatellite mc = gs.Values.First();
        labels[ksc] = "KSC";
        W($"RemoteTech: {rts.RangeModelType}, multiplier {rts.MultipleAntennaMultiplier}, relay rule {rts.SignalRelayEnabled}, map filter {rts.MapFilter}; {mc.Name} omni {mc.Antennas.Max(x => x.Omni) / 1e6:0.#} Mm");

        // ---- Phil's network, roughly ----
        CelestialBody kerbin = FlightGlobals.GetHomeBody();
        CelestialBody mun = FlightGlobals.Bodies.First(b => b.bodyName == "Mun");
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
            "zz Kerbin-Mun Link I", "zz Kerbin-Mun Link II", "zz Mun-Kerbin Link I", "zz Mun-Kerbin Link II", "zz Duna Relay", "zz Cosmographer", "zz Mun Probe" };
        var id = new Dictionary<string, Guid>();
        foreach (string n in names) { id[n] = Guid.NewGuid(); labels[id[n]] = n; }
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
            Spawn(names[i], "NetRelay", sig[i], VesselType.Relay, id[names[i]], t.ToArray());
        }
        for (int i = 0; i < 3; i++)
            Spawn(names[4 + i], "NetRelay", new Orbit(0, 0, mun.Radius + 500000, 0, 0, i * 2 * Math.PI / 3, now, mun), VesselType.Relay, id[names[4 + i]],
                id[names[4 + (i + 1) % 3]], id[names[4 + (i + 2) % 3]]);
        // Over the poles, so each sees the other planet clear of its own.
        Spawn("zz Kerbin-Mun Link I", "NetRelay", new Orbit(90, 0, keo, 0, 0, Math.PI / 2, now, kerbin), VesselType.Relay, id["zz Kerbin-Mun Link I"],
            id["zz Mun-Kerbin Link I"], id["zz Mun-Kerbin Link II"], id["zz Signal II"]);
        Spawn("zz Kerbin-Mun Link II", "NetRelay", new Orbit(90, 0, keo, 0, 0, 3 * Math.PI / 2, now, kerbin), VesselType.Relay, id["zz Kerbin-Mun Link II"],
            id["zz Mun-Kerbin Link I"], id["zz Mun-Kerbin Link II"], id["zz Signal IV"]);
        Spawn("zz Mun-Kerbin Link I", "NetRelay", new Orbit(90, 0, mun.Radius + 1000000, 0, 0, Math.PI / 2, now, mun), VesselType.Relay, id["zz Mun-Kerbin Link I"],
            id["zz Kerbin-Mun Link I"], id["zz Kerbin-Mun Link II"], id["zz Mun Signal I"]);
        Spawn("zz Mun-Kerbin Link II", "NetRelay", new Orbit(90, 0, mun.Radius + 1000000, 0, 0, 3 * Math.PI / 2, now, mun), VesselType.Relay, id["zz Mun-Kerbin Link II"],
            id["zz Kerbin-Mun Link I"], id["zz Kerbin-Mun Link II"], id["zz Mun Signal II"]);
        Orbit dunaOrbit = Enumerable.Range(0, 36).Select(k => new Orbit(0, 0, duna.Radius + 1000000, 0, 0, k * Math.PI / 18, now, duna))
            .OrderByDescending(o => Vector3d.Dot((o.getPositionAtUT(now) - duna.position).normalized, (kerbin.position - duna.position).normalized)).First();
        Spawn("zz Duna Relay", "NetRelay", dunaOrbit, VesselType.Relay, id["zz Duna Relay"], id[sDuna]);
        Spawn("zz Cosmographer", "NetProbe", new Orbit(90, 0, kerbin.Radius + 300000, 30, 0, 1.0, now, kerbin), VesselType.Probe, id["zz Cosmographer"]);
        Spawn("zz Mun Probe", "NetProbe", new Orbit(90, 0, mun.Radius + 300000, 0, 0, 2.0, now, mun), VesselType.Probe, id["zz Mun Probe"]);
        // Stock's "Welcome to the ..." boxes (a new save's first visits) marked as seen, so they don't cover the shots.
        int flags = 0;
        foreach (ScenarioModule m in ScenarioRunner.GetLoadedModules())
            if (m is ScenarioNewGameIntro intro) { intro.kscComplete = intro.editorComplete = intro.tsComplete = true; flags++; }
        foreach (ProtoScenarioModule p in HighLogic.CurrentGame.scenarios)
            if (p.moduleName == "ScenarioNewGameIntro" && p.GetData() != null)
                foreach (string k in new[] { "kscComplete", "editorComplete", "tsComplete" }) { p.GetData().SetValue(k, "True", true); flags++; }
        W($"Test only: stock's welcome boxes marked as seen ({flags})");
        GamePersistence.SaveGame("persistent", SaveName, SaveMode.OVERWRITE);

        // ---- Tracking Station: a new save ----
        HighLogic.LoadScene(GameScenes.TRACKSTATION);
        yield return Arrive(GameScenes.TRACKSTATION, 10f);
        DENetworks sc = DENetworks.Instance;
        Check(sc != null && MapNetworksView.Instance != null, "Tracking Station: the networks (from the save) and the map drawer are there");
        if (sc == null || MapNetworksView.Instance == null) yield break;
        RemoteTechNet.ReadAt = -1f;
        RemoteTechNet.Refresh();
        int ships = RemoteTechNet.Nodes.Values.Count(n => n.Vessel != null), rtLinks = RemoteTechNet.Links.Count;
        W($"RemoteTech network: {ships} ships, {RemoteTechNet.Nodes.Count - ships} ground stations, {rtLinks} links");
        foreach (RemoteTechNet.Link k in RemoteTechNet.Links.OrderBy(k => k.A.Name).ThenBy(k => k.B.Name))
            W($"  link {k.A.Name} - {k.B.Name}: {(k.Dish ? "dish" : "omni")}, {k.Distance / 1000:0} km, {(k.Speed >= 0 ? (k.Speed.ToString("0.##") + " kB/s") : "speed unknown")}, weight {k.Weight:0.##}");
        Check(ships == names.Length && rtLinks >= 15, $"all {names.Length} test ships in RemoteTech's network, with links ({rtLinks})");
        Check(RemoteTechNet.Links.Any(k => k.A.Name == "zz Duna Relay" || k.B.Name == "zz Duna Relay"), "the Duna relay links home (its dish at the Signal facing Duna, that Signal's dish at Duna)");

        Check(sc.Networks.Count == 0 && sc.Look && !sc.AllLinks, $"a new save starts with no networks, the networks look on, all links off ({sc.Networks.Count}, {sc.Look}, {sc.AllLinks})");
        PlanetariumCamera cam = PlanetariumCamera.fetch;
        void View(MapObject target, float distance, float pitchDeg, float hdgDeg)
        {
            cam.SetTarget(target);
            cam.SetDistance(Mathf.Clamp(distance, cam.minDistance, cam.maxDistance));
            cam.camPitch = pitchDeg * Mathf.Deg2Rad;
            cam.camHdg = hdgDeg * Mathf.Deg2Rad;
        }
        View(kerbin.MapObject, 6200f, 28f, 30f);
        yield return new WaitForSeconds(2.5f);
        Check(MapNetworks.Drawing && RtLines() == 0, $"no networks yet: DETweaks draws the map and RemoteTech's own lines are hidden ({RtLines()})");
        Check(MapNetworksView.ShownInside == 0 && MapNetworksView.ShownBetween == 0 && MapNetworksView.ShownRings == 0, "no networks yet: a quiet map (no network lines or rings)");
        yield return Shot("1-new-save-no-networks");

        // ---- Suggestions ----
        List<MapNetworksWindow.Suggestion> sug = MapNetworksWindow.Suggest();
        foreach (MapNetworksWindow.Suggestion s in sug) W($"Suggestion: {s.Why}: {string.Join(", ", s.Ships.Select(n => n.Name).ToArray())} -> \"{s.Name}\"");
        string Set(IEnumerable<string> l) => string.Join(",", l.OrderBy(x => x).ToArray());
        var dishGroups = sug.Where(s => s.Why.StartsWith("Dishes")).Select(s => Set(s.Ships.Select(n => n.Name))).ToList();
        string keoSet = Set(names.Take(4)), munSet = Set(names.Skip(4).Take(3)), linkSet = Set(names.Skip(7).Take(4));
        Check(dishGroups.Count == 3 && dishGroups.Contains(keoSet) && dishGroups.Contains(munSet) && dishGroups.Contains(linkSet),
            "dishes aimed at each other suggest exactly the three groups (Signals, Mun Signals, the four links), as on Phil's network");
        Check(sug.Any(s => s.Why.StartsWith("Share one orbit (Kerbin, keostationary height, polar)") && s.Ships.Count == 2)
            && sug.Any(s => s.Why.StartsWith("Share one orbit (Mun") && s.Ships.Count == 2) && sug.Count == 5,
            $"shared orbits suggest the link pairs; groups already suggested aren't repeated ({sug.Count} suggestions)");
        Check(!sug.Any(s => s.Ships.Any(n => n.Name == "zz Cosmographer" || n.Name == "zz Mun Probe" || n.Name == "zz Duna Relay")),
            "probes (not marked Relay) and the lone Duna relay are in no suggestion");

        // ---- Networks from the suggestions, named as Phil might ----
        MapNetwork nKeo = MapNetworksWindow.Make(sc, sug.First(s => Set(s.Ships.Select(n => n.Name)) == keoSet));
        MapNetwork nMun = MapNetworksWindow.Make(sc, sug.First(s => Set(s.Ships.Select(n => n.Name)) == munSet));
        MapNetwork nLink = MapNetworksWindow.Make(sc, sug.First(s => Set(s.Ships.Select(n => n.Name)) == linkSet));
        W($"Made networks: \"{nKeo.Name}\" ({MapNetworksView.PaletteNames[nKeo.Colour]}, {nKeo.Ships.Count}), \"{nMun.Name}\" ({MapNetworksView.PaletteNames[nMun.Colour]}, {nMun.Ships.Count}), \"{nLink.Name}\" ({MapNetworksView.PaletteNames[nLink.Colour]}, {nLink.Ships.Count})");
        Check(nKeo.Name == "zz Signal" && nMun.Name == "zz Mun Signal" && nKeo.Colour == 0 && nMun.Colour == 1 && nLink.Colour == 2 && nKeo.Ships.Count == 4 && nMun.Ships.Count == 3 && nLink.Ships.Count == 4,
            "each suggestion makes a network: the shared words as its name, the next free colour (gold, silver, violet), its ships");
        nKeo.Name = "KEO"; nMun.Name = "Mun Signal"; nLink.Name = "Link Daddies";
        var nDuna = new MapNetwork { Name = "Duna Relay", Colour = MapNetworksWindow.FreeColour(sc) };
        sc.Networks.Add(nDuna);
        sc.SetMember(nDuna, Find("zz Duna Relay").persistentId, true);
        W("Renamed them KEO, Mun Signal, Link Daddies; added a one-ship network \"Duna Relay\" (" + MapNetworksView.PaletteNames[nDuna.Colour] + ")");

        // Expected from RemoteTech's own links, worked out here.
        var groupOf = new Dictionary<Guid, int>();
        foreach (RemoteTech.ISatellite s in RemoteTech.RTCore.Instance.Network)
        {
            if (gs.ContainsKey(s.Guid)) { groupOf[s.Guid] = -2; continue; }
            Vessel v = s.parentVessel;
            int gi = v == null ? -1 : sc.Networks.FindIndex(m => m.Ships.Contains(v.persistentId));
            groupOf[s.Guid] = gi;
        }
        var expInside = new HashSet<string>();
        var expPairs = new HashSet<string>();
        foreach (var kv in RemoteTech.RTCore.Instance.Network.Graph)
            foreach (var l in kv.Value)
            {
                if (!groupOf.TryGetValue(kv.Key, out int ga) || !groupOf.TryGetValue(l.Target.Guid, out int gb) || ga == -1 || gb == -1) continue;
                string pair = kv.Key.CompareTo(l.Target.Guid) < 0 ? kv.Key + "|" + l.Target.Guid : l.Target.Guid + "|" + kv.Key;
                if (ga == gb) { if (ga >= 0) expInside.Add(pair); }
                else expPairs.Add(Math.Min(ga, gb) + "|" + Math.Max(ga, gb));
            }
        W($"Expected from RemoteTech's links: {expInside.Count} links inside networks, {expPairs.Count} pairs of networks linked ({string.Join(", ", expPairs.ToArray())})");

        View(kerbin.MapObject, 6200f, 28f, 30f);
        yield return new WaitForSeconds(2.5f);
        W("Kerbin and Mun: " + Stats());
        Check(MapNetworks.Drawing && RtLines() == 0, "with networks: RemoteTech's own lines stay hidden");
        Check(MapNetworksView.PairsInside == expInside.Count && MapNetworksView.ShownInside > 0,
            $"each network's own links are drawn: {MapNetworksView.PairsInside} (expected {expInside.Count}), {MapNetworksView.ShownInside} on screen");
        Check(MapNetworksView.PairsBetween == expPairs.Count && MapNetworksView.ShownBetween > 0,
            $"one line per pair of linked networks: {MapNetworksView.PairsBetween} (expected {expPairs.Count}), {MapNetworksView.ShownBetween} on screen");
        Check(MapNetworksView.ShownRings >= 3 && MapNetworksView.ShownMarks >= 8, $"orbit rings ({MapNetworksView.ShownRings}) and member rings ({MapNetworksView.ShownMarks}) drawn");
        Check(MapNetworksView.ShownLabels.Contains("KEO") && MapNetworksView.ShownLabels.Contains("Link Daddies"), "network names shown: " + string.Join(", ", MapNetworksView.ShownLabels.ToArray()));
        yield return Shot("2-networks-kerbin-and-mun");
        View(kerbin.MapObject, 1900f, 22f, 60f);
        yield return new WaitForSeconds(2f);
        yield return Shot("3-networks-kerbin");
        View(mun.MapObject, 520f, 30f, 200f);
        yield return new WaitForSeconds(2f);
        Check(MapNetworksView.ShownLabels.Contains("Mun Signal"), "Mun view: Mun Signal named");
        yield return Shot("4-networks-mun");

        // ---- The window, from its toolbar button ----
        View(kerbin.MapObject, 6200f, 28f, 30f);
        var button = MapNetworksView.Instance.Button;
        Check(button != null, "the Networks button is on the toolbar in the Tracking Station");
        button?.SetTrue(true);
        yield return new WaitForSeconds(1.5f);
        Check(MapNetworksWindow.Open, "clicking it opens the Networks window");
        yield return Shot("5-networks-window");
        button?.SetFalse(true);
        yield return new WaitForSeconds(0.5f);
        Check(!MapNetworksWindow.Open, "clicking it again closes the window");

        // ---- All links; then RemoteTech's own look ----
        sc.AllLinks = true;
        yield return new WaitForSeconds(1.5f);
        Check(MapNetworksView.ShownWeb > 0 && RtLines() == 0, $"All links: every link drawn faint ({MapNetworksView.ShownWeb}), RemoteTech's still hidden");
        yield return Shot("6-all-links");
        sc.AllLinks = false;
        sc.Look = false;
        yield return new WaitForSeconds(1.5f);
        int rtOff = RtLines();
        Check(!MapNetworks.Drawing && rtOff > 0, $"Networks look off: RemoteTech's own lines are back ({rtOff})");
        yield return Shot("7-networks-off-remotetech-lines");
        View(kerbin.MapObject, 1900f, 22f, 60f);
        yield return new WaitForSeconds(2f);
        yield return Shot("7b-networks-off-kerbin");   // the same view as 3-networks-kerbin
        View(kerbin.MapObject, 6200f, 28f, 30f);
        sc.Look = true;
        yield return new WaitForSeconds(1.5f);
        Check(MapNetworks.Drawing && RtLines() == 0, "and on again: hidden again");

        // ---- A ship in focus: its two routes ----
        Vessel munProbe = Find("zz Mun Probe");
        View(munProbe.mapObject, 6200f, 28f, 30f);
        cam.SetDistance(Mathf.Clamp(6200f, cam.minDistance, cam.maxDistance));
        yield return new WaitForSeconds(2.5f);
        List<FastestRoute.Hop> route = FastestRoute.RouteFor(munProbe.id);
        Guid[] path = RTApi.GetControlPath(munProbe.id);
        W("zz Mun Probe: science route " + (route == null ? "none" : string.Join(" > ", route.Select(h => h.ToName).ToArray())) +
          "; control route " + (path == null ? "none" : string.Join(" > ", path.Select(Label).ToArray())) + "; " + Stats());
        Check(route != null && path != null && MapNetworksView.ShownScience >= 1 && MapNetworksView.ShownScience <= route.Count && MapNetworksView.ShownControl >= 1 && MapNetworksView.ShownControl <= path.Length,
            $"the focused ship's science route ({MapNetworksView.ShownScience} of {route?.Count} hops on screen) and control route ({MapNetworksView.ShownControl} of {path?.Length}) are drawn");
        yield return Shot("8-focused-ship-routes");

        // ---- Zoomed out to the solar system ----
        CelestialBody sun = Planetarium.fetch.Sun;
        View(sun.MapObject, 2.2e7f, 35f, 0f);
        yield return new WaitForSeconds(2.5f);
        W($"Solar system view (camera distance {cam.Distance:0}, max {cam.maxDistance:0}): " + Stats());
        Check(MapNetworksView.BigNetworks == 0 && MapNetworksView.ShownRings == 0 && MapNetworksView.ShownLabels.Count == 0,
            "zoomed out to the solar system: every network is too small on screen, so no rings, names or inside lines");
        Check(MapNetworksView.ShownBetween >= 1, "the long Kerbin-Duna line stays");
        yield return Shot("9-solar-system");
        View(sun.MapObject, 6e6f, 40f, 0f);
        yield return new WaitForSeconds(2f);
        yield return Shot("9b-inner-planets");

        // ---- An error while drawing ----
        View(kerbin.MapObject, 6200f, 28f, 30f);
        yield return new WaitForSeconds(1.5f);
        FieldInfo handle = typeof(RemoteTechNet).GetField("satPosition", BindingFlags.NonPublic | BindingFlags.Static);
        int e0 = MapNetworks.Errors;
        Check(handle != null && e0 == 0, $"no map errors before the error test ({e0})");
        object saved = handle?.GetValue(null);
        handle?.SetValue(null, null);
        W("Test only: DETweaks' handle on RemoteTech's ship positions taken away");
        yield return new WaitForSeconds(1f);
        int during = RtLines();
        Check(MapNetworks.Errors == e0 + 1 && !MapNetworks.Drawing && during > 0, $"an error: RemoteTech's own lines back at once ({during}), one error counted ({MapNetworks.Errors - e0})");
        handle?.SetValue(null, saved);
        W("Handle put back");
        yield return new WaitForSeconds(3f);
        Check(MapNetworks.Drawing && RtLines() == 0 && MapNetworksView.ShownInside > 0 && !MapNetworks.GaveUp, "two seconds later the networks are back");
        Check(detweaks.Count(l => l.Contains("Map networks: an error")) == 1, "the error is logged once, with its stack");

        // ---- Saved and loaded: a renamed ship stays in, a destroyed one drops out ----
        Vessel s2 = Find("zz Signal II");
        uint s2Id = s2.persistentId;
        s2.vesselName = "zz Signal Two";
        if (s2.protoVessel != null) s2.protoVessel.vesselName = "zz Signal Two";
        W("Renamed zz Signal II to zz Signal Two");
        GamePersistence.SaveGame("persistent", SaveName, SaveMode.OVERWRITE);
        W("Saved, then left the Tracking Station (as its leave button does)");
        HighLogic.LoadScene(GameScenes.SPACECENTER);
        yield return Arrive(GameScenes.SPACECENTER, 4f);
        GamePersistence.SaveGame("persistent", SaveName, SaveMode.OVERWRITE);
        ConfigNode file = ConfigNode.Load(Path.Combine(KSPUtil.ApplicationRootPath, "saves", SaveName, "persistent.sfs"));
        ConfigNode scen = file?.GetNode("GAME")?.GetNodes("SCENARIO").FirstOrDefault(n => n.GetValue("name") == "DENetworks");
        string Describe(ConfigNode n) => n.GetValue("name") + " (colour " + n.GetValue("colour") + ", " + n.GetValues("ship").Length + " ships)";
        W("In the save file: " + (scen == null ? "no DENetworks scenario" : string.Join("; ", scen.GetNodes("NETWORK").Select(Describe).ToArray())));
        Check(scen != null && scen.GetNodes("NETWORK").Length == 4 && scen.GetNodes("NETWORK")[0].GetValue("name") == "KEO" && scen.GetNodes("NETWORK")[0].GetValues("ship").Contains(s2Id.ToString()),
            "saved in the save file: four networks, KEO with the renamed ship's persistent id");
        HighLogic.LoadScene(GameScenes.TRACKSTATION);
        yield return Arrive(GameScenes.TRACKSTATION, 6f);
        sc = DENetworks.Instance;
        Check(sc != null && sc.Networks.Count == 4 && sc.Networks[0].Name == "KEO" && sc.Networks[0].Ships.Count == 4 && sc.Networks[0].Ships.Contains(s2Id) && sc.Networks[2].Name == "Link Daddies" && sc.Networks[2].Colour == 2,
            "loaded back in the Tracking Station: names, colours and ships, the renamed ship still in KEO");
        Vessel m3 = Find("zz Mun Signal III");
        uint m3Id = m3.persistentId;
        HighLogic.CurrentGame.flightState.protoVessels.Remove(m3.protoVessel);
        m3.Die();
        yield return new WaitForSeconds(2f);
        GamePersistence.SaveGame("persistent", SaveName, SaveMode.OVERWRITE);
        sc = DENetworks.Instance;
        Check(sc != null && sc.Networks.Count > 1 && sc.Networks[1].Ships.Count == 2 && !sc.Networks[1].Ships.Contains(m3Id), "zz Mun Signal III destroyed: it drops out of Mun Signal when the game saves");
        View(kerbin.MapObject, 6200f, 28f, 30f);
        yield return new WaitForSeconds(2f);
        W("After the reload: " + Stats());
        Check(MapNetworks.Drawing && RtLines() == 0 && MapNetworksView.ShownInside > 0, "after the reload the networks are drawn");

        // ---- Flight, map view ----
        int idx = HighLogic.CurrentGame.flightState.protoVessels.FindIndex(p => p.vesselName == "zz Cosmographer");
        FlightDriver.StartAndFocusVessel("persistent", idx);
        yield return Arrive(GameScenes.FLIGHT, 6f);
        float t0 = Time.realtimeSinceStartup;
        while ((FlightGlobals.ActiveVessel == null || FlightGlobals.ActiveVessel.packed) && Time.realtimeSinceStartup - t0 < 30) yield return new WaitForSeconds(0.5f);
        yield return new WaitForSeconds(4f);
        Check(!MapView.MapIsEnabled && !MapNetworks.Drawing, "flight, outside map view: nothing drawn");
        MapView.EnterMapView();
        yield return new WaitForSeconds(3f);
        cam = PlanetariumCamera.fetch;
        cam.SetDistance(Mathf.Clamp(5200f, cam.minDistance, cam.maxDistance));
        cam.camPitch = 30f * Mathf.Deg2Rad;
        yield return new WaitForSeconds(2.5f);
        Vessel cosmo = FlightGlobals.ActiveVessel;
        sc = DENetworks.Instance;
        List<FastestRoute.Hop> cr = FastestRoute.RouteFor(cosmo.id);
        Guid[] cp = RTApi.GetControlPath(cosmo.id);
        W($"Flight map view, {cosmo.vesselName}: science route " + (cr == null ? "none" : string.Join(" > ", cr.Select(h => h.ToName).ToArray())) +
          "; control route " + (cp == null ? "none" : string.Join(" > ", cp.Select(Label).ToArray())) + "; " + Stats());
        Check(sc != null && sc.Networks.Count == 4 && MapNetworks.Drawing && RtLines() == 0 && MapNetworksView.ShownInside > 0,
            "flight map view: the save's networks drawn, RemoteTech's lines hidden");
        Check(cr != null && cp != null && MapNetworksView.ShownScience >= 1 && MapNetworksView.ShownControl >= 1, "flight map view: the active ship's two routes drawn");
        Check(MapNetworksView.Instance?.Button != null, "the Networks button is on the toolbar in flight map view");
        yield return Shot("10-flight-map-view");
        MapNetworksView.Instance?.Button?.SetTrue(true);
        yield return new WaitForSeconds(1.5f);
        yield return Shot("11-flight-map-window");
        MapNetworksView.Instance?.Button?.SetFalse(true);
        MapView.ExitMapView();
        yield return new WaitForSeconds(2f);
        Check(!MapNetworks.Drawing, "map view closed: nothing drawn");
    }
}
