using System.Linq;
using NUnit.Framework;
using RiseOn.Bootstrap.Editor;
using RiseOn.Bootstrap.Testing;
using UnityEditor;
using UnityEngine.TestTools;

namespace RiseOn.Bootstrap.Tests {
    [PrebuildSetup(typeof(BootTestSetup))]
    public class BootEditorTests {
        [Test] public void GeneratedProductionCatalogContainsSharedStepsAcrossAssemblies() {
            var plan = BootPlan.Catalog();
            Assert.That(plan.nodes.Any(x => ReferenceEquals(x.step, ShaderSdk.Boot)), Is.True);
            Assert.That(BootCatalog.native, Is.Not.Null);
        }

        [Test] public void GeneratedCatalogPreservesPublicSdkFacadeIdentityIncludingBaseTypedProperties() {
            var plan = BootPlan.Catalog();
            var facades = System.AppDomain.CurrentDomain.GetAssemblies().Where(assembly => assembly.GetName().Name.StartsWith("RiseOn.") && !assembly.GetName().Name.Contains("Editor") && !assembly.GetName().Name.Contains("Test"))
                .SelectMany(assembly => assembly.GetTypes()).Where(type => !type.ContainsGenericParameters)
                .SelectMany(type => type.GetProperties(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.DeclaredOnly))
                .Where(property => typeof(BootStep).IsAssignableFrom(property.PropertyType) && property.GetIndexParameters().Length is 0).ToArray();
            Assert.That(facades.Length, Is.GreaterThan(0));
            foreach (var facade in facades) {
                var step = (BootStep)facade.GetValue(null);
                Assert.That(plan.nodes.Any(node => ReferenceEquals(node.step, step)), Is.True, facade.DeclaringType.FullName + "." + facade.Name + " must be the registered object, not a second constructed instance.");
            }
        }

        [Test] public void CatalogDoesNotOwnSceneLoading() {
            Assert.That(BootPlan.Catalog().nodes.Any(x => x.step.GetType().Assembly.GetName().Name.StartsWith("RiseOn.Bootstrap") && x.step.Lane is "SceneQueue"), Is.False);
        }

        [Test] public void SettingsButtonCreatesCanonicalAssetAndIsIdempotent() {
            const string path = "Assets/RiseOn/Bootstrap/Resources/RiseOnBootstrapperSettings.asset";
            var existed = System.IO.File.Exists(path);
            try {
                BootSettingsProvider.CreateAsset();
                var guid = AssetDatabase.AssetPathToGUID(path);
                Assert.That(guid, Is.Not.Empty);
                Assert.That(AssetDatabase.GetAssetPath(BootSettings.Current), Is.EqualTo(path));
                BootSettingsProvider.CreateAsset();
                Assert.That(AssetDatabase.AssetPathToGUID(path), Is.EqualTo(guid));
            } finally { if (!existed) { AssetDatabase.DeleteAsset(path); BootSettings.Clear(); } }
        }

        [Test] public void TestBuildMarkerDoesNotConstructTheRealAppPlan() {
            var previous = BootstrapSdk.testMarker;
            var calls = 0;
            const string Id = "IsolatedTest:ThrowingOwner";
            BootCatalog.editor.Add(Id, new BootCatalog.Entry { id = Id, factory = () => { calls++; throw new System.InvalidOperationException("Real SDK settings must not be read in an isolated test build."); } });
            try {
                BootstrapSdk.testMarker = () => true;
                new BootValidator().OnPreprocessBuild(null);
                Assert.That(calls, Is.Zero);
            } finally { BootstrapSdk.testMarker = previous; BootCatalog.editor.Remove(Id); }
        }

        [Test] public void FrozenRunSettingsLeaveTheOwnerAssetEditable() {
            var owner = BootSettings.Current;
            var previous = owner.loadingSortingOrder;
            owner.loadingSortingOrder = 10001;
            BootSettings.Freeze();
            var frozen = BootSettings.Session;
            try {
                owner.loadingSortingOrder = 10002;
                Assert.That(BootSettings.Current, Is.SameAs(owner));
                Assert.That(BootSettings.Session, Is.SameAs(frozen));
                Assert.That(frozen.loadingSortingOrder, Is.EqualTo(10001));
                Assert.That(frozen, Is.Not.SameAs(owner));
            } finally { owner.loadingSortingOrder = previous; UnityEngine.Object.DestroyImmediate(frozen); }
        }
    }
}