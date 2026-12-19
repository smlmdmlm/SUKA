using System;
using UnityEngine;

namespace CarRecolorizator
{
    // Only the mod's visual child owns these shapes. They join the existing
    // vehicle body, leaving the game's seat scripts, triggers and layers alone.
    internal sealed class SeatCollision
    {
        private const string Child = "mm_seat_solid";
        private const int Bands = 8;
        private GameObject holder;
        private Mesh current;
        private BoxCollider[] boxes;
        private bool logged;

        public static bool SeatFile(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            return path.StartsWith("seats/", StringComparison.OrdinalIgnoreCase)
                || path.StartsWith("seats\\", StringComparison.OrdinalIgnoreCase)
                || System.IO.Path.GetFileNameWithoutExtension(path).IndexOf("seat", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public void Sync(Transform visual, Mesh mesh, bool isSeat, string path)
        {
            if (holder == null || holder.transform.parent != visual)
            {
                Transform old = visual.Find(Child);
                holder = old == null ? null : old.gameObject;
                current = null;
                boxes = null;
            }
            if (!isSeat || !Plugin.SeatCollisions.Value || mesh == null)
            {
                if (holder != null) holder.SetActive(false);
                return;
            }
            if (holder == null)
            {
                holder = new GameObject(Child);
                holder.transform.SetParent(visual, false);
            }
            int layer = Plugin.SeatLayer.Value;
            holder.layer = layer < 0 ? visual.gameObject.layer : layer;
            if (!holder.activeSelf) holder.SetActive(true);
            if (boxes == null) boxes = holder.GetComponents<BoxCollider>();
            if (current != mesh || boxes.Length < Bands || Array.Exists(boxes, b => b == null))
            {
                var bounds = Slice(mesh);
                var existing = holder.GetComponents<BoxCollider>();
                boxes = new BoxCollider[Bands];
                for (int i = 0; i < Bands; i++)
                {
                    var box = boxes[i] = i < existing.Length ? existing[i] : holder.AddComponent<BoxCollider>();
                    box.center = bounds[i].center;
                    box.size = bounds[i].size;
                }
                for (int i = Bands; i < existing.Length; i++) existing[i].enabled = false;
                current = mesh;
            }
            int active = 0;
            foreach (var box in boxes)
            {
                bool solid = box.size.y > 0;
                if (box.isTrigger) box.isTrigger = false;
                if (box.enabled != solid) box.enabled = solid;
                if (solid) active++;
            }
            if (!logged)
            {
                Plugin.Log.LogInfo("CarRecolorizator seat collision " + path + " | solid boxes=" + active
                    + " layer=" + holder.layer + " mesh bounds=" + mesh.bounds.size
                    + " rigidbody=" + (boxes[0].attachedRigidbody != null));
                logged = true;
            }
        }

        // Intersect triangle edges with horizontal planes. Including crossings
        // keeps the middle of a long, low-poly backrest solid. Separate boxes
        // leave the space above the cushion open.
        private static Bounds[] Slice(Mesh mesh)
        {
            var result = new Bounds[Bands];
            var v = mesh.vertices;
            var tri = mesh.triangles;
            float bottom = mesh.bounds.min.y;
            float dy = mesh.bounds.size.y / Bands;
            if (dy <= 0f) { result[0] = new Bounds(mesh.bounds.center, Vector3.Max(mesh.bounds.size, Vector3.one * .005f)); return result; }
            for (int band = 0; band < Bands; band++)
            {
                float low = bottom + band * dy, high = low + dy;
                bool any = false;
                var b = new Bounds();
                for (int k = 0; k + 2 < tri.Length; k += 3)
                {
                    var a = v[tri[k]]; var c = v[tri[k + 1]]; var d = v[tri[k + 2]];
                    if ((a.y <= low && c.y <= low && d.y <= low) ||
                        (a.y >= high && c.y >= high && d.y >= high)) continue;
                    Edge(a, c, low, high, ref b, ref any);
                    Edge(c, d, low, high, ref b, ref any);
                    Edge(d, a, low, high, ref b, ref any);
                }
                if (!any) continue;
                result[band] = new Bounds(b.center, Vector3.Max(b.size, Vector3.one * .005f));
            }
            return result;
        }

        private static void Edge(Vector3 a, Vector3 b, float low, float high, ref Bounds bounds, ref bool any)
        {
            if (a.y > b.y) { var tmp = a; a = b; b = tmp; }
            if (b.y < low || a.y > high) return;
            var p = a.y < low ? Vector3.Lerp(a, b, (low - a.y) / (b.y - a.y)) : a;
            var q = b.y > high ? Vector3.Lerp(a, b, (high - a.y) / (b.y - a.y)) : b;
            if (!any) { bounds = new Bounds(p, Vector3.zero); any = true; }
            else bounds.Encapsulate(p);
            bounds.Encapsulate(q);
        }
    }
}
