// Adapted from Apocars 0.7.16 by Maxim Loginov. See LICENSE.
using HutongGames.PlayMaker;
using System.Linq;
using UnityEngine;

namespace Apocars
{
    // A removable custom panel on a stock car. SUKA cars already have a
    // HingeSlot, which owns both placement and opening direction there.
    public sealed class HingedPart : MonoBehaviour
    {
        public string swing = "out";
        private Transform hinge;
        private Hinges.Fitted fitted;
        private float next;

        private void Update()
        {
            if (Time.time < next) return;
            next = Time.time + Hinges.CheckEvery;
            var parent = transform.parent;
            var current = parent != null && CompareTag("vehPart") && parent.GetComponent<HingeSlot>() == null
                ? parent : null;
            if (hinge != current)
            {
                fitted?.Undo();
                fitted = null;
                hinge = current;
            }
            if (current == null) return;
            if (fitted == null)
            {
                var box = Hinges.Measure(transform);
                if (!box.HasValue) return;
                float shift = StockShift(current);
                var place = new Vector3(0, 0, Mathf.Abs(shift) < 0.001f ? 0f :
                    (shift < 0f ? -box.Value.max.z : -box.Value.min.z));
                var direction = swing == "up" ? Hinges.Swing.Up : swing == "out" ? Hinges.Swing.Out : Hinges.Swing.AsIs;
                fitted = new Hinges.Fitted
                {
                    Place = place, Middle = box.Value.center + place,
                    Swing = direction, Decided = direction == Hinges.Swing.AsIs
                };
            }
            fitted.Apply(transform);
            fitted.Decide(gameObject, Hinges.SideOf(current), Hinges.Where(current));
        }

        private static float StockShift(Transform parent)
        {
            var attach = parent.GetComponents<PlayMakerFSM>().FirstOrDefault(f => f.FsmName == "vehPart_Attach");
            if (attach?.Fsm == null) return 0f;
            foreach (var state in attach.FsmStates)
            {
                FsmStateAction[] actions;
                try { actions = state.Actions; }
                catch { continue; }
                var move = actions.FirstOrDefault(a => a != null && a.GetType().Name == "SetPosition");
                if (move != null && move.GetType().GetField("z")?.GetValue(move) is FsmFloat z && !z.IsNone)
                    return z.Value;
            }
            return 0f;
        }
    }
}
