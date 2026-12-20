using System;
using NUnit.Framework;
using RiseOn.Core.Editor;

namespace RiseOn.Bootstrap.Editor.Tests {
    // These boundary tests also run outside Unity against the real compiled Editor assemblies.
    public sealed class BootstrapActionContractTests {
        [Test] public void DescriptorsAreHeadlessMutationsWithStableRequestIdsAndNoUndoClaim() {
            foreach (var id in new[] { BootstrapAction.Create, BootstrapAction.ApplyProfiles }) {
                var descriptor = new BootstrapAction(id).Descriptor;
                Assert.AreEqual(id, descriptor.id); Assert.IsTrue(descriptor.headless);
                Assert.AreEqual(ActionKind.Mutation, descriptor.kind);
                Assert.IsTrue(descriptor.requiresRequestId); Assert.IsFalse(descriptor.undo);
                Assert.AreEqual(id == BootstrapAction.ApplyProfiles, descriptor.requiresRecompile);
            }
        }
        [Test] public void BothActionsUseTheSameStrictEmptyInputContract() {
            Assert.AreEqual("{}", ActionInput.Schema<EmptyActionInput>());
            Assert.IsNotNull(ActionInput.Parse<EmptyActionInput>("{}"));
        }
        [TestCase(BootstrapAction.Create, "{\"refactorCallers\":true}")]
        [TestCase(BootstrapAction.ApplyProfiles, "{\"unknown\":true}")]
        [TestCase(BootstrapAction.ApplyProfiles, "{\"refactorCallers\":1}")]
        [TestCase(BootstrapAction.ApplyProfiles, "{\"refactorCallers\":\"true\"}")]
        [TestCase(BootstrapAction.ApplyProfiles, "{\"refactorCallers\":null}")]
        [TestCase(BootstrapAction.ApplyProfiles, "{\"refactorCallers\":true,\"refactorCallers\":false}")]
        public void InvalidInputIsRejectedBeforeAnyUnityReadsOrWrites(string id, string json) {
            Assert.Throws<ArgumentException>(() => new BootstrapAction(id).Preview(json));
        }
        [Test] public void UnknownActionIsRejectedInsteadOfFallingThroughToCreation() {
            Assert.Throws<ArgumentException>(() => new BootstrapAction("bootstrap.unknown"));
        }
        [Test] public void MissingOrWrongActionPlanIsRejectedBeforeUnityAccess() {
            var action = new BootstrapAction(BootstrapAction.Create);
            Assert.AreEqual("stalePlan", action.Apply(null, "revision").status);
            Assert.AreEqual("stalePlan", action.Apply(new ActionPlan { actionId = BootstrapAction.ApplyProfiles }, "revision").status);
        }
    }
}