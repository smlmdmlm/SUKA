using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;

namespace CarRecolorizator
{
    /// Model swaps: a part keeps its object, scripts, colliders and stats; a .glb from the "carmodels" folder is drawn instead.
    ///
    /// Two ways, chosen by what the part is:
    ///  - HUB (a wheel hub, "wheel_hub"): the car's own object that draws the fitted wheel. The game never saves it, so its
    ///    mesh and materials are exchanged directly. It only shows a model while a wheel is fitted to its hinge.
    ///  - SHADOW (everything else: seats, steering wheels, ...): these are items the game saves, mesh and materials included,
    ///    and a mesh made at run time can't be saved by it (it loaded back empty). So the game's renderer is not touched
    ///    except to stop drawing it, and the model is drawn by a child object "mm_model" next to it.
    ///
    /// The model is fitted to the part it replaces (centred, scaled to the vanilla size) once, then cached; turning and moving
    /// is baked into that mesh. The cost while playing is a few reference comparisons per swapped part per frame (Refresh).
    internal static partial class Models
    {
        public const string ChildName = "mm_model";
        private const string OurPrefix = "mm ";
        private const string CatalogPrefix = "pc ";

        public static string Root;

        /// Everything that decides how a model sits on a part.
        public struct Spec
        {
            public string path, mbase;          // glb path under carmodels; name of the game's own mesh (to repair a part that lost it)
            public float rx, ry, rz;            // turn, degrees
            public float px, py, pz;            // move, metres, in the part's own axes
            public float size;                  // 1 = 100% of fitted or exported size
            public bool fileScale;
        }

        private class Loaded { public Mesh[] helpers; public Vector3 rootScale; public Mesh mesh; public Material[] mats; }

        private class Swapped
        {
            public Renderer baseR;
            public MeshRenderer baseMr;
            public MeshFilter baseMf;
            public bool hub, fitted = true;
            public readonly ManualRadius radius = new ManualRadius();
            public Spec spec;
            public Mesh orig;                   // the game's mesh
            public Mesh current;                // our mesh now on the drawing renderer
            public Material[] origMats, mats;   // hub only: the game's materials, ours
            public Transform child;             // shadow only
            public MeshRenderer cmr;
            public MeshFilter cmf;
            public readonly PackedCollision packed = new PackedCollision();
            public readonly SeatCollision collision = new SeatCollision();
            public bool seat;
        }

        private static readonly Dictionary<string, Loaded> Cache = new Dictionary<string, Loaded>();
        private static readonly Dictionary<string, Mesh> Fitted = new Dictionary<string, Mesh>();
        private static readonly Dictionary<int, Swapped> Tracked = new Dictionary<int, Swapped>();
        private static readonly Dictionary<string, List<string>> Lists = new Dictionary<string, List<string>>();
        private static readonly HashSet<string> Warned = new HashSet<string>();
        private static readonly List<Swapped> work = new List<Swapped>();
        private static readonly List<int> gone = new List<int>();
        private static Dictionary<string, Mesh> meshIndex;
        private static float meshIndexAt = -100f;
        private static List<string> folders;
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        /// Renderers whose swap changed on their own (the game put something back): the caller paints them again.
        public static readonly List<Renderer> Changed = new List<Renderer>();
        public static int Created;              // how many shadow objects were made: tells the caller to look again
        public static int TrackedCount { get { return Tracked.Count; } }

        /// The folders, in the order they are offered. Made next to the dll when missing.
        public static readonly string[] Categories =
        {
            "wheels", "steering_wheels", "seats", "lights", "bumpers", "doors", "hoods", "trunks",
            "exhausts", "gearlevers", "gauges", "radiators", "chargers", "misc", "decorations",
        };

        // ---------- folders ----------

        private static string PluginDir() { return Plugin.ContentRoot("carmodels"); }

        public static void Locate()
        {
            Root = null; folders = null; Lists.Clear();
            try
            {
                foreach (var d in Directory.GetDirectories(PluginDir()))
                    if (string.Equals(Path.GetFileName(d), "carmodels", StringComparison.OrdinalIgnoreCase)) { Root = d; break; }
                if (Root == null) { Root = Path.Combine(PluginDir(), "carmodels"); Directory.CreateDirectory(Root); }
                foreach (var c in Categories)
                {
                    string p = Path.Combine(Root, c);
                    if (!Directory.Exists(p)) Directory.CreateDirectory(p);
                }
            }
            catch (Exception e) { Plugin.Log.LogWarning("CarRecolorizator: carmodels folder: " + e.Message); }
        }

