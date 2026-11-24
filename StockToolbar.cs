// Definitive Edition: KSP's own contracts button opens Contracts Window +.
//
// Settings: GameData/zzz_DefinitiveEdition/Settings/StockToolbar.cfg, a
// DE_STOCK_TOOLBAR node, read once at the main menu:
//   contractsWindowTakesOverContracts = True
//                    Contracts Window + takes over KSP's contracts button.
// Delete the line and that change is gone on the next launch.
//
// Contracts Window + has its own "replace stock app" setting
// (contractLoader.Settings.replaceStockApp). With it on, Contracts Window +
// reuses KSP's contracts button, in KSP's spot with KSP's icon, and drops its own.
// It reads that setting each scene, so it is switched on here, at the main menu,
// in memory only: Contracts Window +'s own settings file is not written.
//
// Hiding and ordering toolbar buttons is Phil's Toolbar Sorter's job (its own mod);
// this plugin no longer hides any button (removed 2026-11-22).
//
// Everything is found by name: anything missing or changed logs one line and is
// skipped.

using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace DETweaks
{
    [KSPAddon(KSPAddon.Startup.MainMenu, true)]
    public class StockToolbar : MonoBehaviour
    {
        void Start()
        {
            bool contractsTakeover = false;
            foreach (ConfigNode node in GameDatabase.Instance.GetConfigNodes("DE_STOCK_TOOLBAR"))
            {
                bool value = false;
                if (node.TryGetValue("contractsWindowTakesOverContracts", ref value) && value)
                    contractsTakeover = true;
            }
            if (contractsTakeover) ContractsWindowTakesOver();
        }

        // Switches on Contracts Window +'s own "replace stock app" setting, in memory.
        static void ContractsWindowTakesOver()
        {
            Type loader = AccessTools.TypeByName("ContractsWindow.contractLoader");
            object settings = loader == null ? null : AccessTools.Property(loader, "Settings")?.GetValue(null, null);
            FieldInfo replace = settings == null ? null : AccessTools.Field(settings.GetType(), "replaceStockApp");
            if (replace == null || replace.FieldType != typeof(bool))
            {
                Debug.Log("[DETweaks] Contracts Window + settings (contractLoader.Settings.replaceStockApp) not found; contracts button unchanged.");
                return;
            }
            replace.SetValue(settings, true);
            Debug.Log("[DETweaks] Contracts Window + takes over the stock contracts button.");
        }
    }
}
