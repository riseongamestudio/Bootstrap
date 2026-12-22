using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace RiseOn.Bootstrap.Tests {
    [PrebuildSetup(typeof(Testing.BootTestSetup))]
    public class BootLoadingTests {
        [Test] public void VisualNeverLeadsTargetAndDropsAfterRetry() {
            var root = new GameObject("Loading view test");
            try {
                var view = root.AddComponent<LoadingViewTest>();
                view.Setup();
                var state = State(.8f, 1, false);
                for (var i = 0; i < 60; i++) view.Draw(state);
                Assert.That(view.Visual, Is.LessThanOrEqualTo(.8f));
                Assert.That(view.Visual, Is.GreaterThan(0));
                view.Draw(State(.1f, 2, false));
                Assert.That(view.Visual, Is.LessThanOrEqualTo(.1f));
            } finally { Object.DestroyImmediate(root); }
        }

        [Test] public void IndeterminateHidesPercentAndUnchangedSnapshotDoesNotRewriteText() {
            var root = new GameObject("Loading view test");
            try {
                var view = root.AddComponent<LoadingViewTest>();
                view.Setup();
                var state = State(.5f, 1, true);
                view.Draw(state);
                Assert.That(view.Percent.text, Is.Empty);
                Assert.That(view.Status.text, Is.EqualTo("Preparing"));
                var writes = view.Status.Writes;
                for (var i = 0; i < 30; i++) view.Draw(state);
                Assert.That(view.Status.Writes, Is.EqualTo(writes));
            } finally { Object.DestroyImmediate(root); }
        }

        [Test] public void WaitingForPlayerShowsHonestTextAndStopsRotation() {
            var root = new GameObject("Loading view test");
            try {
                var view = root.AddComponent<LoadingViewTest>();
                view.Setup();
                var state = State(.5f, 1, true);
                state.Steps[0].State = BootState.WaitingForPlayer;
                view.Draw(state);
                Assert.That(view.Status.text, Is.EqualTo("Waiting for your response"));
                state.Version++; state.ActiveSeconds = 100; view.Draw(state);
                Assert.That(view.Status.text, Is.EqualTo("Waiting for your response"));
            } finally { Object.DestroyImmediate(root); }
        }

        [Test] public void AParentCanvasKeepsItsSortingOrder() {
            var parent = new GameObject("Game canvas", typeof(Canvas));
            try {
                parent.GetComponent<Canvas>().sortingOrder = 7;
                var child = new GameObject("Loading view test", typeof(RectTransform));
                child.transform.SetParent(parent.transform);
                child.AddComponent<LoadingViewTest>().Wake();
                Assert.That(parent.GetComponent<Canvas>().sortingOrder, Is.EqualTo(7));
            } finally { Object.DestroyImmediate(parent); }
        }

        private static BootSnapshot State(float target, int attempt, bool indeterminate) {
            return new BootSnapshot {
                Session = 1, Version = attempt, Target = target, Indeterminate = indeterminate,
                Steps = new[] { new BootStepSnapshot { Id = "a", Name = "Prepare", Enabled = true, State = BootState.Running, Attempt = attempt, Stage = "Initialize", WaitingText = "Waiting for your response", Text = new[] { "Preparing", "Preparing more" } } }
            };
        }
    }

    internal class LoadingViewTest : BootLoadingView {
        internal CountingText Status => (CountingText)stage;
        internal Text Percent => percent;
        internal void Setup() {
            stage = new GameObject("Stage", typeof(RectTransform)).AddComponent<CountingText>();
            stage.transform.SetParent(transform);
            percent = new GameObject("Percent", typeof(RectTransform)).AddComponent<Text>();
            percent.transform.SetParent(transform);
        }
        internal void Wake() { Awake(); }
        internal void Draw(BootSnapshot snapshot) { Render(snapshot, .016f); }
    }
    internal class CountingText : Text {
        internal int Writes { get; private set; }
        public override string text { get => base.text; set { Writes++; base.text = value; } }
    }
}