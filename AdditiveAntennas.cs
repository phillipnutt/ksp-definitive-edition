// Definitive Edition: with Kerbalism and RemoteTech, a ship's antennas add up.
//
// Kerbalism (CommHandlerRemoteTech.UpdateTransmitters) sends at the speed of the
// fastest active antenna on the ship, wherever it points, and charges that one
// antenna's sending power. Its own comment says it would rather use the antennas
// RemoteTech's link actually uses, but RemoteTech has no API for them.
//
// RemoteTech does keep them: NetworkManager.Graph holds every link a ship has, and
// each link's Interfaces are the ship's antennas that make it (omnis in range,
// dishes aimed at the other end or holding it in their cone, also in range).
// After Kerbalism's method, this sets the ship's send speed to the sum of the
// active antennas in its link to the first hop (the next ship or KSC), and the
// sending power to the sum of theirs. Kerbalism then applies everything else as
// before: signal strength, the slowest link on a relay chain, storms, power, its
// antenna speed setting.
//
// With FastestRoute on (Settings/FastestRoute.cfg), the science speed then follows the fastest route home instead,
// with these sums as each hop's speed (FastestRoute.cs).
//
// Passive antennas (probe cores' built-in ones) send nothing in Kerbalism, so they
// count for nothing here either. If the link has no active antenna in it,
// Kerbalism's own number stays.
//
// Settings: GameData/zzz_DefinitiveEdition/Settings/AdditiveAntennas.cfg, a
// DE_ADDITIVE_ANTENNAS node, read once at the main menu: enabled = True.
// Without it (or with False), nothing is patched.
//
// Everything is found by name at the main menu. If anything is missing there, this
// logs one line and patches nothing for the session.
// An error during play (RemoteTech can throw for a moment while a ship loads or
// unloads) leaves Kerbalism's own numbers for that one update, and the next update
// tries again. The first such error is logged with its stack; after that only a
// count, at 10, 100, 1000 and so on.

