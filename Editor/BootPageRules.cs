using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace RiseOn.Bootstrap.Editor {
    // Presentation and list operations only. Catalog keys and serialized identities never enter Caption.
    internal static class BootPageRules {
        internal static string Caption(string name) {
            if (string.IsNullOrWhiteSpace(name)) return "Step";
            var text = Regex.Replace(name.Trim(), "(?:BootStep|Step)$", "");
            text = Regex.Replace(text, "([A-Z]+)([A-Z][a-z])", "$1 $2");
            text = Regex.Replace(text, "([a-z0-9])([A-Z])", "$1 $2");
            text = text.Replace("Apps Flyer", "AppsFlyer").Replace("Ad Mob", "AdMob");
            if (string.IsNullOrWhiteSpace(text)) return "Step";
            return Regex.Replace(text.Replace('.', ' ').Replace('_', ' '), @"\s+", " ").Trim();
        }
        internal static void Move<T>(IList<T> list, int from, int to) {
            if (from < 0 || from >= list.Count || to < 0 || to >= list.Count) throw new ArgumentOutOfRangeException();
            if (from == to) return;
            var item = list[from]; list.RemoveAt(from); list.Insert(to, item);
        }
        internal static void Insert<T>(IList<T> list, int index, IEnumerable<T> items) {
            index = Math.Max(0, Math.Min(index, list.Count));
            foreach (var item in items) list.Insert(index++, item);
        }
        internal static bool CanRemoveProfile(string id) => id != BootProfileId.DefaultGuid;
    }
}