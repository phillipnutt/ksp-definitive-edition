// Definitive Edition: the Networks window (see MapNetworks.cs), opened from its toolbar button in map view and the
// Tracking Station. Make a network, name it, pick its colour, tick its ships; or take a suggestion. Uses
// ClickThroughBlocker's window when it's installed (clicks on the window don't reach the map behind it).

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using HarmonyLib;
using UnityEngine;

namespace DETweaks
{
    public class MapNetworksWindow
    {
        public static bool Open;
        static Rect rect = new Rect(-1f, -1f, 10f, 10f);
        static int selected;
        static readonly int windowId = "DETweaks.MapNetworks".GetHashCode();
        const string NameField = "DETweaksNetworkName", LockId = "DETweaksNetworkName";

        Vector2 scroll, shipScroll;
        bool locked;
        float ui;
        float listHeight = 200f;        // the scrolling part's content, measured at each repaint, used from the next frame
        GUIStyle win, text, small, grey, head, chip, chipOn, button, toggle, field, close, measure;
        GUIStyle[] swatch, swatchOn;
        float stylesFor = -1f;

        // ---- Suggestions ----

        public class Suggestion
        {
            public string Why;
            public readonly List<RemoteTechNet.Node> Ships = new List<RemoteTechNet.Node>();
            public string Name => SuggestedName(Ships.Select(s => s.Name).ToList());
        }

        static readonly Regex Numeral = new Regex(@"^(#?\d+|[IVXL]+)$");
        static readonly Regex TrailingNumerals = new Regex(@"(\s+(#?\d+|[IVXL]+))+$");

        // From the ships marked Relay: dishes aimed at each other (both ways), a shared orbit, a shared name.
        public static List<Suggestion> Suggest()
        {
            var relays = RemoteTechNet.Nodes.Values.Where(n => n.Relay && n.Vessel != null).OrderBy(n => n.Name, StringComparer.OrdinalIgnoreCase).ToList();
            var found = new List<Suggestion>();
            var seen = new HashSet<string>();
            void Push(string why, List<RemoteTechNet.Node> ships)
            {
                if (ships.Count < 2) return;
                string key = string.Join(",", ships.Select(s => s.Pid.ToString()).OrderBy(s => s).ToArray());
                if (!seen.Add(key)) return;
                var s2 = new Suggestion { Why = why };
                s2.Ships.AddRange(ships);
                found.Add(s2);
            }
            bool Aims(RemoteTechNet.Node a, RemoteTechNet.Node b) => a.DishTargets.Contains(b.Id);

            var left = new HashSet<RemoteTechNet.Node>(relays);
            foreach (RemoteTechNet.Node s in relays)
            {
                if (!left.Remove(s)) continue;
                var group = new List<RemoteTechNet.Node>();
                var stack = new Stack<RemoteTechNet.Node>();
                stack.Push(s);
                while (stack.Count > 0)
                {
                    RemoteTechNet.Node x = stack.Pop();
                    group.Add(x);
                    foreach (RemoteTechNet.Node o in relays)
                        if (left.Contains(o) && Aims(x, o) && Aims(o, x)) { left.Remove(o); stack.Push(o); }
                }
                Push("Dishes aimed at each other", group.OrderBy(n => n.Name, StringComparer.OrdinalIgnoreCase).ToList());
            }

            var orbits = new Dictionary<string, List<RemoteTechNet.Node>>();
            foreach (RemoteTechNet.Node s in relays)
            {
                Orbit o = s.Vessel.orbit;
                if (s.Vessel.LandedOrSplashed || o == null || o.referenceBody == null || o.eccentricity >= 1.0) continue;
                string key = o.referenceBody.bodyName + (Stationary(o) ? "geo" : Math.Round(o.semiMajorAxis / 50000.0) + (o.inclination > 45.0 && o.inclination < 135.0 ? "p" : "e"));
                if (!orbits.TryGetValue(key, out List<RemoteTechNet.Node> l)) orbits[key] = l = new List<RemoteTechNet.Node>();
                l.Add(s);
            }
            foreach (List<RemoteTechNet.Node> l in orbits.Values) Push("Share one orbit (" + OrbitText(l[0].Vessel) + ")", l);

            var stems = new Dictionary<string, List<RemoteTechNet.Node>>();
            foreach (RemoteTechNet.Node s in relays)
            {
                string key = TrailingNumerals.Replace(s.Name.Trim(), "");
                if (!stems.TryGetValue(key, out List<RemoteTechNet.Node> l)) stems[key] = l = new List<RemoteTechNet.Node>();
                l.Add(s);
            }
            foreach (KeyValuePair<string, List<RemoteTechNet.Node>> kv in stems) Push("Share a name (\"" + kv.Key + "\")", kv.Value);
            return found;
        }

