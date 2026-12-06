// Definitive Edition: the networks the map draws (MapNetworks), kept in each save.
//
// SCENARIO { name = DENetworks
//   networksLook = True       the map drawn as networks (False: RemoteTech's own lines, in this save)
//   allLinks = False          every link shown, faint
//   NETWORK { name = KEO  colour = 0  orbitLines = True  linksInside = True  ship = <persistent id> ... }
// }
// Ships are kept by their persistent id, so renaming keeps them in. A ship that no longer exists (destroyed,
// recovered, docked into another) drops out when the game saves. A ship is in one network at most.
// Kept whatever the setting: with the map tweak off, the networks stay in the save untouched.

using System.Collections.Generic;
using UnityEngine;

namespace DETweaks
{
    public class MapNetwork
    {
        public string Name = "New network";
        public int Colour;
        public bool Orbits = true, Links = true;
        public readonly List<uint> Ships = new List<uint>();
    }

    [KSPScenario(ScenarioCreationOptions.AddToAllGames, GameScenes.FLIGHT, GameScenes.TRACKSTATION)]
    public class DENetworks : ScenarioModule
    {
        public static DENetworks Instance;
        public readonly List<MapNetwork> Networks = new List<MapNetwork>();
        public bool Look = true, AllLinks;

        public override void OnAwake() => Instance = this;

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        public override void OnLoad(ConfigNode node)
        {
            Networks.Clear();
            node.TryGetValue("networksLook", ref Look);
            node.TryGetValue("allLinks", ref AllLinks);
            var taken = new HashSet<uint>();
            foreach (ConfigNode n in node.GetNodes("NETWORK"))
            {
                var m = new MapNetwork { Name = Clean(n.GetValue("name")) };
                n.TryGetValue("colour", ref m.Colour);
                n.TryGetValue("orbitLines", ref m.Orbits);
                n.TryGetValue("linksInside", ref m.Links);
                if (m.Colour < 0 || m.Colour >= MapNetworksView.Palette.Length) m.Colour = 0;
                foreach (string s in n.GetValues("ship"))
                    if (uint.TryParse(s, out uint id) && taken.Add(id)) m.Ships.Add(id);
                Networks.Add(m);
            }
        }

        public override void OnSave(ConfigNode node)
        {
            DropGone();
            node.AddValue("networksLook", Look);
            node.AddValue("allLinks", AllLinks);
            foreach (MapNetwork m in Networks)
            {
                ConfigNode n = node.AddNode("NETWORK");
                n.AddValue("name", Clean(m.Name));
                n.AddValue("colour", m.Colour);
                n.AddValue("orbitLines", m.Orbits);
                n.AddValue("linksInside", m.Links);
                foreach (uint id in m.Ships) n.AddValue("ship", id);
            }
        }

        // Ships that no longer exist leave their network.
        public void DropGone()
        {
            var have = new HashSet<uint>();
            if (FlightGlobals.Vessels != null)
                foreach (Vessel v in FlightGlobals.Vessels) if (v != null) have.Add(v.persistentId);
            if (HighLogic.CurrentGame?.flightState?.protoVessels != null)
                foreach (ProtoVessel pv in HighLogic.CurrentGame.flightState.protoVessels) if (pv != null) have.Add(pv.persistentId);
            if (have.Count == 0) return;
            foreach (MapNetwork m in Networks) m.Ships.RemoveAll(id => !have.Contains(id));
        }

        public MapNetwork NetworkOf(uint ship)
        {
            foreach (MapNetwork m in Networks) if (m.Ships.Contains(ship)) return m;
            return null;
        }

        // Puts a ship in a network (out of any other), or takes it out.
        public void SetMember(MapNetwork m, uint ship, bool member)
        {
            foreach (MapNetwork o in Networks) o.Ships.Remove(ship);
            if (member && m != null) m.Ships.Add(ship);
        }

        // A name the save file can hold: one line, no braces, no comment marks, at most 40 letters.
        public static string Clean(string name)
        {
            if (string.IsNullOrEmpty(name)) return "New network";
            name = name.Replace("{", "").Replace("}", "").Replace("\r", " ").Replace("\n", " ").Replace("\t", " ");
            while (name.Contains("//")) name = name.Replace("//", "/");
            name = name.Trim();
            if (name.Length > 40) name = name.Substring(0, 40).Trim();
            return name.Length == 0 ? "New network" : name;
        }
    }
}
