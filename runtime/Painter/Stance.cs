using System.Collections.Generic;
using NWH.WheelController3D;
using UnityEngine;

namespace CarRecolorizator
{
    // All values are adjustments to the car's own setup. Zero means stock.
    internal struct Stance
    {
        internal float lift, spring, size, offset, camber;
        internal bool Active => lift != 0 || spring != 0 || size != 0 || offset != 0 || camber != 0;
        internal bool Valid => lift >= -15 && lift <= 25 && spring >= -60 && spring <= 150 &&
            size >= -30 && size <= 50 && offset >= -10 && offset <= 30 && camber >= -15 && camber <= 15;
    }

    internal struct AxleStance
    {
        internal Stance front, rear;
        internal bool Active => front.Active || rear.Active;
    }

    internal partial class Recolorizator
    {
        private const string StanceKey = "@stance";
        private bool stanceFront = true, stanceRear = true;

        private void Tune(string label, ref float front, ref float rear, float min, float max, float baseline = 0)
        {
            GUILayout.BeginHorizontal();
            bool mixed = stanceFront && stanceRear && front != rear;
            GUILayout.Label(label + (mixed ? " *" : ""), GUILayout.Width(U(155f)));
            float result = Number(baseline + (stanceFront ? front : rear), min, max, "0.0", min, max);
            GUILayout.EndHorizontal();
            // Selecting both axles must not copy unrelated front values to the rear.
            if (!numberChanged) return;
            if (stanceFront) front = result - baseline;
            if (stanceRear) rear = result - baseline;
        }

        private void DrawStance()
        {
            var st = StateOf(true);
            if (st == null) return;
            var s = st.stance;
            GUILayout.BeginHorizontal();
            bool front = GUILayout.Toggle(stanceFront, "Front wheels");
            bool rear = GUILayout.Toggle(stanceRear, "Rear wheels");
            GUILayout.EndHorizontal();
            if (front != stanceFront || rear != stanceRear)
            {
                ResetNumbers();
                stanceFront = front;
                stanceRear = rear;
            }
            GUI.enabled = front || rear;
            Tune("Ride height (cm)", ref s.front.lift, ref s.rear.lift, -15, 25);
            Tune("Stiffness (%)", ref s.front.spring, ref s.rear.spring, 40, 250, 100);
            Tune("Wheel size (%)", ref s.front.size, ref s.rear.size, 70, 150, 100);
            Tune("X per side (cm)", ref s.front.offset, ref s.rear.offset, -10, 30);
            Tune("Camber (degrees)", ref s.front.camber, ref s.rear.camber, -15, 15);
            GUILayout.Label(!front && !rear ? "Select an axle to edit." :
                front && rear && !s.front.Equals(s.rear) ? "* Different values. Front shown. Editing a row sets both axles." :
                "Positive X widens the track. Negative camber tilts the tops inward.");
            if (GUILayout.Button("Reset selected stance"))
            {
                if (front) s.front = default;
                if (rear) s.rear = default;
                ResetNumbers();
            }
            GUI.enabled = true;
            if (s.front.Valid && s.rear.Valid && !s.Equals(st.stance))
            {
                st.stance = s;
                Touched(StanceKey);
                status = "";
            }
            DrawCost(new List<string> { StanceKey }, "stance");
        }

        private static void ReleaseStance(CarState state)
        {
            if (state.wheels == null) return;
            foreach (var w in state.wheels) w.Release();
            state.wheels = null;
        }

        private void UpdateStance()
        {
            foreach (var pair in states)
            {
                var st = pair.Value;
                if (!st.stance.Active || !live.TryGetValue(pair.Key, out var vc) || vc == null)
                {
                    ReleaseStance(st);
                    continue;
                }
                if (st.wheels == null || Time.unscaledTime >= st.nextWheels)
                {
                    if (st.wheels == null) st.wheels = new List<StanceWheel>();
                    st.nextWheels = Time.unscaledTime + 1;
                    var found = vc.GetComponentsInChildren<WheelController>(true);
                    for (int i = st.wheels.Count - 1; i >= 0; --i)
                        if (st.wheels[i].wc == null || System.Array.IndexOf(found, st.wheels[i].wc) < 0)
                        {
                            st.wheels[i].Release();
                            st.wheels.RemoveAt(i);
                        }
                    foreach (var wc in found)
                        if (!st.wheels.Exists(w => w.wc == wc) && wc.GetComponentInParent<NWH.VehiclePhysics2.VehicleController>() == vc)
                            st.wheels.Add(new StanceWheel(wc, vc.transform));
                    // Use the wheel span, since custom vehicle origins can be off centre.
                    float min = float.MaxValue, max = float.MinValue;
                    foreach (var w in st.wheels)
                    {
                        min = Mathf.Min(min, w.z);
                        max = Mathf.Max(max, w.z);
                    }
                    st.axleMid = (min + max) * 0.5f;
                }
                foreach (var w in st.wheels) if (w.wc != null) w.Apply(w.z >= st.axleMid ? st.stance.front : st.stance.rear);
            }
        }
    }