using System;
using System.Collections;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace DETweaks
{
    [KSPAddon(KSPAddon.Startup.MainMenu, true)]
    public class AdditiveAntennas : MonoBehaviour
    {
        // Patched and switched on. The in-game check turns it off and on to compare with Kerbalism's own numbers.
        public static bool Enabled;
        // Patched this session (FastestRoute builds on it).
        public static bool Patched;

        // Errors during play this session, and the count at which the next one is logged.
        static int errors, nextLogged = 10;
        static FieldInfo handlerVd, baseRate, connEc, connEcIdle, ecFactor, transmitFactor;
        static PropertyInfo vdVessel, prefsInstance, rtInstance, rtNetwork, netGraph, satGuid;
        static MethodInfo controlPath;
        static FieldInfo linkTarget, linkInterfaces, protoPart, protoModule;

        void Start()
        {
            bool on = false;
            foreach (ConfigNode node in GameDatabase.Instance.GetConfigNodes("DE_ADDITIVE_ANTENNAS"))
            {
                bool value = false;
                if (node.TryGetValue("enabled", ref value)) on = value;
            }
            if (!on) return;

            Type handler = AccessTools.TypeByName("KERBALISM.CommHandlerRemoteTech");
            MethodInfo update = handler == null ? null : AccessTools.Method(handler, "UpdateTransmitters");
            Type conn = AccessTools.TypeByName("KERBALISM.ConnectionInfo");
            Type prefs = AccessTools.TypeByName("KERBALISM.PreferencesScience");
            Type core = AccessTools.TypeByName("RemoteTech.RTCore");
            Type net = AccessTools.TypeByName("RemoteTech.NetworkManager");
            Type sat = AccessTools.TypeByName("RemoteTech.ISatellite");
            Type link = AccessTools.TypeByName("RemoteTech.SimpleTypes.NetworkLink`1");
            Type proto = AccessTools.TypeByName("RemoteTech.Modules.ProtoAntenna");
            Type api = AccessTools.TypeByName("RemoteTech.API.API");

            handlerVd = handler == null ? null : AccessTools.Field(handler, "vd");
            baseRate = handler == null ? null : AccessTools.Field(handler, "baseRate");
            vdVessel = handlerVd == null ? null : AccessTools.Property(handlerVd.FieldType, "Vessel");
            connEc = conn == null ? null : AccessTools.Field(conn, "ec");
            connEcIdle = conn == null ? null : AccessTools.Field(conn, "ec_idle");
            ecFactor = AccessTools.Field(AccessTools.TypeByName("KERBALISM.Settings"), "TransmitterActiveEcFactorRT");
            prefsInstance = prefs == null ? null : AccessTools.Property(prefs, "Instance");
            transmitFactor = prefs == null ? null : AccessTools.Field(prefs, "transmitFactor");
            rtInstance = core == null ? null : AccessTools.Property(core, "Instance");
            rtNetwork = core == null ? null : AccessTools.Property(core, "Network");
            netGraph = net == null ? null : AccessTools.Property(net, "Graph");
            satGuid = sat == null ? null : AccessTools.Property(sat, "Guid");
            controlPath = api == null ? null : AccessTools.Method(api, "GetControlPath", new[] { typeof(Guid) });
            Type satLink = link == null || sat == null ? null : link.MakeGenericType(sat);
            linkTarget = satLink == null ? null : AccessTools.Field(satLink, "Target");
            linkInterfaces = satLink == null ? null : AccessTools.Field(satLink, "Interfaces");
            protoPart = proto == null ? null : AccessTools.Field(proto, "mProtoPart");
            protoModule = proto == null ? null : AccessTools.Field(proto, "mProtoModule");

            if (update == null || handlerVd == null || baseRate == null || vdVessel == null || connEc == null || connEcIdle == null
                || ecFactor == null || prefsInstance == null || transmitFactor == null || rtInstance == null || rtNetwork == null
                || netGraph == null || satGuid == null || controlPath == null || linkTarget == null || linkInterfaces == null
                || protoPart == null || protoModule == null)
            {
                Debug.Log("[DETweaks] Kerbalism or RemoteTech not found (or changed); antennas don't add up, Kerbalism's own send speed stays.");
                return;
            }
            new Harmony("DefinitiveEdition.AdditiveAntennas")
                .Patch(update, postfix: new HarmonyMethod(typeof(AdditiveAntennas), nameof(SumLinkAntennas)));
            Enabled = Patched = true;
            Debug.Log("[DETweaks] Kerbalism + RemoteTech: a ship sends at the sum of the antennas in its link.");
        }

        // After Kerbalism's UpdateTransmitters. __0 is the ConnectionInfo it just filled in.
        static void SumLinkAntennas(object __instance, object __0)
        {
            if (!Enabled || __0 == null) return;
            try
            {
                Vessel v = vdVessel.GetValue(handlerVd.GetValue(__instance), null) as Vessel;
                IList interfaces = v == null ? null : LinkInterfaces(v.id);
                if (interfaces == null) return;

                double rate = 0.0, sendEc = 0.0;
                foreach (object antenna in interfaces)
                {
                    if (!Transmitter(antenna, out float size, out float interval, out float cost, out bool known)) { if (!known) return; continue; }
                    double r = size / interval;
                    rate += r;
                    sendEc += r * cost;
                }
                if (rate <= 0.0) return;   // only passive or inactive antennas in the link: Kerbalism's own number stays

                // Everything is worked out before anything is written, so an error leaves Kerbalism's numbers whole.
                object prefs = prefsInstance.GetValue(null, null);
                double factor = prefs == null ? 1.0 : (float)transmitFactor.GetValue(prefs);
                double ec = (sendEc + (double)connEcIdle.GetValue(__0)) * (double)ecFactor.GetValue(null);
                baseRate.SetValue(__instance, rate * factor);
                connEc.SetValue(__0, ec);
            }
            catch (Exception e)
            {
                // Kerbalism's own numbers stay for this update; the next update tries again.
                errors++;
                if (errors == 1)
                    Debug.Log("[DETweaks] Antennas: an error, so this update keeps Kerbalism's own send speed; the next update tries again. Later errors are only counted. " + e);
                else if (errors == nextLogged)
                {
                    nextLogged = nextLogged > int.MaxValue / 10 ? int.MaxValue : nextLogged * 10;
                    Debug.Log("[DETweaks] Antennas: " + errors + " errors so far this session; each kept Kerbalism's own send speed for that update.");
                }
            }
        }

        // The ship's antennas in its RemoteTech link to the first hop on its way to KSC, or null if it has none.
        static IList LinkInterfaces(Guid vessel)
        {
            Guid[] path = controlPath.Invoke(null, new object[] { vessel }) as Guid[];
            if (path == null || path.Length == 0) return null;
            object core = rtInstance.GetValue(null, null);
            object network = core == null ? null : rtNetwork.GetValue(core, null);
            IDictionary graph = network == null ? null : netGraph.GetValue(network, null) as IDictionary;
            if (graph == null || !graph.Contains(vessel)) return null;
            foreach (object link in (IList)graph[vessel])
            {
                object target = linkTarget.GetValue(link);
                if (target != null && (Guid)satGuid.GetValue(target, null) == path[0]) return linkInterfaces.GetValue(link) as IList;
            }
            return null;
        }

        // An active (non-passive) RemoteTech antenna's packet size, interval and cost, as Kerbalism reads them:
        // a loaded ship's own module, or an unloaded ship's saved state with its part's prefab values.
        // known is false for an antenna type this doesn't recognise.
        internal static bool Transmitter(object antenna, out float size, out float interval, out float cost, out bool known)
        {
            size = interval = cost = 0f;
            known = true;
            PartModule module = antenna as PartModule;
            if (module != null)
            {
                if (module.moduleName != "ModuleRTAntenna" || !Get<bool>(module, "IsRTActive")) return false;
            }
            else if (protoModule.DeclaringType.IsInstanceOfType(antenna))
            {
                ProtoPartModuleSnapshot saved = protoModule.GetValue(antenna) as ProtoPartModuleSnapshot;
                ProtoPartSnapshot part = protoPart.GetValue(antenna) as ProtoPartSnapshot;
                if (saved == null || part?.partInfo?.partPrefab == null || saved.moduleName != "ModuleRTAntenna") return false;
                bool active = false;
                if (saved.moduleValues == null || !saved.moduleValues.TryGetValue("IsRTActive", ref active) || !active) return false;
                PartModuleList prefab = part.partInfo.partPrefab.Modules;
                int i = part.modules.IndexOf(saved);
                module = i >= 0 && i < prefab.Count && prefab[i].moduleName == "ModuleRTAntenna" ? prefab[i] : prefab["ModuleRTAntenna"];
                if (module == null) return false;
            }
            else
            {
                known = false;
                return false;
            }
            size = Get<float>(module, "RTPacketSize");
            interval = Get<float>(module, "RTPacketInterval");
            cost = Get<float>(module, "RTPacketResourceCost");
            return size > 0f && interval > 0f;
        }

        static T Get<T>(object o, string field) => (T)AccessTools.Field(o.GetType(), field).GetValue(o);
    }
}
