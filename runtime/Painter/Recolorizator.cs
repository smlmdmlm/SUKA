using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using NWH.VehiclePhysics2;
using UnityEngine;

namespace CarRecolorizator
{
    /// The hotkey opens a recolor window for the car the player is in (or the nearest one), for the part the crosshair points at.
    ///
    /// Colours, textures and numbers are put on parts as per-renderer property blocks. The game's materials are never
    /// replaced or edited, so nothing of ours ends up in the game's own save, and a part that is detached, fitted or loaded
    /// again simply gets its block back from the next sweep.
    ///
    /// A look is stored under a key: a material name (every part using that material) or "@path#slot" (one part only).
    /// Paint is kept in BepInEx/config/CarRecolorizator.txt and given back to the car after the game loads a save.
    [DefaultExecutionOrder(32000)]
    internal partial class Recolorizator : MonoBehaviour
    {
        // ---------- data ----------

        private class Style
        {
            private static int counter;
            public int rev = ++counter;                 // changes whenever the look changes: tells the sweep to paint again
            public bool touched;                        // the first colour change has set the texture amount
            public float opacity = 1f;                  // how much of the texture shows: 1 all of it, 0 none (flat colour)
            public string skin, skinProp;               // texture path or link, and the texture slot it goes on (null: the main one)
            public string model, mbase;                 // model swap: .glb path under carmodels (only on "@path#slot" keys, slot 0 of the part), and the game's own mesh name
            public float mrx, mry, mrz;                 // turn, degrees
            public float mpx, mpy, mpz;                 // move, metres
            public float mscale = 1f;
            public bool fileScale;
            public readonly Dictionary<string, Color> colors = new Dictionary<string, Color>();
            public readonly Dictionary<string, float> floats = new Dictionary<string, float>();
            public readonly Dictionary<string, Vector4> vecs = new Dictionary<string, Vector4>();

            public void Bump() { rev = ++counter; }

            /// A model is on it, or the part is moved/turned/scaled.
            public bool HasMove { get { return mrx != 0f || mry != 0f || mrz != 0f || mpx != 0f || mpy != 0f || mpz != 0f || Mathf.Abs(mscale - 1f) > 0.001f; } }

            /// Takes over another look's paint (colours, texture, skin) but keeps this one's own model settings.
            public void PaintFrom(Style o)
            {
                opacity = o.opacity; touched = o.touched; skin = o.skin; skinProp = o.skinProp;
                colors.Clear(); floats.Clear(); vecs.Clear();
                foreach (var kv in o.colors) colors[kv.Key] = kv.Value;
                foreach (var kv in o.floats) floats[kv.Key] = kv.Value;
                foreach (var kv in o.vecs) vecs[kv.Key] = kv.Value;
            }

            public Style Copy()
            {
                var s = new Style { opacity = opacity, touched = touched, skin = skin, skinProp = skinProp, model = model, mbase = mbase, mrx = mrx, mry = mry, mrz = mrz, mpx = mpx, mpy = mpy, mpz = mpz, mscale = mscale, fileScale = fileScale };
                foreach (var kv in colors) s.colors[kv.Key] = kv.Value;
                foreach (var kv in floats) s.floats[kv.Key] = kv.Value;
                foreach (var kv in vecs) s.vecs[kv.Key] = kv.Value;
                return s;
            }
        }

        private readonly Placements packPoses = new Placements();
        private class CarState
        {
            public AxleStance stance, savedStance;
            public List<StanceWheel> wheels;
            public float nextWheels, axleMid;
            public Placements poses = new Placements();
            public List<string> previousIds = new List<string>();
            public void UpdateId(string id)
            {
                if (id == null || id == key) return;
                previousIds.Remove(id);
                if (key != null && !previousIds.Contains(key)) previousIds.Insert(0,key);
                if (previousIds.Count > 32) previousIds.RemoveAt(32);
                key = id;
            }
            public string key, model;
            public Vector3 pos;
            public readonly Dictionary<string, Style> mats = new Dictionary<string, Style>();   // what is on the car now (may be a preview)
            public readonly Dictionary<string, Style> paid = new Dictionary<string, Style>();   // what is kept, and saved to the file
            public readonly List<DecorItem> decor = new List<DecorItem>();                       // models added to the car now (may be a preview)
            public readonly Dictionary<int, DecorItem> decorPaid = new Dictionary<int, DecorItem>();   // the kept ones, saved to the file
        }

        private class Aim { public Renderer r; public int slot; public Material m; }
        private class Prop { public string name, label; public int kind; public float min, max; }   // kind: 0 colour, 2 float, 3 range, 4 texture

        private static readonly string[] TexProps = { "_MainTex", "_BaseMap" };
        private static readonly MaterialPropertyBlock Mpb = new MaterialPropertyBlock();
        private static readonly Style BlinkStyle = new Style { opacity = 0f };

        private readonly Dictionary<int, CarState> states = new Dictionary<int, CarState>();
        private readonly Dictionary<int, VehicleController> live = new Dictionary<int, VehicleController>();
        private List<CarRec> stored = new List<CarRec>();                       // saved paint of cars not (yet) in the world
        private readonly Dictionary<long, int> applied = new Dictionary<long, int>();   // renderer slot -> rev of the look it carries
        private readonly HashSet<string> pending = new HashSet<string>();       // looks changed but not paid for yet (cost mode)
        private readonly HashSet<string> errors = new HashSet<string>();
        private readonly Dictionary<int, bool> paintableCache = new Dictionary<int, bool>();

        private VehicleController car;
        private bool open, dirty, viewLocked, onlyPart;
        private Rect win = new Rect(40, 40, 550, 550);
        private float sizeW = 550f, sizeH = 550f;       // the window's size while it is open (dragging the corner changes it)
        private bool resizing;
        private Vector2 grabOff;
        private int pendingFreeze = -1;
        private bool fontsAll;
        private Vector2 fontScroll;
        private Renderer focusR;                // the part the player aimed at
        private int focusSlot;
        private Material focusMat;              // its material (as the game made it)
        private readonly Dictionary<string, Material> listMats = new Dictionary<string, Material>();
        private readonly List<string> listNames = new List<string>();
        private string status = "";
        private string skinFolder;              // the carskins subfolder being browsed
        private string modelFolder, modelHint;  // the carmodels subfolder being browsed, and the one that suits the aimed part
        private Vector2 modelScroll, menuScroll;
        private int menu;                       // 0 main, 1 paint, 2 model
        private bool reapplying;
        private int enforceHits;
        private Vector2 skinScroll, expScroll, listScroll;
        private float nextSweep, nextSave, nextPosSave, nextBlink, blinkUntil, nextWaitLog, nextRefresh;
        private string blinkMat;                // what flashes: every part with this material, or the parts whose keys are in blinkKeys
        private readonly HashSet<string> blinkKeys = new HashSet<string>();

        // which parts an edit goes to: the four wheels (all ticked at first), or one part / every part in its group
        private readonly List<Renderer> grp = new List<Renderer>();
        private readonly HashSet<int> grpOn = new HashSet<int>();
        private int grpKind;                    // 0 one part, 1 the four wheels
        private bool grpDirty;
        private int decorSel;                   // the decoration being edited (its uid)
        private string decorFolder;
        private Vector2 decorScroll;
        private int bindTick, lastSaved = -1, waitLogs;

        private static float Now { get { return Time.realtimeSinceStartup; } }

        // ---------- lifecycle ----------

        private void Awake()
        {
            previousModels = Plugin.ModelsOn.Value;
            previousDecor = previousModels && Plugin.DecorOn.Value;
            stored = Store.Load();
            Apocars.GarageSave.VehicleListLoaded += RememberLoadedCars;
            Skins.Runner = this;
            Skins.Locate();
            if (Plugin.ModelsOn.Value) Models.Locate();
        }

        private void OnApplicationQuit() { SaveAll("quit"); }
        private void OnApplicationPause(bool paused) { if (paused) SaveAll("pause"); }
        private void OnDisable() { LeaveGarage(); SaveAll("disable"); foreach (var st in states.Values) ReleaseStance(st); }
        private void OnDestroy()
        {
            UnlockView();
            Apocars.GarageSave.VehicleListLoaded -= RememberLoadedCars;
            Apocars.Library.BeingEdited = null;
            Apocars.Library.OnReplaced = null;
            SaveAll("destroy");
        }

        private void Err(string where, Exception e)
        {
            if (errors.Add(where + e.Message)) Plugin.Log.LogError("CarRecolorizator " + where + ": " + e);
        }

        private void Update()
        {
            try { Tick(); } catch (Exception e) { Err("Update", e); }
        }

        private bool previousModels, previousDecor;

        private void Tick()
        {
            // Config changes take effect on the Unity thread. Cancel uncommitted
            // previews and restore the stock meshes when leaving edit mode.
            bool models = Plugin.ModelsOn.Value, decor = models && Plugin.DecorOn.Value;
            if (models != previousModels || decor != previousDecor)
            {
                if (open && (menu == 2 || menu == 3 || pending.Count > 0)) Close();
                if (models && !previousModels) Models.Locate();
                if (!models && previousModels) Models.RestoreAll();
                previousModels = models;
                previousDecor = decor;
                foreach (var c in live.Values.ToList()) Apply(c, true);
            }
            if (inGarage && (!Plugin.GarageOn.Value || garageGeneration != Apocars.GarageSave.Generation ||
                (creativeBank && !Plugin.CreativeOn.Value))) { Close(); return; }
            if (inGarage && queuedOperation != null) RunGarageAction();
            if (open && car == null && viewLocked && !inGarage) Close();
            if (Plugin.GarageOn.Value && Plugin.GarageKey.Value != KeyCode.None && Input.GetKeyDown(Plugin.GarageKey.Value))
            {
                if (inGarage) Close();
                else { if (!open) Open(garageOnly:true); EnterGarage(false); }
                return;
            }
            if (Input.GetKeyDown(Plugin.Hotkey.Value)) { if (open) Close(); else Open(); }
            if (open) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }

            float now = Now;
            if (blinkUntil > 0f)
            {
                if (now >= blinkUntil) { blinkUntil = 0f; blinkKeys.Clear(); blinkMat = null; Apply(car, false); }
                else if (now >= nextBlink) { nextBlink = now + 0.2f; Apply(car, false); }
            }
            if (now >= nextSweep) { nextSweep = now + 1f; Sweep(); }
            if (pending.Count > 0 && !Plugin.CostOn.Value && !Plugin.ApplyButton.Value) { foreach (var p in pending.ToList()) Commit(p); pending.Clear(); }   // cost switched off: keep what is on the car
            if ((Fade.Pending || Skins.Pending) && now >= nextRefresh)
            {
                Fade.Pending = false; Skins.Pending = false; nextRefresh = now + 0.15f;
                foreach (var c in live.Values.ToList()) Apply(c, true);
            }
            if (dirty && now >= nextSave) { dirty = false; nextSave = now + 0.5f; SaveAll("change"); }
            if (now >= nextPosSave)
            {
                nextPosSave = now + 20f;
                if (states.Values.Any(s => s.paid.Count > 0 || s.decorPaid.Count > 0 || s.poses.Count > 0 || s.savedStance.Active)) SaveAll("periodic");   // keeps the cars' positions fresh
            }
        }