    internal sealed class StanceWheel
    {
        private static readonly Dictionary<WheelController, StanceWheel> active = new Dictionary<WheelController, StanceWheel>();
        private static readonly Dictionary<Transform, float> scales = new Dictionary<Transform, float>();
        internal readonly WheelController wc;
        internal readonly float z;
        private readonly Transform root;
        private readonly float side;
        private Transform hub;
        private Vector3 position, lastPosition, scale, lastScale;
        private float force, lastForce, angle, lastAngle, radius, lastRadius, factor = 1;

        internal StanceWheel(WheelController wheel, Transform car)
        {
            wc = wheel;
            root = car;
            var local = root.InverseTransformPoint(wc.transform.position);
            z = local.z;
            var x = local.x;
            side = Mathf.Abs(x) < 0.001f ? 0 : Mathf.Sign(x);
            position = lastPosition = wc.transform.localPosition;
            force = lastForce = wc.spring.maxForce;
            angle = lastAngle = wc.Camber;
            radius = lastRadius = wc.Radius;
            active[wc] = this;
        }

        // Fitted and painter GLBs own the base radius. Multiply it exactly once.
        internal static float ScaleFor(Transform t) => scales.TryGetValue(t, out var f) ? f : 1;
        internal static float Read(WheelController c) =>
            active.TryGetValue(c, out var w) && c.Radius == w.lastRadius ? w.radius : c.Radius;
        internal static void Write(WheelController c, float value)
        {
            if (!active.TryGetValue(c, out var w)) { c.Radius = value; return; }
            w.radius = value;
            w.lastRadius = value * w.factor;
            if (c.Radius != w.lastRadius) c.Radius = w.lastRadius;
        }

        private void ClearHub()
        {
            if (ReferenceEquals(hub, null)) return;
            scales.Remove(hub);
            if (hub != null && hub.localScale == lastScale) hub.localScale = scale;
            hub = null;
        }

        internal void Apply(Stance s)
        {
            var t = wc.transform;
            var p = t.localPosition;
            if (p.x != lastPosition.x) position.x = p.x;
            if (p.y != lastPosition.y) position.y = p.y;
            if (p.z != lastPosition.z) position.z = p.z;
            var shift = root.TransformVector(new Vector3(side * s.offset, -s.lift, 0) * 0.01f);
            lastPosition = position + t.parent.InverseTransformVector(shift);
            if (p != lastPosition) t.localPosition = lastPosition;
            else lastPosition = p;
            if (wc.spring.maxForce != lastForce) force = wc.spring.maxForce;
            lastForce = force * (1 + s.spring * 0.01f);
            if (wc.spring.maxForce != lastForce) wc.spring.maxForce = lastForce;
            if (wc.Camber != lastAngle) angle = wc.Camber;
            lastAngle = Mathf.Clamp(angle + s.camber, -16, 16);
            if (wc.Camber != lastAngle) wc.Camber = lastAngle;
            factor = 1 + s.size * 0.01f;
            Write(wc, Read(wc));
            if (hub == null || (!hub.IsChildOf(t) && hub.gameObject != wc.WheelVisual))
            {
                ClearHub();
                hub = t.Find("wheel_hub");
                if (hub == null && wc.WheelVisual != null && wc.WheelVisual.transform != t)
                    hub = wc.WheelVisual.transform;
                if (hub != null) scale = lastScale = hub.localScale;
            }
            if (hub == null) return;
            if (hub.localScale != lastScale) scale = hub.localScale;
            scales[hub] = factor;
            lastScale = scale * factor;
            if (hub.localScale != lastScale) hub.localScale = lastScale;
        }

        internal void Release()
        {
            if (wc != null && wc.transform.parent != null) Apply(default);
            ClearHub();
            active.Remove(wc);
        }
    }
}