        // The words every ship's name has, numbers left out: "Signal I" and "Signal II" make "Signal".
        public static string SuggestedName(List<string> names)
        {
            if (names.Count == 0) return "New network";
            List<string>[] words = names.Select(n => n.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries).Where(w => !Numeral.IsMatch(w)).ToList()).ToArray();
            string common = string.Join(" ", words[0].Where(w => words.All(l => l.Contains(w))).ToArray());
            return common.Length == 0 ? "New network" : DENetworks.Clean(common);
        }

        public static int FreeColour(DENetworks sc)
        {
            for (int i = 0; i < MapNetworksView.Palette.Length; i++)
                if (!sc.Networks.Any(n => n.Colour == i)) return i;
            return sc.Networks.Count % MapNetworksView.Palette.Length;
        }

        // A network from a suggestion, as its "Make network" button does. Its ships leave any other network.
        public static MapNetwork Make(DENetworks sc, Suggestion s)
        {
            var m = new MapNetwork { Name = s.Name, Colour = FreeColour(sc) };
            sc.Networks.Add(m);
            foreach (RemoteTechNet.Node n in s.Ships) sc.SetMember(m, n.Pid, true);
            selected = sc.Networks.Count - 1;
            return m;
        }

        // The network a suggestion already is, if any.
        static MapNetwork Already(DENetworks sc, Suggestion s)
        {
            foreach (MapNetwork m in sc.Networks)
                if (m.Ships.Count == s.Ships.Count && s.Ships.All(n => m.Ships.Contains(n.Pid))) return m;
            return null;
        }

        static bool Stationary(Orbit o)
        {
            CelestialBody b = o.referenceBody;
            if (b.rotationPeriod <= 0.0 || o.eccentricity > 0.01 || o.inclination > 5.0) return false;
            double r = Math.Pow(b.gravParameter * Math.Pow(b.rotationPeriod / (2.0 * Math.PI), 2.0), 1.0 / 3.0);
            return Math.Abs(o.semiMajorAxis - r) < Math.Max(5000.0, r * 0.002);
        }

        static bool StationaryHeight(Orbit o)
        {
            CelestialBody b = o.referenceBody;
            if (b.rotationPeriod <= 0.0) return false;
            double r = Math.Pow(b.gravParameter * Math.Pow(b.rotationPeriod / (2.0 * Math.PI), 2.0), 1.0 / 3.0);
            return Math.Abs(o.semiMajorAxis - r) < Math.Max(5000.0, r * 0.002);
        }

        // "Kerbin, keostationary, equatorial", "Mun, 500 km, polar", ...
        public static string OrbitText(Vessel v)
        {
            if (v == null) return "";
            if (v.LandedOrSplashed) return v.mainBody.bodyName + ", on the ground";
            Orbit o = v.orbit;
            if (o == null || o.referenceBody == null) return "";
            string body = o.referenceBody.bodyName;
            if (o.eccentricity >= 1.0) return body + ", escaping";
            if (o.eccentricity > 0.3) return body + ", long orbit";
            string tilt = o.inclination < 5.0 || o.inclination > 175.0 ? "equatorial" : Math.Abs(o.inclination - 90.0) < 10.0 ? "polar" : "tilted " + Math.Round(o.inclination) + "°";
            string stationary = o.referenceBody.isHomeWorld ? "keostationary" : "stationary";
            if (Stationary(o)) return body + ", " + stationary + ", " + tilt;
            if (StationaryHeight(o)) return body + ", " + stationary + " height, " + tilt;
            return body + ", " + Km(o.semiMajorAxis - o.referenceBody.Radius) + ", " + tilt;
        }

        static string Km(double m) => Math.Round(m / 1000.0).ToString("#,0") + " km";

        // ---- The window ----

        static Func<int, Rect, GUI.WindowFunction, string, GUIStyle, GUILayoutOption[], Rect> blockerWindow;
        static bool blockerLooked;

