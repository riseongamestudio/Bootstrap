using System;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.LowLevel;

namespace RiseOn.Bootstrap {
    public static class BootstrapSdk {
        private struct Loop { }
        private static BootSession session;
        private static long serial;
        private static bool testing;
        private static BootRun run;
        private static bool activating, catalogReady;
        private static int thread;
        internal static Func<string> editorSceneGuid;
        public static BootSnapshot Snapshot => session?.Snapshot;
        public static Task Completed => run?.Completed ?? throw new InvalidOperationException("Boot has not been activated. Call BootstrapSdk.Start(profile), or let Auto activate after the first scene loads.");
        public static BootReport Report => session?.Report;
        internal static Func<bool> testMarker;
        internal static Func<System.Collections.Generic.Dictionary<string, (int Mode, double Delay)>> simulations;
        internal static BootSession Session => session;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        internal static void Reset() {
            session?.Dispose(); session = null;
            run = null; activating = catalogReady = false; thread = System.Threading.Thread.CurrentThread.ManagedThreadId;
            SetLoop(false);
            BootCatalog.Reset(); BootSettings.Clear();
            testing = testMarker?.Invoke() ?? Resources.Load<TextAsset>("RiseOnBootstrapperTestRun") != null;
            Application.quitting -= Stop;
            Application.quitting += Stop;
            Application.focusChanged -= Focus;
            Application.focusChanged += Focus;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        internal static void CatalogReady() { catalogReady = true; }

        /// <summary>Activates the app's only boot run. Call on Unity's main thread after catalog registration.</summary>
        public static BootRun Start(BootProfileId profile) {
            if (System.Threading.Thread.CurrentThread.ManagedThreadId != thread) throw new InvalidOperationException("Call BootstrapSdk.Start on Unity's main thread.");
            if (!Application.isPlaying) throw new InvalidOperationException("BootstrapSdk.Start is available only while the app is running.");
            if (!catalogReady) throw new InvalidOperationException("Boot catalog registration has not completed. Call Start from Awake, Start, or later on Unity\'s main thread.");
            if (run != null) {
                if (run.Profile != profile) throw new InvalidOperationException($"Boot already started with profile {run.Profile}; cannot start profile {profile} in the same app session.");
                return run;
            }
            if (activating) throw new InvalidOperationException("Boot activation is reentrant. Step factories must not call BootstrapSdk.Start.");
            activating = true;
            try {
                BootSettings.Current.Profile(profile);
                BootSettings.Freeze();
                var entries = new System.Collections.Generic.List<(string, BootStep)>();
                var constructionErrors = new System.Collections.Generic.List<string>();
                foreach (var entry in BootCatalog.runtime.Values) {
                    try { entries.Add((entry.id, entry.factory() ?? throw new InvalidOperationException("Factory returned null."))); }
                    catch (Exception exception) { constructionErrors.Add(entry.id + ": step construction failed: " + exception); }
                }
                var plan = new BootPlan(entries, BootSettings.Session.Profile(profile));
                plan.errors.AddRange(BootCatalog.errors); plan.errors.AddRange(constructionErrors);
                IBootDecisionWindow window = null;
                var settings = BootSettings.Session;
                try {
                    window = settings.decisionViewPrefab != null ? new PrefabBootWindow(settings.decisionViewPrefab, settings.decisionSortingOrder) : BootCatalog.native?.Invoke();
                } catch (Exception exception) { plan.errors.Add("Decision window construction failed: " + exception); }
                session = new BootSession(++serial, plan, window, () => BootCatalog.native?.Invoke() ?? throw new InvalidOperationException("Native decision window is unavailable."), simulations: simulations?.Invoke(), profile: profile);
                run = new BootRun(profile, session);
                foreach (var error in plan.errors) Debug.LogError("Bootstrap configuration: " + error);
                SetLoop(true);
                session.Start();
                return run;
            } finally { activating = false; }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoStart() {
            if (testing || run != null || !BootSettings.Current.autoStart) return;
            Start(BootSettings.Current.ResolveScene(0, Application.isEditor ? editorSceneGuid?.Invoke() : null));
        }
        private static void Tick() {
            if (session == null) return;
            session.Tick();
        }
        private static void Focus(bool focused) {
            if (!Application.isEditor) SetPaused(!focused);
        }
        internal static void SetPaused(bool paused) { if (session != null) session.Paused = paused; }
        internal static void Stop() { session?.Dispose(); SetLoop(false); }
        internal static int LoopCount() { return Count(PlayerLoop.GetCurrentPlayerLoop());
            static int Count(PlayerLoopSystem loop) { return (loop.type == typeof(Loop) ? 1 : 0) + (loop.subSystemList?.Sum(Count) ?? 0); }
        }
        private static void SetLoop(bool install) {
            var loop = PlayerLoop.GetCurrentPlayerLoop();
            Remove(ref loop);
            if (install) {
                var children = loop.subSystemList.ToList();
                children.Add(new PlayerLoopSystem { type = typeof(Loop), updateDelegate = Tick });
                loop.subSystemList = children.ToArray();
            }
            PlayerLoop.SetPlayerLoop(loop);
            static void Remove(ref PlayerLoopSystem loop) {
                if (loop.subSystemList == null) return;
                var children = loop.subSystemList.Where(x => x.type != typeof(Loop)).ToArray();
                for (var i = 0; i < children.Length; i++) Remove(ref children[i]);
                loop.subSystemList = children;
            }
        }
    }
}