// Definitive Edition: at high time warp, Kerbalism no longer switches a well-powered SCANsat scanner off and on.
//
// Kerbalism (KerbalismScansat) charges a running scanner for each stretch of time it simulates. If the ship's charge at
// that moment can't pay for the whole stretch up front, it switches the scanner off ("SCANsat sensor was disabled on
// ...") and back on once the batteries are a quarter full ("SCANsat sensor resumed operations on ..."). At normal speed a
// stretch is a fiftieth of a second, so that happens only when the batteries are flat. At 10,000x and faster, though, a
// ship you aren't flying is simulated in stretches of an hour or more. The scanner's hour of power is more than the
// batteries hold, and the check comes before that hour's solar power is counted. So on a ship with plenty of power the
// scanner goes off and on over and over, with a note each time, and maps only half the time.
//
// Now, on a ship you aren't flying, a running scanner is switched off only when the ship's batteries ran dry: empty
// when the last stretch ended. Until then it takes its power like any other part, and Kerbalism settles the ship's
// charge for that stretch as usual, the scanner's use and the panels' and generators' output together.
// Once the batteries did run dry, Kerbalism's own rule decides, with its note, and a scanner it switched off comes back
// on as before (batteries a quarter full). Pauses for drive space are Kerbalism's (and ScannerPauses'), untouched.
//
// The ship you're flying keeps Kerbalism's own rule. There the scanner is charged a physics step ahead of the power
// that generators (RTGs, fuel cells) make, so when the warp drops, a step's worth taken at the old speed meets a step's
// output at the new one; without Kerbalism's up-front check that emptied the batteries for a moment in the in-game check
// ("no more ElectricCharge"). Flown, Kerbalism's check fails only when one physics step's power is more than the
// batteries hold: 100,000x with a small battery.
//
// How: for one call of Kerbalism's scanner update, the scanner's power use reads 0, so Kerbalism's check passes, and
// DETweaks charges the same power itself, as Kerbalism would (ResourceInfo.Consume, under Kerbalism's "Scanner" name).
// The power use is put back as soon as the call ends. Nothing else in that update reads it.
//
// Everything is found by name at the main menu. If anything is missing there, this logs one line and patches nothing.
// An error during play keeps Kerbalism's own rule for that one check; the first error is logged in full.