        public static List<string> Folders()
        {
            if (Root == null) return new List<string>();
            if (folders == null)
            {
                try { folders = Directory.GetDirectories(Root).Select(d => Path.GetFileName(d)).OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList(); }
                catch (Exception e) { Plugin.Log.LogWarning("CarRecolorizator: could not list carmodels: " + e.Message); folders = new List<string>(); }
            }
            return folders;
        }

        public static List<string> Files(string folder)
        {
            List<string> list;
            if (Lists.TryGetValue(folder, out list)) return list;
            list = new List<string>();
            try
            {
                string full = Path.Combine(Root, folder);
                foreach (var f in Directory.GetFiles(full, "*.glb", SearchOption.AllDirectories))
                {
                    string inside = f.Substring(full.Length).TrimStart('/', '\\').Replace('\\', '/');
                    list.Add(folder + "/" + inside);
                }
                list.Sort(StringComparer.OrdinalIgnoreCase);
            }
            catch (Exception e) { Plugin.Log.LogWarning("CarRecolorizator: could not list " + folder + ": " + e.Message); }
            Lists[folder] = list;
            return list;
        }

        // ---------- which folder suits a part ----------

        /// An object's name without "(Clone)" and its counter: "poloska_seat_front(Clone)201" -> "poloska_seat_front".
        public static string Stem(string name)
        {
            int cut = name.IndexOf("(Clone)", StringComparison.Ordinal);
            return (cut > 0 ? name.Substring(0, cut) : name).Trim();
        }

        /// The folder for a game item or part name (from the game's item list), or null.
        private static string ByName(string n)
        {
            n = n.ToLowerInvariant();
            if (n == "wheel_hub") return "wheels";
            if (n.Contains("steeringwheel") || n.Contains("steering_wheel")) return "steering_wheels";
            if (n.Contains("wheel")) return "wheels";                    // small_wheel_*, wheel_1..5 (+_armored), truck_wheel_*, UTV_wheel_*, motorcycle_wheel
            if (n.Contains("seat")) return "seats";                      // duke_/poloska_/rustallion_seat_*, seat_motorcycle
            if (n.StartsWith("headlight", StringComparison.Ordinal)) return "lights";
            if (n.Contains("bumper")) return "bumpers";
            if (n.Contains("door_")) return "doors";
            if (n.StartsWith("hood", StringComparison.Ordinal) || n.Contains("_hood")) return "hoods";
            if (n.StartsWith("trunk", StringComparison.Ordinal) || n.Contains("_trunk")) return "trunks";
            if (n.Contains("exhaust")) return "exhausts";
            if (n.Contains("gearlever")) return "gearlevers";
            if (n.StartsWith("gauge_", StringComparison.Ordinal)) return "gauges";
            if (n.Contains("radiator")) return "radiators";
            if (n.Contains("supercharger") || n.StartsWith("turbo_", StringComparison.Ordinal)) return "chargers";
            if (n.StartsWith("spikes_", StringComparison.Ordinal) || n.Contains("roofrack") || n.StartsWith("windshield_", StringComparison.Ordinal)
                || n.Contains("metal_plate") || n.Contains("wire_plate") || n.Contains("suspension_lift") || n.Contains("divider")
                || n.Contains("firewall") || n.Contains("rear_part") || n.EndsWith("_front", StringComparison.Ordinal) || n == "radio_car") return "misc";
            return null;
        }

        /// The folder that probably holds models for this part: looked up from the part's own name, then its parents' (4 up),
        /// then its siblings' (a wheel hub sits beside the wheel fitted to it). Only done when the window opens.
        public static string CategoryOf(Renderer r)
        {
            int depth = 0;
            for (var t = r.transform; t != null && depth < 4; t = t.parent, depth++)
            {
                string c = ByName(Stem(t.name));
                if (c != null) return c;
            }
            var parent = r.transform.parent;
            if (parent != null) foreach (Transform s in parent) { string c = ByName(Stem(s.name)); if (c != null) return c; }
            return null;
        }

        // ---------- the part a window works on ----------

        public static bool IsShadow(Renderer r) { return r != null && r.gameObject.name == ChildName; }

        /// The game's own renderer of a part: the renderer itself, or (for our drawing child) the renderer it hangs from.
        public static Renderer BaseOf(Renderer r)
        {
            if (!IsShadow(r) || r.transform.parent == null) return r;
            var b = r.transform.parent.GetComponent<Renderer>();
            return b != null ? b : r;
        }

        /// A renderer we have stopped drawing (the game's own one behind a model): not paintable, not aimable.
        public static bool IsHidden(Renderer r)
        {
            return Tracked.Count > 0 && r.forceRenderingOff && Tracked.ContainsKey(r.GetInstanceID());
        }

