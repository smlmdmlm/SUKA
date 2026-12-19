// Driver pose, exit, pedal and accessory placement adapted from the supplied Apocars 0.7.16 build. See LICENSE.
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Object = UnityEngine.Object;
using Dict = System.Collections.Generic.Dictionary<string, object>;

namespace Apocars
{
    internal static partial class Assembler
    {
        // Apocars 0.7.16 uses two independent "driver" entries. The box owns
        // the player and camera. The attachment positions the visible rig.
        private static void PlaceDriver(Transform car, Transform drive, Dict box, List<Dict> attach,
                                        Func<string, Marker> point, Bounds bounds, Vector3 stockDrive, Result res)
        {
            if (drive != null && box != null)
            {
                // A snapshot can retain an explicit Poloska connectedAnchor.
                // Keep the seat's native spring, anchored at the new trigger.
                var joint = drive.GetComponent<ConfigurableJoint>();
                if (joint != null && joint.connectedBody != null && joint.connectedBody.transform == car)
                {
                    joint.autoConfigureConnectedAnchor = false;
                    joint.connectedAnchor = car.InverseTransformPoint(drive.TransformPoint(joint.anchor));
                }

                // MouseLook and Zoom control the pivot's rotation and Camera
                // child. Move only the pivot, leaving the view distance alone.
                var orbit = drive.Find("3rdCamera");
                string name = Json.Str(box, "third_view");
                var third = point(name);
                if (name != null && third == null) res.Problems.Add($"driver: missing third_view '{name}', using centre line");
                if (orbit != null)
                {
                    var p = car.InverseTransformPoint(orbit.position);
                    p.x = 0f;
                    orbit.position = car.TransformPoint(third?.Origin ?? p);
                }
                else res.Problems.Add("driver: missing DriveTrigger/3rdCamera on donor");

                // In the old box-only format the trigger itself is the entry.
                // With a spherical entry, Drive toggles the box for exiting.
                if (box.ContainsKey("radius"))
                {
                    var exit = point(Json.Str(box, "exit_box"));
                    var seat = drive.Find("sitPos") ?? drive;
                    bool left = car.InverseTransformPoint(seat.position).x < bounds.center.x;
                    foreach (var target in drive.GetComponents<BoxCollider>())
                    {
                        if (exit != null)
                        {
                            target.center = drive.InverseTransformPoint(car.TransformPoint(exit.Pos));
                            // A rotated empty must fit in the unrotated trigger.
                            target.size = Abs(exit.Rot * Vector3.right) * exit.Size.x
                                        + Abs(exit.Rot * Vector3.up) * exit.Size.y
                                        + Abs(exit.Rot * Vector3.forward) * exit.Size.z;
                        }
                        else
                        {
                            // Preserve the donor's clearance from the side of
                            // the 1.32 m Poloska, even on a wider body.
                            var centre = target.center;
                            float margin = Mathf.Max(0.1f, -(stockDrive.x + centre.x) - 0.66f);
                            centre.x = (left ? bounds.min.x - margin : bounds.max.x + margin) - drive.localPosition.x;
                            target.center = centre;
                        }
                    }
                }
            }

            foreach (var kind in new[] { "driver", "pedals" })
            {
                var slots = attach.Where(a => Json.Str(a, "kind") == kind);
                var target = car.Find(Controls[kind]);
                var marker = slots.Select(a => point(Json.Str(a, "node"))).FirstOrDefault(m => m != null);
                if (target == null)
                {
                    if (marker != null) res.Problems.Add($"{kind}: missing {Controls[kind]} on donor");
                    continue;
                }
                // Rotate from the donor's orientation. Keep the pedal children
                // and their PlayMaker position animations intact.
                if (marker != null)
                {
                    target.position = car.TransformPoint(marker.Origin);
                    target.rotation = car.rotation * marker.Rot * Quaternion.Inverse(car.rotation) * target.rotation;
                    target.localScale = ControlScale(target.localScale, marker);
                }
                if (kind == "driver")
                {
                    var pose = slots.Select(s => Json.Obj(s, "pose")).FirstOrDefault(p => p != null);
                    if (pose != null) PoseDriver(target, pose, res);
                }
            }
        }

