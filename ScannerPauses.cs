// Definitive Edition: a SCANsat scanner that Kerbalism pauses for drive space no longer
// flickers, and the player can stop it.
//
// Kerbalism (KerbalismScansat) pauses a scanner when the ship's drives can't take the
// data it owes ("Scanner halted ... No storage left on vessel"). It turns the scanner
// back on as soon as the drives have any free space at all (HasResumeDriveSpace:
// free > 0). On a ship that is sending data, that is the very next moment. The scanner
// comes back on, fills the few kB just sent, and pauses again, so the player gets
// "halted" and "resumed" over and over. Its part menu only ever shows SCANsat's
// Start Scan, and Kerbalism keeps turning it back on, so the player can't stop it.
//
// 1. A paused scanner comes back on only when the ship's drives are at least half
//    empty, loaded or not. A ship with unlimited drives, or with no drive space,
//    keeps Kerbalism's own rule.
// 2. While Kerbalism has a scanner paused for space, its part menu shows "Stop Scan
//    (waiting for drive space)". Pressing it clears Kerbalism's pause
//    (storage_disabled), so Kerbalism won't turn it back on. It stays off until the
//    player presses SCANsat's Start Scan; after that Kerbalism pauses it for space as
//    usual.
// Neither changes the data. What a paused scanner owes stays in Kerbalism's
// ScanCoverageStore and is stored the next time the scanner runs.
//
// Everything is found by name at the main menu. If anything is missing there, this
// logs one line and patches nothing. An error during play keeps Kerbalism's own rule
// for that one check; the first error is logged in full.

using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace DETweaks
{
    [KSPAddon(KSPAddon.Startup.MainMenu, true)]
    public class ScannerPauses : MonoBehaviour
    {
        // Patched and switched on. The in-game check turns it off and on to compare with Kerbalism's own rule.
        public static bool Enabled;

        const string StopName = "DEStopPausedScan";
        static MethodInfo getCapacity;      // Drive.GetCapacity(VesselData, out free, out total), as Kerbalism counts drive space
        static FieldInfo storageDisabled;   // KerbalismScansat.storage_disabled: paused for space, Kerbalism will turn it back on
        static PropertyInfo isScanning;     // KerbalismScansat.IsScanning
        static bool errorLogged;

        void Start()
        {
            Type scansat = AccessTools.TypeByName("KERBALISM.KerbalismScansat");
            Type drive = AccessTools.TypeByName("KERBALISM.Drive");
            Type vesselData = AccessTools.TypeByName("KERBALISM.VesselData");
            MethodInfo resume = scansat == null ? null : AccessTools.Method(scansat, "HasResumeDriveSpace");
            MethodInfo onStart = scansat == null ? null : AccessTools.Method(scansat, "OnStart");
            MethodInfo fixedUpdate = scansat == null ? null : AccessTools.Method(scansat, "FixedUpdate");
            getCapacity = drive == null || vesselData == null ? null : AccessTools.Method(drive, "GetCapacity",
                new[] { vesselData, typeof(double).MakeByRefType(), typeof(double).MakeByRefType() });
            storageDisabled = scansat == null ? null : AccessTools.Field(scansat, "storage_disabled");
            isScanning = scansat == null ? null : AccessTools.Property(scansat, "IsScanning");

            if (resume == null || resume.ReturnType != typeof(bool) || resume.GetParameters().Length != 1 || onStart == null
                || fixedUpdate == null || getCapacity == null || storageDisabled == null || storageDisabled.FieldType != typeof(bool)
                || isScanning == null)
            {
                Debug.Log("[DETweaks] Kerbalism's SCANsat scanner not found (or changed); its pauses for drive space stay Kerbalism's own.");
                return;
            }
            Harmony harmony = new Harmony("DefinitiveEdition.ScannerPauses");
            harmony.Patch(resume, prefix: new HarmonyMethod(typeof(ScannerPauses), nameof(ResumeAtHalfEmpty)));
            harmony.Patch(onStart, postfix: new HarmonyMethod(typeof(ScannerPauses), nameof(AddStopButton)));
            harmony.Patch(fixedUpdate, postfix: new HarmonyMethod(typeof(ScannerPauses), nameof(ShowStopButton)));
            Enabled = true;
            Debug.Log("[DETweaks] Kerbalism SCANsat scanners: a paused scanner waits for half-empty drives, and can be stopped.");
        }

        // Before Kerbalism's HasResumeDriveSpace(vd), loaded or not. Returning false skips it and uses __result.
        // Drive space is counted fresh here: Kerbalism's own totals on the ship can be a moment old.
        static bool ResumeAtHalfEmpty(object __0, ref bool __result)
        {
            if (!Enabled || __0 == null) return true;
            try
            {
                object[] args = { __0, 0.0, 0.0 };
                getCapacity.Invoke(null, args);
                double free = (double)args[1], total = (double)args[2];
                if (total <= 0.0 || total >= double.MaxValue) return true;   // no drive space, or unlimited: Kerbalism's rule
                __result = free >= total * 0.5;
                return false;
            }
            catch (Exception e)
            {
                if (!errorLogged) Debug.Log("[DETweaks] Scanners: an error, so this check keeps Kerbalism's own rule. " + e);
                errorLogged = true;
                return true;
            }
        }

        // After Kerbalism's OnStart: the stop button, hidden until Kerbalism pauses the scanner for space.
        static void AddStopButton(PartModule __instance)
        {
            if (__instance == null || __instance.Events[StopName] != null) return;
            PartModule module = __instance;
            BaseEvent stop = new BaseEvent(__instance.Events, StopName, () => StopPaused(module),
                new KSPEvent { guiActive = true, requireFullControl = false, guiName = "Stop Scan (waiting for drive space)" });   // like SCANsat's own Stop Scan
            stop.active = stop.guiActive = false;
            __instance.Events.Add(stop);
        }

        // After Kerbalism's FixedUpdate (loaded ships only): the button shows while the scanner is off and paused for space.
        static void ShowStopButton(PartModule __instance)
        {
            BaseEvent stop = __instance == null ? null : __instance.Events[StopName];
            if (stop == null) return;
            bool show = Enabled && Paused(__instance);
            if (stop.active != show) stop.active = stop.guiActive = show;
        }

        static bool Paused(PartModule module) =>
            (bool)storageDisabled.GetValue(module) && !(bool)isScanning.GetValue(module, null);

        // The player's stop: Kerbalism forgets the pause, so nothing turns the scanner back on but Start Scan.
        static void StopPaused(PartModule module)
        {
            if (module == null || !Paused(module)) return;
            storageDisabled.SetValue(module, false);
            BaseEvent stop = module.Events[StopName];
            if (stop != null) stop.active = stop.guiActive = false;
            ScreenMessages.PostScreenMessage(module.vessel.vesselName + ": scanner stopped. Start Scan turns it back on.", 5f);
        }
    }
}
