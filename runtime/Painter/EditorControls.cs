using System.Globalization;
using UnityEngine;

namespace CarRecolorizator
{
    internal partial class Recolorizator
    {
        private struct FineRange
        {
            internal float center, last, low, high;
        }
        private static readonly System.Collections.Generic.Dictionary<int, FineRange> fineRanges =
            new System.Collections.Generic.Dictionary<int, FineRange>();
        private static bool numberChanged;
        private static void ResetNumbers()
        {
            editing = null;
            fineRanges.Clear();
            GUI.FocusControl(null);
        }
        private static int numberIndex;
        private static string editing, draft;

        private static GUILayoutOption ListHeight()
        {
            var b = GUI.skin.button;
            float row = b.CalcHeight(new GUIContent("Ag"), 300f) + Mathf.Max(b.margin.top, b.margin.bottom);
            return GUILayout.Height(9f * row + 12f);
        }

        // Only the thumb is limited by the fine tuning range. An idle slider
        // must never overwrite a typed value or round a loaded transform.
        private static float Number(float value, float low, float high, string format,
            float minimum = float.MinValue, float maximum = float.MaxValue, float step = 0f)
        {
            numberChanged = false;
            int slot = numberIndex++;
            string id = "crNumber" + slot;
            bool fine = fineRanges.TryGetValue(slot, out var range) && range.low == low &&
                range.high == high && Mathf.Approximately(value, range.last);
            if (!fine) fineRanges.Remove(slot);
            // Work in offsets so the midpoint is exactly zero, even for large inputs.
            float origin = fine ? range.center : 0f;
            float radius = (high - low) * 0.5f;
            float left = fine ? -radius : low, right = fine ? radius : high;
            float thumb = Mathf.Clamp(value - origin, left, right);
            float next = GUILayout.HorizontalSlider(thumb, left, right);
            if (next != thumb)
            {
                float offset = step > 0 ? Mathf.Round(next / step) * step : next;
                value = Mathf.Clamp(origin + offset, minimum, maximum);
                numberChanged = true;
                if (fine)
                {
                    range.last = value;
                    fineRanges[slot] = range;
                }
                editing = null;
                GUI.FocusControl(null);
            }

            var ev = Event.current;
            bool focused = GUI.GetNameOfFocusedControl() == id;
            if (editing == id && !focused) editing = null;
            if (focused && ev.type == EventType.KeyDown &&
                (ev.keyCode == KeyCode.Return || ev.keyCode == KeyCode.KeypadEnter))
            {
                GUI.FocusControl(null);
                editing = null;
                ev.Use();
            }
            string shown = editing == id ? draft : value.ToString(format, CultureInfo.InvariantCulture);
            GUI.SetNextControlName(id);
            string input = GUILayout.TextField(shown, 24, GUILayout.Width(U(74)));
            if (input != shown)
            {
                editing = id;
                draft = input;
                float n;
                if (float.TryParse(input.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out n)
                    && !float.IsInfinity(n) && !float.IsNaN(n))
                {
                    value = Mathf.Clamp(n, minimum, maximum);
                    numberChanged = true;
                    fineRanges[slot] = new FineRange { center=value, last=value, low=low, high=high };
                }
            }
            return value;
        }
    }
}
