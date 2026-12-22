# KSP Definitive Edition

A modpack for Kerbal Space Program 1.12.5 with both expansions (Making History and Breaking Ground). It is made of:

- about 90 mods chosen through CKAN, which pulls in what they need (about 120 mods in all);
- a few mods installed by hand, listed below;
- the pack's own folder, `GameData/zzz_DefinitiveEdition`: Module Manager patches, settings and the pack's small plugin,
  DETweaks, whose source is this repository;
- one KRASH cost profile, `Flat_500`, in `GameData/KRASH/PluginData/KRASHCustom.cfg`.

The pack's rule: **never edit another mod's files to change how it behaves.** Changes live in the pack's folder as
Module Manager patches. The folder loads last (`zzz_`), so its patches have the final word and a CKAN update can't
quietly undo them. The one file outside it is the KRASH profile: KRASH only reads cost profiles from that file, which
KRASH's download doesn't include (KRASH writes it when you save a profile of your own).

Every mod and version is in [MODLIST.md](MODLIST.md).

## Install

1. **KSP 1.12.5** with Making History and Breaking Ground, starting from a clean `GameData`.
2. **CKAN mods.** In CKAN: File > Install from .ckan, and pick
   [`GameData/zzz_DefinitiveEdition/DefinitiveEdition.ckan`](GameData/zzz_DefinitiveEdition/DefinitiveEdition.ckan).
