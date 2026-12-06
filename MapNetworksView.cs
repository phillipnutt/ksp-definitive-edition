// Definitive Edition: draws the map as networks (see MapNetworks.cs), in map view and the Tracking Station, and puts
// the Networks window's toolbar button there.
//
// Lines are drawn after the map camera (PlanetariumCamera) renders the planets and orbits, and before KSP's own icons
// and buttons, in screen pixels: their width doesn't change as you zoom. Each line is cut into short pieces and a
// piece is left out where a planet or moon stands between it and the camera.

using System;
using System.Collections.Generic;
using KSP.UI.Screens;
using UnityEngine;
using UnityEngine.Rendering;

namespace DETweaks
{
    [KSPAddon(KSPAddon.Startup.Flight, false)]
    public class MapNetworksFlight : MapNetworksView { }

    [KSPAddon(KSPAddon.Startup.TrackingStation, false)]
    public class MapNetworksTracking : MapNetworksView { }

    public class MapNetworksView : MonoBehaviour
    {
        // Network colours: Gold, Silver, Violet, Green, Rose, Orange, Blue.
        public static readonly Color[] Palette =
        {
            C(255, 196, 92), C(222, 230, 244), C(185, 156, 255), C(120, 220, 150), C(255, 128, 176), C(255, 160, 80), C(130, 180, 255)
        };
        public static readonly string[] PaletteNames = { "Gold", "Silver", "Violet", "Green", "Rose", "Orange", "Blue" };
        static readonly Color HomeColour = C(240, 244, 250), Science = C(79, 208, 255), Control = C(255, 138, 107),
            WebDish = C(255, 196, 92), WebOmni = C(150, 190, 255);
        static Color C(int r, int g, int b) => new Color(r / 255f, g / 255f, b / 255f, 1f);

        public static MapNetworksView Instance;

        // What the last frame drew, for the in-game check.
        public static int Frames, ShownInside, ShownBetween, ShownRings, ShownScience, ShownControl, ShownWeb, ShownMarks, PairsInside, PairsBetween, BigNetworks;
        public static readonly List<string> ShownLabels = new List<string>();

        static Material material;
        MapNetworksWindow window;
        ApplicationLauncherButton button;
        bool uiHidden;

        protected virtual void Start()
        {
            if (!MapNetworks.Patched) { Destroy(this); return; }
            Instance = this;
            if (material == null) material = MakeMaterial();
            window = new MapNetworksWindow();
            Camera.onPostRender += AfterRender;
            GameEvents.onHideUI.Add(HideUI);
            GameEvents.onShowUI.Add(ShowUI);
            GameEvents.onGUIApplicationLauncherReady.Add(AddButton);
            if (ApplicationLauncher.Ready) AddButton();
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            MapNetworks.Drawing = false;
            Camera.onPostRender -= AfterRender;
            GameEvents.onHideUI.Remove(HideUI);
            GameEvents.onShowUI.Remove(ShowUI);
            GameEvents.onGUIApplicationLauncherReady.Remove(AddButton);
            if (button != null && ApplicationLauncher.Instance != null) ApplicationLauncher.Instance.RemoveModApplication(button);
            button = null;
            window?.Unlock();
        }

        void HideUI() => uiHidden = true;
        void ShowUI() => uiHidden = false;

        public static bool MapOpen => HighLogic.LoadedScene == GameScenes.TRACKSTATION || MapView.MapIsEnabled;

        // ---- Toolbar button ----

        static Texture2D icon;

        void AddButton()
        {
            if (button != null || ApplicationLauncher.Instance == null) return;
            if (icon == null) icon = MakeIcon();
            var scenes = HighLogic.LoadedScene == GameScenes.TRACKSTATION ? ApplicationLauncher.AppScenes.TRACKSTATION : ApplicationLauncher.AppScenes.MAPVIEW;
            button = ApplicationLauncher.Instance.AddModApplication(() => MapNetworksWindow.Open = true, () => MapNetworksWindow.Open = false,
                null, null, null, null, scenes, icon);
            if (MapNetworksWindow.Open) button.SetTrue(false);
        }

        // For the in-game check: the button, as a player would click it.
        public ApplicationLauncherButton Button => button;

