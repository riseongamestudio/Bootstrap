using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using RiseOn.Bootstrap.Editor;

namespace RiseOn.Bootstrap.Tests {
    public class BootPageAlignmentTests {
        [Test] public void CaptionsHideImplementationSuffixesAndKeys() {
            var cases = new Dictionary<string, string> {
                ["DataBootStep"] = "Data", ["AchievementBootStep"] = "Achievement",
                ["AchievementCloudBootStep"] = "Achievement Cloud", ["AudioBootStep"] = "Audio",
                ["LocalizationStep"] = "Localization", ["Data.Cloud"] = "Data Cloud",
                ["Analytics Firebase"] = "Analytics Firebase", ["Analytics AppsFlyer"] = "Analytics AppsFlyer",
                ["Initialize Addressables"] = "Initialize Addressables", ["Scene: prepare Home"] = "Scene: prepare Home",
                ["UIBootStep"] = "UI", ["HTTPServiceStep"] = "HTTP Service", ["Remote_Config"] = "Remote Config",
                ["Notification.Cloud"] = "Notification Cloud", ["Auth"] = "Auth", ["Step"] = "Step"
            };
            foreach (var item in cases) Assert.That(BootPageRules.Caption(item.Key), Is.EqualTo(item.Value), item.Key);
            Assert.That(BootPageRules.Caption(null), Is.EqualTo("Step"));
            Assert.That(BootPageRules.Caption("   "), Is.EqualTo("Step"));
        }
        [Test] public void ReorderPreservesEveryIdentityAndSelectedObject() {
            for (var count = 1; count <= 8; count++) for (var from = 0; from < count; from++) for (var to = 0; to < count; to++) {
                var rows = Enumerable.Range(0, count).Select(i => new Row { Id = i.ToString(), Name = "Profile" + i }).ToList();
                var before = rows.ToArray(); var selected = rows[from];
                BootPageRules.Move(rows, from, to);
                Assert.That(rows[to], Is.SameAs(selected));
                Assert.That(rows.Select(x => x.Id).OrderBy(x => x), Is.EqualTo(before.Select(x => x.Id).OrderBy(x => x)));
                Assert.That(rows.Where(x => x != selected), Is.EqualTo(before.Where(x => x != selected)), "Unmoved profiles retain relative order.");
                foreach (var item in before) { Assert.That(rows.Contains(item), Is.True); Assert.That(item.Name, Is.EqualTo("Profile" + item.Id)); }
            }
        }
        [Test] public void MultipleDropsKeepInputOrderAndDuplicatesAtEveryLandingIndex() {
            for (var count = 0; count < 6; count++) for (var index = -1; index <= count + 1; index++) {
                var existing = Enumerable.Range(0, count).Select(i => "old" + i).ToList();
                var before = existing.ToArray();
                var dropped = new[] { "assetA", "assetB", "assetA", null };
                var landing = Math.Max(0, Math.Min(index, count));
                BootPageRules.Insert(existing, index, dropped);
                Assert.That(existing, Is.EqualTo(before.Take(landing).Concat(dropped).Concat(before.Skip(landing))));
            }
        }
        [Test] public void RemovingOneDuplicateLeavesTheOtherAndReorderIsReversible() {
            var a = new Row { Id = "A" }; var b = new Row { Id = "B" };
            var rows = new List<Row> { a, b, a, null };
            var before = rows.ToArray();
            BootPageRules.Move(rows, 0, 3); BootPageRules.Move(rows, 3, 0);
            Assert.That(rows, Is.EqualTo(before));
            rows.RemoveAt(0);
            Assert.That(rows, Is.EqualTo(new Row[] { b, a, null }));
        }
        [Test] public void DefaultCannotBeRemovedAndCustomProfileCan() {
            Assert.That(BootPageRules.CanRemoveProfile("00000000000000000000000000000001"), Is.False);
            Assert.That(BootPageRules.CanRemoveProfile("ba759df402684ca0886fc6a4a19b9df1"), Is.True);
        }
        [Test] public void InvalidReorderDoesNotMutateTheList() {
            var rows = new List<string> { "first", "second" };
            Assert.Throws<ArgumentOutOfRangeException>(() => BootPageRules.Move(rows, -1, 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => BootPageRules.Move(rows, 0, 2));
            Assert.That(rows, Is.EqualTo(new[] { "first", "second" }));
        }
        private sealed class Row { internal string Id; internal string Name; }
    }
}