3. **Mods installed by hand** (CKAN can't install these). Each repository's Releases page has a ready-to-use zip:
   unzip it into your KSP folder so its `GameData` folder merges with yours.
   - Phil's mods:
     - [Phil's Design Bureau](https://github.com/phillipnutt/phils-design-bureau): craft saved as families and marks,
       launchers rated by payload, one library window in place of the stock craft loader.
     - [Phil's Hangar](https://github.com/phillipnutt/phils-hangar): build queue, hangar, recovery and reuse of stages
       and ships, with wear. Needs Phil's Design Bureau.
     - [Phil's Part Hider](https://github.com/phillipnutt/phils-part-hider): hide parts you don't want from the
       VAB/SPH list.
     - [Phil's Toolbar Sorter](https://github.com/phillipnutt/phils-toolbar-sorter): hide and reorder the toolbar's
       buttons, with folders and a setup for each scene.
     - [Phil's Observatory](https://github.com/phillipnutt/phils-observatory): study planets and moons with
       telescopes through Kerbalism. It replaces ResearchBodies.
     - [Phil's Networks](https://github.com/phillipnutt/phils-networks): RemoteTech relay networks drawn on the map
       as named, coloured groups, with each ship's science and control route.
   - [Phil's B9 Aerospace 1.12 update](https://github.com/phillipnutt/b9-aerospace-1.12): B9 Aerospace 6.6.0's
     parts fixed for KSP 1.12, with Waterfall plumes and three small fix plugins. CKAN's B9 Aerospace stops at
     KSP 1.8, so don't install it or B9 Animation Modules from CKAN.
   - [Blackrack's volumetric clouds](https://www.patreon.com/blackrack) v5 (paid), with the EVE and Scatterer builds
     that come with it. **Never install EVE through CKAN**: it would overwrite Blackrack's build.
4. **This pack's folder.** Download the zip from this repository's Releases page and unzip it into your KSP folder.
   It holds `GameData/zzz_DefinitiveEdition` with `Plugins/DETweaks.dll` already built, and KRASH's `Flat_500` cost
   profile. If you've saved KRASH profiles of your own, back up `GameData/KRASH/PluginData/KRASHCustom.cfg` first:
   unzipping replaces it.
5. **Building DETweaks.dll yourself (optional).** The source is in this repository:

   ```
   msbuild DETweaks.csproj /p:KspDir="<your KSP folder>"
   ```

   It needs MSBuild with the .NET Framework 4.7.2 targeting pack (Visual Studio has both), and builds against your
   KSP's own DLLs and Harmony 2 (installed by CKAN). The build copies the DLL into your KSP's
   `GameData/zzz_DefinitiveEdition/Plugins` itself; add `/p:SkipInstall=true` to only build it, to `bin/Release`.

## What the pack changes

### DETweaks, the pack's plugin

- RemoteTech ignores debris you aren't flying or near, which removes about half of its network checks.
- Contracts Window + takes over KSP's own contracts button (`Settings/StockToolbar.cfg`).
- KRASH simulations get every MechJeb feature your buildings allow and Kerbal Engineer's flight readouts, whatever
  you've researched.
- In a KRASH simulation only the ship waiting to launch moves to the simulation's start; ships you switch to stay put.
- In a KRASH landed or splashdown simulation the ship waits at the drop height until physics starts, then KRASH lowers
  it gently instead of letting it fall.
- With Kerbalism and RemoteTech, a ship sends science at the sum of the antennas in its link to the next ship or KSC,
  not only its fastest one (`Settings/AdditiveAntennas.cfg`).
- With Kerbalism and RemoteTech, science goes home by the fastest route your relays allow, while commands keep
  RemoteTech's shortest. Kerbalism's connection window shows both routes, hop by hop (`Settings/FastestRoute.cfg`).
  Other mods can read the routes (`RoutesApi`); Phil's Networks draws them.
- A SCANsat scanner that Kerbalism pauses for drive space comes back on only once the ship's drives are half empty,
  and its part menu can stop it.
- On a ship you aren't flying, Kerbalism switches a SCANsat scanner off for power only when the ship's batteries
  actually ran dry, so high time warp no longer switches a well-powered scanner off and on with a note each time.
- RemoteTech contracts count a body's coverage as a real probe would get it, so "Create a network for Minmus" can be
  offered (`Settings/CoverageProbe.cfg`).
- In the Tracking Station, Contract Configurator's orbit buttons also show and hide the orbits of KSP's own contracts
  (`Settings/ContractOrbits.cfg`).

### Compatibility patches (`Compat/`)

- `AmpYear_Leftovers.cfg`: a hidden, inert stand-in for AmpYear's ReservePower resource, so ships built while AmpYear
  was installed don't make Kerbalism throw errors.
- `RemoteTech_NearFutureAntennas.cfg`: Near Future Exploration's antennas send as fast as a stock antenna with the same
  RemoteTech range, and use the same power per MB, instead of a flat 50 kB/s. The RA-X3 and RA-X2 dishes get a stock
  dish's cone for their range (0.14 and 0.07 degrees).
- `RemoteTech_UncrewedControl.cfg`: every part that can fly a ship with nobody aboard needs a RemoteTech connection,
  as stock probe cores do. Before, nine parts from ReStock+, Near Future, B9 and KAS flew with no connection.

### KRASH cost profile (`GameData/KRASH/PluginData/KRASHCustom.cfg`)

- `Flat_500`: every simulation costs a flat 500 funds, whatever the ship's size and however long it flies. Its max cost
  is 1,000, so KRASH's "Limit max costs" box can never end a simulation. With the max at 500, the same as the setup
  cost, ticking that box ended every simulation the moment it started.
- To use it, click KRASH's toolbar button at the Space Center to open the KRASH Config Window, click `Flat_500` on the
  left, then Accept. Each save keeps its own choice.

### Settings (`Settings/`)

- `AdditiveAntennas.cfg`: switches DETweaks' adding-up of antennas on or off.
- `FastestRoute.cfg`: switches DETweaks' fastest science route on or off (needs `AdditiveAntennas.cfg` on).
- `CoverageProbe.cfg`: switches DETweaks' contract coverage fix on or off, and sets the test probe's antenna.
- `ContractOrbits.cfg`: switches DETweaks' contract orbit buttons on or off.
- `StockToolbar.cfg`: lets Contracts Window + take over KSP's contracts button.
- `CommunityFixes.cfg`: two KSP Community Fixes options: no full save when you leave a building that is only a menu,
  and saves written without indentation, which is faster.
- `ContractConfigurator.cfg`: part-test contracts off in new saves (each save can turn them back on in Difficulty
  Options).
- `Kopernicus.cfg`: Kopernicus' shadow system off, because Scatterer handles shadows.
- `PhilsObservatory_Start.cfg`: Phil's Observatory's one-time start for a save played with ResearchBodies: Minmus at
  10%, the rest from nothing. New games start from nothing.

Every DETweaks switch takes effect from the next launch, and nothing in your saves changes either way.

## Known harmless error

Dynamic Battery Storage shows a "SystemsMonitorUI" error each time you enter the VAB, SPH or a flight. It switches
itself off when Kerbalism is installed, because Kerbalism runs electric charge, and the error is it labelling a toolbar
button it never made. It stays because Near Future Electrical and Cryo Tanks need it.

## License

DETweaks and the pack's own files are under the [MIT License](LICENSE). Every other mod belongs to its authors and
keeps its own license.
