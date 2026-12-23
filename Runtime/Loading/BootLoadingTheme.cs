using RiseOn.Core.PlatformKit;
using UnityEngine;
using UnityEngine.UI;

namespace RiseOn.Bootstrap {
    [RequireComponent(typeof(BootLoadingView))]
    public class BootLoadingTheme : MonoBehaviour {
        private bool? dark;
        /// <summary>Return null to preserve authored colors; otherwise return the current light/dark preference.</summary>
        protected virtual bool? ReadTheme() { return PlatformAppearance.IsDark; }
        protected virtual void OnEnable() { Apply(); }
        // The player leaves the app to change the theme.
        protected virtual void OnApplicationFocus(bool focused) { if (focused) Apply(); }
        private void Apply() {
            var theme = ReadTheme();
            if (!theme.HasValue || dark == theme) return;
            dark = theme;
            var value = theme.Value;
            var background = GetComponent<Image>();
            if (background != null) background.color = value ? new(.035f, .055f, .09f) : new(.96f, .97f, .99f);
            foreach (var label in GetComponentsInChildren<Text>(true)) label.color = value ? Color.white : new(.1f, .1f, .1f);
            var track = transform.Find("Progress track");
            if (track != null) track.GetComponent<Image>().color = value ? new(.16f, .2f, .27f) : new(.75f, .79f, .84f);
        }
    }
}