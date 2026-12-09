// Definitive Edition: Contract Configurator's orbit buttons in the Tracking Station also show and hide the orbits of
// KSP's own contracts.
//
// Contract Configurator (CC) adds four buttons to the Tracking Station's filter bar: offered and active orbits,
// offered and active waypoints. Each click flips a setting saved with the game (ContractConfiguratorParameters
// DisplayOfferedOrbits / DisplayActiveOrbits) and fires GameEvents.OnMapViewFiltersModified, but only CC's own
// contracts listen. KSP's own contracts draw their orbits by their own rule, set once as the contracts load: active
// satellite orbits always, offered ones while KSP's ContractDefs.DisplayOfferedOrbits is on (True in
// Squad/Contracts/Contracts.cfg). So the offered satellite orbits stayed on whatever the buttons said.
//
// In the Tracking Station, KSP's own contract orbits follow CC's rule there:
//   - a satellite contract's orbit (SpecificOrbitParameter, not yet reached): shown if the contract is offered and
//     "offered orbits" is on, or active and "active orbits" is on;
//   - an offered orbital construction or vessel repair contract's orbit (KSP draws those only while offered): shown if
//     "offered orbits" is on.
// Applied on entering the Tracking Station, when contracts load or a new one is offered, and on every filter change
// (CC's buttons included), at most once a frame. Everything goes through KSP's own SetupRenderer / CleanupRenderer on
// those contracts, so KSP draws and removes the orbit itself. Flight's map view is unchanged (KSP's own rule there).
//
// Settings: GameData/zzz_DefinitiveEdition/Settings/ContractOrbits.cfg, a DE_CONTRACT_ORBITS node: enabled = True.
// Without it (or with False), nothing changes. Without Contract Configurator, nothing changes. An error logs once
// (with its stack) and the tweak steps aside until KSP restarts: orbits stay as they are, and KSP's own rule is back
// on the next visit to the Tracking Station. Nothing in a save changes.

using System;
using System.Collections;
using System.Reflection;
using Contracts;
using Contracts.Templates;
using FinePrint.Contracts.Parameters;
using HarmonyLib;
using UnityEngine;

namespace DETweaks
{
    [KSPAddon(KSPAddon.Startup.TrackingStation, false)]
    public class ContractOrbitButtons : MonoBehaviour
    {
        // Found and switched on (read once, on the first visit). The in-game check turns Enabled off and on to show KSP's
        // own rule next to this one.
        public static bool Enabled;
        public static bool Failed;
        public static int Applied;            // times the rule was applied this session
        static bool setup, ready;
        static Type ccParameters;             // ContractConfigurator.ContractConfiguratorParameters
        static FieldInfo offeredOrbits, activeOrbits;

        bool dirty;

        void Start()
        {
            if (!setup)
            {
                setup = true;
                bool on = false;
                foreach (ConfigNode node in GameDatabase.Instance.GetConfigNodes("DE_CONTRACT_ORBITS"))
                {
                    bool value = false;
                    if (node.TryGetValue("enabled", ref value)) on = value;
                }
                if (!on) return;
                ccParameters = AccessTools.TypeByName("ContractConfigurator.ContractConfiguratorParameters");
                offeredOrbits = ccParameters == null ? null : AccessTools.Field(ccParameters, "DisplayOfferedOrbits");
                activeOrbits = ccParameters == null ? null : AccessTools.Field(ccParameters, "DisplayActiveOrbits");
                if (offeredOrbits == null || offeredOrbits.FieldType != typeof(bool) || activeOrbits == null || activeOrbits.FieldType != typeof(bool)
                    || !typeof(GameParameters.CustomParameterNode).IsAssignableFrom(ccParameters))
                {
                    Debug.Log("[DETweaks] Contract Configurator's orbit buttons not found (or changed); KSP's own contract orbits keep KSP's rule.");
                    return;
                }
                ready = Enabled = true;
                Debug.Log("[DETweaks] Contract Configurator's orbit buttons also show and hide KSP's own contract orbits in the Tracking Station.");
            }
            if (!ready || Failed) return;
            GameEvents.OnMapViewFiltersModified.Add(OnFilters);
            GameEvents.Contract.onContractsLoaded.Add(OnContracts);
            GameEvents.Contract.onOffered.Add(OnContract);
            StartCoroutine(FirstApply());
        }

        void OnDestroy()
        {
            GameEvents.OnMapViewFiltersModified.Remove(OnFilters);
            GameEvents.Contract.onContractsLoaded.Remove(OnContracts);
            GameEvents.Contract.onOffered.Remove(OnContract);
        }

        // The Tracking Station's contracts load with the scene; wait for them, then once more a moment later.
        IEnumerator FirstApply()
        {
            float t0 = Time.realtimeSinceStartup;
            while (ContractSystem.Instance == null && Time.realtimeSinceStartup - t0 < 30f) yield return null;
            dirty = true;
            yield return new WaitForSeconds(1f);
            dirty = true;
        }

        void OnFilters(MapViewFiltering.VesselTypeFilter filter) => dirty = true;
        void OnContracts() => dirty = true;
        void OnContract(Contract c) => dirty = true;

        // Once a frame at most: KSP's CleanupRenderer removes the orbit at the end of the frame, and SetupRenderer does
        // nothing while the old one is still there.
        void LateUpdate()
        {
            if (!dirty) return;
            dirty = false;
            Apply();
        }

        static void Apply()
        {
            if (!Enabled || Failed || HighLogic.LoadedScene != GameScenes.TRACKSTATION || ContractSystem.Instance == null) return;
            try
            {
                object cc = HighLogic.CurrentGame?.Parameters?.CustomParams(ccParameters);
                if (cc == null) return;
                bool offered = (bool)offeredOrbits.GetValue(cc), active = (bool)activeOrbits.GetValue(cc);
                foreach (Contract c in ContractSystem.Instance.Contracts.ToArray())
                {
                    if (c == null) continue;
                    bool isOffered = c.ContractState == Contract.State.Offered, isActive = c.ContractState == Contract.State.Active;
                    if (!isOffered && !isActive) continue;
                    if (isOffered && c is OrbitalConstructionContract oc) { if (offered) oc.SetupRenderer(); else oc.CleanupRenderer(); }
                    else if (isOffered && c is VesselRepairContract vr) { if (offered) vr.SetupRenderer(); else vr.CleanupRenderer(); }
                    foreach (ContractParameter p in c.AllParameters)
                    {
                        if (!(p is SpecificOrbitParameter orbit)) continue;
                        if (p.State == ParameterState.Incomplete && ((isOffered && offered) || (isActive && active))) orbit.SetupRenderer();
                        else orbit.CleanupRenderer();
                    }
                }
                Applied++;
            }
            catch (Exception e)
            {
                Failed = true;
                Debug.Log("[DETweaks] Contract orbits: an error, so KSP's own contract orbits keep KSP's rule until KSP restarts. " + e);
            }
        }
    }
}