        public static bool CanTake(Renderer r)
        {
            return r is MeshRenderer && r.GetComponent<MeshFilter>() != null;
        }

        public static string Original(Renderer r)
        {
            Swapped sw;
            if (Tracked.TryGetValue(r.GetInstanceID(), out sw) && sw.orig != null) return sw.orig.name;
            var mf = r.GetComponent<MeshFilter>();
            return mf != null && mf.sharedMesh != null ? mf.sharedMesh.name : "";
        }

        public static bool IsHubRenderer(Renderer r) { return r is MeshRenderer && IsHub(r); }

        private static bool IsHub(Renderer r) { return string.Equals(r.gameObject.name, "wheel_hub", StringComparison.OrdinalIgnoreCase); }

        // ---------- loading ----------

        private static void Warn(string what, string why)
        {
            if (Warned.Add(what)) Plugin.Log.LogWarning("CarRecolorizator: model '" + what + "': " + why);
        }

        private static bool IsOurs(Mesh m) { return m != null && m.name.StartsWith(OurPrefix, StringComparison.Ordinal); }

        private static Loaded Get(string rel)
        {
            if (!Plugin.ModelsOn.Value || string.IsNullOrEmpty(rel)) return null;
            Loaded l;
            if (Cache.TryGetValue(rel, out l) && l.mesh != null) return l;
            try
            {
                if (Root == null || string.IsNullOrEmpty(rel)) return null;
                string root = Path.GetFullPath(Root);
                string full = Path.GetFullPath(Path.Combine(root, rel.Replace('/', Path.DirectorySeparatorChar)));
                if (!full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) || !File.Exists(full)
                    || !string.Equals(Path.GetExtension(full), ".glb", StringComparison.OrdinalIgnoreCase)) { Warn(rel, "file not found"); return null; }

                var watch = System.Diagnostics.Stopwatch.StartNew();
                var model = Glb.Load(full);
                try { l = Combine(model, rel); }
                finally { UnityEngine.Object.Destroy(model); }
                if (l == null) { Warn(rel, "the file holds no mesh with a material"); return null; }
                Cache[rel] = l;
                Plugin.Log.LogInfo("CarRecolorizator: loaded model " + rel + " (" + l.mesh.vertexCount + " vertices, " + l.mats.Length + " material slot(s), " + watch.ElapsedMilliseconds + " ms)");
                return l;
            }
            catch (Exception e) { Warn(rel, e.Message); return null; }
        }

        /// The model as it is in the file (not fitted to anything), loaded once: for decorations.
        public static bool GetRaw(string rel, out Mesh mesh, out Material[] mats)
        {
            var l = Get(rel);
            mesh = l != null ? l.mesh : null;
            mats = l != null ? l.mats : null;
            return l != null;
        }

        private static Loaded Combine(GameObject model, string rel)
        {
            var nodes = model.GetComponentsInChildren<MeshFilter>(true).Where(f => f.sharedMesh != null).ToArray();
            var parts = nodes.Where(f => !IsHelper(f.name) && f.GetComponent<MeshRenderer>() != null).ToList();
            if (parts.Count == 0) return null;

            var inv = model.transform.worldToLocalMatrix;
            var ci = new List<CombineInstance>();
            var mats = new List<Material>();
            int verts = 0;
            Material fallback = null;
            foreach (var f in parts)
            {
                var mesh = f.sharedMesh;
                var rm = f.GetComponent<MeshRenderer>().sharedMaterials;
                verts += mesh.vertexCount;
                for (int s = 0; s < mesh.subMeshCount; s++)
                {
                    ci.Add(new CombineInstance { mesh = mesh, subMeshIndex = s, transform = inv * f.transform.localToWorldMatrix });
                    Material m = rm.Length == 0 ? null : rm[Mathf.Min(s, rm.Length - 1)];
                    if (m == null) { if (fallback == null) fallback = new Material(Shader.Find("Standard")) { name = "mm fallback" }; m = fallback; }
                    mats.Add(m);
                }
            }
            var combined = new Mesh { name = Path.GetFileNameWithoutExtension(rel) };
            if (verts > 65000) combined.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            combined.CombineMeshes(ci.ToArray(), false, true);
            combined.hideFlags = HideFlags.DontUnloadUnusedAsset;
            foreach (var m in mats)
            {
                m.hideFlags = HideFlags.DontUnloadUnusedAsset;
                foreach (var slot in new[] { "_MainTex", "_BumpMap", "_MetallicGlossMap", "_EmissionMap" })
                    if (m.HasProperty(slot) && m.GetTexture(slot) is Texture t) t.hideFlags = HideFlags.DontUnloadUnusedAsset;
            }
            // Read helpers even when no material was assigned. Keep their transforms
            // in the same model space as the visible vertices, outside fit bounds.
            var helpers = new List<Mesh>();
            foreach (var f in nodes)
            {
                if (!IsHelper(f.name)) continue;
                var mesh = f.sharedMesh;
                var matrix = inv * f.transform.localToWorldMatrix;
                var points = mesh.vertices;
                for (int i = 0; i < points.Length; ++i) points[i] = matrix.MultiplyPoint3x4(points[i]);
                var shape = new Mesh { name = f.name, indexFormat = mesh.indexFormat,
                    hideFlags = HideFlags.DontUnloadUnusedAsset };
                shape.vertices = points;
                shape.triangles = mesh.triangles;
                shape.RecalculateBounds();
                helpers.Add(shape);
            }
            return new Loaded { helpers = helpers.ToArray(), rootScale = model.transform.localScale, mesh = combined, mats = mats.ToArray() };
        }

