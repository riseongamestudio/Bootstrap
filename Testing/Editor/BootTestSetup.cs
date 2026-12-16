using System;
using System.IO;
using UnityEditor;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;
using UnityEngine.TestTools;

namespace RiseOn.Bootstrap.Testing {
    public sealed class BootTestSetup : IPrebuildSetup, IPostBuildCleanup {
        private const string Key = "RiseOn.Bootstrap.TestRun";
        private const string Marker = "Assets/RiseOn/Bootstrap/Resources/RiseOnBootstrapperTestRun.txt";
        public void Setup() {
            SessionState.SetBool(Key, true);
            if (File.Exists(Marker) && File.ReadAllText(Marker) is not "Bootstrap isolated test run") throw new InvalidOperationException("A Bootstrap test marker already exists; clean the previous test run first.");
            Directory.CreateDirectory("Assets/RiseOn/Bootstrap/Resources");
            File.WriteAllText(Marker, "Bootstrap isolated test run");
            AssetDatabase.ImportAsset(Marker, ImportAssetOptions.ForceSynchronousImport);
            BootstrapSdk.testMarker = () => SessionState.GetBool(Key, false);
        }
        public void Cleanup() { Clean(); }
        internal static void Clean() {
            SessionState.SetBool(Key, false);
            if (File.Exists(Marker)) AssetDatabase.DeleteAsset(Marker);
        }
        [InitializeOnLoadMethod]
        private static void Install() {
            BootstrapSdk.testMarker = () => SessionState.GetBool(Key, false);
            var api = ScriptableObject.CreateInstance<TestRunnerApi>();
            api.RegisterCallbacks(new Callbacks());
            EditorApplication.quitting += Clean;
        }
        private sealed class Callbacks : IErrorCallbacks {
            public void RunStarted(ITestAdaptor testsToRun) { }
            public void RunFinished(ITestResultAdaptor result) { Clean(); }
            public void TestStarted(ITestAdaptor test) { }
            public void TestFinished(ITestResultAdaptor result) { }
            public void OnError(string message) { Clean(); }
        }
    }
}