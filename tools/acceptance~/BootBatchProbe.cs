using System;
using System.IO;
using System.Linq;
using RiseOn.Bootstrap;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

internal static class BootBatchProbe {
    public static void Run() {
        try {
            var root = new GameObject("Boot Loading", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster), typeof(CanvasGroup), typeof(BootLoadingView));
            root.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            root.GetComponent<Canvas>().sortingOrder = 0;
            root.GetComponent<CanvasScaler>().uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            root.GetComponent<CanvasScaler>().referenceResolution = new Vector2(1080, 1920);
            var background = root.AddComponent<Image>(); background.color = new Color(.035f, .055f, .09f);
            var track = Image("Progress track", root.transform, new Color(.16f, .2f, .27f), new Vector2(0, -50), new Vector2(720, 14));
            var fill = Image("Progress", track.transform, new Color(.28f, .72f, .95f), Vector2.zero, new Vector2(720, 14));
            fill.sprite = AssetDatabase.LoadAssetAtPath<Sprite>("Packages/com.riseon.bootstrap/Runtime/Loading/Progress.png");
            if (fill.sprite == null) throw new InvalidOperationException("The package progress sprite is missing.");
            fill.type = UnityEngine.UI.Image.Type.Filled; fill.fillMethod = UnityEngine.UI.Image.FillMethod.Horizontal; fill.fillAmount = 0;
            var stage = Text("Stage", root.transform, "Preparing", new Vector2(0, 25), 36);
            var percent = Text("Percent", root.transform, "", new Vector2(0, -105), 28);
            var component = new SerializedObject(root.GetComponent<BootLoadingView>());
            component.FindProperty("progress").objectReferenceValue = fill;
            component.FindProperty("stage").objectReferenceValue = stage;
            component.FindProperty("percent").objectReferenceValue = percent;
            component.FindProperty("group").objectReferenceValue = root.GetComponent<CanvasGroup>();
            component.ApplyModifiedPropertiesWithoutUndo();
            const string prefab = "Packages/com.riseon.bootstrap/Runtime/Loading/BootLoading.prefab";
            PrefabUtility.SaveAsPrefabAsset(root, prefab);
            UnityEngine.Object.DestroyImmediate(root);
            AssetDatabase.SaveAssets();
            var catalog = typeof(BootstrapSdk).Assembly.GetType("RiseOn.Bootstrap.BootCatalog");
            File.WriteAllText("../probe-result.json", JsonUtility.ToJson(new Result { ok = true, prefab = prefab, catalog = catalog != null, assemblies = AppDomain.CurrentDomain.GetAssemblies().Where(x => x.GetName().Name.StartsWith("RiseOn.Bootstrap")).Select(x => x.GetName().Name).ToArray() }, true));
            SettingsService.OpenProjectSettings("Project/RiseOn/Bootstrap");
            EditorApplication.delayCall += () => {
                try {
                    var window = Resources.FindObjectsOfTypeAll<EditorWindow>().FirstOrDefault(x => x.GetType().Name is "SettingsWindow");
                    if (window == null) throw new InvalidOperationException("Batchmode did not create a SettingsWindow.");
                    window.position = new Rect(40, 40, 760, 900); window.Repaint();
                    EditorApplication.delayCall += () => {
                        try {
                            var rect = window.position;
                            var pixels = UnityEditorInternal.InternalEditorUtility.ReadScreenPixel(rect.position, (int)rect.width, (int)rect.height);
                            var image = new Texture2D((int)rect.width, (int)rect.height); image.SetPixels(pixels); image.Apply();
                            File.WriteAllBytes("../settings-batch.png", image.EncodeToPNG());
                            UnityEngine.Object.DestroyImmediate(image);
                        } catch (Exception error) { File.WriteAllText("../settings-capture.txt", error.ToString()); }
                        EditorApplication.Exit(0);
                    };
                } catch (Exception error) { File.WriteAllText("../settings-capture.txt", error.ToString()); EditorApplication.Exit(0); }
            };
        } catch (Exception error) { Debug.LogException(error); EditorApplication.Exit(3); }

        static UnityEngine.UI.Image Image(string name, Transform parent, Color color, Vector2 position, Vector2 size) {
            var image = new GameObject(name, typeof(RectTransform), typeof(UnityEngine.UI.Image)).GetComponent<UnityEngine.UI.Image>();
            image.transform.SetParent(parent, false); image.color = color;
            var rect = (RectTransform)image.transform; rect.anchorMin = rect.anchorMax = new Vector2(.5f, .5f); rect.anchoredPosition = position; rect.sizeDelta = size;
            return image;
        }
        static UnityEngine.UI.Text Text(string name, Transform parent, string value, Vector2 position, int size) {
            var label = new GameObject(name, typeof(RectTransform), typeof(UnityEngine.UI.Text)).GetComponent<UnityEngine.UI.Text>();
            label.transform.SetParent(parent, false); label.text = value; label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); label.fontSize = size; label.color = Color.white; label.alignment = TextAnchor.MiddleCenter;
            var rect = (RectTransform)label.transform; rect.anchorMin = rect.anchorMax = new Vector2(.5f, .5f); rect.anchoredPosition = position; rect.sizeDelta = new Vector2(900, 80);
            return label;
        }
    }
    [Serializable] private sealed class Result { public bool ok; public string prefab; public bool catalog; public string[] assemblies; }
}