        static Rect Window(int id, Rect r, GUI.WindowFunction f, string title, GUIStyle style, params GUILayoutOption[] options)
        {
            if (!blockerLooked)
            {
                blockerLooked = true;
                Type ctb = AccessTools.TypeByName("ClickThroughFix.ClickThruBlocker");
                MethodInfo m = ctb == null ? null : AccessTools.Method(ctb, "GUILayoutWindow",
                    new[] { typeof(int), typeof(Rect), typeof(GUI.WindowFunction), typeof(string), typeof(GUIStyle), typeof(GUILayoutOption[]) });
                if (m != null && m.ReturnType == typeof(Rect))
                    blockerWindow = (Func<int, Rect, GUI.WindowFunction, string, GUIStyle, GUILayoutOption[], Rect>)Delegate.CreateDelegate(
                        typeof(Func<int, Rect, GUI.WindowFunction, string, GUIStyle, GUILayoutOption[], Rect>), m);
            }
            return blockerWindow != null ? blockerWindow(id, r, f, title, style, options) : GUILayout.Window(id, r, f, title, style, options);
        }

        public void Draw()
        {
            DENetworks sc = DENetworks.Instance;
            if (!Open || sc == null) { Unlock(); return; }
            ui = Mathf.Max(0.5f, GameSettings.UI_SCALE);
            if (stylesFor != ui) Styles();
            float width = 380f * ui;
            if (rect.x < 0f) rect = new Rect(Screen.width - width - 90f * ui, 80f * ui, width, 10f);
            rect.width = width;
            rect.height = 10f;          // the window fits its contents each frame, shrinking too
            try
            {
                rect = Window(windowId, rect, Body, "Networks", win, GUILayout.Width(width));
            }
            catch (ArgumentException) { }   // a layout change between IMGUI's two passes: drawn right on the next frame
            rect.x = Mathf.Clamp(rect.x, 0f, Screen.width - rect.width);
            rect.y = Mathf.Clamp(rect.y, 0f, Screen.height - 40f * ui);

            // While the name is being typed, keys go to the name, not to the ship or the map.
            bool typing = GUI.GetNameOfFocusedControl() == NameField;
            if (typing && !locked) { InputLockManager.SetControlLock(ControlTypes.ALLBUTCAMERAS, LockId); locked = true; }
            else if (!typing) Unlock();
        }

        public void Unlock()
        {
            if (!locked) return;
            InputLockManager.RemoveControlLock(LockId);
            locked = false;
        }

        // IMGUI draws each frame in two passes (layout, then the event) that must hold the same controls. So what the
        // window shows is read once, at the layout pass, and buttons that add or remove things act at the next one.
        float sugAt = -10f;
        List<Suggestion> suggestions = new List<Suggestion>();
        List<RemoteTechNet.Node> ships = new List<RemoteTechNet.Node>();
        int shown = -1, count;
        bool lookNote, gaveUpNote;
        Action pending;

