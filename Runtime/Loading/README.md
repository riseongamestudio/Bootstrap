# Loading UI

[Overview](../../README.md)

Dev places BootLoading.prefab or BootLoadingView directly in the loading scene to display Boot progress. Scene owns Load/Activate and loading scene lifecycle; Bootstrap does not create loading views or maintain scene configuration.

The view author uses uGUI because loading only draws, assigns Image Filled, Stage/Percent Text and CanvasGroup; Setup Editor receives child. BootLoadingView gets Canvas sorting order from settings (default 10000). Sample prefab has BootLoadingTheme according to Android/iOS, Windows app theme or Editor skin, updated when changed. On macOS/Linux/WebGL, the component retains its prefab color; The author inherits and overrides `ReadTheme()` and returns `true` / `false` when there is a separate theme source, or `null` to own the colors. The game removes the theme component when owning its own art. Prefab has raycast barrier, no EventSystem; Game configures input when raycast uGUI is needed.

View only writes fields when the value changes, reads Snapshot according to Version and smooth bar each frame. Visual does not exceed target; Retry lowers the bar according to target. Stage unknown hidden %. Text rotates according to active clock, stops when modal/app background. Waiting/error uses explicit state. No fake creep or minimum loading.

Dev configures LoadingSceneBinding and BootLoadingExit of Scene to leave loading after readiness; BootLoadingView does not activate or deactivate the scene itself. Closing a private view does not cancel booting. Games that use inputs other than uGUI must maintain a corresponding barrier.
