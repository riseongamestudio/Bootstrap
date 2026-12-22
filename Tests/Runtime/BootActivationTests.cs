using System;
using System.Collections;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using UnityEngine.TestTools;

namespace RiseOn.Bootstrap.Tests {
    [PrebuildSetup("RiseOn.Bootstrap.Testing.BootTestSetup")]
    public class BootActivationTests {
        internal enum Stage { Initialize }
        internal sealed class Service : BootStep {
            internal int calls;
            public override BootStepSettings CreateDefaults() { return new() { Stages = { new("Initialize", "Service") } }; }
            public override void Declare(BootDeclaration declaration) { declaration.Stages<Stage>(); }
            public override UniTask<BootResult> ExecuteAsync(BootContext context, CancellationToken token) { calls++; context.Begin(Stage.Initialize); return UniTask.FromResult(BootResult.Succeeded()); }
        }
        [UnityTest] public IEnumerator StartReturnsOneRunRejectsOtherProfilesAndSurvivesSceneChanges() {
            var catalog = BootCatalog.runtime.Values.ToArray();
            BootstrapSdk.Reset();
            var settings = BootSettings.Current;
            var original = settings.profiles.ToArray();
            var service = new Service();
            var first = BootProfileSettings.Default(); var other = new BootProfileSettings { name = "Other" };
            settings.profiles.Clear(); settings.profiles.Add(first); settings.profiles.Add(other);
            BootCatalog.RegisterStages(new[] { Stage.Initialize }, new[] { "Initialize" });
            BootCatalog.Register("ActivationTest:Service", () => service, false);
            Assert.Throws<InvalidOperationException>(() => BootstrapSdk.Start(BootProfileId.Default));
            BootstrapSdk.CatalogReady();
            try {
                Assert.That(BootstrapSdk.IsReady, Is.False);
                var early = BootstrapSdk.WhenReady().AsTask();
                Assert.Throws<InvalidOperationException>(() => BootstrapSdk.Start(new BootProfileId("99999999999999999999999999999999")));
                Assert.That(BootstrapSdk.Snapshot, Is.Null);
                var wrongThread = Task.Run(() => {
                    try { BootstrapSdk.Start(BootProfileId.Default); return (Exception)null; }
                    catch (Exception error) { return error; }
                }).GetAwaiter().GetResult();
                Assert.That(wrongThread, Is.TypeOf<InvalidOperationException>());
                Assert.That(wrongThread.Message, Does.Contain("main thread"));
                var run = BootstrapSdk.Start(BootProfileId.Default);
                Assert.That(BootstrapSdk.Start(BootProfileId.Default), Is.SameAs(run));
                Assert.Throws<InvalidOperationException>(() => BootstrapSdk.Start(new BootProfileId(other.id)));
                var scene = UnityEngine.SceneManagement.SceneManager.CreateScene("Activation additive");
                for (var i = 0; i < 30 && !early.IsCompleted; i++) yield return null;
                Assert.That(early.IsCompletedSuccessfully, Is.True, "A wait that began before the start ends with the boot.");
                Assert.That(run.IsReady && BootstrapSdk.IsReady, Is.True);
                Assert.That(service.calls, Is.EqualTo(1));
                Assert.That(BootstrapSdk.LoopCount(), Is.EqualTo(1));
                Assert.That(run.Report.Profile, Is.EqualTo(BootProfileId.Default));
                yield return UnityEngine.SceneManagement.SceneManager.UnloadSceneAsync(scene);
                BootstrapSdk.Stop();
                Assert.That(BootstrapSdk.Start(BootProfileId.Default), Is.SameAs(run));
            } finally {
                settings.profiles.Clear(); settings.profiles.AddRange(original);
                BootstrapSdk.Reset();
                foreach (var entry in catalog) BootCatalog.Register(entry.id, entry.factory, false);
                BootstrapSdk.CatalogReady();
            }
        }
    }
}