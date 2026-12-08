// Definitive Edition: RemoteTech contract coverage counts what a real probe would get.
//
// Contract Configurator (CC, its RemoteTech part) works out each body's "coverage" with an invisible test probe
// (RemoteTechProgressTracker.FakeSatellite): 10 km above 20 spots on each body in turn, a spot counts as covered when
// that probe could get a signal to Mission Control through your ships. Contracts read it: "Create a network for X"
// is offered only while X is at most 70% covered, and needs 95% to finish.
//
// CC gave its test probe an omni of "infinite" range (float.MaxValue). RemoteTech's Standard model takes the weaker
// antenna of a link, so that's harmless there. Under the Root model (as this pack plays) a link reaches
// min + sqrt(a * b), capped at 100 times the weaker omni: every relay omni reached the test probe at 100 times its own
// range (a 1.5 Mm Communotron 16-S at 150 Mm), so Minmus counted 80% covered with no ship there. Also, any dish aimed
// at "Active Vessel" linked to the test probe (it takes the active ship's place in RemoteTech's tests), so the dish
// the Minmus contract asks for covered Minmus again.
//
// Two rules:
//   1. Under Root, the test probe carries one Communotron 16 (part longAntenna, its omni read from the part at the
//      main menu, times RemoteTech's range multiplier). Under Standard, CC's own value stays.
//   2. A dish aimed at "Active Vessel" doesn't link to the test probe. It still works for your ships, and still counts
//      for the contracts' "antenna aimed at Active Vessel" line (CC's ActiveVesselRange, worked out elsewhere).
//      Dishes aimed at a body still link to test probes there, as they would to a real probe.
// Rule 2 sits in RemoteTech's own dish test (AbstractRangeModel.GetDishesThatSee's filter, called once per antenna
// through a delegate), not in the small IsTargetingDirectly helper it calls, which the game may compile inline.
//
// Settings: GameData/zzz_DefinitiveEdition/Settings/CoverageProbe.cfg, a DE_COVERAGE_PROBE node read once at the main
// menu: enabled = True, referencePart = longAntenna. Without it (or with False), nothing is patched.
//
// Everything is found by name at the main menu; if anything is missing, this logs one line and patches nothing. An
// error during play logs once (with its stack) and both rules step aside until KSP restarts: CC's own numbers come
// back. Nothing in a save changes; coverage updates itself as CC re-checks each spot.
//
// Nothing in RemoteTech is read at the main menu, only looked up. RemoteTech reads a save's RemoteTech_Settings.cfg
// the first time anything asks for its settings after a save is loaded; asked at the main menu, it settles on its
// defaults and later saves them over the save's file. (1.6 read NetworkManager.ActiveVesselGuid there, whose
// first read asks for the settings: that reset Root to Standard.) Both rules read RemoteTech only while CC checks
// a spot in a loaded game, when RemoteTech is already running on the save's own settings.