        // ---------- keeping track of cars ----------

        /// The prefab name of a car: the game names spawned ones "volvo_rally(Clone)49", and the counter changes every session.
        private static string Model(Component c) { return Clean(c.gameObject.name); }

        private static string Clean(string n)
        {
            int cut = n.IndexOf("(Clone)", StringComparison.Ordinal);
            if (cut <= 0) cut = n.IndexOf(" (", StringComparison.Ordinal);
            return (cut > 0 ? n.Substring(0, cut) : n).Trim();
        }

        private static bool SameModel(string a, string b) =>
            string.Equals(Clean(a ?? ""), Clean(b ?? ""), StringComparison.OrdinalIgnoreCase);
        // Never allow newly spawned cars into the legacy position/model fallback.
        // Keep references (not just instance IDs, which Unity can reuse).
        private readonly Dictionary<int, VehicleController> loadedCars = new Dictionary<int, VehicleController>();
        private int loadedGeneration = -1;
        private void RememberLoadedCars()
        {
            loadedCars.Clear();
            uniqueCandidates.Clear();
            loadedGeneration = Apocars.GarageSave.Generation;
            if (!stored.Any(Store.LegacyCandidate)) return;
            foreach (var v in FindObjectsOfType<VehicleController>())
                if (v != null) loadedCars[v.GetInstanceID()] = v;
        }

        private readonly HashSet<int> uniqueCandidates = new HashSet<int>();

        private readonly List<int> sweepIds = new List<int>();
        private void Sweep()
        {
            sweepIds.Clear();
            sweepIds.AddRange(live.Keys);
            foreach (int id in sweepIds)
            {
                var vc = live[id];
                var st = states[id];
                if (vc == null)
                {
                    // the car is gone (scene unloaded, game reloaded): keep its paint for when it comes back
                    if (st.paid.Count > 0 || st.decorPaid.Count > 0 || st.poses.Count > 0 || st.savedStance.Active)
                    {
                        var rec = ToRec(st);
                        if (rec.key != null) stored.RemoveAll(r => r.key == rec.key && SameModel(r.model, rec.model));
                        stored.Add(rec);
                        dirty = true;
                    }
                    ReleaseStance(st);
                    states.Remove(id);
                    live.Remove(id);
                    continue;
                }
                st.pos = vc.transform.position;
                st.UpdateId(Store.Es3Key(vc.gameObject));
                Apply(vc, false);
            }
            if (applied.Count > 20000) applied.Clear();
            if (paintableCache.Count > 20000) paintableCache.Clear();
            Fade.Prune();
            Models.Prune();
            if (stored.Count > 0 && bindTick++ % 3 == 0) BindStored();
            if (open && !inGarage && car != null && Plugin.ShowPartList.Value) Gather(car);
        }

        // Rows with known IDs can only be claimed using those IDs or their recorded history.
        private void BindStored()
        {
            var all = FindObjectsOfType<VehicleController>().Where(v => v != null).ToList();
            var free = all.Where(v => !states.ContainsKey(v.GetInstanceID())).ToList();
            if (free.Count == 0) { uniqueCandidates.Clear(); return; }

            foreach (var v in free.ToList())
            {
                string key = Store.Es3Key(v.gameObject);
                if (key == null) continue;
                var rec = stored.LastOrDefault(r => r.key == key && SameModel(r.model, Model(v)));
                if (rec == null) continue;
                Bind(v, rec, "Easy Save id");
                stored.Remove(rec);
                free.Remove(v);
            }

            foreach (var v in free.ToList())
            {
                string key = Store.Es3Key(v.gameObject);
                if (key == null) continue;
                var matches = stored.Where(r => r.previousIds.Contains(key) && SameModel(r.model, Model(v))).Take(2).ToArray();
                if (matches.Length != 1) continue;
                Bind(v, matches[0], "previous Easy Save id");
                stored.Remove(matches[0]);
                free.Remove(v);
            }

            // Exact IDs and aliases above remain valid for late-loading vehicles.
            free.RemoveAll(v => loadedGeneration != Apocars.GarageSave.Generation ||
                !loadedCars.TryGetValue(v.GetInstanceID(), out var saved) || !ReferenceEquals(saved, v));
            while (stored.Count > 0 && free.Count > 0)
            {
                CarRec bestR = null; VehicleController bestV = null; float bestD = 6f;
                foreach (var r in stored)
                    foreach (var v in free)
                    {
                        if (!Store.LegacyCandidate(r) || !SameModel(Model(v), r.model)) continue;
                        float d = Vector3.Distance(v.transform.position, r.pos);
                        if (d < bestD) { bestD = d; bestR = r; bestV = v; }
                    }
                if (bestR == null) break;
                Bind(bestV, bestR, "position (" + bestD.ToString("0.0") + " m)");
                stored.Remove(bestR);
                free.Remove(bestV);
            }

            // Earlier saves can predate both the current position and the ID
            // assigned on hot export. Wait for two scans to avoid partial loads.
            var seen = new HashSet<int>();
            if (Plugin.UniqueRestore.Value)
            foreach (var v in free.ToList())
            {
                string name = Model(v);
                if (all.Count(x => SameModel(Model(x), name)) != 1) continue;
                var records = stored.Where(x => Store.LegacyCandidate(x) && SameModel(x.model, name)).Take(2).ToArray();
                if (records.Length != 1) continue;
                int id = v.GetInstanceID();
                seen.Add(id);
                if (!uniqueCandidates.Contains(id)) continue;
                Bind(v, records[0], "legacy record without ID");
                stored.Remove(records[0]);
                free.Remove(v);
            }
            uniqueCandidates.Clear();
            uniqueCandidates.UnionWith(seen);

            // still waiting: say what is there, so a mismatch can be seen in the log
            if (waitLogs < 5 && Now >= nextWaitLog && stored.Any(r => !r.exactOnly))
            {
                waitLogs++;
                nextWaitLog = Now + 30f;
                Plugin.Log.LogInfo("CarRecolorizator: waiting for saved car(s): " + string.Join(", ", stored.Where(r => !r.exactOnly).Select(r => r.model + " " + (r.key ?? "-") + " at " + r.pos.ToString("0")).ToArray())
                    + " | cars here: " + string.Join(", ", free.Take(8).Select(v => Model(v) + " " + (Store.Es3Key(v.gameObject) ?? "-") + " at " + v.transform.position.ToString("0")).ToArray()));
            }
        }

        private void Bind(VehicleController v, CarRec rec, string how)
        {
            var st = FromRec(rec);
            st.model = Model(v);
            st.UpdateId(Store.Es3Key(v.gameObject));
            st.pos = v.transform.position;
            states[v.GetInstanceID()] = st;
            live[v.GetInstanceID()] = v;
            Apply(v, true);
            dirty = true;
            Plugin.Log.LogInfo("CarRecolorizator: gave saved paint back to '" + v.name + "' by " + how);
        }

        // ---------- saving ----------

        private static CarRec ToRec(CarState st)
        {
            var rec = new CarRec { stance = st.savedStance, previousIds = st.previousIds, poses = st.poses, key = st.key, model = st.model, pos = st.pos };
            foreach (var kv in st.paid)
            {
                var s = kv.Value;
                var m = new MatRec { name = kv.Key, flat = s.opacity <= 0.005f, opacity = s.opacity, skin = s.skin, skinProp = s.skinProp, model = s.model, modelBase = s.mbase, modelRx = s.mrx, modelRy = s.mry, modelRz = s.mrz, modelPx = s.mpx, modelPy = s.mpy, modelPz = s.mpz, modelScale = s.mscale, fileScale = s.fileScale };
                foreach (var c in s.colors) m.colors.Add(new PropC { n = c.Key, r = c.Value.r, g = c.Value.g, b = c.Value.b, a = c.Value.a });
                foreach (var f in s.floats) m.floats.Add(new PropF { n = f.Key, v = f.Value });
                foreach (var v in s.vecs) m.vecs.Add(new PropV { n = v.Key, x = v.Value.x, y = v.Value.y, z = v.Value.z, w = v.Value.w });
                rec.mats.Add(m);
            }
            foreach (var d in st.decorPaid.Values.OrderBy(x => x.uid))
                rec.decor.Add(new DecorRec { path = d.path, px = d.px, py = d.py, pz = d.pz, rx = d.rx, ry = d.ry, rz = d.rz, size = d.size, mirror = d.mirror });
            return rec;
        }

        private static CarState FromRec(CarRec rec)
        {
            var st = new CarState { stance = rec.stance, savedStance = rec.stance, previousIds = rec.previousIds, poses = rec.poses, key = rec.key, model = rec.model, pos = rec.pos };
            foreach (var m in rec.mats)
            {
                var s = new Style { opacity = m.flat ? 0f : m.opacity, touched = true, skin = m.skin, skinProp = m.skinProp, model = m.model, mbase = m.modelBase, mscale = m.modelScale, fileScale = m.fileScale,
                    mrx = Wrap(m.modelRx + ((m.modelRot & 1) != 0 ? 180f : 0f)), mry = Wrap(m.modelRy + ((m.modelRot & 2) != 0 ? 180f : 0f)), mrz = Wrap(m.modelRz + ((m.modelRot & 4) != 0 ? 180f : 0f)),
                    mpx = m.modelPx, mpy = m.modelPy, mpz = m.modelPz };
                foreach (var c in m.colors) s.colors[c.n] = new Color(c.r, c.g, c.b, c.a);
                foreach (var f in m.floats) s.floats[f.n] = f.v;
                foreach (var v in m.vecs) s.vecs[v.n] = new Vector4(v.x, v.y, v.z, v.w);
                if (s.model == null) { s.mrx = s.mry = s.mrz = 0f; s.mpx = s.mpy = s.mpz = 0f; s.mscale = 1f; }   // moves without a model (an older build) are dropped
                st.mats[m.name] = s;
                st.paid[m.name] = s.Copy();
                if (s.model != null) st.poses.Remember(m.name, SpecOf(s));
            }
            foreach (var d in rec.decor)
            {
                var it = new DecorItem { uid = Decor.NextUid(), path = d.path, px = d.px, py = d.py, pz = d.pz, rx = d.rx, ry = d.ry, rz = d.rz, size = d.size, mirror = d.mirror };
                st.decor.Add(it);
                st.decorPaid[it.uid] = it.Copy();
            }
            return st;
        }

