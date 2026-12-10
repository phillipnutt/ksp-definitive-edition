# Mod list

KSP 1.12.5 with Making History and Breaking Ground.

## Installed by hand (CKAN can't install these)

### Phil's mods

| Mod | Version | Where to get it (zip on each Releases page) | Needs |
|---|---|---|---|
| Phil's Design Bureau | latest | https://github.com/phillipnutt/phils-design-bureau | |
| Phil's Hangar | latest | https://github.com/phillipnutt/phils-hangar | Module Manager, Harmony 2, Phil's Design Bureau |
| Phil's Part Hider | latest | https://github.com/phillipnutt/phils-part-hider | |
| Phil's Toolbar Sorter | latest | https://github.com/phillipnutt/phils-toolbar-sorter | Harmony 2 |
| Phil's Observatory | latest | https://github.com/phillipnutt/phils-observatory | Kerbalism |
| Phil's Networks | latest | https://github.com/phillipnutt/phils-networks | RemoteTech, Harmony 2 |

Phil's Hangar does stage recovery itself: don't install StageRecovery with it.

### Phil's B9 Aerospace 1.12 update: https://github.com/phillipnutt/b9-aerospace-1.12

| Folder | Version | Notes |
|---|---|---|
| B9_Aerospace, B9_Aerospace_HX, B9_Aerospace_Legacy | 6.6.1 (a KSP 1.12 update of 6.6.0) | B9 Aerospace's parts, with 17 of B9's own files fixed for KSP 1.12. Never unzip the original 6.6.0 packs over it: their bundled 1.8 plugins downgrade B9PartSwitch and RasterPropMonitor. Needs B9PartSwitch, RasterPropMonitor, B9AnimationModules, Firespitter Core, SmokeScreen and, for the four Legacy HDG landing gears, KSP Wheel. |
| B9_Aerospace_Upgrades | new | Inventory and EVA-construction sizes for B9 parts, Waterfall plumes for 10 engines and 11 RCS parts, the Tiny surface air brake. |
| B9AnimationModules | 1.7.0, rebuilt for 1.12.5 | If CKAN offers B9 Animation Modules, leave it unticked: it would replace this rebuild. |
| B9PSDragCubeFix | new | Clears a stale duplicate drag cube that B9PartSwitch leaves on 32 B9 parts. |
| KSPWheelGroundFix | new | Clears KSP Wheel's stale "touching the ground" flag after lift-off (the "cannot warp while moving over terrain" bug). |

### Blackrack's volumetric clouds (paid) and Scatterer

From Blackrack's Patreon: https://www.patreon.com/blackrack