        // ---------- fitting ----------

        private static Bounds BoundsOf(Vector3[] v)
        {
            var b = new Bounds(v[0], Vector3.zero);
            for (int i = 1; i < v.Length; i++) b.Encapsulate(v[i]);
            return b;
        }

        /// Uniform scale that makes the model take the place of the vanilla mesh: round parts with a thin axis (wheels,
        /// steering wheels) by diameter, anything else to fit inside the vanilla box.
        private static float FitScale(Vector3 model, Vector3 vanilla)
        {
            float[] vs = { vanilla.x, vanilla.y, vanilla.z }, gs = { model.x, model.y, model.z };
            int thin = 0;
            for (int i = 1; i < 3; i++) if (vs[i] < vs[thin]) thin = i;
            int a = (thin + 1) % 3, b = (thin + 2) % 3;
            float big = Mathf.Max(vs[a], vs[b]), small = Mathf.Min(vs[a], vs[b]);
            bool disc = small > 0.8f * big && vs[thin] < 0.75f * small;

            float s = float.MaxValue;
            if (disc)
            {
                float gd = Mathf.Max(gs[a], gs[b]);
                if (gd > 1e-6f) s = big / gd;
            }
            else
            {
                for (int i = 0; i < 3; i++) if (gs[i] > 1e-6f && vs[i] > 1e-6f) s = Mathf.Min(s, vs[i] / gs[i]);
            }
            return s == float.MaxValue ? 1f : s;
        }

        private static Mesh Build(Loaded l, Mesh vanilla, Spec sp, bool mirror, string name)
        {
            var src = l.mesh;
            var v = src.vertices;
            var n = src.normals;
            var uv = src.uv;
            bool hasN = n.Length == v.Length, hasUv = uv.Length == v.Length;

            // Combine strips the root transform. Include its scale exactly once
            // in file mode, including when Blender left it on a single root node.
            bool reverse = mirror;
            if (sp.fileScale)
            {
                var a = l.rootScale;
                if (a.x * a.y * a.z < 0f) reverse = !reverse;
                var inv = new Vector3(a.x == 0 ? 0 : 1f / a.x, a.y == 0 ? 0 : 1f / a.y, a.z == 0 ? 0 : 1f / a.z);
                for (int i = 0; i < v.Length; i++)
                {
                    v[i] = Vector3.Scale(v[i], a);
                    if (hasN) n[i] = Vector3.Scale(n[i], inv).normalized;
                }
            }
            var q = Quaternion.Euler(sp.rx, sp.ry, sp.rz);
            for (int i = 0; i < v.Length; i++) { v[i] = q * v[i]; if (hasN) n[i] = q * n[i]; }

            var gb = BoundsOf(v);
            float s = sp.size;
            Vector3 vc = Vector3.zero;
            if (vanilla != null) { if (!sp.fileScale) s *= FitScale(gb.size, vanilla.bounds.size); vc = vanilla.bounds.center; }
            Vector3 gc = gb.center, move = new Vector3(sp.px, sp.py, sp.pz);
            for (int i = 0; i < v.Length; i++) v[i] = (v[i] - gc) * s + vc + move;

            // a part drawn flipped (negative scale) gets the mesh mirrored front to back, as PartsCatalog does for its wheels
            if (mirror)
                for (int i = 0; i < v.Length; i++) { v[i].z = -v[i].z; if (hasN) n[i].z = -n[i].z; }

            var mesh = new Mesh { name = OurPrefix + name, indexFormat = src.indexFormat, hideFlags = HideFlags.DontUnloadUnusedAsset };
            mesh.vertices = v;
            if (hasN) mesh.normals = n;
            if (hasUv) mesh.uv = uv;
            mesh.subMeshCount = src.subMeshCount;
            for (int sub = 0; sub < src.subMeshCount; sub++)
            {
                var t = src.GetTriangles(sub);
                if (reverse) for (int i = 0; i + 2 < t.Length; i += 3) { int a = t[i + 1]; t[i + 1] = t[i + 2]; t[i + 2] = a; }
                mesh.SetTriangles(t, sub);
            }
            mesh.RecalculateBounds();
            if (l.helpers.Length != 0)
                placements[mesh] = new HelperPose { rotation = q, mirror = mirror,
                    scale = (sp.fileScale ? l.rootScale : Vector3.one) * s,
                    offset = vc + move - gc * s };
            if (hasUv) { try { mesh.RecalculateTangents(); } catch { } }
            return mesh;
        }