        // A gold orbit ring with three white relays linked across it.
        static Texture2D MakeIcon()
        {
            const int S = 64;
            var t = new Texture2D(S, S, TextureFormat.ARGB32, false);
            var gold = new Color(1f, 0.77f, 0.36f);
            Vector2 c = new Vector2(32f, 32f);
            Vector2[] relay = new Vector2[3];
            for (int i = 0; i < 3; i++)
            {
                float a = Mathf.PI / 2f + i * 2f * Mathf.PI / 3f;
                relay[i] = c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * 23f;
            }
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    Vector2 p = new Vector2(x + 0.5f, y + 0.5f);
                    float ring = Mathf.Clamp01(1.8f - Mathf.Abs((p - c).magnitude - 23f));
                    float link = 0f, dot = 0f;
                    for (int i = 0; i < 3; i++)
                    {
                        link = Mathf.Max(link, Mathf.Clamp01(1.4f - SegmentDistance(p, relay[i], relay[(i + 1) % 3])) * 0.85f);
                        dot = Mathf.Max(dot, Mathf.Clamp01(6.5f - (p - relay[i]).magnitude));
                    }
                    Color col = Color.clear;
                    if (ring > 0f) col = new Color(gold.r, gold.g, gold.b, ring);
                    float w = Mathf.Max(link, dot);
                    if (w > 0f) col = Color.Lerp(col, Color.white, w) ;
                    col.a = Mathf.Max(ring, w);
                    t.SetPixel(x, y, col);
                }
            t.Apply();
            return t;
        }

