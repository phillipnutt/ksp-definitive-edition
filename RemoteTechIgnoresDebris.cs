// Definitive Edition: RemoteTech ignores unloaded debris.
//
// RemoteTech makes every vessel with a probe core or command part a network
// node, whatever its type, and rebuilds the whole network every physics tick,
// so its work grows with the square of the node count. Kerbalism already skips
// debris (Lib.IsVessel), which also means debris batteries never drain and
// RemoteTech treats old debris probes as permanently powered relays.
//
// This skips RemoteTech.SatelliteManager.RegisterProto for debris, the call
// that adds an unloaded vessel to the network. A debris vessel you fly or come
// near still registers normally through the loaded-vessel path, so it can be
// controlled; it leaves the network again when it goes back on rails.
//
// Found by name at startup: if RemoteTech is missing or changed, this logs one
// line and does nothing.

using System.Reflection;
using HarmonyLib;
using UnityEngine;

[assembly: KSPAssembly("DETweaks", 1, 2)]

namespace DETweaks
{
    [KSPAddon(KSPAddon.Startup.Instantly, true)]
    public class RemoteTechIgnoresDebris : MonoBehaviour
    {
        void Start()
        {
            MethodInfo registerProto = AccessTools.TypeByName("RemoteTech.SatelliteManager") is System.Type manager
                ? AccessTools.Method(manager, "RegisterProto", new[] { typeof(Vessel) })
                : null;
            if (registerProto == null)
            {
                Debug.Log("[DETweaks] RemoteTech.SatelliteManager.RegisterProto(Vessel) not found; debris stays in the RemoteTech network.");
                return;
            }
            new Harmony("DefinitiveEdition.RemoteTechIgnoresDebris")
                .Patch(registerProto, prefix: new HarmonyMethod(typeof(RemoteTechIgnoresDebris), nameof(SkipDebris)));
            Debug.Log("[DETweaks] RemoteTech now ignores unloaded debris.");
        }

        // Returning false skips RegisterProto. __0 binds the first argument by position.
        static bool SkipDebris(Vessel __0) => __0 == null || __0.vesselType != VesselType.Debris;
    }
}