        private static string F(float v) { return v.ToString("0.###", Inv); }

        private static Mesh Fit(Loaded l, Mesh vanilla, Spec sp, bool mirror)
        {
            string key = sp.path + (sp.fileScale ? "|raw|" : "|fit|") + F(sp.rx) + "|" + F(sp.ry) + "|" + F(sp.rz) + "|" + F(sp.px) + "|" + F(sp.py) + "|" + F(sp.pz) + "|"
                + F(sp.size) + "|" + (vanilla != null ? vanilla.GetInstanceID() : 0) + (mirror ? "|m" : "");
            Mesh fit;
            if (Fitted.TryGetValue(key, out fit) && fit != null) return fit;
            fit = Build(l, vanilla, sp, mirror, Path.GetFileNameWithoutExtension(sp.path));
            Fitted[key] = fit;
            return fit;
        }

        /// A fitted mesh nobody wears any more (a slider being dragged makes a new one at every step) is freed at once.
        private static void Release(Mesh old)
        {
            if (old == null || !IsOurs(old)) return;
            foreach (var sw in Tracked.Values) if (sw.current == old) return;
            foreach (var k in Fitted.Where(kv => kv.Value == old).Select(kv => kv.Key).ToList()) Fitted.Remove(k);
            placements.Remove(old);
            UnityEngine.Object.Destroy(old);
        }