        private void SaveAll(string reason)
        {
            try
            {
                foreach (var kv in live)
                {
                    CarState st;
                    if (kv.Value != null && states.TryGetValue(kv.Key, out st)) st.pos = kv.Value.transform.position;
                }
                var list = new List<CarRec>(stored);
                foreach (var st in states.Values) if (st.paid.Count > 0 || st.decorPaid.Count > 0 || st.poses.Count > 0 || st.savedStance.Active) list.Add(ToRec(st));
                bool ok = Store.Save(list);
                if (ok && (reason != "periodic" || list.Count != lastSaved))
                    Plugin.Log.LogInfo("CarRecolorizator: saved " + list.Count + " painted car(s) (" + reason + ")");
                lastSaved = list.Count;
            }
            catch (Exception e) { Err("SaveAll", e); }
        }

        // ---------- finding the car ----------

        /// Renderers we paint: not effects, and not the player (the seated player is a child of the car).
        private bool Paintable(Renderer r, Material[] ms)
        {
            bool ok;
            int id = r.GetInstanceID();
            if (paintableCache.TryGetValue(id, out ok)) return ok;
            ok = CheckPaintable(r, ms);
            paintableCache[id] = ok;
            return ok;
        }

        private static bool CheckPaintable(Renderer r, Material[] ms)
        {
            if (r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer) return false;
            if (Decor.IsDecor(r)) return false;        // our own decorations are not car parts
            for (var t = r.transform; t != null; t = t.parent)
                if (t.name.StartsWith("Player", StringComparison.OrdinalIgnoreCase) || t.tag == "Player") return false;
            foreach (var m in ms)
                if (m != null && m.name.IndexOf("player", StringComparison.OrdinalIgnoreCase) >= 0) return false;
            return true;
        }

        private Bounds BoundsOf(VehicleController vc)
        {
            Bounds b = new Bounds(vc.transform.position, Vector3.one);
            bool first = true;
            foreach (var r in vc.GetComponentsInChildren<Renderer>())
            {
                if (!Paintable(r, r.sharedMaterials)) continue;
                if (first) { b = r.bounds; first = false; } else b.Encapsulate(r.bounds);
            }
            return b;
        }

        /// The car whose bounds hold the camera (the player sits in it), else the nearest within 6 m, else the last one.
        private VehicleController FindCar()
        {
            var cam = Camera.main;
            if (cam == null) return car;
            Vector3 p = cam.transform.position;
            VehicleController best = null;
            float bestD = 36f;
            foreach (var vc in FindObjectsOfType<VehicleController>())
            {
                if (vc == null) continue;
                var b = BoundsOf(vc);
                b.Expand(0.3f);
                float d = b.Contains(p) ? 0f : b.SqrDistance(p);
                if (d < bestD) { bestD = d; best = vc; }
            }
            return best != null ? best : car;
        }

        // ---------- what the player is looking at ----------

        private static bool MeshOf(Renderer r, out Mesh mesh)
        {
            mesh = null;
            if (!(r is MeshRenderer)) return false;
            var mf = r.GetComponent<MeshFilter>();
            if (mf == null) return false;
            mesh = mf.sharedMesh;
            return mesh != null && mesh.isReadable;
        }

        private static bool RayTri(Vector3 o, Vector3 d, Vector3 a, Vector3 b, Vector3 c, out float t)
        {
            t = 0f;
            Vector3 e1 = b - a, e2 = c - a, p = Vector3.Cross(d, e2);
            float det = Vector3.Dot(e1, p);
            if (Mathf.Abs(det) < 1e-9f) return false;
            float inv = 1f / det;
            Vector3 sv = o - a;
            float u = Vector3.Dot(sv, p) * inv;
            if (u < 0f || u > 1f) return false;
            Vector3 q = Vector3.Cross(sv, e1);
            float v = Vector3.Dot(d, q) * inv;
            if (v < 0f || u + v > 1f) return false;
            t = Vector3.Dot(e2, q) * inv;
            return t > 0.001f;
        }

