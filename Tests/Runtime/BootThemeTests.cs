using Cysharp.Threading.Tasks;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using Image = UnityEngine.UI.Image;
using UnityEngine.UIElements;

namespace RiseOn.Bootstrap.Tests {
    [UnityEngine.TestTools.PrebuildSetup("RiseOn.Bootstrap.Testing.BootTestSetup")]
    public class BootThemeTests {
        [Test] public void CustomDecisionThemeChangesWithoutCallingThePlatformReader() {
            var root = new GameObject("Custom decision theme", typeof(UIDocument), typeof(ThemeDecisionFixture));
            var panel = ScriptableObject.CreateInstance<PanelSettings>();
            root.GetComponent<UIDocument>().panelSettings = panel;
            try {
                var view = root.GetComponent<ThemeDecisionFixture>();
                view.Theme = true; view.Paint();
                Assert.That(view.IsDark, Is.True); Assert.That(view.Document.rootVisualElement.ClassListContains("boot-dark"), Is.True);
                view.Paint(); Assert.That(view.Writes, Is.EqualTo(1));
                view.Theme = false; view.Paint();
                Assert.That(view.Document.rootVisualElement.ClassListContains("boot-light"), Is.True);
                Assert.That(view.Document.rootVisualElement.ClassListContains("boot-dark"), Is.False);
                Assert.That(view.Writes, Is.EqualTo(2));
            } finally { Object.DestroyImmediate(root); Object.DestroyImmediate(panel); }
        }
        [Test] public void ViewOwnedAppearancePreservesAuthoredStylingAndColors() {
            var decision = new GameObject("Authored decision", typeof(UIDocument), typeof(ThemeDecisionFixture));
            var loading = new GameObject("Authored loading", typeof(Image), typeof(ThemeLoadingFixture));
            try {
                var view = decision.GetComponent<ThemeDecisionFixture>(); view.Theme = null; view.Paint();
                Assert.That(view.Writes, Is.Zero);
                Assert.Throws<System.InvalidOperationException>(() => { _ = view.IsDark; });
                var image = loading.GetComponent<Image>(); image.color = Color.magenta;
                var theme = loading.GetComponent<ThemeLoadingFixture>(); theme.Theme = null; theme.Paint();
                Assert.That(image.color, Is.EqualTo(Color.magenta));
                theme.Theme = true; theme.Paint(); Assert.That(image.color.r, Is.EqualTo(.035f));
                theme.Theme = false; theme.Paint(); Assert.That(image.color.r, Is.EqualTo(.96f));
            } finally { Object.DestroyImmediate(decision); Object.DestroyImmediate(loading); }
        }
        [Test] public void DefaultViewThemeUpdatesOnTheActualRuntimePlatform() {
            var decision = new GameObject("Platform decision", typeof(UIDocument), typeof(PlatformDecisionFixture));
            var loading = new GameObject("Platform loading", typeof(Image), typeof(PlatformLoadingFixture));
            var panel = ScriptableObject.CreateInstance<PanelSettings>();
            decision.GetComponent<UIDocument>().panelSettings = panel;
            try {
                var view = decision.GetComponent<PlatformDecisionFixture>();
                Assert.DoesNotThrow(view.Paint); Assert.DoesNotThrow(loading.GetComponent<PlatformLoadingFixture>().Paint);
#if UNITY_EDITOR
                Assert.That(view.IsDark, Is.EqualTo(UnityEditor.EditorGUIUtility.isProSkin));
#endif
            } finally { Object.DestroyImmediate(decision); Object.DestroyImmediate(loading); Object.DestroyImmediate(panel); }
        }
    }
    public class PlatformDecisionFixture : BootDecisionView {
        public void Paint() { base.Update(); }
        public override UniTask<BootAction> ShowAsync(BootDecisionRequest request, CancellationToken token) { return UniTask.FromResult(BootAction.Retry); }
    }
    public class ThemeDecisionFixture : PlatformDecisionFixture {
        internal bool? Theme;
        internal int Writes;
        protected override bool? ReadTheme() { return Theme; }
        protected override void ApplyTheme(bool value) { Writes++; base.ApplyTheme(value); }
    }
    public class PlatformLoadingFixture : BootLoadingTheme { public void Paint() { base.Update(); } }
    public class ThemeLoadingFixture : PlatformLoadingFixture {
        internal bool? Theme;
        protected override bool? ReadTheme() { return Theme; }
    }
}