        static float SegmentDistance(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float k = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-6f));
            return (p - (a + ab * k)).magnitude;
        }

        // ---- Each frame ----

        // Before the map camera's OnPreCull (where RemoteTech decides its lines): this frame, does DETweaks draw?
        void LateUpdate()
        {
            DENetworks sc = DENetworks.Instance;
            MapNetworks.Drawing = MapOpen && sc != null && sc.Look && !MapNetworks.Holding && PlanetariumCamera.Camera != null;
            if (!MapNetworks.Drawing) labels.Clear();
        }

        void OnGUI()
        {
            if (uiHidden || !MapOpen) { window?.Unlock(); return; }
            window?.Draw();
        }

        // ---- Drawing ----

        Camera cam;
        Vector3d camPos;
        float px;                       // line width scale: a mockup pixel on this screen
        readonly List<CelestialBody> bodies = new List<CelestialBody>();
        readonly List<Label> labels = new List<Label>();
        bool glOpen;

        struct Label { public string Text; public Color Colour; public Vector2 At; }

        void AfterRender(Camera c)
        {
            if (!MapNetworks.Drawing || c == null || c != PlanetariumCamera.Camera) return;
            labels.Clear();
            try { Draw(c); }
            catch (Exception e)
            {
                labels.Clear();
                MapNetworks.Failed("drawing the map", e);
            }
            finally
            {
                if (glOpen) { GL.End(); GL.PopMatrix(); glOpen = false; }
            }
        }

        void Draw(Camera c)
        {
            DENetworks sc = DENetworks.Instance;
            if (sc == null) return;
            RemoteTechNet.Refresh();
            cam = c;
            camPos = ScaledSpace.ScaledToLocalSpace(cam.transform.position);
            px = Mathf.Max(1f, Screen.height / 720f);
            bodies.Clear();
            if (FlightGlobals.Bodies != null) bodies.AddRange(FlightGlobals.Bodies);

            // Which network each ship is in.
            var netOf = new Dictionary<uint, int>();
            for (int i = 0; i < sc.Networks.Count; i++)
                foreach (uint id in sc.Networks[i].Ships) netOf[id] = i;
            foreach (RemoteTechNet.Node n in RemoteTechNet.Nodes.Values)
            {
                n.Pos = RemoteTechNet.Position(n);
                n.Screen = Project(n.Pos);
                n.Shown = n.Visible && n.Screen.z > 0f && !Hidden(n.Pos);
                n.Group = n.Ground ? RemoteTechNet.Home : n.Vessel != null && netOf.TryGetValue(n.Pid, out int g) ? g : RemoteTechNet.None;
            }

            // How big each network is on screen: too small (zoomed far out) and it draws nothing.
            var big = new bool[sc.Networks.Count];
            for (int i = 0; i < sc.Networks.Count; i++) big[i] = Extent(sc.Networks[i], i) >= 14f * px;

            // The ship in focus and its two routes.
            Vessel focus = PlanetariumCamera.fetch != null && PlanetariumCamera.fetch.target != null ? PlanetariumCamera.fetch.target.vessel : null;
            if (focus == null && HighLogic.LoadedSceneIsFlight) focus = FlightGlobals.ActiveVessel;
            var science = new List<KeyValuePair<RemoteTechNet.Node, RemoteTechNet.Node>>();
            var control = new List<KeyValuePair<RemoteTechNet.Node, RemoteTechNet.Node>>();
            var onRoute = new HashSet<RemoteTechNet.Link>();
            if (focus != null && RemoteTechNet.Nodes.TryGetValue(focus.id, out RemoteTechNet.Node start))
            {
                if (FastestRoute.Enabled)
                {
                    List<FastestRoute.Hop> route = FastestRoute.RouteFor(focus.id);
                    if (route != null)
                        foreach (FastestRoute.Hop h in route)
                            if (RemoteTechNet.Nodes.TryGetValue(h.From, out RemoteTechNet.Node a) && RemoteTechNet.Nodes.TryGetValue(h.To, out RemoteTechNet.Node b))
                                science.Add(new KeyValuePair<RemoteTechNet.Node, RemoteTechNet.Node>(a, b));
                }
                Guid[] path = RemoteTechNet.ControlPath(focus.id);
                RemoteTechNet.Node at = start;
                if (path != null)
                    foreach (Guid g in path)
                    {
                        if (!RemoteTechNet.Nodes.TryGetValue(g, out RemoteTechNet.Node next)) break;
                        control.Add(new KeyValuePair<RemoteTechNet.Node, RemoteTechNet.Node>(at, next));
                        at = next;
                    }
            }
            foreach (RemoteTechNet.Link k in RemoteTechNet.Links)
                if (OnHops(k, science) || OnHops(k, control)) onRoute.Add(k);

            // Each network's own links; between networks, one link per pair (the fastest, then the shortest).
            var inside = new List<RemoteTechNet.Link>();
            var between = new Dictionary<long, RemoteTechNet.Link>();
            foreach (RemoteTechNet.Link k in RemoteTechNet.Links)
            {
                if (!k.A.Visible || !k.B.Visible) continue;
                int ga = k.A.Group, gb = k.B.Group;
                if (ga == RemoteTechNet.None || gb == RemoteTechNet.None) continue;
                if (ga == gb)
                {
                    if (ga >= 0 && sc.Networks[ga].Links && big[ga]) inside.Add(k);
                    continue;
                }
                long key = Math.Min(ga, gb) * 100000L + Math.Max(ga, gb);
                if (!between.TryGetValue(key, out RemoteTechNet.Link had) || Better(k, had)) between[key] = k;
            }

            Frames++;
            ShownInside = ShownBetween = ShownRings = ShownScience = ShownControl = ShownWeb = ShownMarks = 0;
            PairsInside = inside.Count;
            PairsBetween = between.Count;
            BigNetworks = 0;
            foreach (bool b in big) if (b) BigNetworks++;
            ShownLabels.Clear();

            GL.PushMatrix();
            material.SetPass(0);
            GL.LoadPixelMatrix();
            GL.Begin(GL.QUADS);
            glOpen = true;

            // All links, faint, behind everything.
            if (sc.AllLinks)
                foreach (RemoteTechNet.Link k in RemoteTechNet.Links)
                {
                    if (onRoute.Contains(k) || !k.A.Visible || !k.B.Visible) continue;
                    float t = (float)k.Weight, a = (0.04f + 0.92f * t * t) * 0.35f, w = 0.5f + 2.1f * Mathf.Pow(t, 1.5f);
                    bool drawn = k.Dish ? Line(k.A.Pos, k.B.Pos, WebDish, WebDish, a, w, 0.3f, 3.4f)
                                        : Line(k.A.Pos, k.B.Pos, WebOmni, WebOmni, a * 0.85f, w * 0.8f, 0.4f, 3.6f);
                    if (drawn) ShownWeb++;
                }

            // Orbit rings, one per orbit (ships sharing an orbit share a ring); the label goes above the highest point.
            var tops = new Vector2?[sc.Networks.Count];
            for (int i = 0; i < sc.Networks.Count; i++)
            {
                MapNetwork m = sc.Networks[i];
                if (!m.Orbits || !big[i]) continue;
                var seen = new HashSet<string>();
                foreach (RemoteTechNet.Node n in RemoteTechNet.Nodes.Values)
                {
                    if (n.Group != i || !n.Visible || n.Vessel == null || n.Vessel.LandedOrSplashed) continue;
                    Orbit o = n.Vessel.orbit;
                    if (o == null || o.referenceBody == null || o.eccentricity >= 1.0 || !seen.Add(RingKey(o))) continue;
                    if (Ring(o, Palette[m.Colour], 0.42f, 1.2f, ref tops[i])) ShownRings++;
                }
            }

            foreach (RemoteTechNet.Link k in inside)
            {
                if (onRoute.Contains(k)) continue;
                float t = (float)k.Weight;
                Color col = Palette[sc.Networks[k.A.Group].Colour];
                if (Line(k.A.Pos, k.B.Pos, col, col, 0.5f + 0.45f * t, 0.9f + 1.3f * t, 0.3f, 3.2f)) ShownInside++;
            }
            foreach (RemoteTechNet.Link k in between.Values)
            {
                if (onRoute.Contains(k)) continue;
                if (k.A.Screen.z > 0f && k.B.Screen.z > 0f && ((Vector2)k.A.Screen - (Vector2)k.B.Screen).magnitude < 4f * px) continue;
                float t = (float)k.Weight;
                if (Line(k.A.Pos, k.B.Pos, GroupColour(sc, k.A.Group), GroupColour(sc, k.B.Group), 0.3f + 0.6f * t, 1.1f + 1.5f * t, 0.25f, 3f)) ShownBetween++;
            }
            foreach (KeyValuePair<RemoteTechNet.Node, RemoteTechNet.Node> h in control)
                if (Line(h.Key.Pos, h.Value.Pos, Control, Control, 0.95f, 2f, 0f, 0f, 7f, 6f)) ShownControl++;
            foreach (KeyValuePair<RemoteTechNet.Node, RemoteTechNet.Node> h in science)
                if (Line(h.Key.Pos, h.Value.Pos, Science, Science, 1f, 2.8f, 0.22f, 3f)) ShownScience++;

            // A ring in its network's colour round each member ship (KSP's own icon sits inside it).
            float ui = Mathf.Max(0.5f, GameSettings.UI_SCALE);
            foreach (RemoteTechNet.Node n in RemoteTechNet.Nodes.Values)
            {
                if (n.Group < 0 || !n.Shown || !big[n.Group]) continue;
                Circle(n.Screen, 12f * ui, 1.6f * px * 0.75f, Palette[sc.Networks[n.Group].Colour], 0.9f);
                ShownMarks++;
            }

            GL.End();
            GL.PopMatrix();
            glOpen = false;

            // Network names, above each network's highest ring point (or its highest ship); drawn with the lines, so
            // KSP's own windows and buttons stay on top of them.
            for (int i = 0; i < sc.Networks.Count; i++)
            {
                if (!big[i]) continue;
                Vector2? top = tops[i];
                foreach (RemoteTechNet.Node n in RemoteTechNet.Nodes.Values)
                    if (n.Group == i && n.Shown && OnScreen(n.Screen) && (top == null || n.Screen.y > top.Value.y)) top = n.Screen;
                if (top == null) continue;
                string name = string.IsNullOrEmpty(sc.Networks[i].Name) ? "New network" : sc.Networks[i].Name;
                labels.Add(new Label { Text = name, Colour = Palette[sc.Networks[i].Colour], At = top.Value });
            }
            if (!uiHidden) DrawLabels();
        }

        static bool OnHops(RemoteTechNet.Link k, List<KeyValuePair<RemoteTechNet.Node, RemoteTechNet.Node>> hops)
        {
            foreach (KeyValuePair<RemoteTechNet.Node, RemoteTechNet.Node> h in hops)
                if (h.Key == k.A && h.Value == k.B || h.Key == k.B && h.Value == k.A) return true;
            return false;
        }

        static bool Better(RemoteTechNet.Link k, RemoteTechNet.Link had)
        {
            double a = k.Speed >= 0.0 ? k.Speed : k.Weight, b = had.Speed >= 0.0 ? had.Speed : had.Weight;
            return a > b || a == b && k.Distance < had.Distance;
        }

        static Color GroupColour(DENetworks sc, int g) => g >= 0 ? Palette[sc.Networks[g].Colour] : HomeColour;

        // Ships in one orbit share a ring: the same planet, size, tilt and (for a tilted orbit) the same heading.
        static string RingKey(Orbit o)
        {
            bool flat = o.inclination < 1.0 || o.inclination > 179.0;
            return o.referenceBody.bodyName + "|" + Math.Round(o.semiMajorAxis / 20000.0) + "|" + Math.Round(o.inclination) + "|" +
                (flat ? "-" : Math.Round(o.LAN).ToString()) + "|" + Math.Round(o.eccentricity * 50.0);
        }

        // A network's size on screen: its ships and four points of each of their orbits.
        float Extent(MapNetwork m, int i)
        {
            float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
            void Add(Vector3 s)
            {
                if (s.z <= 0f) return;
                x0 = Mathf.Min(x0, s.x); x1 = Mathf.Max(x1, s.x); y0 = Mathf.Min(y0, s.y); y1 = Mathf.Max(y1, s.y);
            }
            foreach (RemoteTechNet.Node n in RemoteTechNet.Nodes.Values)
            {
                if (n.Group != i || n.Vessel == null) continue;
                Add(n.Screen);
                Orbit o = n.Vessel.orbit;
                if (!m.Orbits || n.Vessel.LandedOrSplashed || o == null || o.referenceBody == null || o.eccentricity >= 1.0) continue;
                for (int q = 0; q < 4; q++) Add(Project(o.getPositionFromTrueAnomaly(q * Math.PI / 2.0)));
            }
            return x1 < x0 ? 0f : Mathf.Max(x1 - x0, y1 - y0);
        }

        // ---- Geometry ----

        Vector3 Project(Vector3d world) => cam.WorldToScreenPoint(ScaledSpace.LocalToScaledSpace(world));

        bool OnScreen(Vector3 s) => s.z > 0f && s.x > 0f && s.x < Screen.width && s.y > 0f && s.y < Screen.height;

        // Behind a planet or moon, seen from the camera.
        bool Hidden(Vector3d p)
        {
            Vector3d d = p - camPos;
            double len = d.magnitude;
            if (len < 1.0) return false;
            d /= len;
            foreach (CelestialBody b in bodies)
            {
                if (b == null) continue;
                Vector3d oc = b.position - camPos;
                double along = Vector3d.Dot(oc, d);
                if (along <= 0.0) continue;
                double r = b.Radius * 0.999, miss2 = oc.sqrMagnitude - along * along;
                if (miss2 >= r * r) continue;
                if (along - Math.Sqrt(r * r - miss2) < len) return true;
            }
            return false;
        }

        readonly List<Vector3> cut = new List<Vector3>();
        readonly List<Vector2> run = new List<Vector2>();
        readonly List<float> runT = new List<float>();

        // A straight link from world point a to b, cut where a planet hides it. Colours shade from ca to cb.
        // w: width in mockup pixels; glow: its alpha (0 for none) and width (times w). dash/gap in mockup pixels.
        bool Line(Vector3d a, Vector3d b, Color ca, Color cb, float alpha, float w, float glow, float glowWidth, float dash = 0f, float gap = 0f)
        {
            if (alpha <= 0f) return false;
            Vector3 sa = Project(a), sb = Project(b);
            int pieces;
            if (sa.z > 0f && sb.z > 0f)
            {
                float len = ((Vector2)sa - (Vector2)sb).magnitude;
                if (len < 1.5f) return false;
                pieces = Mathf.Clamp(Mathf.CeilToInt(len / (16f * px)), 1, 48);
            }
            else pieces = 48;
            cut.Clear();
            for (int i = 0; i <= pieces; i++) cut.Add(i == 0 ? sa : i == pieces ? sb : Project(Vector3d.Lerp(a, b, (double)i / pieces)));
            bool any = false;
            run.Clear(); runT.Clear();
            for (int i = 0; i < pieces; i++)
            {
                bool vis = cut[i].z > 0f && cut[i + 1].z > 0f && !Hidden(Vector3d.Lerp(a, b, (i + 0.5) / pieces));
                if (vis)
                {
                    if (run.Count == 0) { run.Add(cut[i]); runT.Add((float)i / pieces); }
                    run.Add(cut[i + 1]); runT.Add((float)(i + 1) / pieces);
                }
                else if (run.Count > 0) { any |= Flush(ca, cb, alpha, w, glow, glowWidth, dash, gap); run.Clear(); runT.Clear(); }
            }
            if (run.Count > 0) { any |= Flush(ca, cb, alpha, w, glow, glowWidth, dash, gap); run.Clear(); runT.Clear(); }
            return any;
        }

        // A visible stretch of a straight line: its first and last points are enough (it stays straight on screen).
        bool Flush(Color ca, Color cb, float alpha, float w, float glow, float glowWidth, float dash, float gap)
        {
            Vector2 p = run[0], q = run[run.Count - 1];
            float tp = runT[0], tq = runT[runT.Count - 1];
            float len = (q - p).magnitude;
            if (len < 0.5f) return false;
            Color cp = Shade(ca, cb, tp, alpha), cq = Shade(ca, cb, tq, alpha);
            if (dash <= 0f)
            {
                if (glow > 0f) Glow(p, q, cp, cq, w * glowWidth * px / 2f, glow);
                Band(p, q, cp, cq, w * px);
                return true;
            }
            float on = dash * px, step = (dash + gap) * px;
            for (float s = 0f; s < len; s += step)
            {
                float e = Mathf.Min(s + on, len);
                Vector2 a = Vector2.Lerp(p, q, s / len), b = Vector2.Lerp(p, q, e / len);
                Band(a, b, Color.Lerp(cp, cq, s / len), Color.Lerp(cp, cq, e / len), w * px);
            }
            return true;
        }

        static Color Shade(Color a, Color b, float t, float alpha)
        {
            Color c = Color.Lerp(a, b, t);
            c.a = alpha;
            return c;
        }

        // An orbit, as a ring of short pieces; pieces behind a planet are left out. Returns true if any piece was drawn,
        // and moves `top` to the ring's highest on-screen point.
        bool Ring(Orbit o, Color col, float alpha, float w, ref Vector2? top)
        {
            const int N = 120;
            double e = o.eccentricity;
            Vector3d prevW = Vector3d.zero;
            Vector3 prevS = Vector3.zero;
            bool any = false;
            var line = new List<Vector2>();
            col.a = alpha;
            for (int i = 0; i <= N; i++)
            {
                // Even steps of eccentric anomaly, so a long orbit isn't crowded at its low point.
                double E = i * 2.0 * Math.PI / N;
                double nu = 2.0 * Math.Atan2(Math.Sqrt(1.0 + e) * Math.Sin(E / 2.0), Math.Sqrt(1.0 - e) * Math.Cos(E / 2.0));
                Vector3d pw = o.getPositionFromTrueAnomaly(nu);
                Vector3 ps = Project(pw);
                if (i > 0)
                {
                    bool vis = prevS.z > 0f && ps.z > 0f && !Hidden((prevW + pw) / 2.0);
                    if (vis)
                    {
                        if (line.Count == 0) line.Add(prevS);
                        line.Add(ps);
                        if (OnScreen(ps) && (top == null || ps.y > top.Value.y)) top = ps;
                    }
                    else if (line.Count > 0) { any |= Strip(line, col, w * px); line.Clear(); }
                }
                prevW = pw;
                prevS = ps;
            }
            if (line.Count > 0) any |= Strip(line, col, w * px);
            return any;
        }

        // ---- Pixels: GL quads in screen space ----

        static void V(Vector2 p, Color c)
        {
            GL.Color(c);
            GL.Vertex3(p.x, p.y, 0f);
        }

        // A solid band from p to q, w px wide, with a one-pixel soft edge on each side.
        static void Band(Vector2 p, Vector2 q, Color cp, Color cq, float w)
        {
            Vector2 d = q - p;
            if (d.sqrMagnitude < 1e-6f) return;
            Vector2 n = new Vector2(-d.y, d.x).normalized;
            float core = Mathf.Max(0f, w / 2f - 0.5f);
            if (w < 1f) { cp.a *= w; cq.a *= w; }
            Color tp = cp, tq = cq;
            tp.a = 0f; tq.a = 0f;
            V(p + n * core, cp); V(q + n * core, cq); V(q - n * core, cq); V(p - n * core, cp);
            V(p + n * core, cp); V(p + n * (core + 1f), tp); V(q + n * (core + 1f), tq); V(q + n * core, cq);
            V(p - n * core, cp); V(q - n * core, cq); V(q - n * (core + 1f), tq); V(p - n * (core + 1f), tp);
        }

        // A soft glow along p to q: `strength` of the colour's alpha on the line, fading to nothing `half` px away.
        static void Glow(Vector2 p, Vector2 q, Color cp, Color cq, float half, float strength)
        {
            Vector2 d = q - p;
            if (d.sqrMagnitude < 1e-6f || half < 0.5f) return;
            Vector2 n = new Vector2(-d.y, d.x).normalized;
            Color gp = cp, gq = cq, ep = cp, eq = cq;
            gp.a *= strength; gq.a *= strength; ep.a = 0f; eq.a = 0f;
            V(p, gp); V(q, gq); V(q + n * half, eq); V(p + n * half, ep);
            V(p, gp); V(p - n * half, ep); V(q - n * half, eq); V(q, gq);
        }

        static readonly List<Vector2> normals = new List<Vector2>();

        // A curved line through screen points, joined smoothly (each point's offset is the average of its two pieces').
        static bool Strip(List<Vector2> pts, Color col, float w)
        {
            int n = pts.Count;
            if (n < 2) return false;
            normals.Clear();
            for (int i = 0; i < n; i++)
            {
                Vector2 d0 = i > 0 ? (pts[i] - pts[i - 1]).normalized : Vector2.zero;
                Vector2 d1 = i < n - 1 ? (pts[i + 1] - pts[i]).normalized : Vector2.zero;
                Vector2 d = d0 + d1;
                if (d.sqrMagnitude < 1e-6f) d = d1.sqrMagnitude > 0f ? d1 : d0;
                d.Normalize();
                Vector2 nn = new Vector2(-d.y, d.x);
                if (i > 0 && i < n - 1)
                {
                    float cos = Vector2.Dot(nn, new Vector2(-d1.y, d1.x));
                    nn *= cos > 0.5f ? 1f / cos : 2f;
                }
                normals.Add(nn);
            }
            float core = Mathf.Max(0f, w / 2f - 0.5f);
            Color c = col, t = col;
            if (w < 1f) c.a *= w;
            t.a = 0f;
            for (int i = 0; i < n - 1; i++)
            {
                Vector2 p = pts[i], q = pts[i + 1], np = normals[i], nq = normals[i + 1];
                if ((q - p).sqrMagnitude < 1e-6f) continue;
                V(p + np * core, c); V(q + nq * core, c); V(q - nq * core, c); V(p - np * core, c);
                V(p + np * core, c); V(p + np * (core + 1f), t); V(q + nq * (core + 1f), t); V(q + nq * core, c);
                V(p - np * core, c); V(q - nq * core, c); V(q - nq * (core + 1f), t); V(p - np * (core + 1f), t);
            }
            return true;
        }

        // A thin circle round a screen point.
        static void Circle(Vector3 at, float radius, float w, Color col, float alpha)
        {
            var pts = new List<Vector2>(41);
            for (int i = 0; i <= 40; i++)
            {
                float a = i * 2f * Mathf.PI / 40f;
                pts.Add(new Vector2(at.x + Mathf.Cos(a) * radius, at.y + Mathf.Sin(a) * radius));
            }
            col.a = alpha;
            Strip(pts, col, w);
        }

        // ---- Labels ----

        static Font labelFont;

        // The font KSP's own windows use (or Unity's built-in Arial), drawn as glyphs from the font's texture in the
        // same pass as the lines: under KSP's windows and buttons, as the lines are.
        static Font LabelFont()
        {
            if (labelFont != null) return labelFont;
            Font f = HighLogic.Skin != null && HighLogic.Skin.label != null ? HighLogic.Skin.label.font : null;
            if (f == null || !f.dynamic) f = HighLogic.Skin != null ? HighLogic.Skin.font : null;
            if (f == null || !f.dynamic) f = Resources.GetBuiltinResource<Font>("Arial.ttf");
            return labelFont = f;
        }

        // Each name centred above its point; one that would overlap a name already placed goes a line higher (up to
        // three lines), else it's left out.
        void DrawLabels()
        {
            if (labels.Count == 0) return;
            Font font = LabelFont();
            if (font == null || font.material == null) return;
            float ui = Mathf.Max(0.5f, GameSettings.UI_SCALE);
            int size = Mathf.RoundToInt(14f * ui);
            foreach (Label l in labels) font.RequestCharactersInTexture(l.Text, size, FontStyle.Bold);   // all first: asking can rebuild the texture
            float lineH = size * 1.3f, gap = 8f * ui, outline = 1.5f * ui, descent = size * 0.25f;
            var used = new List<Rect>();
            var placed = new List<KeyValuePair<Label, Vector2>>();
            foreach (Label l in labels)
            {
                float w = TextWidth(font, l.Text, size);
                float x = Mathf.Round(Mathf.Clamp(l.At.x - w / 2f, 6f, Screen.width - w - 6f));
                for (int line = 0; line < 4; line++)
                {
                    float y = Mathf.Round(Mathf.Clamp(l.At.y + gap + line * (lineH + 2f), 6f, Screen.height - lineH - 6f));
                    var r = new Rect(x, y, w, lineH);
                    bool clash = false;
                    foreach (Rect u in used) if (u.Overlaps(r)) { clash = true; break; }
                    if (clash) continue;
                    used.Add(r);
                    placed.Add(new KeyValuePair<Label, Vector2>(l, new Vector2(x, y)));
                    break;
                }
            }
            if (placed.Count == 0) return;
            font.material.SetPass(0);
            GL.PushMatrix();
            GL.LoadPixelMatrix();
            GL.Begin(GL.QUADS);
            glOpen = true;
            var dark = new Color(0.02f, 0.03f, 0.06f, 0.95f);
            foreach (KeyValuePair<Label, Vector2> p in placed)
            {
                float bx = p.Value.x, by = p.Value.y + descent;
                for (int dx = -1; dx <= 1; dx++)
                    for (int dy = -1; dy <= 1; dy++)
                        if (dx != 0 || dy != 0) Glyphs(font, p.Key.Text, size, bx + dx * outline, by + dy * outline, dark);
                Glyphs(font, p.Key.Text, size, bx, by, p.Key.Colour);
                ShownLabels.Add(p.Key.Text);
            }
            GL.End();
            GL.PopMatrix();
            glOpen = false;
        }

        static float TextWidth(Font font, string s, int size)
        {
            float w = 0f;
            foreach (char ch in s)
                if (font.GetCharacterInfo(ch, out CharacterInfo ci, size, FontStyle.Bold)) w += ci.advance;
            return w;
        }

        // One line of text, its baseline at y (screen pixels, y up).
        static void Glyphs(Font font, string s, int size, float x, float y, Color col)
        {
            GL.Color(col);
            foreach (char ch in s)
            {
                if (!font.GetCharacterInfo(ch, out CharacterInfo ci, size, FontStyle.Bold)) continue;
                float x0 = x + ci.minX, x1 = x + ci.maxX, y0 = y + ci.minY, y1 = y + ci.maxY;
                GL.TexCoord2(ci.uvBottomLeft.x, ci.uvBottomLeft.y); GL.Vertex3(x0, y0, 0f);
                GL.TexCoord2(ci.uvTopLeft.x, ci.uvTopLeft.y); GL.Vertex3(x0, y1, 0f);
                GL.TexCoord2(ci.uvTopRight.x, ci.uvTopRight.y); GL.Vertex3(x1, y1, 0f);
                GL.TexCoord2(ci.uvBottomRight.x, ci.uvBottomRight.y); GL.Vertex3(x1, y0, 0f);
                x += ci.advance;
            }
        }

        // ---- Material ----

        static Material MakeMaterial()
        {
            Shader shader = Shader.Find("Hidden/Internal-Colored");
            if (shader != null)
            {
                var m = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
                m.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                m.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                m.SetInt("_Cull", (int)CullMode.Off);
                m.SetInt("_ZWrite", 0);
                m.SetInt("_ZTest", (int)CompareFunction.Always);
                return m;
            }
            shader = Shader.Find("Sprites/Default") ?? Shader.Find("UI/Default");
            Debug.Log("[DETweaks] Map networks: drawing with the " + (shader == null ? "default" : shader.name) + " shader.");
            return new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
        }
    }
}
