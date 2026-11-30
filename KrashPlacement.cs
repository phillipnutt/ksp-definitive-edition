// Definitive Edition: in a KRASH sim, only the ship waiting to launch is moved.
//
// Phil, 2026-11-29: switching to one of his keostationary satellites during an orbital
// KRASH sim dropped it into the sim's 80 km circular orbit.
//
// KRASH (0.5.34.2) moves FlightGlobals.activeVessel to the sim's start (an orbit, or a
// landing spot on another body) from SimulationPauseMenu.DrawGUI. It does that once per
// SimulationPauseMenu: its "done" flag, hyper, lives on that object, and nothing checks
// which ship is active. Switching ships from the map or the Tracking Station reloads the
// flight scene, which makes a new SimulationPauseMenu, so the ship you switch to is moved
// too. So is the sim ship when you switch back to it.
//
// The rule: in a sim, KRASH only moves a ship that's waiting on the launch pad or runway.
// A ship that's already flying, orbiting or landed stays where it is. Restarting the sim
// puts the ship back on the pad, so it's moved to the start again, as before.
//
// How: the first time a SimulationPauseMenu could move a ship (the active ship's physics
// is running), if a sim is on and that ship isn't waiting to launch (PRELAUNCH), KRASH's
// own hyper flag is set, which is what KRASH sets itself after it has moved a ship. Each
// SimulationPauseMenu is looked at once, so KRASH's two-step landing (into orbit, then
// down) carries on untouched.
//
// Found by name at the main menu. If KRASH has changed, this logs one line and does
// nothing: KRASH behaves as it always has.

using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace DETweaks
{
    public static class KrashPlacement
    {
        static FieldInfo persistent, simulationActive, hyper, doLanding;
        static object checkedMenu;

        public static void Patch(Harmony harmony)
        {
            Type menu = AccessTools.TypeByName("KRASH.SimulationPauseMenu");
            Type shelter = AccessTools.TypeByName("KRASH.KRASHShelter");
            MethodInfo drawGui = menu == null ? null : AccessTools.Method(menu, "DrawGUI", Type.EmptyTypes);
            persistent = shelter == null ? null : AccessTools.Field(shelter, "persistent");
            simulationActive = persistent == null ? null : AccessTools.Field(persistent.FieldType, "shelterSimulationActive");
            hyper = menu == null ? null : AccessTools.Field(menu, "hyper");
            doLanding = menu == null ? null : AccessTools.Field(menu, "doLanding");
            if (drawGui == null || persistent == null || !persistent.IsStatic || !IsBool(simulationActive) || !IsBool(hyper) || !IsBool(doLanding))
            {
                Debug.Log("[DETweaks] KRASH has changed (SimulationPauseMenu.DrawGUI / hyper / doLanding, KRASHShelter.persistent); sims may still move ships you switch to.");
                return;
            }
            try
            {
                harmony.Patch(drawGui, prefix: new HarmonyMethod(typeof(KrashPlacement), nameof(BeforeDrawGui)));
                Debug.Log("[DETweaks] KRASH sims only move the ship waiting to launch.");
            }
            catch (Exception e)
            {
                Debug.Log("[DETweaks] Couldn't patch KRASH's DrawGUI; sims may still move ships you switch to (" + e.Message + ")");
            }
        }

        static bool IsBool(FieldInfo f) => f != null && !f.IsStatic && f.FieldType == typeof(bool);

        static void BeforeDrawGui(object __instance)
        {
            if (ReferenceEquals(__instance, checkedMenu)) return;
            try
            {
                // KRASH moves nothing until the active ship's physics is running; decide on that same frame.
                Vessel ship = FlightGlobals.fetch != null ? FlightGlobals.fetch.activeVessel : null;
                if (!HighLogic.LoadedSceneIsFlight || ship == null || ship.HoldPhysics) return;
                checkedMenu = __instance;
                object p = persistent.GetValue(null);
                if (p == null || !(bool)simulationActive.GetValue(p)) return;
                if ((bool)hyper.GetValue(__instance) || (bool)doLanding.GetValue(__instance)) return;
                if (ship.situation == Vessel.Situations.PRELAUNCH) return;
                hyper.SetValue(__instance, true);
                Debug.Log("[DETweaks] KRASH sim: " + ship.vesselName + " isn't waiting to launch (" + ship.situation + "), so it stays where it is.");
            }
            catch (Exception e)
            {
                checkedMenu = __instance;
                Debug.Log("[DETweaks] KRASH sim: couldn't check the active ship (" + e.Message + "); KRASH may move it.");
            }
        }
    }
}
