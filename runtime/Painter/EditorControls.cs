using System.Globalization;
using UnityEngine;

namespace CarRecolorizator
{
    internal partial class Recolorizator
    {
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
            string id = "crNumber" + numberIndex++;
            float thumb = Mathf.Clamp(value, low, high);
            float next = GUILayout.HorizontalSlider(thumb, low, high);
            if (next != thumb)
            {
                value = step > 0 ? Mathf.Round(next / step) * step : next;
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
                    value = Mathf.Clamp(n, minimum, maximum);
            }
            return value;
        }
    }
}