        private static bool SameMats(Material[] a, Material[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        // ---------- repairing a part that lost its mesh ----------

        private static Mesh MeshByName(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            if (meshIndex == null || (Time.realtimeSinceStartup - meshIndexAt > 30f && !meshIndex.ContainsKey(name)))
            {
                meshIndexAt = Time.realtimeSinceStartup;
                meshIndex = new Dictionary<string, Mesh>();
                foreach (var m in Resources.FindObjectsOfTypeAll<Mesh>())
                    if (m != null && !IsOurs(m) && !m.name.StartsWith(CatalogPrefix, StringComparison.Ordinal) && !meshIndex.ContainsKey(m.name)) meshIndex[m.name] = m;
            }
            Mesh found;
            return meshIndex.TryGetValue(name, out found) ? found : null;
        }

        /// A part saved while it wore a model of ours comes back without a mesh. Find the game's own: by the name we kept,
        /// else from another copy of the same item. Setting it also makes the next game save correct again.
        // game meshes of items seen in the part scanner, for parts saved by the first 0.6.0 build (before the name was kept)
        private static readonly Dictionary<string, string> KnownMeshes = new Dictionary<string, string>
        {
            { "rustallion_steeringwheel", "steering wheel.002" },
            { "poloska_seat_front", "seat_1.001" },
        };

        private static Mesh Repair(MeshFilter mf, string name)
        {
            string stem = Stem(mf.gameObject.name);
            Mesh found = MeshByName(name);
            string known;
            if (found == null && KnownMeshes.TryGetValue(stem, out known)) found = MeshByName(known);
            if (found == null)
            {
                foreach (var f in UnityEngine.Object.FindObjectsOfType<MeshFilter>())
                    if (f != mf && f.sharedMesh != null && !IsOurs(f.sharedMesh) && Stem(f.gameObject.name) == stem) { found = f.sharedMesh; break; }
            }
            if (found != null)
            {
                mf.sharedMesh = found;
                Plugin.Log.LogInfo("CarRecolorizator: '" + mf.gameObject.name + "' had lost its mesh; gave it '" + found.name + "' back.");
            }
            else Warn("lost:" + mf.gameObject.name, "has no mesh and the game's own could not be found");
            return found;
        }

        // ---------- swapping ----------

        private static bool WheelFitted(Transform hub)
        {
            var p = hub.parent;
            if (p == null) return true;
            for (int i = 0; i < p.childCount; i++)
            {
                var c = p.GetChild(i);
                if (c == hub) continue;
                if (c.CompareTag("vehPart")) return true;
                var f = c.GetComponent<MeshFilter>();
                if (f != null && f.sharedMesh != null) return true;
            }
            return false;
        }

        /// Puts the model on a part (and keeps it there). Returns true when what is drawn changed.
        public static bool Ensure(Renderer r, Spec sp)
        {
            var mr = r as MeshRenderer;
            var mf = r.GetComponent<MeshFilter>();
            if (mr == null || mf == null) { Warn(r.name, "not a plain mesh renderer: can't take a model"); return false; }

            int id = r.GetInstanceID();
            Swapped sw;
            Tracked.TryGetValue(id, out sw);
            bool hub = IsHub(r);
            if (string.IsNullOrEmpty(sp.path)) return false;

            if (hub)
            {
                bool fitted = WheelFitted(r.transform);
                if (!fitted)
                {
                    // no wheel on this hinge: the game draws nothing there, and neither do we
                    if (sw == null) return false;
                    sw.radius.Reset();
                    bool was = sw.fitted;
                    sw.fitted = false; sw.spec = sp;
                    if (!mr.forceRenderingOff) mr.forceRenderingOff = true;
                    return was;
                }
                if (mr.forceRenderingOff) mr.forceRenderingOff = false;
            }

            Mesh cur = mf.sharedMesh;
            if (sw == null)
            {
                if (cur == null && hub) return false;
                sw = new Swapped { baseR = r, baseMr = mr, baseMf = mf, hub = hub };
                Tracked[id] = sw;
            }
            sw.spec = sp; sw.fitted = true;

            if (hub)
            {
                if (cur == null) return false;
                if (!IsOurs(cur))
                {
                    if (cur.name.StartsWith(CatalogPrefix, StringComparison.Ordinal)) { Warn(cur.name, "is a PartsCatalog mesh: left alone"); return false; }
                    sw.orig = cur;                    // the game (re)set its own mesh: our fit is made from it
                    sw.origMats = mr.sharedMaterials;
                }
            }
            else
            {
                if (cur == null) cur = Repair(mf, sp.mbase);
                if (cur != null && !IsOurs(cur)) sw.orig = cur;
            }

            var l = Get(sp.path);
            if (l == null) return false;

            bool mirror = r.transform.localToWorldMatrix.determinant < 0f;
            Mesh fit = Fit(l, sw.orig, sp, mirror);
            bool changed = false;
            Mesh old = sw.current;

            if (hub)
            {
                if (old == null || !IsOurs(cur))
                    r.GetComponentInParent<Apocars.FittedModel>()?.Restore();
                sw.radius.Sync(r, fit);
                if (mf.sharedMesh != fit) { mf.sharedMesh = fit; changed = true; }
                if (!SameMats(mr.sharedMaterials, l.mats)) { mr.sharedMaterials = l.mats; changed = true; }
            }
            else
            {
                if (sw.child == null) changed |= MakeChild(sw);
                sw.child.localPosition = Vector3.zero; sw.child.localRotation = Quaternion.identity; sw.child.localScale = Vector3.one;
                if (sw.cmf.sharedMesh != fit) { sw.cmf.sharedMesh = fit; changed = true; }
                if (!SameMats(sw.cmr.sharedMaterials, l.mats)) { sw.cmr.sharedMaterials = l.mats; changed = true; }
                if (sw.cmr.enabled != mr.enabled) sw.cmr.enabled = mr.enabled;
                if (sw.child.gameObject.layer != r.gameObject.layer) sw.child.gameObject.layer = r.gameObject.layer;
                bool seat = sw.seat || sp.path.Replace((char)92, '/').StartsWith("seats/", StringComparison.OrdinalIgnoreCase);
                sw.collision.Sync(sw.child, fit, seat && l.helpers.Length == 0, sp.path);
                sw.packed.Sync(sw.child, fit, l.helpers, seat);
                if (!mr.forceRenderingOff) { mr.forceRenderingOff = true; changed = true; }
            }
            sw.current = fit; sw.mats = l.mats;
            if (old != null && old != fit) Release(old);
            return changed;
        }

        private static bool MakeChild(Swapped sw)
        {
            var host = sw.baseR.transform;
            Transform t = null;
            // a copy the game gave back from a save is reused; any further ones are removed
            for (int i = host.childCount - 1; i >= 0; i--)
            {
                var c = host.GetChild(i);
                if (c.name != ChildName) continue;
                if (t == null) t = c; else UnityEngine.Object.Destroy(c.gameObject);
            }
            if (t == null)
            {
                var go = new GameObject(ChildName);
                t = go.transform;
                t.SetParent(host, false);
                Created++;
            }
            sw.child = t;
            sw.seat = ByName(Stem(host.name)) == "seats" ||
                (host.parent != null && ByName(Stem(host.parent.name)) == "seats");
            sw.cmf = t.GetComponent<MeshFilter>() ?? t.gameObject.AddComponent<MeshFilter>();
            sw.cmr = t.GetComponent<MeshRenderer>() ?? t.gameObject.AddComponent<MeshRenderer>();
            sw.cmr.shadowCastingMode = sw.baseMr.shadowCastingMode;
            sw.cmr.receiveShadows = sw.baseMr.receiveShadows;
            sw.cmr.lightProbeUsage = sw.baseMr.lightProbeUsage;
            sw.cmr.reflectionProbeUsage = sw.baseMr.reflectionProbeUsage;
            return true;
        }

        /// Gives the game's own mesh and materials back. Returns true when the renderer was one of ours.
        public static bool Restore(Renderer r)
        {
            if (Tracked.Count == 0) return false;
            int id = r.GetInstanceID();
            Swapped sw;
            if (!Tracked.TryGetValue(id, out sw)) return false;
            Tracked.Remove(id);
            sw.radius.Reset();
            var worn = sw.current;
            var mr = r as MeshRenderer;
            if (mr != null) mr.forceRenderingOff = false;
            if (sw.hub)
            {
                if (sw.baseMf != null && IsOurs(sw.baseMf.sharedMesh) && sw.orig != null) sw.baseMf.sharedMesh = sw.orig;
                if (mr != null && sw.origMats != null && SameMats(mr.sharedMaterials, sw.mats)) mr.sharedMaterials = sw.origMats;
            }
            else if (sw.child != null) { sw.child.gameObject.SetActive(false); UnityEngine.Object.Destroy(sw.child.gameObject); }
            sw.current = null;
            Release(worn);
            return true;
        }

        // ---------- keeping it there ----------

        internal static void RestoreAll()
        {
            foreach (var sw in Tracked.Values.ToArray())
                if (sw.baseR != null) Restore(sw.baseR);
            foreach (var id in Tracked.Where(p => p.Value.baseR == null).Select(p => p.Key).ToArray())
                { Tracked[id].radius.Reset(); Tracked.Remove(id); }
            Changed.Clear();
        }

        private static bool Bad(Swapped sw)
        {
            if (sw.hub)
            {
                bool fitted = WheelFitted(sw.baseR.transform);
                if (fitted != sw.fitted) return true;                       // a wheel was fitted or taken off
                if (!fitted) return false;
                var m = sw.baseMf.sharedMesh;
                return (m != null && m != sw.current) || sw.baseMr.forceRenderingOff;   // the game wrote its own mesh back
            }
            if (sw.child == null || sw.cmr == null || !sw.baseMr.forceRenderingOff || sw.cmr.enabled != sw.baseMr.enabled) return true;
            return false;
        }

        /// Run every frame. Compares a few references per swapped part and corrects only what the game changed (a load, a
        /// refit). Returns true when what is drawn changed, and lists those renderers in Changed.
        public static bool Refresh()
        {
            if (Tracked.Count == 0) return false;
            work.Clear(); gone.Clear();
            foreach (var kv in Tracked)
            {
                var sw = kv.Value;
                if (sw.baseR == null) { sw.radius.Reset(); gone.Add(kv.Key); continue; }
                if (Bad(sw)) work.Add(sw);
                else if (sw.hub && sw.fitted && sw.current != null) sw.radius.Sync(sw.baseR, sw.current);
            }
            foreach (var id in gone) Tracked.Remove(id);
            if (work.Count == 0) return false;
            bool any = false;
            foreach (var sw in work)
                if (Ensure(sw.baseR, sw.spec)) { Changed.Add(sw.baseR); any = true; }
            return any;
        }

        /// Frees every unused fitted mesh (the sweep calls this).
        public static void Prune()
        {
            if (Fitted.Count <= 16) return;
            var worn = new HashSet<Mesh>();
            foreach (var sw in Tracked.Values) if (sw.current != null) worn.Add(sw.current);
            foreach (var k in Fitted.Keys.ToList())
            {
                var m = Fitted[k];
                if (m != null && worn.Contains(m)) continue;
                if (m != null) { placements.Remove(m); UnityEngine.Object.Destroy(m); }
                Fitted.Remove(k);
            }
        }

        // ---------- scanner ----------

        private static string PathOf(Transform car, Transform t)
        {
            var names = new List<string>();
            for (var p = t; p != null && p != car; p = p.parent) names.Add(p.name);
            names.Reverse();
            return string.Join("/", names.ToArray());
        }

        public static void Probe(Component car, Renderer r, int slot)
        {
            try
            {
                var sb = new StringBuilder("CarRecolorizator part scan of '" + car.name + "':\n");
                sb.Append("  path: ").Append(PathOf(car.transform, r.transform)).Append("   slot ").Append(slot).Append('\n');
                sb.Append("  renderer: ").Append(r.GetType().Name).Append(r.enabled ? ", enabled" : ", DISABLED")
                  .Append(r.forceRenderingOff ? ", drawing forced off (a model of ours is on it)" : "")
                  .Append(", layer ").Append(LayerMask.LayerToName(r.gameObject.layer)).Append('\n');

                var mf = r.GetComponent<MeshFilter>();
                if (mf != null && mf.sharedMesh != null)
                {
                    var m = mf.sharedMesh;
                    sb.Append("  mesh: '").Append(m.name).Append("'  ").Append(m.vertexCount).Append(" vertices, ").Append(m.subMeshCount)
                      .Append(" submesh(es), bounds centre ").Append(m.bounds.center.ToString("0.###")).Append(" size ").Append(m.bounds.size.ToString("0.###"))
                      .Append(m.isReadable ? ", readable" : ", NOT readable").Append('\n');
                }
                else sb.Append("  mesh: none on a MeshFilter (").Append(r is SkinnedMeshRenderer ? "skinned renderer" : "other").Append(")\n");

                sb.Append("  materials:");
                foreach (var m in r.sharedMaterials)
                    sb.Append("  '").Append(m != null ? m.name : "null").Append("' [").Append(m != null && m.shader != null ? m.shader.name : "?").Append(']');
                sb.Append('\n');

                var t = r.transform;
                sb.Append("  local position ").Append(t.localPosition.ToString("0.###")).Append(", rotation ").Append(t.localEulerAngles.ToString("0.#"))
                  .Append(", scale ").Append(t.localScale.ToString("0.###")).Append(", world scale ").Append(t.lossyScale.ToString("0.###"))
                  .Append(", flipped: ").Append(t.localToWorldMatrix.determinant < 0f ? "YES" : "no").Append('\n');

                var lod = r.GetComponentInParent<LODGroup>();
                sb.Append("  LODGroup above: ").Append(lod != null ? lod.gameObject.name + " (" + lod.lodCount + " levels)" : "none").Append('\n');
                sb.Append("  suggested folder: ").Append(CategoryOf(r) ?? "none").Append('\n');

                sb.Append("  this object and its parents, up to the car (components, PlayMaker machines in [], Easy Save id):\n");
                for (var p = r.transform; p != null; p = p.parent)
                {
                    sb.Append("    ").Append(p.name).Append(": ");
                    foreach (var c in p.GetComponents<Component>())
                    {
                        if (c == null || c is Transform) continue;
                        sb.Append(c.GetType().Name);
                        var fsm = c as PlayMakerFSM;
                        if (fsm != null) sb.Append('[').Append(fsm.FsmName).Append(']');
                        sb.Append(' ');
                    }
                    sb.Append(" es3=").Append(Store.Es3Key(p.gameObject) ?? "-").Append('\n');
                    if (p == car.transform) break;
                }

                var parent = r.transform.parent;
                if (parent != null)
                {
                    sb.Append("  siblings (a wheel hub sits beside the wheel fitted to it):\n");
                    foreach (Transform s in parent)
                    {
                        if (s == r.transform) continue;
                        var smf = s.GetComponent<MeshFilter>();
                        var sr = s.GetComponent<Renderer>();
                        sb.Append("    ").Append(s.name).Append(s.gameObject.activeSelf ? "" : " (inactive)")
                          .Append(sr != null ? (sr.enabled ? "  renderer on" : "  renderer OFF") : "  no renderer")
                          .Append(smf != null && smf.sharedMesh != null ? "  mesh '" + smf.sharedMesh.name + "'" : "")
                          .Append("  es3=").Append(Store.Es3Key(s.gameObject) ?? "-").Append('\n');
                    }
                }
                Plugin.Log.LogInfo(sb.ToString());
            }
            catch (Exception e) { Plugin.Log.LogWarning("CarRecolorizator: part scan failed: " + e.Message); }
        }
    }
}
