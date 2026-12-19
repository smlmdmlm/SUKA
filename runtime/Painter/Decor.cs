using System;
using System.Collections.Generic;
using UnityEngine;

namespace CarRecolorizator
{
    /// One decoration on a car: a .glb from the carmodels folder, fixed to the car, placed in the car's own axes.
    internal class DecorItem
    {
        public bool mirror;
        public GameObject twin;
        public readonly SeatCollision solid = new SeatCollision(), twinSolid = new SeatCollision();
        public int uid;                     // unique in this session; names the drawing object and the pending/paid key
        public string path;                 // glb path under carmodels
        public float px, py, pz;            // position, metres, in the car's local axes
        public float rx, ry, rz;            // turn, degrees
        public float size = 1f;
        public GameObject go;               // the drawing object under the car (not copied)
        public MeshFilter mf;
        public MeshRenderer mr;

        public DecorItem Copy()
        {
            return new DecorItem { uid = uid, path = path, px = px, py = py, pz = pz, rx = rx, ry = ry, rz = rz, size = size, mirror = mirror };
        }

        public void CopyFrom(DecorItem o)
        {
            path = o.path; px = o.px; py = o.py; pz = o.pz; rx = o.rx; ry = o.ry; rz = o.rz; size = o.size; mirror = o.mirror;
        }
    }

    /// Car decoration: models ADDED to a car (air fresheners, floor mats...), not replacing anything. Each is a child object of
    /// the car named "mm_decor_<uid>" with its own mesh renderer, so it moves with the car and nothing of the game is touched.
    /// Objects the game may have saved under the car from an earlier session are not ours any more and are removed.
    internal static class Decor
    {
        public const string Prefix = "mm_decor_";
        private static int counter = 1000;

        public static int NextUid() { return ++counter; }

        public static bool IsDecor(Renderer r)
        {
            return r != null && r.gameObject.name.StartsWith(Prefix, StringComparison.Ordinal);
        }

        /// Makes the car's decoration objects match the list: adopts ours, removes strays, creates what is missing, places all.
        public static void Sync(Transform root, List<DecorItem> items)
        {
            for (int i = root.childCount - 1; i >= 0; i--)
            {
                var c = root.GetChild(i);
                if (!c.name.StartsWith(Prefix, StringComparison.Ordinal)) continue;
                if (items.Exists(item => item.twin == c.gameObject)) continue;
                int uid;
                DecorItem owner = null;
                if (int.TryParse(c.name.Substring(Prefix.Length), out uid))
                {
                    foreach (var d in items) if (d.uid == uid) { owner = d; break; }
                }
                if (owner == null || (owner.go != null && owner.go != c.gameObject)) { UnityEngine.Object.Destroy(c.gameObject); continue; }
                if (owner.go == null)
                {
                    owner.go = c.gameObject;
                    owner.mf = c.GetComponent<MeshFilter>();
                    owner.mr = c.GetComponent<MeshRenderer>();
                }
            }
            foreach (var d in items) Place(root, d);
        }

        /// Creates (once) and positions one decoration.
        public static void Place(Transform root, DecorItem d)
        {
            Mesh mesh;
            Material[] mats;
            if (!Models.GetRaw(d.path, out mesh, out mats))
            {
                if (d.twin != null) d.twin.SetActive(false);
                if (d.go != null) d.go.SetActive(false);        // the file is missing: hidden, but kept in the list
                return;
            }
            if (d.go == null)
            {
                d.go = new GameObject(Prefix + d.uid);
                d.go.transform.SetParent(root, false);
                d.go.layer = root.gameObject.layer;
                d.mf = d.go.AddComponent<MeshFilter>();
                d.mr = d.go.AddComponent<MeshRenderer>();
            }
            if (d.mf == null) d.mf = d.go.GetComponent<MeshFilter>() ?? d.go.AddComponent<MeshFilter>();
            if (d.mr == null) d.mr = d.go.GetComponent<MeshRenderer>() ?? d.go.AddComponent<MeshRenderer>();
            if (!d.go.activeSelf) d.go.SetActive(true);

            if (d.mf.sharedMesh != mesh) d.mf.sharedMesh = mesh;
            var cur = d.mr.sharedMaterials;
            bool same = cur.Length == mats.Length;
            for (int i = 0; same && i < cur.Length; i++) if (cur[i] != mats[i]) same = false;
            if (!same) d.mr.sharedMaterials = mats;

            var t = d.go.transform;
            t.localPosition = new Vector3(d.px, d.py, d.pz);
            t.localRotation = Quaternion.Euler(d.rx, d.ry, d.rz);
            t.localScale = Vector3.one * d.size;
            bool seat = SeatCollision.SeatFile(d.path);
            d.solid.Sync(t, mesh, seat, d.path);
            if (!d.mirror)
            {
                RemoveTwin(d);
                return;
            }
            if (d.twin == null)
            {
                d.twin = new GameObject(Prefix + d.uid + "_mirror");
                d.twin.transform.SetParent(root, false);
                d.twin.layer = d.go.layer;
                d.twin.AddComponent<MeshFilter>();
                d.twin.AddComponent<MeshRenderer>();
            }
            d.twin.SetActive(true);
            d.twin.GetComponent<MeshFilter>().sharedMesh = mesh;
            d.twin.GetComponent<MeshRenderer>().sharedMaterials = mats;
            // Reflect the entire pose across the car's local YZ plane.
            var other = d.twin.transform;
            other.localPosition = new Vector3(-d.px, d.py, d.pz);
            var q = t.localRotation;
            other.localRotation = new Quaternion(q.x, -q.y, -q.z, q.w);
            other.localScale = new Vector3(-d.size, d.size, d.size);
            d.twinSolid.Sync(other, mesh, seat, d.path);
        }

        private static void RemoveTwin(DecorItem d)
        {
            if (d.twin != null) UnityEngine.Object.Destroy(d.twin);
            d.twin = null;
        }

        public static void Remove(DecorItem d)
        {
            RemoveTwin(d);
            if (d.go != null) UnityEngine.Object.Destroy(d.go);
            d.go = null; d.mf = null; d.mr = null;
        }
    }
}
