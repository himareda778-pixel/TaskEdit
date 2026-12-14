using System;
using System.Collections.Generic;
using System.Text;
using TaskEdit.Core;

namespace TaskEdit.Diagnostics
{
    internal sealed class LedgerEntry
    {
        public DateTime At { get; set; }
        public string Setting { get; set; }
        public string Api { get; set; }
        public bool Ok { get; set; }
        public string Detail { get; set; }
        public override string ToString()
            => (Ok ? "ok   " : "FAIL ") + Setting + " -> " + Api + " :: " + Detail;
    }

    /// <summary>
    /// The proof ledger. Every setting that gets applied records which API was called and what came back,
    /// so the Status tab can show what really happened instead of what the code intended.
    /// </summary>
    internal static class SettingLedger
    {
        private const int Max = 400;
        private static readonly List<LedgerEntry> Entries = new List<LedgerEntry>();
        private static readonly object Gate = new object();

        public static LedgerEntry LastFailure { get; private set; }
        public static LedgerEntry LastError { get; private set; }

        public static void Record(string setting, string api, bool ok, string detail)
        {
            var e = new LedgerEntry { At = DateTime.Now, Setting = setting, Api = api, Ok = ok, Detail = detail ?? "" };
            if (ok && e.Detail.Length == 0)
            {
                var info = SettingRegistry.Find(setting);
                if (info != null) e.Detail = info.Proof;
            }
            lock (Gate)
            {
                Entries.Add(e);
                if (Entries.Count > Max) Entries.RemoveAt(0);
                if (!ok) LastFailure = e;
            }
            Log.Info("setting " + setting + " via " + api + " -> " + (ok ? "ok" : "FAILED") + " " + e.Detail);
        }

        public static void Fail(string setting, string api, string detail)
        {
            Record(setting, api, false, detail);
            LastError = new LedgerEntry { At = DateTime.Now, Setting = setting, Api = api, Ok = false, Detail = detail };
        }

        public static LedgerEntry[] Snapshot()
        {
            lock (Gate) return Entries.ToArray();
        }

        public static string Report(int maxLines)
        {
            var all = Snapshot();
            var sb = new StringBuilder();
            int start = Math.Max(0, all.Length - maxLines);
            for (int i = start; i < all.Length; i++) sb.AppendLine(all[i].ToString());
            if (all.Length == 0) sb.AppendLine("(nothing applied yet)");
            return sb.ToString();
        }

        public static void Clear()
        {
            lock (Gate) Entries.Clear();
            LastFailure = null;
        }
    }
}