        void Snapshot(DENetworks sc)
        {
            if (pending != null) { Action a = pending; pending = null; a(); }
            if (Time.realtimeSinceStartup - sugAt > 2f || Time.realtimeSinceStartup < sugAt)
            {
                sugAt = Time.realtimeSinceStartup;
                sc.DropGone();
                suggestions = Suggest();
            }
            selected = Math.Min(Math.Max(selected, sc.Networks.Count > 0 ? 0 : -1), sc.Networks.Count - 1);
            shown = selected;
            count = sc.Networks.Count;
            lookNote = !sc.Look;
            gaveUpNote = MapNetworks.GaveUp;
            MapNetwork m = shown >= 0 ? sc.Networks[shown] : null;
            // Every ship in RemoteTech's network: this network's first, then relays, then the rest.
            ships = RemoteTechNet.Nodes.Values
                .Where(n => n.Vessel != null && n.Vessel.vesselType != VesselType.Debris && n.Vessel.vesselType != VesselType.SpaceObject && n.Vessel.vesselType != VesselType.Flag)
                .OrderBy(n => m != null && m.Ships.Contains(n.Pid) ? 0 : n.Relay ? 1 : 2).ThenBy(n => n.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }

        void Body(int id)
        {
            DENetworks sc = DENetworks.Instance;
            if (sc == null) return;
            if (Event.current.type == EventType.Layout) Snapshot(sc);
            if (count > sc.Networks.Count || shown >= sc.Networks.Count) return;   // changed outside the window: drawn next frame

            if (GUI.Button(new Rect(rect.width - 30f * ui, 6f * ui, 24f * ui, 22f * ui), "×", close))
                pending = () => { Open = false; MapNetworksView.Instance?.Button?.SetFalse(false); };

            GUILayout.BeginHorizontal();
            sc.Look = Toggle(sc.Look, " Networks look");
            GUILayout.FlexibleSpace();
            GUI.enabled = sc.Look;
            sc.AllLinks = Toggle(sc.AllLinks, " All links");
            GUI.enabled = true;
            GUILayout.EndHorizontal();
            if (lookNote) GUILayout.Label("The map shows RemoteTech's own lines in this save.", grey);
            if (gaveUpNote) GUILayout.Label("Drawing failed this session, so the map shows RemoteTech's own lines.", grey);
            GUILayout.Space(4f * ui);

            // A scroll view in a window that sizes itself gets no height of its own, so it's given its contents'
            // height (as measured last frame), up to most of the screen.
            scroll = GUILayout.BeginScrollView(scroll, false, false, GUILayout.Height(Mathf.Min(listHeight, Screen.height * 0.72f)));
            GUILayout.BeginVertical();

            // The networks, as chips; then "+ New network".
            const int perRow = 3;
            int i = 0;
            GUILayout.BeginHorizontal();
            for (; i < count; i++)
            {
                if (i > 0 && i % perRow == 0) { GUILayout.FlexibleSpace(); GUILayout.EndHorizontal(); GUILayout.BeginHorizontal(); }
                MapNetwork m = sc.Networks[i];
                string label = "<color=#" + ColorUtility.ToHtmlStringRGB(MapNetworksView.Palette[m.Colour]) + ">●</color> " + Short(Name(m)) + "  <color=#8E9AAC>" + m.Ships.Count + "</color>";
                int pick = i;
                if (GUILayout.Button(label, i == shown ? chipOn : chip)) pending = () => selected = pick;
            }
            if (i > 0 && i % perRow == 0) { GUILayout.FlexibleSpace(); GUILayout.EndHorizontal(); GUILayout.BeginHorizontal(); }
            if (GUILayout.Button("+ New network", chip))
                pending = () => { sc.Networks.Add(new MapNetwork { Name = "New network", Colour = FreeColour(sc) }); selected = sc.Networks.Count - 1; };
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();

            if (count == 0) GUILayout.Label("No networks yet. Start one, or take a suggestion below.", text);
            else if (shown >= 0) Editor(sc, sc.Networks[shown]);

            GUILayout.Space(8f * ui);
            GUILayout.Label("Suggestions from your relays", head);
            if (suggestions.Count == 0) GUILayout.Label("None right now: suggestions come from ships marked Relay.", grey);
            foreach (Suggestion s in suggestions)
            {
                GUILayout.BeginVertical(GUI.skin.box);
                GUILayout.Label(s.Why, text);
                GUILayout.Label(string.Join(", ", s.Ships.Select(n => n.Name).ToArray()), grey);
                MapNetwork already = Already(sc, s);
                if (already != null) GUILayout.Label("Already your network \"" + Name(already) + "\"", grey);
                else if (GUILayout.Button("Make network", button, GUILayout.ExpandWidth(false)))
                {
                    Suggestion take = s;
                    pending = () => Make(sc, take);
                }
                GUILayout.EndVertical();
            }
            GUILayout.EndVertical();
            if (Event.current.type == EventType.Repaint)
            {
                float h = GUILayoutUtility.GetLastRect().height + 6f * ui;
                if (Mathf.Abs(h - listHeight) > 1f) listHeight = h;
            }
            GUILayout.EndScrollView();

            GUILayout.Space(4f * ui);
            GUILayout.Label("Kept in this save, so each career has its own. Suggestions come from ships marked Relay. Networks only change what the map draws.", grey);
            GUI.DragWindow();
        }

        void Editor(DENetworks sc, MapNetwork m)
        {
            GUILayout.Space(6f * ui);
            GUILayout.Label("Name", grey);
            GUI.SetNextControlName(NameField);
            string typed = GUILayout.TextField(m.Name ?? "", 40, field);
            if (typed != m.Name) m.Name = typed.Replace("{", "").Replace("}", "").Replace("\n", "").Replace("\r", "").Replace("\t", " ");

            GUILayout.BeginHorizontal();
            for (int c = 0; c < MapNetworksView.Palette.Length; c++)
                if (GUILayout.Button(new GUIContent("", MapNetworksView.PaletteNames[c]), c == m.Colour ? swatchOn[c] : swatch[c])) m.Colour = c;
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            m.Orbits = Toggle(m.Orbits, " Orbit lines");
            GUILayout.Space(16f * ui);
            m.Links = Toggle(m.Links, " Links inside");
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUILayout.Label("Members, " + m.Ships.Count, text);
            GUILayout.FlexibleSpace();
            GUILayout.Label(ships.Count + " ships", grey);
            GUILayout.EndHorizontal();
            shipScroll = GUILayout.BeginScrollView(shipScroll, false, true, GUILayout.Height(Mathf.Min(220f * ui, Screen.height * 0.3f)));
            foreach (RemoteTechNet.Node n in ships)
            {
                bool member = m.Ships.Contains(n.Pid);
                MapNetwork other = member ? null : sc.NetworkOf(n.Pid);
                bool now = Toggle(member, " " + n.Name);
                if (now != member) sc.SetMember(m, n.Pid, now);
                GUILayout.Label("      " + OrbitText(n.Vessel) + (other != null ? "  ·  in " + Name(other) : ""), grey);
            }
            GUILayout.EndScrollView();

            if (GUILayout.Button("Delete network", button, GUILayout.ExpandWidth(false)))
                pending = () => { sc.Networks.Remove(m); selected = Math.Min(selected, sc.Networks.Count - 1); };
        }

        // KSP's toggle style is only as wide as its button, so its text spilled past the window's edge: as wide as
        // the text and button (the name can be clicked too), at most the window.
        bool Toggle(bool on, string label) =>
            GUILayout.Toggle(on, label, toggle, GUILayout.Width(Mathf.Min(measure.CalcSize(new GUIContent(label)).x + 32f * ui, rect.width - 50f * ui)));

        static string Name(MapNetwork m) => string.IsNullOrEmpty(m.Name) ? "New network" : m.Name;
        static string Short(string s) => s.Length > 16 ? s.Substring(0, 15) + "…" : s;

        void Styles()
        {
            stylesFor = ui;
            GUISkin skin = HighLogic.Skin;
            int f = Mathf.RoundToInt(14f * ui), fs = Mathf.RoundToInt(12f * ui);
            win = new GUIStyle(skin.window) { fontSize = f, fontStyle = FontStyle.Bold };
            win.padding = new RectOffset((int)(10 * ui), (int)(10 * ui), (int)(30 * ui), (int)(10 * ui));
            text = new GUIStyle(skin.label) { fontSize = f, wordWrap = true, richText = true };
            text.normal.textColor = new Color(0.9f, 0.93f, 0.97f);
            head = new GUIStyle(text) { fontStyle = FontStyle.Bold };
            grey = new GUIStyle(skin.label) { fontSize = fs, wordWrap = true, richText = true };
            grey.normal.textColor = new Color(0.56f, 0.6f, 0.67f);
            small = new GUIStyle(grey);
            button = new GUIStyle(skin.button) { fontSize = f, richText = true };
            chip = new GUIStyle(skin.button) { fontSize = f, richText = true, wordWrap = false };
            chipOn = new GUIStyle(chip);
            chipOn.normal = chip.active;
            chipOn.normal.textColor = Color.white;
            toggle = new GUIStyle(skin.toggle) { fontSize = f, richText = true, wordWrap = false };
            measure = new GUIStyle(skin.label) { fontSize = f, richText = true, wordWrap = false };
            field = new GUIStyle(skin.textField) { fontSize = f };
            close = new GUIStyle(skin.button) { fontSize = f, padding = new RectOffset(0, 0, 0, 0) };
            swatch = new GUIStyle[MapNetworksView.Palette.Length];
            swatchOn = new GUIStyle[MapNetworksView.Palette.Length];
            for (int c = 0; c < swatch.Length; c++)
            {
                var tex = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
                tex.SetPixel(0, 0, MapNetworksView.Palette[c]);
                tex.Apply();
                swatch[c] = new GUIStyle { fixedWidth = 20f * ui, fixedHeight = 20f * ui, margin = new RectOffset((int)(5 * ui), (int)(5 * ui), (int)(7 * ui), (int)(7 * ui)) };
                swatch[c].normal.background = swatch[c].hover.background = swatch[c].active.background = tex;
                swatchOn[c] = new GUIStyle(swatch[c]) { fixedWidth = 28f * ui, fixedHeight = 28f * ui, margin = new RectOffset((int)(3 * ui), (int)(3 * ui), (int)(3 * ui), (int)(3 * ui)) };
            }
        }
    }
}
