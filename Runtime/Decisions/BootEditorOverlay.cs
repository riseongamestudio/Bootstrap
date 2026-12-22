#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Cysharp.Threading.Tasks;
using LitMotion;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace RiseOn.Bootstrap {
    internal static class BootEditorOverlay {
        internal static UniTask<BootAction> Show(BootDecisionRequest request, CancellationToken token) {
            return Show(request, token, EditorUserBuildSettings.activeBuildTarget is BuildTarget.iOS, () => EditorGUIUtility.isProSkin);
        }
        internal static UniTask<BootAction> Show(BootDecisionRequest request, CancellationToken token, bool ios, Func<bool> readDark) {
            token.ThrowIfCancellationRequested();
            var unityThread = SynchronizationContext.Current ?? throw new InvalidOperationException("Show a Boot decision on the Unity thread.");
            var ready = new TaskCompletionSource<BootAction>(TaskCreationOptions.RunContinuationsAsynchronously);
            var root = new GameObject("Bootstrap Native dialog (Editor)");
            UnityEngine.Object.DontDestroyOnLoad(root);
            var panel = ScriptableObject.CreateInstance<PanelSettings>();
            panel.sortingOrder = BootSettings.Session.decisionSortingOrder;
            panel.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            panel.referenceResolution = new(390, 844);
            panel.match = .5f;
            panel.themeStyleSheet = Resources.Load<ThemeStyleSheet>("BootDecisionTheme");
            if (panel.themeStyleSheet == null) {
                UnityEngine.Object.Destroy(root); UnityEngine.Object.Destroy(panel);
                throw new InvalidOperationException("Bootstrap's decision theme is missing.");
            }
            var document = root.AddComponent<UIDocument>();
            document.panelSettings = panel;
            var overlay = document.rootVisualElement;
            overlay.name = "BootDecision";
            overlay.style.flexGrow = 1;
            overlay.style.alignItems = Align.Center;
            overlay.style.justifyContent = Justify.Center;
            overlay.style.backgroundColor = new Color(0, 0, 0, .4f);
            overlay.style.opacity = 0;
            var card = new VisualElement { name = ios ? "iOS Alert" : "Android Alert" };
            card.style.width = ios ? 280 : 320;
            card.style.maxWidth = Length.Percent(95);
            card.style.maxHeight = Length.Percent(95);
            card.style.paddingLeft = card.style.paddingRight = 24;
            card.style.paddingTop = 20; card.style.paddingBottom = 16;
            card.style.borderTopLeftRadius = card.style.borderTopRightRadius = card.style.borderBottomLeftRadius = card.style.borderBottomRightRadius = ios ? 14 : 20;
            card.AddToClassList("boot-card");
            overlay.Add(card);
            var scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.style.flexShrink = 1;
            card.Add(scroll);
            var title = Label(request.Title, 20, ios);
            title.style.unityFontStyleAndWeight = FontStyle.Bold;
            scroll.Add(title);
            scroll.Add(Label(request.Message, 16, ios));
            var buttons = new List<Button>();
            var picked = false;
            var closed = false;
            MotionHandle fadeIn = default, fadeOut = default;
            IVisualElementScheduledItem theme = null;
            VisualElement previousFocus = null;
            foreach (var choice in request.Choices) {
                var button = new Button(() => {
                    if (picked || closed || token.IsCancellationRequested) return;
                    picked = true;
                    foreach (var item in buttons) item.SetEnabled(false);
                    if (fadeIn.IsActive()) fadeIn.Cancel();
                    fadeOut = LMotion.Create(overlay.resolvedStyle.opacity, 0, .2f).WithScheduler(MotionScheduler.UpdateIgnoreTimeScale).WithOnComplete(() => {
                        Close(); ready.TrySetResult(choice.Action);
                    }).Bind(value => overlay.style.opacity = value);
                }) { text = choice.Label };
                button.style.minHeight = 44;
                button.style.flexShrink = 0;
                button.style.marginTop = 8;
                buttons.Add(button); scroll.Add(button);
            }
            overlay.RegisterCallback<NavigationMoveEvent>(e => { MoveFocus(e.direction is NavigationMoveEvent.Direction.Up or NavigationMoveEvent.Direction.Left or NavigationMoveEvent.Direction.Previous); e.StopPropagation(); e.PreventDefault(); });
            overlay.RegisterCallback<KeyDownEvent>(e => { if (e.keyCode is KeyCode.Tab) { MoveFocus(e.shiftKey); e.StopPropagation(); e.PreventDefault(); } });
            overlay.RegisterCallback<NavigationCancelEvent>(e => { e.StopPropagation(); e.PreventDefault(); });
            overlay.RegisterCallback<PointerDownEvent>(e => e.StopPropagation());
            overlay.RegisterCallback<PointerUpEvent>(e => e.StopPropagation());
            bool? dark = null;
            ApplyTheme();
            theme = overlay.schedule.Execute(ApplyTheme).Every(100);
            overlay.schedule.Execute(() => {
                if (closed) return;
                previousFocus = overlay.focusController?.focusedElement as VisualElement;
                if (buttons.Count > 0) buttons[0].Focus();
            }).ExecuteLater(1);
            var registration = token.Register(() => unityThread.Post(_ => {
                Close(); ready.TrySetCanceled();
            }, null));
            _ = ready.Task.ContinueWith(_ => registration.Dispose(), TaskScheduler.Default);
            fadeIn = LMotion.Create(0, 1, .2f).WithScheduler(MotionScheduler.UpdateIgnoreTimeScale).Bind(value => overlay.style.opacity = value);
            return ready.Task.AsUniTask();

            void Close() {
                if (closed) return;
                closed = true;
                if (fadeIn.IsActive()) fadeIn.Cancel();
                if (fadeOut.IsActive()) fadeOut.Cancel();
                theme?.Pause();
                overlay.RemoveFromHierarchy();
                UnityEngine.Object.Destroy(root); UnityEngine.Object.Destroy(panel);
                previousFocus?.Focus();
            }
            void MoveFocus(bool backward) {
                var index = buttons.FindIndex(x => ReferenceEquals(x, overlay.focusController.focusedElement));
                if (buttons.Count > 0) buttons[index < 0 ? (backward ? buttons.Count - 1 : 0) : (index + (backward ? buttons.Count - 1 : 1)) % buttons.Count].Focus();
            }
            void ApplyTheme() {
                var value = readDark();
                if (dark == value) return;
                dark = value;
                RiseOn.Core.UIToolkitTheme.Apply(overlay, value);
                overlay.EnableInClassList("boot-dark", value);
                overlay.EnableInClassList("boot-light", !value);
            }
            static Label Label(string value, int size, bool ios) {
                var label = new Label(value);
                label.style.fontSize = size;
                label.style.whiteSpace = WhiteSpace.Normal;
                label.style.flexShrink = 0;
                label.style.marginBottom = 12;
                label.style.unityTextAlign = ios ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft;
                return label;
            }
        }
    }
}
#endif