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
// Everything is found by name at the main menu, and read through accessors compiled
// there (Accessors.cs: no reflection calls or boxing during play). If anything is
// missing there, this logs one line and patches nothing for the session.
// A ship RemoteTech can't read for a moment (while KSP makes, packs or moves it,
// RemoteTech has no signal processor for it and throws) keeps Kerbalism's own numbers
// for that one update, or, if it's only the far end of one of the ship's links, that
// link is passed over. That isn't an error: the first one in a session is logged in
// one line, the rest not at all. Any other error during play leaves Kerbalism's own
// numbers for that one update, and the next update tries again. The first such error
// is logged with its stack; after that only a count, at 10, 100, 1000 and so on.

using System;
using System.Collections;
using System.Collections.Generic;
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
        // Times RemoteTech couldn't read a ship this session (that ship's update, or one of its links, passed over).
        public static int Unreadable;
        static FieldInfo handlerVd, baseRate, connEc, connEcIdle, ecFactor, transmitFactor;
        static PropertyInfo vdVessel, prefsInstance, rtInstance, rtNetwork, netGraph, satGuid;
        static MethodInfo controlPath;
        static FieldInfo linkTarget, linkInterfaces, protoPart, protoModule;

        // The same members, compiled (DETweaks 1.7.1).
        static Func<object, object> getVd, getNetwork, getGraph, getTarget, getProtoPart, getProtoModule;
        static Func<object, Vessel> getVessel;
        static Action<object, double> setBaseRate, setEc;
        static Func<object, double> getEcIdle;
        static Func<double> getEcFactor;
        static Func<object> getPrefs, getCore;
        static Func<object, float> getTransmitFactor;
        static Func<object, Guid> getGuid;
        static Func<Guid, Guid[]> getControlPath;
        static Func<object, IList> getInterfaces;
        static Func<object, Guid, IList> linksOf;
        static Type protoAntenna;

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
            try
            {
                getVd = Accessors.Get<object>(handlerVd);
                getVessel = Accessors.Get<Vessel>(vdVessel);
                setBaseRate = Accessors.Set<double>(baseRate);
                setEc = Accessors.Set<double>(connEc);
                getEcIdle = Accessors.Get<double>(connEcIdle);
                getEcFactor = Accessors.GetStatic<double>(ecFactor);
                getPrefs = Accessors.GetStatic<object>(prefsInstance);
                getTransmitFactor = Accessors.Get<float>(transmitFactor);
                getCore = Accessors.GetStatic<object>(rtInstance);
                getNetwork = Accessors.Get<object>(rtNetwork);
                getGraph = Accessors.Get<object>(netGraph);
                linksOf = Accessors.Lookup(netGraph.PropertyType);
                getGuid = Accessors.Get<Guid>(satGuid);
                getControlPath = Accessors.Call<Func<Guid, Guid[]>>(controlPath);
                getTarget = Accessors.Get<object>(linkTarget);
                getInterfaces = Accessors.Get<IList>(linkInterfaces);
                getProtoPart = Accessors.Get<object>(protoPart);
                getProtoModule = Accessors.Get<object>(protoModule);
                protoAntenna = proto;
            }
            catch (Exception e)
            {
                Debug.Log("[DETweaks] Kerbalism or RemoteTech changed (" + e.Message + "); antennas don't add up, Kerbalism's own send speed stays.");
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
                Vessel v = getVessel(getVd(__instance));
                IList interfaces = v == null ? null : LinkInterfaces(v.id);
                if (interfaces == null) return;

                double rate = 0.0, sendEc = 0.0;
                for (int i = 0; i < interfaces.Count; i++)
                {
                    if (!Transmitter(interfaces[i], out float size, out float interval, out float cost, out bool known)) { if (!known) return; continue; }
                    double r = size / interval;
                    rate += r;
                    sendEc += r * cost;
                }
                if (rate <= 0.0) return;   // only passive or inactive antennas in the link: Kerbalism's own number stays

                // Everything is worked out before anything is written, so an error leaves Kerbalism's numbers whole.
                object prefs = getPrefs();
                double factor = prefs == null ? 1.0 : getTransmitFactor(prefs);
                double ec = (sendEc + getEcIdle(__0)) * getEcFactor();
                setBaseRate(__instance, rate * factor);
                setEc(__0, ec);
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

        // The ship's antennas in its RemoteTech link to the first hop on its way to KSC, or null if it has none (or
        // RemoteTech can't read the ship this moment).
        static IList LinkInterfaces(Guid vessel)
        {
            Guid[] path;
            try { path = getControlPath(vessel); }
            catch (Exception e) { CantRead("that ship keeps Kerbalism's own send speed for this update", e); return null; }
            if (path == null || path.Length == 0) return null;
            object core = getCore();
            object network = core == null ? null : getNetwork(core);
            object graph = network == null ? null : getGraph(network);
            IList links = graph == null ? null : linksOf(graph, vessel);
            if (links == null) return null;
            for (int i = 0; i < links.Count; i++)
            {
                object target = getTarget(links[i]);
                if (target == null) continue;
                Guid to;
                try { to = getGuid(target); }
                catch (Exception e) { CantRead("that link is passed over for this update", e); continue; }   // the far end: not this ship
                if (to == path[0]) return getInterfaces(links[i]);
            }
            return null;
        }

        static void CantRead(string what, Exception e)
        {
            if (Unreadable++ == 0)
                Debug.Log("[DETweaks] Antennas: RemoteTech couldn't read a ship this moment (" + e.GetType().Name + ": " + e.Message
                    + "), so " + what + ". Not an error; later ones aren't logged.");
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
                if (module.moduleName != "ModuleRTAntenna" || !FieldsOf(module).Active(module)) return false;
            }
            else if (protoAntenna.IsInstanceOfType(antenna))
            {
                ProtoPartModuleSnapshot saved = getProtoModule(antenna) as ProtoPartModuleSnapshot;
                ProtoPartSnapshot part = getProtoPart(antenna) as ProtoPartSnapshot;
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
            AntennaFields f = FieldsOf(module);
            size = f.Size(module);
            interval = f.Interval(module);
            cost = f.Cost(module);
            return size > 0f && interval > 0f;
        }

        // An antenna module's four fields, found by name on its own type (as before) the first time that type is seen,
        // then compiled. A missing field throws, as before: the caller counts it as an error.
        class AntennaFields
        {
            public Func<object, bool> Active;
            public Func<object, float> Size, Interval, Cost;
        }

        static readonly Dictionary<Type, AntennaFields> antennaFields = new Dictionary<Type, AntennaFields>();

        static AntennaFields FieldsOf(PartModule module)
        {
            Type t = module.GetType();
            if (antennaFields.TryGetValue(t, out AntennaFields f)) return f;
            f = new AntennaFields
            {
                Active = Accessors.Get<bool>(Field(t, "IsRTActive")),
                Size = Accessors.Get<float>(Field(t, "RTPacketSize")),
                Interval = Accessors.Get<float>(Field(t, "RTPacketInterval")),
                Cost = Accessors.Get<float>(Field(t, "RTPacketResourceCost")),
            };
            antennaFields[t] = f;
            return f;
        }

        static FieldInfo Field(Type t, string name) => AccessTools.Field(t, name) ?? throw new MissingFieldException(t.Name, name);
    }
}
