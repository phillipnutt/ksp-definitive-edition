// Definitive Edition: KRASH sims get every MechJeb feature and Kerbal Engineer's flight readouts.
//
// Phil, 2026-11-15: "it makes sense that a "computer sim" could do that". Research only,
// not buildings ("no don't upgrade the tracking stations"). This lived in Phil's Iterative
// Parts until PIP left the pack (2026-11-21) and moved here on 2026-11-23.
//
// The rule: while KRASH says a sim is running, every MechJeb feature and Kerbal
// Engineer's flight readouts are on, whatever you've researched. When the sim ends,
// you're back to your real research. A MechJeb feature that needs a Tracking Station
// upgrade (maneuver planner, node editor, landing guidance, rendezvous) still needs it.
//
// Nothing is written anywhere: not craft files, vessels or Kerbal Engineer's settings.
// MechJeb checks its features against research every frame in a career, and Kerbal
// Engineer asks every frame whether to show its readouts, so the answer changes on the
// frame a sim starts or ends.
//
// Each mod is found by name at the main menu. If one is missing, or the members used
// here have changed, its part does nothing and logs one line: a failure always means
// your real research, never "unlocked".

using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace DETweaks
{
    [KSPAddon(KSPAddon.Startup.MainMenu, true)]
    public class KrashSim : MonoBehaviour
    {
        static object simApi;
        static MethodInfo simulationActive, buildingUnlocked;
        static int frame = -1;
        static bool running;

        void Start()
        {
            if (!FindKrash()) return;
            var harmony = new Harmony("DefinitiveEdition.KrashSim");
            PatchMechJeb(harmony);
            PatchKerbalEngineer(harmony);
            KrashPlacement.Patch(harmony);
            KrashSetDown.Patch(harmony);
        }

        // KRASH's public API (README4Modders.txt): APIManager.ApiInstance.simAPI.simulationActive().
        // Called by reflection rather than copying KRASH's wrapper file, which is GPL.
        static bool FindKrash()
        {
            try
            {
                Type manager = AccessTools.TypeByName("KRASH.APIManager");
                if (manager == null)
                {
                    Debug.Log("[DETweaks] KRASH not found; no sim unlocks.");
                    return false;
                }
                object instance = manager.GetProperty("ApiInstance", BindingFlags.Public | BindingFlags.Static)?.GetValue(null, null);
                simApi = instance == null ? null : manager.GetField("simAPI", BindingFlags.Public | BindingFlags.Instance)?.GetValue(instance);
                simulationActive = simApi?.GetType().GetMethod("simulationActive", BindingFlags.Public | BindingFlags.Instance, null, Type.EmptyTypes, null);
                if (simulationActive != null && simulationActive.ReturnType == typeof(bool)) return true;
                Debug.Log("[DETweaks] KRASH has changed (APIManager.ApiInstance.simAPI.simulationActive); sims keep your research.");
            }
            catch (Exception e)
            {
                Debug.Log("[DETweaks] KRASH has changed; sims keep your research (" + e.Message + ")");
            }
            return false;
        }

        // Is a KRASH sim running? Asked at most once a frame, and only in flight:
        // KRASH's answer means nothing anywhere else. Public so a test can read it.
        public static bool Running
        {
            get
            {
                if (!HighLogic.LoadedSceneIsFlight || simulationActive == null) return false;
                if (Time.frameCount != frame)
                {
                    frame = Time.frameCount;
                    try { running = (bool)simulationActive.Invoke(simApi, null); }
                    // KRASH's flight menu isn't there yet in a flight's first frame.
                    catch (Exception) { running = false; }
                }
                return running;
            }
        }

        // MechJeb (2.15): ComputerModule.UnlockCheck locks a feature whose research or
        // building is missing; a window's own override calls it and hides the window when
        // it locks. In a sim, a feature whose building is there skips the check, so research
        // can't lock it. A missing building still runs MechJeb's own check, which locks it.
        static void PatchMechJeb(Harmony harmony)
        {
            Type module = AccessTools.TypeByName("MuMech.ComputerModule");
            if (module == null)
            {
                Debug.Log("[DETweaks] MechJeb not found; no sim unlocks for it.");
                return;
            }
            MethodInfo unlockCheck = AccessTools.Method(module, "UnlockCheck", Type.EmptyTypes);
            buildingUnlocked = AccessTools.Method(module, "IsSpaceCenterUpgradeUnlocked", Type.EmptyTypes);
            if (unlockCheck == null || buildingUnlocked == null || buildingUnlocked.ReturnType != typeof(bool))
            {
                Debug.Log("[DETweaks] MechJeb has changed (ComputerModule.UnlockCheck / IsSpaceCenterUpgradeUnlocked); KRASH sims keep your research for MechJeb.");
                return;
            }
            try
            {
                harmony.Patch(unlockCheck, prefix: new HarmonyMethod(typeof(KrashSim), nameof(MechJebUnlockCheck)));
                Debug.Log("[DETweaks] KRASH sims get every MechJeb feature your buildings allow.");
            }
            catch (Exception e)
            {
                Debug.Log("[DETweaks] Couldn't patch MechJeb's UnlockCheck; KRASH sims keep your research for MechJeb (" + e.Message + ")");
            }
        }

        // Returning false skips MechJeb's check, so nothing locks.
        static bool MechJebUnlockCheck(object __instance)
        {
            if (!Running) return true;
            try { return !(bool)buildingUnlocked.Invoke(__instance, null); }
            catch (Exception) { return true; }
        }

        // Kerbal Engineer (1.1.9): FlightEngineerCore.IsDisplayable says whether its flight
        // readouts show. In a sim they do, unless the UI is hidden (F2). KER's own career
        // switches aren't used: they write to its settings file, which would stick after a crash.
        static void PatchKerbalEngineer(Harmony harmony)
        {
            Type core = AccessTools.TypeByName("KerbalEngineer.Flight.FlightEngineerCore");
            if (core == null)
            {
                Debug.Log("[DETweaks] Kerbal Engineer not found; no sim unlocks for it.");
                return;
            }
            MethodInfo isDisplayable = AccessTools.PropertyGetter(core, "IsDisplayable");
            if (isDisplayable == null || !isDisplayable.IsStatic || isDisplayable.ReturnType != typeof(bool))
            {
                Debug.Log("[DETweaks] Kerbal Engineer has changed (FlightEngineerCore.IsDisplayable); KRASH sims keep your research for it.");
                return;
            }
            try
            {
                harmony.Patch(isDisplayable, postfix: new HarmonyMethod(typeof(KrashSim), nameof(KerIsDisplayable)));
                Debug.Log("[DETweaks] KRASH sims show Kerbal Engineer's flight readouts.");
            }
            catch (Exception e)
            {
                Debug.Log("[DETweaks] Couldn't patch Kerbal Engineer's IsDisplayable; KRASH sims keep your research for it (" + e.Message + ")");
            }
        }

        static void KerIsDisplayable(ref bool __result)
        {
            if (__result || !Running) return;
            if (MainCanvasUtil.MainCanvas != null && !MainCanvasUtil.MainCanvas.enabled) return;
            __result = true;
        }
    }
}
