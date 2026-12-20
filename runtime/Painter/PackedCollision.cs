using System;
using System.Collections.Generic;
using UnityEngine;

namespace CarRecolorizator
{
    internal static partial class Models
    {
        private static bool IsHelper(string name) =>
            name != null && name.StartsWith("collider_", StringComparison.OrdinalIgnoreCase);

        private struct HelperPose
        {
            public Vector3 offset, scale;
            public Quaternion rotation;
            public bool mirror;
        }
        private static readonly Dictionary<Mesh, HelperPose> placements = new Dictionary<Mesh, HelperPose>();

        private sealed class PackedCollision
        {
            private const string Name = "mm_packed_collision";
            private Transform root;
            private Mesh current;

            internal void Sync(Transform visual, Mesh fit, Mesh[] helpers, bool seat)
            {
                if (root == null || root.parent != visual)
                {
                    root = visual.Find(Name);
                    current = null;
                }
                bool enabled = helpers.Length > 0 && (seat ? Plugin.SeatCollisions.Value : Plugin.PartCollisions.Value);
                if (enabled)
                    for (var t = visual.parent; t != null; t = t.parent)
                        if (t.name.StartsWith("hinge_gearlever", StringComparison.OrdinalIgnoreCase) ||
                            t.GetComponent<NWH.WheelController3D.WheelController>() != null)
                        { enabled = false; break; }
                if (enabled && current == fit && root != null) return;
                if (root != null)
                {
                    root.gameObject.SetActive(false);
                    UnityEngine.Object.Destroy(root.gameObject);
                    root = null;
                }
                current = null;
                if (!enabled || !placements.TryGetValue(fit, out var pose)) return;
                root = new GameObject(Name).transform;
                root.gameObject.hideFlags = HideFlags.DontSave;
                root.gameObject.SetActive(false);
                root.SetParent(visual, false);
                // The visual is mirrored after translation, so keep the reflection
                // outside the transform carrying the model's rotation and offset.
                if (pose.mirror) root.localScale = new Vector3(1, 1, -1);
                foreach (var helper in helpers)
                {
                    if (helper == null) continue;
                    var go = new GameObject(helper.name) { layer = 2 };
                    go.transform.SetParent(root, false);
                    go.transform.localPosition = pose.offset;
                    go.transform.localRotation = pose.rotation;
                    go.transform.localScale = pose.scale;
                    var filter = go.AddComponent<MeshFilter>();
                    filter.sharedMesh = helper;
                    try { Apocars.FittedModel.AddShape(filter); }
                    catch (Exception e)
                    {
                        Warn(helper.name, e.Message);
                        UnityEngine.Object.Destroy(go);
                    }
                    finally { UnityEngine.Object.Destroy(filter); }
                }
                root.gameObject.SetActive(true);
                current = fit;
            }
        }
    }
}