using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace DETweaks
{
    [KSPAddon(KSPAddon.Startup.MainMenu, true)]
    public class CoverageProbe : MonoBehaviour
    {
        // Patched and switched on. The in-game check turns it off and on to compare with CC's own numbers.
        public static bool Enabled;
        public static bool Failed;
        public static double ReferenceOmni;   // m, before RemoteTech's range multiplier
        public static string ReferenceFrom;   // where ReferenceOmni came from, for the log

        const double FallbackOmni = 2.5e6;    // Communotron 16 under RemoteTech's own configs
        static Type fakeSatellite;            // CC's test probe
        static PropertyInfo antennaTarget;    // RemoteTech IAntenna.Target (Guid)
        static FieldInfo activeVesselField;   // RemoteTech NetworkManager.ActiveVesselGuid: a dish aimed at "Active Vessel"
        static Guid activeVesselGuid;         // its value, read the first time a dish faces CC's test probe in a game
        static bool haveActiveVesselGuid;
        static PropertyInfo settingsInstance; // RemoteTech RTSettings.Instance
        static FieldInfo rangeModelType;      // Settings.RangeModelType (Root = 1)
        static FieldInfo rangeMultiplier;     // Settings.RangeMultiplier
        static int modelFrame = -1;
        static float probeOmni;               // this frame's answer, or 0 for "CC's own value"

        void Start()
        {
            bool on = false;
            string reference = "longAntenna";
            foreach (ConfigNode node in GameDatabase.Instance.GetConfigNodes("DE_COVERAGE_PROBE"))
            {
                bool value = false;
                if (node.TryGetValue("enabled", ref value)) on = value;
                string part = node.GetValue("referencePart");
                if (!string.IsNullOrEmpty(part)) reference = part.Trim();
            }
            if (!on) return;

            Type tracker = AccessTools.TypeByName("ContractConfigurator.RemoteTech.RemoteTechProgressTracker");
            fakeSatellite = tracker == null ? null : AccessTools.Inner(tracker, "FakeSatellite");
            Type fakeAntenna = fakeSatellite == null ? null : AccessTools.Inner(fakeSatellite, "FakeAntenna");
            MethodInfo omni = fakeAntenna == null ? null : AccessTools.PropertyGetter(fakeAntenna, "Omni");
            MethodInfo filter = FindDishFilter(AccessTools.TypeByName("RemoteTech.RangeModel.AbstractRangeModel"));
            antennaTarget = filter == null ? null : AccessTools.Property(filter.GetParameters()[0].ParameterType, "Target");
            activeVesselField = AccessTools.Field(AccessTools.TypeByName("RemoteTech.NetworkManager"), "ActiveVesselGuid");
            settingsInstance = AccessTools.Property(AccessTools.TypeByName("RemoteTech.RTSettings"), "Instance");
            Type settings = settingsInstance?.PropertyType;
            rangeModelType = settings == null ? null : AccessTools.Field(settings, "RangeModelType");
            rangeMultiplier = settings == null ? null : AccessTools.Field(settings, "RangeMultiplier");

            if (omni == null || omni.ReturnType != typeof(float) || filter == null || antennaTarget == null || antennaTarget.PropertyType != typeof(Guid)
                || activeVesselField == null || activeVesselField.FieldType != typeof(Guid) || settingsInstance == null || rangeModelType == null || rangeMultiplier == null)
            {
                Debug.Log("[DETweaks] Contract Configurator's RemoteTech coverage (or RemoteTech) not found (or changed); coverage stays CC's own.");
                return;
            }
            ReadReference(reference);

            Harmony harmony = new Harmony("DefinitiveEdition.CoverageProbe");
            harmony.Patch(omni, postfix: new HarmonyMethod(typeof(CoverageProbe), nameof(ProbeOmni)));
            harmony.Patch(filter, prefix: new HarmonyMethod(typeof(CoverageProbe), nameof(SkipActiveVesselDish)));
            Enabled = true;
            Debug.Log($"[DETweaks] RemoteTech contract coverage: under Root the test probe carries one {ReferenceFrom} ({ReferenceOmni / 1e6:0.###} Mm), "
                + "and dishes aimed at Active Vessel don't count.");
        }

        // The lambda inside AbstractRangeModel.GetDishesThatSee(sat, target): bool (IAntenna), on a closure with a "target" field.
        static MethodInfo FindDishFilter(Type rangeModel)
        {
            if (rangeModel == null) return null;
            MethodInfo[] found = rangeModel.GetNestedTypes(BindingFlags.NonPublic | BindingFlags.Public)
                .Where(t => AccessTools.Field(t, "target") != null)
                .SelectMany(t => t.GetMethods(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly))
                .Where(m => m.Name.Contains("<GetDishesThatSee>") && m.ReturnType == typeof(bool) && m.GetParameters().Length == 1)
                .ToArray();
            return found.Length == 1 ? found[0] : null;
        }

        // The reference part's omni as its config gives it (ModuleRTAntenna Mode1OmniRange, the highest if several).
        static void ReadReference(string partName)
        {
            ReferenceOmni = FallbackOmni;
            ReferenceFrom = "Communotron 16 (2.5 Mm, the built-in value: " + partName + " not found)";
            AvailablePart ap = PartLoader.getPartInfoByName(partName);
            if (ap?.partConfig == null) return;
            double best = 0;
            foreach (ConfigNode m in ap.partConfig.GetNodes("MODULE"))
            {
                double r = 0;
                if (m.GetValue("name") == "ModuleRTAntenna" && m.TryGetValue("Mode1OmniRange", ref r) && r > best) best = r;
            }
            if (best <= 0) { ReferenceFrom = "Communotron 16 (2.5 Mm, the built-in value: " + partName + " has no omni)"; return; }
            ReferenceOmni = best;
            ReferenceFrom = ap.title;
        }

        // True only in a loaded game, where RemoteTech already runs on the save's settings. Elsewhere CC's own values
        // stay and RemoteTech isn't touched (CC only checks coverage in a game, so this is a safety net).
        static bool InGame() =>
            HighLogic.CurrentGame != null && HighLogic.LoadedScene != GameScenes.MAINMENU && HighLogic.LoadedScene != GameScenes.LOADING;

        // After CC's FakeAntenna.Omni: under Root, a Communotron 16's range.
        static void ProbeOmni(ref float __result)
        {
            if (!Enabled || Failed || !InGame()) return;
            try
            {
                if (modelFrame != Time.frameCount)
                {
                    object s = settingsInstance.GetValue(null, null);
                    probeOmni = Convert.ToInt32(rangeModelType.GetValue(s)) == 1
                        ? (float)(ReferenceOmni * Convert.ToDouble(rangeMultiplier.GetValue(s))) : 0f;
                    modelFrame = Time.frameCount;
                }
                if (probeOmni > 0f) __result = probeOmni;
            }
            catch (Exception e) { Fail("the test probe's antenna", e); }
        }

        // Before RemoteTech's "does this dish see the target": false for a dish aimed at Active Vessel when the target is
        // CC's test probe. ___target is the closure's own field.
        static bool SkipActiveVesselDish(object __0, object ___target, ref bool __result)
        {
            if (!Enabled || Failed || ___target == null || ___target.GetType() != fakeSatellite || !InGame()) return true;
            try
            {
                if (!haveActiveVesselGuid)
                {
                    // RemoteTech is linking CC's test probe, so its network (and this value) is already set up.
                    activeVesselGuid = (Guid)activeVesselField.GetValue(null);
                    haveActiveVesselGuid = true;
                }
                if (__0 == null || (Guid)antennaTarget.GetValue(__0, null) != activeVesselGuid) return true;
                __result = false;
                return false;
            }
            catch (Exception e) { Fail("the Active Vessel dish rule", e); return true; }
        }

        static void Fail(string what, Exception e)
        {
            if (Failed) return;
            Failed = true;
            Debug.Log("[DETweaks] RemoteTech contract coverage: an error in " + what + ", so coverage is Contract Configurator's own until KSP restarts. " + e);
        }
    }
}
