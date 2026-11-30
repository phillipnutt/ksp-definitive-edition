// Definitive Edition: in a KRASH landed or splashdown sim, the ship is set down gently.
//
// Phil, 2026-11-29: "this dumbass mod is launching me 12m in the air and dropping it,
// breaking the ship when it lands".
//
// KRASH (0.5.34.2) puts the ship at its drop height above the ground or sea, then lowers it
// at about 1 m/s (KRASH.Hyperedit.LanderAttachment, copied from HyperEdit). Its teleport leaves
// the ship on rails, and KSP keeps it there for at least 2 s after any orbit change
// (FlightGlobals.overrideOrbit for 2 s, then OrbitPhysicsManager.HoldVesselUnpack). KRASH only
// allows for 1 s: it adds 1 s of gravity as upward speed, and its slow-down
// (Vessel.ChangeWorldVelocity) does nothing while the ship is on rails. So the ship rises,
// falls back past the drop point and comes off rails at about 11 m/s, too late to slow down.
//
// The rule: in a landed or splashdown sim, the ship waits at the drop height until the game's
// physics wakes up, then KRASH lowers it gently.
//
// How: once KRASH's lander has placed the ship, each physics step while the ship is still on
// rails puts it back at KRASH's drop point, moving with the ground. It uses KRASH's own
// position math, without the upward nudge. Once physics starts, KRASH's own soft-lander runs
// as before.
//
// Found by name at the main menu. If KRASH has changed, this logs one line and does nothing:
// KRASH behaves as it always has.

using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace DETweaks
{
    public static class KrashSetDown
    {
        static MethodInfo teleported, body, latitude, longitude, altitude;
        static object heldLander;
        static double heldSince;
        static bool failed;

        public static void Patch(Harmony harmony)
        {
            Type lander = AccessTools.TypeByName("KRASH.Hyperedit.LanderAttachment");
            MethodInfo fixedUpdate = lander == null ? null : AccessTools.Method(lander, "FixedUpdate", Type.EmptyTypes);
            teleported = Getter(lander, "AlreadyTeleported", typeof(bool));
            body = Getter(lander, "Body", typeof(CelestialBody));
            latitude = Getter(lander, "Latitude", typeof(double));
            longitude = Getter(lander, "Longitude", typeof(double));
            altitude = Getter(lander, "Altitude", typeof(double));
            if (fixedUpdate == null || teleported == null || body == null || latitude == null || longitude == null || altitude == null)
            {
                Debug.Log("[DETweaks] KRASH has changed (Hyperedit.LanderAttachment); landed sims may still drop the ship.");
                return;
            }
            try
            {
                harmony.Patch(fixedUpdate, prefix: new HarmonyMethod(typeof(KrashSetDown), nameof(BeforeLanderStep)));
                Debug.Log("[DETweaks] KRASH landed sims wait at the drop height until physics starts.");
            }
            catch (Exception e)
            {
                Debug.Log("[DETweaks] Couldn't patch KRASH's soft-lander; landed sims may still drop the ship (" + e.Message + ")");
            }
        }

        static MethodInfo Getter(Type type, string name, Type returns)
        {
            MethodInfo m = type == null ? null : AccessTools.PropertyGetter(type, name);
            return m != null && !m.IsStatic && m.ReturnType == returns ? m : null;
        }

        static void BeforeLanderStep(MonoBehaviour __instance)
        {
            if (failed) return;
            try
            {
                // Until KRASH has placed the ship, or once it's down, KRASH carries on alone.
                if (!(bool)teleported.Invoke(__instance, null)) return;
                Vessel ship = __instance.GetComponent<Vessel>();
                if (ship == null || ship != FlightGlobals.ActiveVessel || ship.LandedOrSplashed) return;
                if (!ship.packed)
                {
                    if (ReferenceEquals(heldLander, __instance))
                    {
                        heldLander = null;
                        Debug.Log("[DETweaks] KRASH landed sim: physics started after " + (Planetarium.GetUniversalTime() - heldSince).ToString("F1")
                                  + " s; KRASH lowers " + ship.vesselName + " from here.");
                    }
                    return;
                }
                CelestialBody b = (CelestialBody)body.Invoke(__instance, null);
                PQS pqs = b != null ? b.pqsController : null;
                if (pqs == null) return;
                double lat = (double)latitude.Invoke(__instance, null);
                double lon = (double)longitude.Invoke(__instance, null);
                double alt = (double)altitude.Invoke(__instance, null);

                // KRASH's own drop point (LanderAttachment.FixedUpdate): the drop height above the
                // ground, or above the sea where the ground is under water, moving with the ground.
                Vector3d dir = QuaternionD.AngleAxis(lon, Vector3d.down) * QuaternionD.AngleAxis(lat, Vector3d.forward) * Vector3d.right;
                double ground = Math.Max(0, pqs.GetSurfaceHeight(dir) - pqs.radius);
                Vector3d pos = b.GetWorldSurfacePosition(lat, lon, ground + alt) - b.position;
                Vector3d vel = b.getRFrmVel(pos + b.position);
                ship.orbit.UpdateFromStateVectors(pos.xzy, vel.xzy, b, Planetarium.GetUniversalTime());

                if (!ReferenceEquals(heldLander, __instance))
                {
                    heldLander = __instance;
                    heldSince = Planetarium.GetUniversalTime();
                    Debug.Log("[DETweaks] KRASH landed sim: " + ship.vesselName + " waits " + alt.ToString("F0") + " m up until physics starts.");
                }
            }
            catch (Exception e)
            {
                failed = true;
                Debug.Log("[DETweaks] KRASH landed sim: couldn't hold the ship (" + e.Message + "); KRASH may drop it.");
            }
        }
    }
}