| Folder | Version | Notes |
|---|---|---|
| StockVolumetricClouds | v5 | Blackrack's volumetric cloud configs for the stock planets. |
| EnvironmentalVisualEnhancements | 3.2.2 (Blackrack's build, from clouds v5) | Never install EVE through CKAN: it would overwrite this build. CKAN shows EVE as not installed; that's expected. |
| Scatterer | 0.908 (from clouds v5) | Atmosphere, ocean, shadows; v5's default settings. |
| StockScattererConfigs | from clouds v5 | Scatterer's planet configs. |
| ScattererAtmosphereCache | | Precomputed atmosphere tables, for faster loading. |
| Blackrack_TUFX.cfg | from clouds v5 | TUFX post-processing profile. |

### This pack

| Folder | Notes |
|---|---|
| zzz_DefinitiveEdition | The zip on this repository's Releases page (`GameData/zzz_DefinitiveEdition` with `Plugins/DETweaks.dll` built). See the README. |

## Through CKAN

Chosen mods are in `DefinitiveEdition.ckan` (CKAN: File > Install from .ckan). *Italic* = pulled in as a dependency.

| Mod | Version |
|---|---|
| *ASET Consolidated Agency* | v2.0.2 |
| *ASET Consolidated Props Pack* | v2.0.7 |
| B9 Part Switch | v2.21.0.4 |
| *Background Resources* | 1:v0.18.0.0 |
| BetterBurnTime | 1.10 |
| BetterTimeWarpContinued | 2.3.14.2 |
| Chatterer | 0.9.99 |
| ClickThrough Blocker | 1:2.1.10.23 |
| *Community Category Kit* | v112.0.1 |
| Community Resource Pack | v112.0.1 |
| Community Tech Tree | 1:3.4.5 |
| Conformal Decals | 0.4.2 |
| Contract Configurator | v2.14.0.0 |
| Contract Pack: Anomaly Surveyor | 2.1.0 |
| Contract Pack: Bases and Stations Reborn | 2:3.7.3.3 |
| Contract Pack: RemoteTech | 2.1.4 |
| Contract Pack: Tourism Plus | 1.5.2 |
| *Contract Parser* | 9.0 |
| Contracts Window + | 9.4 |
| Cryo Tanks | 1.6.7 |
| *Cryo Tanks Core* | 1.6.7 |
| Cryogenic Engines | 1:2.0.8 |
| DE_IVAExtension | v1.3.0 |
| DeepFreeze Updated | V1.33.0.3 |
| Deferred | 1.3.5.0 |
| Deployable Engines Plugin | 1.3.1 |
| Distant Object Enhancement /L | v2.2.1.8 |
| *Distant Object Enhancement /L default config* | v2.2.1.8 |
| Docking Port Alignment Indicator | 6.13.1.0 |
| Dynamic Battery Storage | 2:2.3.7.0 |
| Editor Extensions Redux | 3.4.7 |
| Firefly | 1.0.6 |
| *FireflyAPI* | 1.0.0.0 |
| Firespitter Core | v7.17 |
| FreeIva | 0.2.20.2 |
| *Harmony 2* | 2.2.1.0 |
| Hide Empty Tech Tree Nodes | 1.3.2 |
| *HUD Replacer* | 1.4.2 |
| Kerbal Alarm Clock Updated | 1:3.14.2.7 |
| Kerbal Atomics | 1:1.3.4 |
| Kerbal Attachment System | 1.12 |
| Kerbal Changelog | v1.4.2 |
| Kerbal Engineer Redux | 1.1.9.5 |
| Kerbal Inventory System | 1.29 |
| Kerbal Joint Reinforcement - Next | v4.2.28 |
| Kerbal NRAP - Procedural Test Weights | 1.6.1.1 |
| Kerbalism | 3.44 |
| Kerbalism - Default Config | 3.44 |
| Kerbalism - Engine Failures | 3.44 |
| Kerbalism - SystemHeat Core | 3.44 |
| *Kopernicus Planetary System Modifier* | 2:release-1.12.1-256 |
| KRASH - Kerbal Ramification Artifical Simulation Hub (simulation mod for KSP) | 0.5.34.2 |
| *KSP Community Fixes* | 1:1.41.1 |
| *KSP Recall* | v0.5.0.3 |
| *KSP Texture Loader* | 1.0.44 |
| KSP Wheel | 1:0.16.14.33 |
| KSPBurst Compiler | v1.7.4.11 |
| *KSPBurst Plugins* | v1.7.4.14 |
| MechJeb 2 | 2.15.4.0 |
| *ModularFlightIntegrator* | 1.2.10.0 |
| Module Manager | 4.2.3 |
| Near Future Construction | 1.3.3 |
| Near Future Electrical | 2.0.1 |
| Near Future Electrical - Decaying RTGs | 2.0.1 |
| Near Future Electrical Core | 2.0.1 |
| Near Future Exploration | 1.1.3 |
| *Near Future IVA Props* | 1:0.7.2 |
| Near Future Launch Vehicles | 2.2.2 |
| Near Future Propulsion | 1.3.6 |
| Near Future Solar | 1.3.3 |
| Near Future Solar Core | 1.3.3 |
| Near Future Spacecraft | 1.4.6 |
| Parallax Continued | 1.1.2 |
| Parallax Continued Planet Textures | 1.0.3 |
| Parallax Continued Scatter Textures | 1.1.1 |
| Parallax Continued Terrain Textures | 1.1.1 |
| PlanetShine | 0.2.6.6 |
| *PlanetShine - Default configuration* | 0.2.6.6 |
| Probes Before Crew [PBC] | 3.3.2 |
| *Progress Parser* | 11.0 |
| RasterPropMonitor | 1:v1.1.0.1 |
| *RasterPropMonitor Core* | 1:v1.1.0.1 |
| Real Windows | 1.2.0.0 |
| RealChute for Stock | v1.4.10.1 |
| RealChute Parachute Systems | v1.4.10.1 |
| RemoteTech | v1.9.12 |
| *REPOSoftTech-Agencies* | V1.5.9.0 |
| ReStock | 1.5.1 |
| ReStock+ | 1.5.1 |
| Reviva | 1.0.2 |
| *Rocket Sound Enhancement* | 0.9.13 |
| Rocket Sound Enhancement - Default | 1.3.1 |
| SCANsat | v21.1 |
| *Shabby* | 0.4.2 |
| SmokeScreen - Extended FX Plugin | 2.8.14.0 |
| Space Dust | 0.5.5 |
| *SpaceTux Library* | 0.0.9.1 |
| Stock Waterfall Effects | 0.8.0 |
| Stockalike Station Parts Expansion Redux | 2.0.11 |
| Stockalike Station Parts Expansion Redux - Internal Spaces | 2.0.11 |
| *System Heat* | 0.9.1 |
| Tarsier Space Technology with Galaxies Continued... | 1:7.13 |
| Through The Eyes of a Kerbal | 2.0.4.5 |
| Toolbar Controller | 1:0.1.9.15 |
| Tracking Station Evolved | 2:1.0.9.2 |
| Trackingstation Ambientlight | 0.3.4 |
| Trajectories | v2.4.5.6 |
| Transfer Window Planner | v1.8.0.0 |
| TUFX | 1.1.1 |
| TweakScale - Rescale Everything! | v2.4.8.9 |
| TweakScale Companion (the "UberPaket") | 2026.3.21.4 |
| *TweakScale Redistributable* | v2.4.8.9 |
| Vessel Viewer Continued | 2:0.8.9 |
| VesselView-UI-RasterPropMonitor | 1:0.8.9 |
| Waterfall - Restock | 0.2.3 |
| Waterfall Core | 0.11.0 |
| Waypoint Manager | 2.8.5.2 |
| ZTheme | v1.2.2 |
