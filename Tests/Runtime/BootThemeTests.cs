using NUnit.Framework;
using UnityEngine;
using Image = UnityEngine.UI.Image;

namespace RiseOn.Bootstrap.Tests {
    [UnityEngine.TestTools.PrebuildSetup("RiseOn.Bootstrap.Testing.BootTestSetup")]
    public class BootThemeTests {
        [Test] public void ViewWithoutAThemeKeepsItsAuthoredColors() {
            var loading = new GameObject("Authored loading", typeof(Image), typeof(ThemeLoadingFixture));
            try {
                var image = loading.GetComponent<Image>(); image.color = Color.magenta;
                var theme = loading.GetComponent<ThemeLoadingFixture>(); theme.Theme = null; theme.Paint();
                Assert.That(image.color, Is.EqualTo(Color.magenta));
                theme.Theme = true; theme.Paint(); Assert.That(image.color.r, Is.EqualTo(.035f));
                theme.Theme = false; theme.Paint(); Assert.That(image.color.r, Is.EqualTo(.96f));
            } finally { Object.DestroyImmediate(loading); }
        }
        [Test] public void DefaultThemeFollowsThePlatform() {
            var loading = new GameObject("Platform loading", typeof(Image), typeof(PlatformLoadingFixture));
            try { Assert.DoesNotThrow(loading.GetComponent<PlatformLoadingFixture>().Paint); }
            finally { Object.DestroyImmediate(loading); }
        }
    }
    public class PlatformLoadingFixture : BootLoadingTheme { public void Paint() { OnApplicationFocus(true); } }
    public class ThemeLoadingFixture : PlatformLoadingFixture {
        internal bool? Theme;
        protected override bool? ReadTheme() { return Theme; }
    }
}