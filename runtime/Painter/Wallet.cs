using System;
using System.Text;
using HutongGames.PlayMaker;

namespace CarRecolorizator
{
    /// The player's money, a PlayMaker global variable (int or float). Cost > MoneyVariable in the settings names it;
    /// empty tries common names. LogVariables writes every global number the game has, to find the right one.
    internal static class Wallet
    {
        private static readonly string[] Guess = { "Money", "money", "Cash", "cash", "Currency", "currency", "Coins", "coins", "Scrap", "scrap", "PlayerMoney", "playerMoney" };
        private static bool logged;

        private static bool Has(string name)
        {
            try
            {
                var g = FsmVariables.GlobalVariables;
                return g.FindFsmInt(name) != null || g.FindFsmFloat(name) != null;
            }
            catch { return false; }
        }

        /// The money variable's name, or null when none is found.
        public static string Resolve()
        {
            string cfg = Plugin.MoneyVar.Value;
            if (!string.IsNullOrEmpty(cfg)) return Has(cfg) ? cfg : null;
            foreach (var n in Guess) if (Has(n)) return n;
            return null;
        }

        public static string Balance(string name)
        {
            try
            {
                var g = FsmVariables.GlobalVariables;
                var i = g.FindFsmInt(name);
                if (i != null) return i.Value.ToString();
                var f = g.FindFsmFloat(name);
                if (f != null) return f.Value.ToString("0.##");
            }
            catch { }
            return "?";
        }

        public static bool TryPay(string name, int cost)
        {
            try
            {
                var g = FsmVariables.GlobalVariables;
                var i = g.FindFsmInt(name);
                if (i != null)
                {
                    if (i.Value < cost) return false;
                    i.Value -= cost;
                    return true;
                }
                var f = g.FindFsmFloat(name);
                if (f != null)
                {
                    if (f.Value < cost) return false;
                    f.Value -= cost;
                    return true;
                }
            }
            catch (Exception e) { Plugin.Log.LogWarning("CarRecolorizator: paying failed: " + e.Message); }
            return false;
        }

        /// Once per session, only while the money cost is on: every PlayMaker global int / float and its value.
        public static void LogVariables()
        {
            if (logged || !Plugin.CostOn.Value) return;
            logged = true;
            try
            {
                var g = FsmVariables.GlobalVariables;
                var sb = new StringBuilder("CarRecolorizator: PlayMaker global numbers:");
                foreach (var v in g.IntVariables) sb.Append(' ').Append(v.Name).Append('=').Append(v.Value);
                foreach (var v in g.FloatVariables) sb.Append(' ').Append(v.Name).Append('=').Append(v.Value.ToString("0.##"));
                Plugin.Log.LogInfo(sb.ToString());
            }
            catch (Exception e) { Plugin.Log.LogWarning("CarRecolorizator: could not list global variables: " + e.Message); }
        }
    }
}