        /// Nearest triangle of the renderer's mesh the ray hits (both sides), and its submesh.
        private static bool HitMesh(Mesh mesh, Renderer r, Ray ray, out float t, out int sub)
        {
            t = float.MaxValue; sub = 0;
            var inv = r.transform.worldToLocalMatrix;
            Vector3 o = inv.MultiplyPoint3x4(ray.origin), d = inv.MultiplyVector(ray.direction);
            var verts = mesh.vertices;
            bool hit = false;
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                var tris = mesh.GetTriangles(s);
                for (int i = 0; i + 2 < tris.Length; i += 3)
                {
                    float tt;
                    if (RayTri(o, d, verts[tris[i]], verts[tris[i + 1]], verts[tris[i + 2]], out tt) && tt < t) { t = tt; sub = s; hit = true; }
                }
            }
            return hit;
        }

        /// The part (renderer and material slot) the camera's centre points at on this car, or null.
        /// Exact (triangle by triangle) where a mesh can be read and ExactAiming is on; else the smallest part whose box the ray goes through.
        private Aim Aimed(VehicleController c)
        {
            var cam = Camera.main;
            if (cam == null) return null;
            var ray = new Ray(cam.transform.position, cam.transform.forward);
            const float Reach = 40f;
            bool exact = Plugin.ExactAim.Value;
            Aim best = null, approx = null;
            float bestT = Reach, approxVol = float.MaxValue;
            foreach (var r in c.GetComponentsInChildren<Renderer>())
            {
                if (!r.enabled || r.forceRenderingOff || !r.gameObject.activeInHierarchy || Models.IsHidden(r)) continue;
                var ms = r.sharedMaterials;
                if (ms.Length == 0 || !Paintable(r, ms)) continue;
                float bt;
                if (!r.bounds.IntersectRay(ray, out bt) || bt > Reach) continue;
                Mesh mesh;
                if (exact && MeshOf(r, out mesh))
                {
                    float t; int sub;
                    if (HitMesh(mesh, r, ray, out t, out sub) && t < bestT)
                    {
                        int slot = Mathf.Min(sub, ms.Length - 1);
                        if (ms[slot] != null) { bestT = t; best = new Aim { r = r, slot = slot, m = ms[slot] }; }
                    }
                }
                else
                {
                    int slot = Array.FindIndex(ms, m => m != null);
                    if (slot < 0) continue;
                    var sz = r.bounds.size;
                    float vol = sz.x * sz.y * sz.z;
                    if (vol < approxVol) { approxVol = vol; approx = new Aim { r = r, slot = slot, m = ms[slot] }; }
                }
            }
            return best ?? approx;
        }

        // ---------- painting ----------

        /// A material's name without the " (Instance)" the game adds to its own copies.
        private static string MatKey(Material m)
        {
            string n = m.name;
            return n.EndsWith(" (Instance)", StringComparison.Ordinal) ? n.Substring(0, n.Length - 11) : n;
        }

        /// Key of one part: its path under the car (without the game's "(Clone)12" counters) and material slot.
        private static string PartKey(VehicleController c, Renderer r, int slot)
        {
            r = Models.BaseOf(r);       // a model's drawing object belongs to the part it hangs from
            var parts = new List<string>();
            for (var t = r.transform; t != null && t != c.transform; t = t.parent) parts.Add(Clean(t.name));
            parts.Reverse();
            return "@" + string.Join("/", parts.ToArray()) + "#" + slot;
        }

        private static string MainColorProp(Material m)
        {
            return m.HasProperty("_Color") ? "_Color" : m.HasProperty("_BaseColor") ? "_BaseColor" : null;
        }

        private static string MainTexProp(Material m)
        {
            foreach (var t in TexProps) if (m.HasProperty(t)) return t;
            return null;
        }

        /// The car's visible materials, for the part list.
        private void Gather(VehicleController c)
        {
            listMats.Clear();
            foreach (var r in c.GetComponentsInChildren<Renderer>(true))
            {
                if (!r.enabled || !r.gameObject.activeInHierarchy) continue;
                var ms = r.sharedMaterials;
                if (!Paintable(r, ms)) continue;
                foreach (var m in ms)
                {
                    if (m == null) continue;
                    string k = MatKey(m);
                    if (!listMats.ContainsKey(k)) listMats[k] = m;
                }
            }
            listNames.Clear();
            listNames.AddRange(listMats.Keys.OrderBy(n => n, StringComparer.OrdinalIgnoreCase));
        }

        /// Puts a look on one material slot of one renderer, as a property block.
        private void Paint(Renderer r, int slot, Material m, Style s, string owner, bool blinking)
        {
            Mpb.Clear();
            string mainTp = MainTexProp(m);
            if (blinking)
            {
                string mc = MainColorProp(m);
                if (mc != null) Mpb.SetColor(mc, ((int)(Now * 4f)) % 2 == 0 ? Color.magenta : Color.white);
                if (mainTp != null) Mpb.SetTexture(mainTp, Texture2D.whiteTexture);
                r.SetPropertyBlock(Mpb, slot);
                return;
            }

            foreach (var kv in s.colors) if (m.HasProperty(kv.Key)) Mpb.SetColor(kv.Key, kv.Value);
            foreach (var kv in s.floats) if (m.HasProperty(kv.Key)) Mpb.SetFloat(kv.Key, kv.Value);
            foreach (var kv in s.vecs) if (m.HasProperty(kv.Key)) Mpb.SetVector(kv.Key, kv.Value);

            Texture skinTex = (s.skin != null && Plugin.SkinsOn.Value) ? Skins.Load(s.skin) : null;
            string skinTp = s.skinProp ?? mainTp;
            if (skinTex != null && skinTp != null && skinTp != mainTp && m.HasProperty(skinTp)) Mpb.SetTexture(skinTp, skinTex);

            if (mainTp != null)
            {
                float op = Plugin.OpacityOn.Value ? s.opacity : (s.opacity <= 0.005f ? 0f : 1f);
                bool skinOnMain = skinTex != null && skinTp == mainTp;
                Texture t = skinOnMain ? skinTex : m.GetTexture(mainTp);
                if (op <= 0.005f) Mpb.SetTexture(mainTp, Texture2D.whiteTexture);
                else if (t != null && op < 0.995f) Mpb.SetTexture(mainTp, Fade.Get(owner, t, op));
                else if (skinOnMain) Mpb.SetTexture(mainTp, skinTex);
            }
            r.SetPropertyBlock(Mpb, slot);
        }

        /// Puts the car's paint on (or takes it off): each renderer slot gets the look stored for its part, else for its material.
        /// Without force, only slots whose look changed since the last pass are touched.
        private void Apply(VehicleController c, bool force)
        {
            int made = Models.Created;
            ApplyPass(c, force);
            // a model's drawing object was just made: it joins the car's renderers on a second pass (so it is painted at once)
            if (Models.Created != made && !reapplying)
            {
                reapplying = true;
                try { ApplyPass(c, force); } finally { reapplying = false; }
            }
        }

        private void ApplyPass(VehicleController c, bool force)
        {
            if (c == null) return;
            int id = c.GetInstanceID();
            CarState st;
            states.TryGetValue(id, out st);
            if (st != null && Plugin.ModelsOn.Value && Plugin.DecorOn.Value)
                Decor.Sync(c.transform, st.decor);
            else if (st != null)
                foreach (var d in st.decor)
                    if (d.go != null || d.twin != null) Decor.Remove(d);
            bool parts = st != null && st.mats.Keys.Any(k => k.Length > 0 && k[0] == '@');
            bool blinkOn = c == car && blinkUntil > Now;
            bool needPartKey = parts || (blinkOn && blinkKeys.Count > 0);
            bool anyModel = Plugin.ModelsOn.Value && st != null && st.mats.Values.Any(v => v.model != null);
            bool swapping = anyModel || Models.TrackedCount > 0;

            foreach (var r in c.GetComponentsInChildren<Renderer>(true))
            {
                var ms = r.sharedMaterials;
                if (!Paintable(r, ms)) continue;
                if (swapping && SwapModel(c, r, st, anyModel)) { ms = r.sharedMaterials; ClearApplied(r); }   // new mesh and materials: paint them afresh
                if (Models.IsHidden(r)) continue;       // the game's own renderer behind a model: nothing to paint
                for (int i = 0; i < ms.Length; i++)
                {
                    var m = ms[i];
                    if (m == null) continue;
                    string mk = MatKey(m);
                    string pk = needPartKey ? PartKey(c, r, i) : null;

                    Style s = null; string key = null;
                    if (st != null)
                    {
                        if (pk != null && st.mats.TryGetValue(pk, out s)) key = pk;
                        else if (st.mats.TryGetValue(mk, out s)) key = mk;
                        else s = null;
                    }

                    long ak = (long)r.GetInstanceID() * 32 + i;
                    int have;
                    applied.TryGetValue(ak, out have);

                    bool blinking = blinkOn && (blinkKeys.Count > 0 ? blinkKeys.Contains(pk) : mk == blinkMat);
                    if (blinking)
                    {
                        Paint(r, i, m, s ?? BlinkStyle, id + "|blink", true);
                        applied[ak] = -1;
                        continue;
                    }

                    if (s != null && s.opacity < 0.995f) Fade.Keep(id + "|" + key);
                    int want = s != null ? s.rev : 0;
                    if (!force && have == want) continue;
                    if (s == null)
                    {
                        if (have != 0) { r.SetPropertyBlock(null, i); applied.Remove(ak); }
                        continue;
                    }
                    Paint(r, i, m, s, id + "|" + key, false);
                    applied[ak] = want;
                }
            }
        }

        /// Model swap of one renderer: the model its part (slot 0 key) asks for, else the game's own mesh back.
        private static Models.Spec SpecOf(Style s)
        {
            return new Models.Spec { path = s.model, mbase = s.mbase, rx = s.mrx, ry = s.mry, rz = s.mrz, px = s.mpx, py = s.mpy, pz = s.mpz, size = s.mscale, fileScale = s.fileScale };
        }

        private static float Wrap(float a) { return ((a + 180f) % 360f + 360f) % 360f - 180f; }

        private bool SwapModel(VehicleController c, Renderer r, CarState st, bool anyModel)
        {
            if (Models.IsShadow(r)) return false;           // our own drawing object
            if (anyModel)
            {
                Style sm;
                if (st.mats.TryGetValue(PartKey(c, r, 0), out sm) && sm.model != null)
                    return Models.Ensure(r, SpecOf(sm));
            }
            return Models.Restore(r);
        }

        private void ClearApplied(Renderer r)
        {
            long id = (long)r.GetInstanceID() * 32;
            for (int i = 0; i < 32; i++) applied.Remove(id + i);
            r.SetPropertyBlock(null);
        }

        // ---------- the looks of the car being edited ----------

        private CarState StateOf(bool create)
        {
            if (car == null) return null;
            int id = car.GetInstanceID();
            CarState st;
            if (!states.TryGetValue(id, out st) && create)
            {
                st = new CarState { model = Model(car), key = Store.Es3Key(car.gameObject), pos = car.transform.position };
                states[id] = st;
                live[id] = car;
            }
            return st;
        }

        private Style Existing(string key)
        {
            var st = StateOf(false);
            Style s;
            return st != null && st.mats.TryGetValue(key, out s) ? s : null;
        }

        private Style Ensure(string key)
        {
            var st = StateOf(true);
            Style s;
            if (!st.mats.TryGetValue(key, out s)) { s = new Style(); st.mats[key] = s; }
            return s;
        }

        /// The key the window edits: this one part, or every part with the material.
        private string Key()
        {
            if (grpKind == 1) { var p = Primary(); if (p != null) return PartKey(car, p, focusSlot); }
            return (onlyPart && focusR != null) ? PartKey(car, focusR, focusSlot) : MatKey(focusMat);
        }

        // keeping, previewing and paying

        private const string DecorKey = "decor:";

        private void Commit(string key)
        {
            var st = StateOf(false);
            if (st == null) return;
            if (key == StanceKey) { st.savedStance = st.stance; dirty = true; return; }
            if (key.StartsWith(DecorKey, StringComparison.Ordinal))
            {
                int uid;
                if (!int.TryParse(key.Substring(DecorKey.Length), out uid)) return;
                var d = st.decor.Find(x => x.uid == uid);
                if (d != null) st.decorPaid[uid] = d.Copy(); else st.decorPaid.Remove(uid);
                dirty = true;
                return;
            }
            Style s;
            if (st.mats.TryGetValue(key, out s))
            {
                st.paid[key] = s.Copy();
                if (s.model != null) st.poses.Remember(key, SpecOf(s));
            }
            else st.paid.Remove(key);
            dirty = true;
        }

        private void Revert(string key)
        {
            var st = StateOf(false);
            if (st == null) return;
            if (key == StanceKey) { st.stance = st.savedStance; return; }
            if (key.StartsWith(DecorKey, StringComparison.Ordinal))
            {
                int uid;
                if (!int.TryParse(key.Substring(DecorKey.Length), out uid)) return;
                var d = st.decor.Find(x => x.uid == uid);
                DecorItem kept;
                if (st.decorPaid.TryGetValue(uid, out kept))
                {
                    if (d == null) { d = kept.Copy(); st.decor.Add(d); } else d.CopyFrom(kept);     // taken away: it comes back
                }
                else if (d != null) { Decor.Remove(d); st.decor.Remove(d); }                         // added: it goes
                return;
            }
            Style p;
            if (st.paid.TryGetValue(key, out p)) st.mats[key] = p.Copy(); else st.mats.Remove(key);
        }

        private void Touched(string key)
        {
            if (Plugin.CostOn.Value || Plugin.ApplyButton.Value) pending.Add(key); else Commit(key);
        }

        // ---------- window ----------

        private void Open(bool garageOnly = false)
        {
            if (garageOnly) car = null;
            car = FindCar();
            open = true;
            pending.Clear();
            status = "";
            focusR = null; focusMat = null; focusSlot = 0;
            fineRanges.Clear(); editing = null;
            stanceFront = stanceRear = true;
            menu = 0; menuScroll = Vector2.zero;
            decorSel = 0; decorFolder = null; decorScroll = Vector2.zero;
            sizeW = Theme.WinW; sizeH = Theme.WinH; resizing = false;
            if (car == null || garageOnly) return;
            Skins.Locate();
            if (Plugin.ModelsOn.Value) Models.Locate();
            if (Plugin.ModelsOn.Value) packPoses.ReadPacks(Models.Root, Model(car));
            if (Plugin.ShowPartList.Value) Gather(car);
            var a = Aimed(car);
            if (a != null) { focusR = a.r; focusSlot = a.slot; focusMat = a.m; }
            Focused();
            if (Plugin.Scanner.Value && focusR != null) Models.Probe(car, focusR, focusSlot);
            if (Plugin.FreezeView.Value) LockView();
            Wallet.LogVariables();
            Plugin.Log.LogInfo("CarRecolorizator: looking at '" + (focusMat != null ? MatKey(focusMat) : "nothing") + "', editing '" + car.name + "' (" + (Store.Es3Key(car.gameObject) ?? "no Easy Save id") + ")");
        }

        /// A part was picked: flash it and open the skin folder that fits.
        private void Focused()
        {
            blinkKeys.Clear(); blinkMat = null;
            skinFolder = null; skinScroll = Vector2.zero;
            modelFolder = null; modelScroll = Vector2.zero;
            modelHint = null;
            if (focusR != null && Plugin.ModelsOn.Value) modelHint = Models.CategoryOf(Models.BaseOf(focusR));
            BuildGroup();
            if (focusMat == null) return;
            if (grpKind == 1) RebuildBlink();
            else
            {
                if (onlyPart && focusR != null) blinkKeys.Add(PartKey(car, focusR, focusSlot)); else blinkMat = MatKey(focusMat);
                blinkUntil = Now + 2f; nextBlink = 0f;
            }

            var have = Existing(Key());
            string model = Model(car);
            foreach (var f in Skins.Folders())
                if ((have != null && have.skin != null && have.skin.StartsWith(f + "/", StringComparison.OrdinalIgnoreCase))
                    || ((have == null || have.skin == null) && (model.IndexOf(f, StringComparison.OrdinalIgnoreCase) >= 0 || f.IndexOf(model, StringComparison.OrdinalIgnoreCase) >= 0)))
                { skinFolder = f; break; }
        }

        private void Close()
        {
            LeaveGarage();
            editing = null;
            open = false;
            foreach (var p in pending.ToList()) Revert(p);       // unpaid previews are undone
            if (pending.Count > 0) Apply(car, true);
            pending.Clear();
            UnlockView();
            resizing = false;
            Theme.Persist();
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
            SaveAll("close");
        }

        // ---------- view lock ----------
        // While the window is open the camera (and what it hangs from, up to the car) keeps the rotation it had,
        // so moving the mouse over the window doesn't turn the view.

        private readonly List<Transform> lockT = new List<Transform>();
        private readonly List<Quaternion> lockQ = new List<Quaternion>();

        private void LockView()
        {
            lockT.Clear(); lockQ.Clear();
            var cam = Camera.main;
            if (cam == null) return;
            for (var t = cam.transform; t != null && t.GetComponent<VehicleController>() == null; t = t.parent)
            {
                lockT.Add(t); lockQ.Add(t.localRotation);
            }
            if (viewLocked) return;
            viewLocked = true;
            Camera.onPreCull += OnPreCullLock;
        }

        private void UnlockView()
        {
            if (!viewLocked) return;
            viewLocked = false;
            Camera.onPreCull -= OnPreCullLock;
            lockT.Clear(); lockQ.Clear();
        }

        private void HoldView()
        {
            if (!viewLocked) return;
            for (int i = 0; i < lockT.Count; i++)
                if (lockT[i] != null) lockT[i].localRotation = lockQ[i];
        }

        private void LateUpdate()
        {
            UpdateStance();
            HoldView();
            if (Plugin.ModelsOn.Value) EnforceModels();
        }

        /// The game puts its own mesh back on a part after loads and refits (and takes a wheel off a hinge): Models corrects
        /// exactly those parts, nothing else. Cheap: a few reference comparisons per swapped part.
        private void EnforceModels()
        {
            if (Models.TrackedCount == 0 || !Models.Refresh()) return;
            if (++enforceHits == 60) Plugin.Log.LogWarning("CarRecolorizator: the game keeps changing swapped parts; if this repeats, tell the author which part.");
            foreach (var r in Models.Changed) if (r != null) ClearApplied(r);
            Models.Changed.Clear();
            foreach (var c in live.Values.ToList()) Apply(c, false);       // paint what changed
        }

        private void OnPreCullLock(Camera cam) { if (cam == Camera.main) HoldView(); }

        // ---------- GUI ----------
        // Anything that decides which controls are drawn is read once at the top of Draw or changed after the last
        // control, so the window has the same layout in every pass of one frame.

        private void OnGUI()
        {
            if (!open) return;
            var prev = GUI.skin;
            try
            {
                GUI.skin = Theme.Skin(prev);
                numberIndex = 0;

                // dragging the bottom right corner: the size follows the mouse (read once per frame, in the layout pass)
                if (resizing)
                {
                    if (!Input.GetMouseButton(0)) EndResize();
                    else if (Event.current.type == EventType.Layout)
                    {
                        sizeW = Event.current.mousePosition.x - win.x + grabOff.x;
                        sizeH = Event.current.mousePosition.y - win.y + grabOff.y;
                    }
                }
                sizeW = Mathf.Clamp(sizeW, 380f, Mathf.Max(380f, Screen.width - 20f));
                sizeH = Mathf.Clamp(sizeH, 300f, Mathf.Max(300f, Screen.height - 20f));

                win = GUILayout.Window(77311, win, Draw, inGarage ? "SUKA   /   Virtual garage" : "SUKA Paint  (" + Plugin.Hotkey.Value + ")", GUILayout.Width(sizeW), GUILayout.Height(sizeH));

                // keep the title bar within reach
                win.x = Mathf.Clamp(win.x, 0f, Mathf.Max(0f, Screen.width - 100f));
                win.y = Mathf.Clamp(win.y, 0f, Mathf.Max(0f, Screen.height - 40f));
            }
            finally { GUI.skin = prev; }
        }

        private void EndResize()
        {
            resizing = false;
            Theme.WinW = Mathf.RoundToInt(sizeW);
            Theme.WinH = Mathf.RoundToInt(sizeH);
        }

        /// Fixed widths grow with the text size.
        private static float U(float w) { return Mathf.Round(w * Theme.Scale); }

        /// The end of the window: room for the resize corner, the corner itself, then the drag handle for the whole window.
        private void FrameEnd()
        {
            GUILayout.Space(6);
            var e = Event.current;
            var grip = new Rect(sizeW - 22f, sizeH - 22f, 20f, 20f);
            var old = GUI.color;
            GUI.color = new Color(Theme.Text.r, Theme.Text.g, Theme.Text.b, 0.6f);
            for (int row = 0; row < 3; row++)
                for (int col = 0; col + row < 3; col++)
                    GUI.DrawTexture(new Rect(grip.xMax - 5f - col * 5f, grip.yMax - 5f - row * 5f, 2f, 2f), Texture2D.whiteTexture);
            GUI.color = old;
            if (e.type == EventType.MouseDown && e.button == 0 && grip.Contains(e.mousePosition))
            {
                resizing = true;
                grabOff = new Vector2(sizeW - e.mousePosition.x, sizeH - e.mousePosition.y);
                e.Use();
            }
            GUI.DragWindow();
        }

        private static float Slider(string label, float v, float min, float max, string fmt, float labelWidth = 60f)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, GUILayout.Width(U(labelWidth)));
            bool bounded = label == "Texture" || label == "Red" || label == "Green" || label == "Blue";
            if (label == "Size") v = Number(v, min, max, fmt, 1f, 1000000f);
            else if (bounded) v = Number(v, min, max, fmt, min, max);
            else v = Number(v, min, max, fmt);
            GUILayout.EndHorizontal();
            return v;
        }

        private static bool Same(Color a, Color b)
        {
            return Mathf.Abs(a.r - b.r) < 1e-4f && Mathf.Abs(a.g - b.g) < 1e-4f && Mathf.Abs(a.b - b.b) < 1e-4f;
        }

        private bool EditColor(Material m, string key, string prop, string label, bool setsFlat)
        {
            var s = Existing(key);
            Color o;
            Color cur = s != null && s.colors.TryGetValue(prop, out o) ? o : m.GetColor(prop);

            GUILayout.BeginHorizontal();
            GUILayout.Label(label);
            var rect = GUILayoutUtility.GetRect(80, 18, GUILayout.Width(80));
            var old = GUI.color;
            GUI.color = new Color(cur.r, cur.g, cur.b, 1f);
            GUI.DrawTexture(rect, Texture2D.whiteTexture, ScaleMode.StretchToFill);
            GUI.color = old;
            GUILayout.EndHorizontal();
            float r = Slider("Red", cur.r * 255f, 0, 255, "0");
            float g = Slider("Green", cur.g * 255f, 0, 255, "0");
            float b = Slider("Blue", cur.b * 255f, 0, 255, "0");
            var nc = new Color(r / 255f, g / 255f, b / 255f, cur.a);
            if (Same(nc, cur)) return false;

            var e = Ensure(key);
            e.colors[prop] = nc;
            if (setsFlat && !e.touched) { e.opacity = 0f; e.touched = true; }   // a colour on top of a texture is muddy: start flat, the Texture slider brings it back
            e.Bump();
            return true;
        }

        private bool EditFloat(Material m, string key, string prop, string label, float min, float max)
        {
            var s = Existing(key);
            float o;
            float cur = s != null && s.floats.TryGetValue(prop, out o) ? o : m.GetFloat(prop);
            float nv = Slider(label, cur, min, max, "0.00", 130f);
            if (Mathf.Approximately(nv, cur)) return false;
            var e = Ensure(key);
            e.floats[prop] = nv;
            e.touched = true;
            e.Bump();
            return true;
        }

        private void Draw(int _)
        {
            if (inGarage) { DrawGarage(); FrameEnd(); return; }
            if (car == null)
            {
                if (Plugin.GarageOn.Value && GUILayout.Button("Virtual garage")) EnterGarage(false);
                GUILayout.Label("No car found nearby. Get in or next to one and reopen.");
                if (GUILayout.Button("Close")) Close();
                FrameEnd();
                return;
            }

            GUILayout.Label("Car: " + car.name + "   [" + (Store.Es3Key(car.gameObject) ?? "position only") + "]");

            string key = focusMat != null ? Key() : null;
            var cur0 = key != null ? Existing(key) : null;
            bool hasSkin = cur0 != null && cur0.skin != null;
            Material pickMat = null;
            bool newOnlyPart = onlyPart;
            int newMenu = menu;

            if (focusMat != null && menu != 3 && menu != 4 && menu != 5)
                GUILayout.Label("Part: " + MatKey(focusMat) + (modelHint != null ? "   (" + modelHint + ")" : "") + "   [" + (focusMat.shader != null ? focusMat.shader.name : "?") + "]");
            if (menu != 0 && GUILayout.Button("<  Back")) newMenu = 0;

            // everything between here and the buttons at the bottom scrolls, so the window never outgrows the screen
            menuScroll = GUILayout.BeginScrollView(menuScroll, GUILayout.ExpandHeight(true));
            if (menu == 0)
            {
                if (Plugin.ShowPartList.Value) pickMat = DrawList();
                if (focusMat == null)
                {
                    GUILayout.Label(Plugin.ShowPartList.Value ? "Pick a part from the list." : "No part of the car was in view.");
                    if (!Plugin.ShowPartList.Value) GUILayout.Label("Close this, aim the crosshair at a part and press " + Plugin.Hotkey.Value + " again.");
                }
                else
                {
                    bool canModel = Plugin.ModelsOn.Value && focusR != null && Models.CanTake(Models.BaseOf(focusR));
                    if (GUILayout.Button("Change paint")) newMenu = 1;
                    if (canModel && GUILayout.Button("Change model")) newMenu = 2;
                }
                if (GUILayout.Button("Stance")) newMenu = 5;
                if (Plugin.GarageOn.Value && GUILayout.Button("Virtual garage")) EnterGarage(false);
                if (Plugin.DecorOn.Value && Plugin.ModelsOn.Value)
                {
                    GUILayout.Space(4);
                    if (GUILayout.Button("Car decoration")) newMenu = 3;
                }
                GUILayout.Space(4);
                if (GUILayout.Button("Appearance")) newMenu = 4;
            }
            else if (menu == 1 && focusMat != null)
            {
                DrawGroup();
                if (grpKind == 1 && Primary() == null) GUILayout.Label("Tick at least one wheel.");
                else
                {
                    if (focusR != null && grpKind != 1) newOnlyPart = GUILayout.Toggle(onlyPart, "Only this part (not everything with the same texture)");

                    var s0 = Existing(key);
                    int rev0 = s0 != null ? s0.rev : 0;
                    bool changed = false;
                    string mc = MainColorProp(focusMat);
                    if (mc != null) changed |= EditColor(focusMat, key, mc, "Colour", true);
                    else GUILayout.Label("(this shader has no colour property)");

                    var sNow = Existing(key);
                    float op = sNow != null ? sNow.opacity : 1f;
                    float nop = Slider("Texture", op * 100f, 0f, 100f, "0") / 100f;
                    if (!Mathf.Approximately(nop, op)) { var e = Ensure(key); e.opacity = nop; e.touched = true; e.Bump(); changed = true; }

                    if (Plugin.SkinsOn.Value) DrawSkins(key, hasSkin);
                    if (Plugin.Experimental.Value) changed |= DrawExperimental(focusMat, key, hasSkin);

                    var s1 = Existing(key);
                    bool spread = grpKind == 1 && (s1 != null ? s1.rev : 0) != rev0;
                    if (spread) PropagatePaint(key);            // the ticked wheels get the same paint
                    if (changed) { Touched(key); status = ""; }
                    if (changed || spread) Apply(car, true);

                    DrawCost(PaintKeys(key), "paint");

                    if (GUILayout.Button("Reset this part's paint"))
                    {
                        var st = StateOf(false);
                        foreach (var k in PaintKeys(key))
                        {
                            if (st != null) ResetPaintKey(st, k);
                            pending.Remove(k);
                        }
                        Apply(car, true);
                        dirty = true;
                    }
                }
            }
            else if (menu == 2 && Plugin.ModelsOn.Value && focusR != null) DrawModels();
            else if (menu == 3 && Plugin.ModelsOn.Value && Plugin.DecorOn.Value) DrawDecor();
            else if (menu == 4) DrawAppearance();
            else if (menu == 5) DrawStance();
            GUILayout.EndScrollView();

            GUILayout.Label(status);

            // keeping and undoing: Apply changes keeps the previews, Cancel changes undoes them (with Cost on, paying keeps them)
            bool confirm = Plugin.ApplyButton.Value && !Plugin.CostOn.Value;
            if (confirm || Plugin.CostOn.Value)
            {
                GUILayout.BeginHorizontal();
                GUI.enabled = pending.Count > 0;
                if (confirm && GUILayout.Button("Apply changes"))
                {
                    foreach (var p in pending.ToList()) Commit(p);
                    pending.Clear();
                    status = "Changes kept.";
                }
                if (GUILayout.Button("Cancel changes"))
                {
                    foreach (var p in pending.ToList()) Revert(p);
                    pending.Clear();
                    Apply(car, true);
                    status = "Changes undone.";
                }
                GUI.enabled = true;
                GUILayout.EndHorizontal();
                GUILayout.Label(pending.Count > 0 ? (confirm ? "Changes not applied yet are undone when you close." : "Changes not paid for are undone when you close.") : "");
            }

            bool freeze = GUILayout.Toggle(Plugin.FreezeView.Value, "Freeze the camera while this window is open");
            if (freeze != Plugin.FreezeView.Value) pendingFreeze = freeze ? 1 : 0;

            GUILayout.BeginHorizontal();
            if (GUILayout.Button(Plugin.ModelsOn.Value ? "Reset whole car" : "Reset all paint"))
            {
                var st = StateOf(false);
                if (st != null)
                {
                    if (Plugin.ModelsOn.Value) { st.stance = st.savedStance = default; st.mats.Clear(); st.paid.Clear(); st.poses = new Placements(); }
                    else { st.stance = st.savedStance; foreach (string k in st.mats.Keys.Union(st.paid.Keys).ToArray()) ResetPaintKey(st, k); }
                    if (Plugin.ModelsOn.Value && Plugin.DecorOn.Value)
                    {
                        foreach (var d in st.decor) Decor.Remove(d);
                        st.decor.Clear();
                        st.decorPaid.Clear();
                    }
                }
                pending.Clear();
                Apply(car, true);
                dirty = true;
            }
            if (GUILayout.Button("Close")) Close();
            GUILayout.EndHorizontal();
            FrameEnd();

            // changes that alter the layout, now that every control is drawn
            if (open && ((menu == 1 && focusMat == null) || (menu == 2 && focusR == null))) newMenu = 0;
            if (open && newMenu != menu) { ResetNumbers(); menu = newMenu; menuScroll = Vector2.zero; if (grpKind != 0) RebuildBlink(); }
            if (open && grpDirty) { grpDirty = false; RebuildBlink(); }
            if (open && pendingFreeze >= 0)
            {
                bool on = pendingFreeze == 1;
                pendingFreeze = -1;
                Plugin.FreezeView.Value = on;
                if (on) LockView(); else UnlockView();      // freezing again keeps the view as it is now
            }
            if (open && newOnlyPart != onlyPart) { onlyPart = newOnlyPart; Focused(); }
            if (open && pickMat != null) { focusMat = pickMat; focusR = null; Focused(); }
        }

        private Material DrawList()
        {
            GUILayout.Label("All materials of this car:");
            listScroll = GUILayout.BeginScrollView(listScroll, ListHeight());
            Material pick = null;
            var st = StateOf(false);
            string cur = focusMat != null ? MatKey(focusMat) : null;
            foreach (var n in listNames)
            {
                bool styled = st != null && st.mats.ContainsKey(n);
                bool sel = n == cur;
                if (GUILayout.Toggle(sel, (styled ? "\u25CF " : "") + n, "Button") && !sel) pick = listMats[n];
            }
            GUILayout.EndScrollView();
            return pick;
        }

        private void DrawSkins(string key, bool hasSkin)
        {
            GUILayout.Label("Skins");
            string openFolder = null, pick = null;
            bool back = false, remove = false;
            var cur = Existing(key);

            if (Skins.Root == null)
            {
                GUILayout.Label("carskins not found");
            }
            else if (skinFolder == null)
            {
                skinScroll = GUILayout.BeginScrollView(skinScroll, ListHeight());
                foreach (var f in Skins.Folders()) if (GUILayout.Button(f)) openFolder = f;
                GUILayout.EndScrollView();
            }
            else
            {
                if (GUILayout.Button("< " + skinFolder)) back = true;
                skinScroll = GUILayout.BeginScrollView(skinScroll, ListHeight());
                foreach (var t in Skins.Textures(skinFolder))
                {
                    string label = (cur != null && cur.skin == t ? "\u25CF " : "") + t.Substring(skinFolder.Length + 1);
                    if (GUILayout.Button(label)) pick = t;
                }
                GUILayout.EndScrollView();
            }

            if (Plugin.WebOn.Value)
            {
                string clip = GUIUtility.systemCopyBuffer;
                bool isLink = Skins.IsUrl(clip);
                GUI.enabled = isLink;
                if (GUILayout.Button(isLink ? "Use the image link from the clipboard" : "Copy an image link, then press here")) pick = clip.Trim();
                GUI.enabled = true;
            }

            GUI.enabled = hasSkin;
            if (GUILayout.Button("Remove skin")) remove = true;
            GUI.enabled = true;

            if (openFolder != null) { skinFolder = openFolder; skinScroll = Vector2.zero; }
            if (back) { skinFolder = null; skinScroll = Vector2.zero; }
            if (pick != null)
            {
                ResetNumbers();
                var e = Ensure(key);
                e.skin = pick; e.opacity = 1f; e.touched = true; e.colors.Clear(); e.Bump();   // a skin starts clean: no tint, full texture
                Apply(car, true); Touched(key); status = Skins.IsUrl(pick) && Skins.Load(pick) == null ? "Downloading the image..." : "";
            }
            if (remove && cur != null) { cur.skin = null; cur.skinProp = null; cur.Bump(); Apply(car, true); Touched(key); }
        }

        /// Every colour and number property of the material's shader, plus tiling. Returns whether anything changed.
        private bool DrawExperimental(Material m, string key, bool hasSkin)
        {
            bool changed = false;
            GUILayout.Label("Experimental: shader properties");
            expScroll = GUILayout.BeginScrollView(expScroll, GUILayout.Height(190));

            string mainTp = MainTexProp(m);
            var props = PropsOf(m);

            if (mainTp != null)
            {
                string stp = mainTp + "_ST";
                var cur = Existing(key);
                Vector4 v = default(Vector4);
                if (cur == null || !cur.vecs.TryGetValue(stp, out v))
                {
                    var sc = m.GetTextureScale(mainTp); var of = m.GetTextureOffset(mainTp);
                    v = new Vector4(sc.x, sc.y, of.x, of.y);
                }
                var n = v;
                n.x = Slider("Tiling X", v.x, 0.05f, 10f, "0.00", 130f);
                n.y = Slider("Tiling Y", v.y, 0.05f, 10f, "0.00", 130f);
                n.z = Slider("Offset X", v.z, -1f, 1f, "0.00", 130f);
                n.w = Slider("Offset Y", v.w, -1f, 1f, "0.00", 130f);
                if (n != v) { var e = Ensure(key); e.vecs[stp] = n; e.touched = true; e.Bump(); changed = true; }
            }

            var texProps = props.Where(p => p.kind == 4 && m.HasProperty(p.name)).Select(p => p.name).ToList();
            if (hasSkin && texProps.Count > 1)
            {
                var cur2 = Existing(key);
                string at = cur2 != null && cur2.skinProp != null ? cur2.skinProp : mainTp;
                if (GUILayout.Button("Skin goes on: " + at + "  (click for the next texture)"))
                {
                    int next = (texProps.IndexOf(at) + 1) % texProps.Count;
                    var e = Ensure(key);
                    e.skinProp = texProps[next] == mainTp ? null : texProps[next];
                    e.Bump();
                    changed = true;
                }
            }

            string mc = MainColorProp(m);
            foreach (var p in props)
            {
                if (p.kind == 4 || p.name == mc || !m.HasProperty(p.name)) continue;
                if (p.kind == 0) changed |= EditColor(m, key, p.name, p.label, false);
                else if (p.kind == 3) changed |= EditFloat(m, key, p.name, p.label, p.min, p.max);
                else
                {
                    float v0 = m.GetFloat(p.name);
                    changed |= EditFloat(m, key, p.name, p.label, Mathf.Min(0f, v0), Mathf.Max(1f, v0 * 3f));
                }
            }
            GUILayout.EndScrollView();
            return changed;
        }

        private static readonly Dictionary<Shader, List<Prop>> PropCache = new Dictionary<Shader, List<Prop>>();

        /// The colour, number and texture properties of a material's shader (read by reflection: older Unity versions lack the API).
        private static List<Prop> PropsOf(Material m)
        {
            var sh = m.shader;
            if (sh == null) return new List<Prop>();
            List<Prop> list;
            if (PropCache.TryGetValue(sh, out list)) return list;
            list = new List<Prop>();
            try
            {
                var t = typeof(Shader);
                var count = t.GetMethod("GetPropertyCount", Type.EmptyTypes);
                if (count != null)
                {
                    var one = new[] { typeof(int) };
                    var name = t.GetMethod("GetPropertyName", one);
                    var type = t.GetMethod("GetPropertyType", one);
                    var range = t.GetMethod("GetPropertyRangeLimits", one);
                    var desc = t.GetMethod("GetPropertyDescription", one);
                    var flags = t.GetMethod("GetPropertyFlags", one);
                    int n = (int)count.Invoke(sh, null);
                    for (int i = 0; i < n; i++)
                    {
                        var arg = new object[] { i };
                        string pn = (string)name.Invoke(sh, arg);
                        int k = Convert.ToInt32(type.Invoke(sh, arg));        // 0 colour, 1 vector, 2 float, 3 range, 4 texture
                        if (k != 0 && k != 2 && k != 3 && k != 4) continue;
                        if (flags != null && (Convert.ToInt32(flags.Invoke(sh, arg)) & 1) != 0) continue;   // HideInInspector
                        string label = desc != null ? (string)desc.Invoke(sh, arg) : pn;
                        var p = new Prop { name = pn, kind = k, label = label == pn ? pn : label + " (" + pn + ")" };
                        if (k == 3 && range != null) { var v = (Vector2)range.Invoke(sh, arg); p.min = v.x; p.max = v.y; }
                        list.Add(p);
                    }
                }
            }
            catch (Exception e) { Plugin.Log.LogWarning("CarRecolorizator: shader property listing failed: " + e.Message); }

            if (list.Count == 0)
            {
                foreach (var n in new[] { "_Color", "_BaseColor", "_EmissionColor", "_SpecColor" })
                    list.Add(new Prop { name = n, label = n, kind = 0 });
                foreach (var n in new[] { "_Glossiness", "_Smoothness", "_Metallic", "_BumpScale", "_OcclusionStrength", "_Cutoff", "_Parallax" })
                    list.Add(new Prop { name = n, label = n, kind = 3, min = 0, max = 1 });
                foreach (var n in new[] { "_MainTex", "_BumpMap", "_OcclusionMap", "_MetallicGlossMap", "_EmissionMap" })
                    list.Add(new Prop { name = n, label = n, kind = 4 });
            }
            PropCache[sh] = list;
            return list;
        }

        private static bool Blank(Style s)
        {
            return s.model == null && s.skin == null && s.colors.Count == 0 && s.floats.Count == 0 && s.vecs.Count == 0 && s.opacity >= 0.995f;
        }

        private static float TurnRow(string label, float v)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, GUILayout.Width(U(52)));
            v = Number(v, -180f, 180f, "0.##", step: 1f);
            if (GUILayout.Button("-90", GUILayout.Width(U(36)))) v = Wrap(v - 90f);
            if (GUILayout.Button("+90", GUILayout.Width(U(36)))) v = Wrap(v + 90f);
            GUILayout.EndHorizontal();
            return v;
        }

        private static float MoveRow(string label, float v, float range = 0.5f, float step = 0.005f)
        {
            
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, GUILayout.Width(U(52)));
            float cm = Number(v * 100f, -range * 100f, range * 100f, "0.###", step: step * 100f);
            if (cm != v * 100f) v = cm / 100f;
            GUILayout.EndHorizontal();
            return v;
        }

        // ---------- which parts an edit goes to ----------

        private static string WheelLabel(Renderer r)
        {
            string n = r.transform.parent != null ? r.transform.parent.name : r.name;
            int i = n.LastIndexOf('_');
            return i >= 0 && i < n.Length - 1 ? n.Substring(i + 1) : n;
        }

        private Renderer Primary()
        {
            foreach (var r in grp) if (r != null && grpOn.Contains(r.GetInstanceID())) return r;
            return null;
        }

        /// Run when a part is picked: a wheel brings its three sisters (all ticked).
        private void BuildGroup()
        {
            grp.Clear(); grpOn.Clear();
            grpKind = 0;
            var b = focusR != null ? Models.BaseOf(focusR) : null;
            if (b == null || car == null) return;
            b = Models.WheelTarget(b, car.transform);
            if (Models.IsHubRenderer(b))
            {
                if (Plugin.ModelsOn.Value) modelHint = "wheels";
                focusR = b;
                foreach (var r in car.GetComponentsInChildren<Renderer>(true))
                    if (Models.IsHubRenderer(r) && r.GetComponentInParent<VehicleController>() == car) grp.Add(r);
                grp.Sort((x, y) => string.CompareOrdinal(x.transform.parent != null ? x.transform.parent.name : "", y.transform.parent != null ? y.transform.parent.name : ""));
                grpKind = 1;
            }
            else grp.Add(b);
            foreach (var r in grp) grpOn.Add(r.GetInstanceID());
        }

        /// Flashes the parts an edit now goes to.
        private void RebuildBlink()
        {
            blinkKeys.Clear(); blinkMat = null;
            int slot = menu == 2 ? 0 : focusSlot;
            foreach (var r in grp) if (r != null && grpOn.Contains(r.GetInstanceID())) blinkKeys.Add(PartKey(car, r, slot));
            if (blinkKeys.Count > 0) { blinkUntil = Now + 1.2f; nextBlink = 0f; }
        }

        private void DrawGroup()
        {
            if (grpKind != 1) return;
            GUILayout.Label("Wheels to edit");
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("All wheels"))
            {
                foreach (var r in grp) if (r != null) grpOn.Add(r.GetInstanceID());
                grpDirty = true;
            }
            if (GUILayout.Button("Aimed wheel only") && focusR != null)
            {
                grpOn.Clear(); grpOn.Add(focusR.GetInstanceID()); grpDirty = true;
            }
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            foreach (var r in grp)
            {
                if (r == null) continue;
                int id = r.GetInstanceID();
                bool on = grpOn.Contains(id);
                bool now = GUILayout.Toggle(on, WheelLabel(r), GUILayout.Width(U(62)));
                if (now != on) { if (now) grpOn.Add(id); else grpOn.Remove(id); grpDirty = true; }
            }
            GUILayout.EndHorizontal();
        }

        private List<string> PaintKeys(string key)
        {
            var keys = new List<string>();
            if (grpKind == 1) { foreach (var r in grp) if (r != null && grpOn.Contains(r.GetInstanceID())) keys.Add(PartKey(car, r, focusSlot)); }
            else keys.Add(key);
            return keys;
        }

        private List<string> ModelKeys()
        {
            var keys = new List<string>();
            foreach (var r in grp) if (r != null && grpOn.Contains(r.GetInstanceID())) keys.Add(PartKey(car, r, 0));
            return keys;
        }

        /// The primary wheel's paint goes to the other ticked wheels (their model settings stay their own).
        private void PropagatePaint(string primaryKey)
        {
            var src = Existing(primaryKey);
            if (src == null) return;
            var prim = Primary();
            foreach (var r in grp)
            {
                if (r == null || r == prim || !grpOn.Contains(r.GetInstanceID())) continue;
                string k = PartKey(car, r, focusSlot);
                var d = Ensure(k);
                d.PaintFrom(src); d.Bump();
                Touched(k);
            }
        }

        /// Clears a part's paint but keeps its model settings.
        private static void ResetPaintKey(CarState st, string k)
        {
            Style s;
            if (st.mats.TryGetValue(k, out s)) { if (s.model != null) { s.PaintFrom(new Style()); s.Bump(); } else st.mats.Remove(k); }
            if (st.paid.TryGetValue(k, out s)) { if (s.model != null) { s.PaintFrom(new Style()); s.Bump(); } else st.paid.Remove(k); }
        }

        /// Changes the model settings of every ticked part.
        private void EditTargets(Action<Style, Renderer> change)
        {
            var st = StateOf(true);
            foreach (var r in grp)
            {
                if (r == null || !grpOn.Contains(r.GetInstanceID())) continue;
                string k = PartKey(car, r, 0);
                var e = Ensure(k);
                change(e, r);
                e.touched = true; e.Bump();
                if (Blank(e)) st.mats.Remove(k);
                Touched(k);
            }
        }

        /// Puts the current settings on the ticked parts without a pass over the whole car (while a slider moves).
        private void ReensureTargets()
        {
            foreach (var r in grp)
            {
                if (r == null || !grpOn.Contains(r.GetInstanceID())) continue;
                var s = Existing(PartKey(car, r, 0));
                if (s != null && s.model != null) Models.Ensure(r, SpecOf(s)); else Models.Restore(r);
            }
        }

        // ---------- the model page ----------

        private void DrawModels()
        {
            var baseR = Models.BaseOf(focusR);
            if (!Models.CanTake(baseR)) { GUILayout.Label("This part is not a plain mesh: it can't take a model."); return; }
            if (Models.Root == null) { GUILayout.Label("The carmodels folder could not be made next to the dll."); return; }

            DrawGroup();
            var prim = Primary();
            if (prim == null) { GUILayout.Label("Tick at least one wheel."); return; }

            string mk = PartKey(car, prim, 0);
            var cur = Existing(mk);
            bool hasGlb = cur != null && cur.model != null;
            string openFolder = null, pick = null;
            bool back = false, removeModel = false, reset = false;

            string orig = Models.Original(prim);
            GUILayout.Label("Game mesh: " + (orig.Length > 0 ? orig : "?") + (modelHint != null ? "     folder: " + modelHint : ""));
            if (hasGlb) GUILayout.Label("Now: " + cur.model);

            if (modelFolder == null)
            {
                modelScroll = GUILayout.BeginScrollView(modelScroll, ListHeight());
                var fl = Models.Folders();
                if (fl.Count == 0) GUILayout.Label("No folders in carmodels yet.");
                foreach (var f in fl) if (GUILayout.Button(f == modelHint ? f + "   (suggested)" : f)) openFolder = f;
                GUILayout.EndScrollView();
            }
            else
            {
                if (GUILayout.Button("<  " + modelFolder)) back = true;
                modelScroll = GUILayout.BeginScrollView(modelScroll, ListHeight());
                var files = Models.Files(modelFolder);
                if (files.Count == 0) GUILayout.Label("No .glb files in this folder yet.");
                foreach (var t in files)
                {
                    string label = (hasGlb && cur.model == t ? "\u25CF " : "") + t.Substring(modelFolder.Length + 1);
                    if (GUILayout.Button(label)) pick = t;
                }
                GUILayout.EndScrollView();
            }

            // turning, moving and sizing only make sense once there is a model on the part
            float rx = 0, ry = 0, rz = 0, px = 0, py = 0, pz = 0, size = 1f;
            if (hasGlb) { rx = cur.mrx; ry = cur.mry; rz = cur.mrz; px = cur.mpx; py = cur.mpy; pz = cur.mpz; size = cur.mscale; }
            bool fileScale = hasGlb && cur.fileScale;
            float nrx = rx, nry = ry, nrz = rz, npx = px, npy = py, npz = pz, nsize = size;
            if (hasGlb)
            {
                GUILayout.Space(4);
                GUILayout.Label("Turn (degrees)");
                nrx = TurnRow("X", rx); nry = TurnRow("Y", ry); nrz = TurnRow("Z", rz);
                GUILayout.Label("Move in cm (the part's own axes)");
                npx = MoveRow("X", px); npy = MoveRow("Y", py); npz = MoveRow("Z", pz);
                if (modelHint == "exhausts" || grpKind == 1 || fileScale)
                    fileScale = GUILayout.Toggle(fileScale, "Use GLB size (skip stock fit)");
                nsize = Slider("Size", size * 100f, 25f, 250f, "0.##", 52f) / 100f;
                GUI.enabled = cur.HasMove;
                if (GUILayout.Button("Reset turn, move and size")) reset = true;
                GUI.enabled = true;
            }
            GUI.enabled = hasGlb;
            if (GUILayout.Button("Remove model")) removeModel = true;
            GUI.enabled = true;
            DrawCost(ModelKeys(), "model");
            if (GUILayout.Button("Export saved placements for this car"))
            {
                var history = StateOf(false)?.poses;
                if (pending.Count != 0) status = "Apply or pay for your changes before exporting.";
                else if (history == null || history.Count == 0) status = "No saved placements on this car.";
                else try { status = "Exported to carmodels/" + history.Export(Models.Root, Model(car)); }
                catch (Exception ex) { status = "Export failed: " + ex.Message; }
            }

            // changes that alter the layout or the car, now that every control is drawn
            if (openFolder != null) { modelFolder = openFolder; modelScroll = Vector2.zero; }
            if (back) { modelFolder = null; modelScroll = Vector2.zero; }
            if (pick != null)
            {
                ResetNumbers();
                string flip = (Plugin.ModelFlip.Value ?? "").ToUpperInvariant();
                EditTargets((e, r) =>
                {
                    e.model = pick;
                    e.fileScale = modelHint == "exhausts" || grpKind == 1;
                    string o = Models.Original(r);
                    if (o.Length > 0) e.mbase = o;
                    e.mscale = 1f; e.mpx = e.mpy = e.mpz = 0f;
                    e.mrx = flip.IndexOf('X') >= 0 ? 180f : 0f;
                    e.mry = flip.IndexOf('Y') >= 0 ? 180f : 0f;
                    e.mrz = flip.IndexOf('Z') >= 0 ? 180f : 0f;
                    var part = PartKey(car, r, 0);
                    if (StateOf(true).poses.Lookup(part, pick, out var saved) || packPoses.Lookup(part, pick, out saved))
                    {
                        e.mscale = saved.size; e.fileScale = saved.fileScale;
                        e.mrx = saved.rx; e.mry = saved.ry; e.mrz = saved.rz;
                        e.mpx = saved.px; e.mpy = saved.py; e.mpz = saved.pz;
                    }
                });
                Apply(car, true);
                status = "";
            }
            else if (removeModel && hasGlb)
            {
                EditTargets((e, r) => { e.model = null; e.fileScale = false; e.mrx = e.mry = e.mrz = 0f; e.mpx = e.mpy = e.mpz = 0f; e.mscale = 1f; });
                Apply(car, true);
            }
            else if (reset && hasGlb)
            {
                EditTargets((e, r) => { if (e.model == null) return; e.mrx = e.mry = e.mrz = 0f; e.mpx = e.mpy = e.mpz = 0f; e.mscale = 1f; });
                ReensureTargets();
            }
            else if (hasGlb && (fileScale != cur.fileScale || nrx != rx || nry != ry || nrz != rz || npx != px || npy != py || npz != pz || !Mathf.Approximately(nsize, size)))
            {
                EditTargets((e, r) =>
                {
                    if (e.model == null) return;        // a ticked wheel without a model keeps none
                    e.fileScale = fileScale; e.mrx = nrx; e.mry = nry; e.mrz = nrz; e.mscale = nsize; e.mpx = npx; e.mpy = npy; e.mpz = npz;
                });
                ReensureTargets();      // only the ticked parts: no pass over the whole car while a slider moves
            }
        }

        // ---------- the decoration page ----------

        private void DrawDecor()
        {
            if (Models.Root == null) { GUILayout.Label("The carmodels folder could not be made next to the dll."); return; }
            GUILayout.Label("Models added to the car. They stay fixed to it and move with it.");

            var st = StateOf(false);
            DecorItem sel = null;
            int newSel = decorSel;
            string openFolder = null, pick = null;
            bool back = false, remove = false;

            if (st != null && st.decor.Count > 0)
            {
                GUILayout.Label("On this car");
                foreach (var d in st.decor)
                {
                    if (d.uid == decorSel) sel = d;
                    string label = (d.uid == decorSel ? "\u25CF " : "") + System.IO.Path.GetFileNameWithoutExtension(d.path);
                    if (GUILayout.Button(label)) newSel = d.uid;
                }
            }

            if (sel != null)
            {
                GUILayout.Space(4);
                GUILayout.Label("Move in cm (the car's axes)");
                float npx = MoveRow("X", sel.px, 3f, 0.01f), npy = MoveRow("Y", sel.py, 3f, 0.01f), npz = MoveRow("Z", sel.pz, 3f, 0.01f);
                GUILayout.Label("Turn (degrees)");
                float nrx = TurnRow("X", sel.rx), nry = TurnRow("Y", sel.ry), nrz = TurnRow("Z", sel.rz);
                float nsize = Slider("Size", sel.size * 100f, 10f, 500f, "0.##", 52f) / 100f;
                bool mirrored = GUILayout.Toggle(sel.mirror, "Mirror across car (left / right)");
                if (GUILayout.Button("Remove this decoration")) remove = true;
                DrawCost(new List<string> { DecorKey + sel.uid }, "decoration");

                if (mirrored != sel.mirror || npx != sel.px || npy != sel.py || npz != sel.pz || nrx != sel.rx || nry != sel.ry || nrz != sel.rz || !Mathf.Approximately(nsize, sel.size))
                {
                    sel.mirror = mirrored; sel.px = npx; sel.py = npy; sel.pz = npz; sel.rx = nrx; sel.ry = nry; sel.rz = nrz; sel.size = nsize;
                    Decor.Place(car.transform, sel);
                    Touched(DecorKey + sel.uid);
                }
            }

            GUILayout.Space(6);
            GUILayout.Label("Add a decoration");
            if (decorFolder == null)
            {
                decorScroll = GUILayout.BeginScrollView(decorScroll, ListHeight());
                var fl = Models.Folders();
                if (fl.Count == 0) GUILayout.Label("No folders in carmodels yet.");
                foreach (var f in fl) if (GUILayout.Button(f == "decorations" ? f + "   (suggested)" : f)) openFolder = f;
                GUILayout.EndScrollView();
            }
            else
            {
                if (GUILayout.Button("<  " + decorFolder)) back = true;
                decorScroll = GUILayout.BeginScrollView(decorScroll, ListHeight());
                var files = Models.Files(decorFolder);
                if (files.Count == 0) GUILayout.Label("No .glb files in this folder yet.");
                foreach (var t in files) if (GUILayout.Button(t.Substring(decorFolder.Length + 1))) pick = t;
                GUILayout.EndScrollView();
            }

            // changes that alter the layout or the car, now that every control is drawn
            if (newSel != decorSel) decorSel = newSel;
            if (openFolder != null) { decorFolder = openFolder; decorScroll = Vector2.zero; }
            if (back) { decorFolder = null; decorScroll = Vector2.zero; }
            if (pick != null)
            {
                ResetNumbers();
                // it appears where the part you aimed at is (else in the middle of the car), ready to be moved
                Vector3 at = focusR != null ? car.transform.InverseTransformPoint(Models.BaseOf(focusR).bounds.center) : new Vector3(0f, 0.5f, 0f);
                var d = new DecorItem
                {
                    uid = Decor.NextUid(), path = pick, size = 1f,
                    px = Mathf.Clamp(Mathf.Round(at.x * 100f) / 100f, -3f, 3f), py = Mathf.Clamp(Mathf.Round(at.y * 100f) / 100f, -3f, 3f), pz = Mathf.Clamp(Mathf.Round(at.z * 100f) / 100f, -3f, 3f),
                };
                StateOf(true).decor.Add(d);
                decorSel = d.uid;
                Decor.Place(car.transform, d);
                Touched(DecorKey + d.uid);
                status = "";
            }
            else if (remove && sel != null)
            {
                st.decor.Remove(sel);
                Decor.Remove(sel);
                decorSel = 0;
                Touched(DecorKey + sel.uid);
            }
        }

        // ---------- the appearance page ----------

        private void DrawAppearance()
        {
            string newTheme = null, newFont = null;
            int newSize = -1;
            bool resetAll = false, resetWin = false;

            GUILayout.BeginHorizontal();
            GUILayout.Label("Window opacity %", GUILayout.Width(U(132)));
            int opacity = Mathf.RoundToInt(Number(Theme.WindowOpacity, 0f, 100f, "0", 0f, 100f, 1f));
            GUILayout.EndHorizontal();
            if (opacity != Theme.WindowOpacity) { Theme.WindowOpacity = opacity; Theme.Invalidate(); }

            GUILayout.Label("Theme");
            int ti = Mathf.Max(0, Array.IndexOf(Theme.Names, Theme.ThemeName));
            int nti = GUILayout.SelectionGrid(ti, Theme.Names, 3);
            if (nti != ti) newTheme = Theme.Names[nti];

            GUILayout.Space(8);
            GUILayout.Label("Text size  (" + (Theme.FontSize > 0 ? Theme.FontSize.ToString() : "default") + ")");
            GUILayout.BeginHorizontal();
            float cur = Theme.FontSize > 0 ? Theme.FontSize : 13f;
            int ns = Mathf.RoundToInt(Number(cur, 9f, 30f, "0", 8f, 40f, 1f));
            if (ns != Mathf.RoundToInt(cur)) newSize = ns;
            GUI.enabled = Theme.FontSize > 0;
            if (GUILayout.Button("Default", GUILayout.Width(U(80)))) newSize = 0;
            GUI.enabled = true;
            GUILayout.EndHorizontal();

            GUILayout.Space(8);
            GUILayout.Label("Font  (" + (string.IsNullOrEmpty(Theme.FontName) ? "default" : Theme.FontName) + ")");
            var common = Theme.Curated();
            var names = new List<string> { "Default" };
            names.AddRange(common);
            int fi = string.IsNullOrEmpty(Theme.FontName) ? 0 : names.IndexOf(Theme.FontName);
            int nfi = GUILayout.SelectionGrid(fi, names.ToArray(), 3);
            if (nfi != fi) newFont = nfi == 0 ? "" : names[nfi];

            fontsAll = GUILayout.Toggle(fontsAll, "Show every installed font");
            if (fontsAll)
            {
                fontScroll = GUILayout.BeginScrollView(fontScroll, GUILayout.Height(140));
                foreach (var f in Theme.Installed()) if (GUILayout.Button(f)) newFont = f;
                GUILayout.EndScrollView();
            }

            GUILayout.Space(8);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Reset appearance")) resetAll = true;
            if (GUILayout.Button("Reset window size")) resetWin = true;
            GUILayout.EndHorizontal();
            GUILayout.Label("Drag the bottom right corner of the window to resize it.");

            // after the last control: the skin is rebuilt at the start of the next frame
            if (newTheme != null) { Theme.ThemeName = newTheme; Theme.Invalidate(); }
            if (newSize >= 0) { Theme.FontSize = newSize; Theme.Invalidate(); }
            if (newFont != null) { Theme.FontName = newFont; Theme.Invalidate(); }
            if (resetAll) { Theme.WindowOpacity = 75; Theme.ThemeName = Theme.DefaultName; Theme.FontName = ""; Theme.FontSize = 0; Theme.Invalidate(); }
            if (resetWin) { sizeW = 550f; sizeH = 550f; Theme.WinW = 550; Theme.WinH = 550; }
        }

        private void DrawCost(List<string> keys, string what)
        {
            if (!Plugin.CostOn.Value) return;

            string money = Wallet.Resolve();
            if (money == null)
            {
                GUILayout.Label("Money variable not found. Set Cost > MoneyVariable in the mod's settings\n(the log lists the game's variables). Changes can't be kept.");
                return;
            }
            int price = Plugin.CostAmount.Value;
            int n = 0;
            foreach (var k in keys) if (pending.Contains(k)) n++;
            GUILayout.Label("Price per part: " + price + "      Money: " + Wallet.Balance(money));
            GUI.enabled = n > 0;
            if (GUILayout.Button("Pay " + (price * Mathf.Max(n, 1)) + " and keep this " + what + (n > 1 ? " (" + n + " parts)" : "")))
            {
                if (Wallet.TryPay(money, price * n))
                {
                    foreach (var k in keys) if (pending.Contains(k)) { Commit(k); pending.Remove(k); }
                    status = "Paid " + price * n + ".";
                }
                else status = "Not enough money.";
            }
            GUI.enabled = true;
            GUILayout.Label("Changes you haven't paid for are undone when you close.");
        }
    }
}