using System;
using System.Linq.Expressions;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace DETweaks
{
    [KSPAddon(KSPAddon.Startup.MainMenu, true)]
    public class ScannerPower : MonoBehaviour
    {
        // Patched and switched on. The in-game check turns it off and on to compare with Kerbalism's own rule.
        public static bool Enabled;

        // Below this share of full, the ship's batteries count as run dry (Kerbalism leaves them at exactly 0).
        const double DryLevel = 0.001;

        static Func<object, double> ecRate;                 // KerbalismScansat.ec_rate: the scanner's charge per second
        static Action<object, double> setEcRate;
        static Func<object, string> experimentType;         // KerbalismScansat.experimentType
        static Func<ProtoPartSnapshot, string, int, ProtoPartModuleSnapshot> findScanner;   // SCANsat.FindScanner, unloaded
        static Func<object, double> level;                  // ResourceInfo.Level: share of full after the last stretch
        static Action<object, double, object> consume;      // ResourceInfo.Consume(amount, broker)
        static object broker;                               // ResourceBroker.Scanner

        static object zeroed;   // the scanner module whose power use reads 0 for the current call, and its own value
        static double zeroedRate;
        static bool errorLogged;

        void Start()
        {
            try
            {
                Type ks = AccessTools.TypeByName("KERBALISM.KerbalismScansat");
                Type sc = AccessTools.TypeByName("KERBALISM.SCANsat");
                Type info = AccessTools.TypeByName("KERBALISM.ResourceInfo");
                Type brokers = AccessTools.TypeByName("KERBALISM.ResourceBroker");
                MethodInfo background = ks == null ? null : AccessTools.Method(ks, "BackgroundUpdate");
                FieldInfo rate = ks == null ? null : AccessTools.Field(ks, "ec_rate");
                FieldInfo exp = ks == null ? null : AccessTools.Field(ks, "experimentType");
                FieldInfo power = ks == null ? null : AccessTools.Field(ks, "power_disabled");
                FieldInfo storage = ks == null ? null : AccessTools.Field(ks, "storage_disabled");
                MethodInfo find = sc == null ? null : AccessTools.Method(sc, "FindScanner", new[] { typeof(ProtoPartSnapshot), typeof(string), typeof(int) });
                PropertyInfo lvl = info == null ? null : AccessTools.Property(info, "Level");
                MethodInfo use = info == null || brokers == null ? null : AccessTools.Method(info, "Consume", new[] { typeof(double), brokers });
                FieldInfo scannerBroker = brokers == null ? null : AccessTools.Field(brokers, "Scanner");
                ParameterInfo[] bp = background?.GetParameters();

                if (background == null || !background.IsStatic || bp.Length != 8 || bp[0].ParameterType != typeof(Vessel)
                    || bp[1].ParameterType != typeof(ProtoPartSnapshot) || bp[2].ParameterType != typeof(ProtoPartModuleSnapshot)
                    || bp[3].ParameterType != ks || bp[6].ParameterType != info || bp[7].ParameterType != typeof(double)
                    || rate?.FieldType != typeof(double) || exp?.FieldType != typeof(string)
                    || power?.FieldType != typeof(bool) || storage?.FieldType != typeof(bool)
                    || find?.ReturnType != typeof(ProtoPartModuleSnapshot) || lvl?.PropertyType != typeof(double)
                    || use == null || scannerBroker == null)
                {
                    Debug.Log("[DETweaks] Kerbalism's SCANsat scanner power not found (or changed); its power cut-offs stay Kerbalism's own.");
                    return;
                }

                ecRate = Accessors.Get<double>(rate);
                setEcRate = Accessors.Set<double>(rate);
                experimentType = Accessors.Get<string>(exp);
                findScanner = Accessors.Call<Func<ProtoPartSnapshot, string, int, ProtoPartModuleSnapshot>>(find);
                level = Accessors.Get<double>(lvl);
                consume = Consumer(use, info, brokers);
                broker = scannerBroker.GetValue(null);
                if (broker == null) { Debug.Log("[DETweaks] Kerbalism's \"Scanner\" power user not found; scanner power cut-offs stay Kerbalism's own."); return; }

                Harmony harmony = new Harmony("DefinitiveEdition.ScannerPower");
                HarmonyMethod restore = new HarmonyMethod(typeof(ScannerPower), nameof(Restore));
                harmony.Patch(background, prefix: new HarmonyMethod(typeof(ScannerPower), nameof(BeforeBackground)), finalizer: restore);
                Enabled = true;
                Debug.Log("[DETweaks] Kerbalism SCANsat scanners: on ships you aren't flying, switched off for power only when the batteries ran dry, at any warp.");
            }
            catch (Exception e)
            {
                Debug.Log("[DETweaks] Kerbalism's SCANsat scanner power couldn't be set up; its power cut-offs stay Kerbalism's own. " + e);
            }
        }

        // ResourceInfo.Consume(amount, broker), compiled once.
        static Action<object, double, object> Consumer(MethodInfo use, Type info, Type brokers)
        {
            ParameterExpression r = Expression.Parameter(typeof(object), "r"), a = Expression.Parameter(typeof(double), "a"),
                b = Expression.Parameter(typeof(object), "b");
            return Expression.Lambda<Action<object, double, object>>(
                Expression.Call(Expression.Convert(r, info), use, a, Expression.Convert(b, brokers)), r, a, b).Compile();
        }

        // Before Kerbalism's KerbalismScansat.BackgroundUpdate(vessel, p, m, prefab, part_prefab, vd, ec, elapsed_s): a ship
        // you aren't flying. The scanner's power use is read from the part prefab, shared by every such part, so it is
        // put back right after this one call.
        static void BeforeBackground(Vessel __0, ProtoPartSnapshot __1, ProtoPartModuleSnapshot __2, object __3, object __5, object __6, double __7)
        {
            zeroed = null;
            if (!Enabled || __0 == null || __1 == null || __2 == null || __3 == null || __5 == null || __6 == null || __7 <= 0.0) return;
            try
            {
                double rate = ecRate(__3);
                if (rate <= double.Epsilon || Flag(__2, "power_disabled") || Flag(__2, "storage_disabled")) return;
                int sensorType = 0;
                __2.moduleValues.TryGetValue("sensorType", ref sensorType);
                ProtoPartModuleSnapshot scanner = findScanner(__1, experimentType(__3), sensorType);
                if (scanner == null || !Flag(scanner, "scanning")) return;   // not running: Kerbalism's rules for turning it on
                if (level(__6) < DryLevel) return;                          // the batteries ran dry: Kerbalism's own rule
                consume(__6, rate * __7, broker);
                setEcRate(__3, 0.0);
                zeroed = __3;
                zeroedRate = rate;
            }
            catch (Exception e) { Failed(e); }
        }

        // After the call, even if it threw: the scanner's power use back as it was.
        static Exception Restore(Exception __exception)
        {
            if (zeroed != null)
            {
                try { setEcRate(zeroed, zeroedRate); }
                catch (Exception e) { Failed(e); }
                zeroed = null;
            }
            return __exception;
        }

        static bool Flag(ProtoPartModuleSnapshot m, string name)
        {
            bool b = false;
            m.moduleValues?.TryGetValue(name, ref b);
            return b;
        }

        static void Failed(Exception e)
        {
            if (!errorLogged) Debug.Log("[DETweaks] Scanner power: an error, so this check keeps Kerbalism's own rule. " + e);
            errorLogged = true;
        }
    }
}