        // Compose a Blender matrix_basis delta in the bone's local rest axes.
        // Only the fresh template is changed. Spawning and loading clone the
        // result, so the same deltas never accumulate across loads.
        private static void PoseDriver(Transform seated, Dict pose, Result res)
        {
            var bones = new Dictionary<string, Transform>(StringComparer.Ordinal);
            foreach (var t in seated.GetComponentsInChildren<Transform>(true))
                if (t != seated && !bones.ContainsKey(t.name)) bones.Add(t.name, t);

            int count = 0;
            foreach (var pair in pose)
            {
                if (!bones.TryGetValue(pair.Key, out var bone))
                {
                    res.Problems.Add($"driver: no bone '{pair.Key}' on the game's seated player");
                    continue;
                }
                if (!(pair.Value is Dict delta) ||
                    !TryPose(delta, bone.localPosition, bone.localRotation, bone.localScale, out var pos, out var rot, out var scale))
                {
                    res.Problems.Add($"driver: invalid pose for '{pair.Key}', kept stock transform");
                    continue;
                }
                bone.localPosition = pos;
                bone.localRotation = rot;
                bone.localScale = scale;
                count++;
            }
            if (Plugin.VerboseLog.Value) Plugin.Log.LogInfo($"Driver: {count} bone(s) posed");
        }

        private static bool TryPose(Dict delta, Vector3 restPos, Quaternion restRot, Vector3 restScale,
                                    out Vector3 pos, out Quaternion rot, out Vector3 scale)
        {
            pos = restPos;
            rot = restRot;
            scale = restScale;
            bool Valid(string key, int length) =>
                !delta.TryGetValue(key, out var raw) || (raw is List<object> values && values.Count == length &&
                    values.All(v => !double.IsNaN(Json.ToDouble(v, double.NaN))));
            if (!Valid("pos", 3) || !Valid("rot", 4) || !Valid("scale", 3)) return false;
            var offset = Spec.Vec(Json.Arr(delta, "pos"), Vector3.zero);
            var mul = Spec.Vec(Json.Arr(delta, "scale"), Vector3.one);
            var q = Json.Arr(delta, "rot");
            var turn = q == null ? Quaternion.identity : Rebuild.Q(q);
            pos = restPos + restRot * Vector3.Scale(restScale, offset);
            scale = Vector3.Scale(restScale, mul);
            rot = restRot * turn;
            float norm = Quaternion.Dot(rot, rot);
            if (!(pos.sqrMagnitude < float.PositiveInfinity && scale.sqrMagnitude < float.PositiveInfinity &&
                  norm > 1e-12f && norm < float.PositiveInfinity)) return false;
            rot = rot.normalized;
            return true;
        }

        private static Vector3 ControlScale(Vector3 stock, Marker at)
        {
            var size = Abs(at.Scale);
            return size.x > 0.001f && size.y > 0.001f && size.z > 0.001f && size.sqrMagnitude < float.PositiveInfinity
                ? Vector3.Scale(stock, size) : stock;
        }

        private static void PlaceCabinAndHitch(Transform car, List<Dict> attach, Func<string, Marker> point,
                                               Func<string, Quaternion> stockRotation, Result res)
        {
            var lamp = car.Find(Controls["ceilinglight"]);
            var stockScale = lamp != null ? lamp.localScale : Vector3.one;
            bool first = true;
            foreach (var slot in attach.Where(a => Json.Str(a, "kind") == "ceilinglight"))
            {
                var m = point(Json.Str(slot, "node"));
                if (m == null) continue;
                if (lamp == null) { res.Problems.Add("ceilinglight: donor has no interior_car_light"); break; }
                var t = first ? lamp : Object.Instantiate(lamp, lamp.parent);
                first = false;
                t.name = lamp.name;
                t.position = car.TransformPoint(m.Origin);
                t.rotation = car.rotation * m.Rot * stockRotation(Controls["ceilinglight"]);
                t.localScale = ControlScale(stockScale, m);
            }

            var hitch = attach.Where(a => Json.Str(a, "kind") == "towhitch")
                              .Select(a => point(Json.Str(a, "node"))).FirstOrDefault(m => m != null);
            if (hitch == null) return;
            foreach (string path in new[] { "hitch", "hitch_raycast" })
            {
                var t = car.Find(path);
                if (t == null) { res.Problems.Add($"towhitch: donor has no {path}"); continue; }
                t.localPosition = hitch.Origin;
                t.localRotation = hitch.Rot * stockRotation(path);
                if (path == "hitch") t.localScale = ControlScale(t.localScale, hitch);
            }
        }
    }
}
