using System;
using System.Collections.Generic;
using System.Linq;
using RiseOn.Core.Editor;
using RiseOn.Core.Editor.SearchWindow;
using Sirenix.OdinInspector;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RiseOn.Bootstrap.Editor {
    internal sealed partial class BootSettingsProvider {
        private readonly SectionRows profileRows = new();
        private readonly SectionRows sceneRows = new();
        private readonly SectionRows shaderRows = new();
        private readonly List<ShaderVariantCollection> pickedShaders = new();
        private bool shaderDropLit;
        private bool sceneDropLit;

        private void DrawProfileList(BootSettings settings) {
            const string key = "Bootstrap.Profiles";
            using var section = Section.Foldout(key, "Profiles", "Select a profile to edit its registered steps. Names keep their immutable profile IDs.", buttons: 1, padded: false, showArrow: settings.profiles.Count > 0);
            SectionRows.AddButton<object>(section, 0, "profile", null, _ => {
                Change(settings, () => {
                    var item = new BootProfileSettings { name = "Profile" + settings.profiles.Count };
                    settings.profiles.Add(item); profileId = item.id;
                });
                SessionState.SetBool(key, true);
            });
            if (!section.Open) return;
            BootProfileSettings removing = null;
            Mark(null, "Profiles");
            profileRows.Draw(settings.profiles.Count, i => {
                var profile = settings.profiles[i];
                using var row = new EditorGUILayout.HorizontalScope();
                if (GUILayout.Toggle(profile == Profile, "Select", EditorStyles.miniButton, GUILayout.Width(64)) && profile != Profile) SelectProfile(profile.id);
                if (!BootPageRules.CanRemoveProfile(profile.id)) EditorGUILayout.LabelField("Default · Built-in", Section.CutLabel);
                else {
                    var name = EditorGUILayout.TextField(profile.name);
                    if (name != profile.name) Change(settings, () => profile.name = name);
                }
                using (new EditorGUI.DisabledScope(!BootPageRules.CanRemoveProfile(profile.id))) {
                    var rect = GUILayoutUtility.GetRect(Section.ButtonWidth, EditorGUIUtility.singleLineHeight, GUILayout.Width(Section.ButtonWidth));
                    if (Section.IconButton(rect, SdfIconType.X, "Remove profile")) removing = profile;
                }
            }, "Add a profile.", (from, to) => Change(settings, () => BootPageRules.Move(settings.profiles, from, to)),
                isSelected: i => settings.profiles[i].id == Profile?.id, select: (i, _) => SelectProfile(settings.profiles[i].id));
            if (removing != null) RemoveProfile(settings, removing);
        }
        private void SelectProfile(string id) { profileId = id; Refresh(); }
        private void RemoveProfile(BootSettings settings, BootProfileSettings profile) {
            if (!BootPageRules.CanRemoveProfile(profile.id)) return;
            Run(() => {
                BootProfilesFile.CheckRemoval(profile.id);
                if (EditorUtility.DisplayDialog("Remove boot profile", "Remove " + profile.name + "? Review caller usages with Preview renames first.", "Remove profile", "Keep profile"))
                    Change(settings, () => {
                        settings.profiles.Remove(profile);
                        if (profileId == profile.id) profileId = BootProfileId.DefaultGuid;
                    });
            });
        }
        private void DrawSceneProfiles(BootSettings settings) {
            const string key = "Bootstrap.SceneProfiles";
            Rect bar;
            var type = Event.current.type;
            using (var section = Section.Foldout(key, "Scene profiles", "Auto uses the initial active scene, then the unassigned-scene profile. Later scene changes never activate boot again.", buttons: 1, padded: false, showArrow: settings.scenes.Count > 0)) {
                bar = section.Bar;
                SectionRows.AddButton<object>(section, 0, "active scene binding", null, _ => Run(() => {
                    var path = UnityEngine.SceneManagement.SceneManager.GetActiveScene().path;
                    var guid = AssetDatabase.AssetPathToGUID(path);
                    if (string.IsNullOrEmpty(guid)) throw new InvalidOperationException("Save the active scene before binding it.");
                    if (settings.scenes.Any(x => x.sceneGuid == guid)) throw new InvalidOperationException("The active scene is already bound.");
                    Change(settings, () => settings.scenes.Add(new BootSceneProfile { sceneGuid = guid, profile = Profile.id }));
                    SessionState.SetBool(key, true);
                }));
                Mark(null, "SceneProfiles");
                if (section.Open) sceneRows.Draw(settings.scenes.Count, i => {
                    var binding = settings.scenes[i];
                    SceneField("Initial scene", AssetDatabase.GUIDToAssetPath(binding.sceneGuid), path => Change(settings, () => binding.sceneGuid = AssetDatabase.AssetPathToGUID(path)));
                    ChoiceFieldUtility.Value(new GUIContent("Profile"), settings.profiles.Select(x => (x.name, x.id)).ToArray(), binding.profile, value => Change(settings, () => binding.profile = value));
                }, "Every scene uses the unassigned-scene profile.",
                    (from, to) => Change(settings, () => BootPageRules.Move(settings.scenes, from, to)),
                    i => Change(settings, () => settings.scenes.RemoveAt(i)), "Remove scene binding",
                    takes: obj => obj is SceneAsset, drop: (index, objects) => DropScenes(settings, index, objects));
            }
            HandleHeaderDrop(bar, type, obj => obj is SceneAsset, objects => DropScenes(settings, settings.scenes.Count, objects), ref sceneDropLit);
        }
        private void DropScenes(BootSettings settings, int index, IReadOnlyList<Object> objects) {
            if (!GUI.enabled) return;
            var known = new HashSet<string>(settings.scenes.Select(x => x.sceneGuid));
            var additions = objects.OfType<SceneAsset>().Select(x => AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(x)))
                .Where(guid => !string.IsNullOrEmpty(guid) && known.Add(guid))
                .Select(guid => new BootSceneProfile { sceneGuid = guid, profile = Profile.id }).ToArray();
            if (additions.Length == 0) return;
            Change(settings, () => BootPageRules.Insert(settings.scenes, index, additions));
            SessionState.SetBool("Bootstrap.SceneProfiles", true);
        }
        private void DrawShaders(BootSettings settings) {
            const string key = "Bootstrap.Shaders";
            if (!GUI.enabled) pickedShaders.Clear();
            if (pickedShaders.Count > 0) {
                var picked = pickedShaders.ToArray(); pickedShaders.Clear();
                Change(settings, () => BootPageRules.Insert(settings.shaders, settings.shaders.Count, picked));
            }
            Rect bar;
            var type = Event.current.type;
            using (var section = Section.Foldout(key, "Shader collections", "Collections warmed before startup. Add an asset or None; drop multiple collection assets in order.", buttons: 1, padded: false, showArrow: settings.shaders.Count > 0)) {
                bar = section.Bar;
                SectionRows.AddButton<object>(section, 0, "shader collection", null, _ => {
                    var window = Sirenix.Utilities.Editor.GUIHelper.CurrentWindow;
                    ObjectSearchWindow.Open(section.ButtonRect(0), "Shader collection", node => {
                        if (!ReferenceEquals(active, this)) return;
                        if (node.Data is Object obj && !(obj is ShaderVariantCollection)) return;
                        pickedShaders.Add(node.Data as ShaderVariantCollection);
                        SessionState.SetBool(key, true);
                        if (window) window.Repaint();
                    }, typeof(ShaderVariantCollection), null, false);
                });
                if (section.Open) shaderRows.Draw(settings.shaders.Count, i => {
                    var value = (ShaderVariantCollection)EditorGUILayout.ObjectField(settings.shaders[i], typeof(ShaderVariantCollection), false);
                    if (value != settings.shaders[i]) Change(settings, () => settings.shaders[i] = value);
                }, "Add or drop shader collections.",
                    (from, to) => Change(settings, () => BootPageRules.Move(settings.shaders, from, to)),
                    i => Change(settings, () => settings.shaders.RemoveAt(i)), "Remove shader collection",
                    takes: TakesShader, drop: (index, objects) => DropShaders(settings, index, objects));
            }
            HandleHeaderDrop(bar, type, TakesShader, objects => DropShaders(settings, settings.shaders.Count, objects), ref shaderDropLit);
        }
        private static bool TakesShader(Object obj) => obj is ShaderVariantCollection && EditorUtility.IsPersistent(obj);
        private void DropShaders(BootSettings settings, int index, IReadOnlyList<Object> objects) {
            if (!GUI.enabled) return;
            var collections = objects.Where(TakesShader).Cast<ShaderVariantCollection>().ToArray();
            if (collections.Length == 0) return;
            Change(settings, () => BootPageRules.Insert(settings.shaders, index, collections));
            SessionState.SetBool("Bootstrap.Shaders", true);
        }
        private static void HandleHeaderDrop(Rect bar, EventType type, Func<Object, bool> takes, Action<IReadOnlyList<Object>> drop, ref bool lit) {
            var previous = lit;
            if (!GUI.enabled || type is EventType.DragExited || SectionRows.HasDragEnded(type)) lit = false;
            else if (type is EventType.DragUpdated or EventType.DragPerform) {
                var objects = Event.current.type is EventType.Used || !bar.Contains(Event.current.mousePosition) ? null : DragAndDrop.objectReferences.Where(takes).ToArray();
                lit = objects is { Length: > 0 };
                if (lit) {
                    DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
                    if (type is EventType.DragPerform) { DragAndDrop.AcceptDrag(); drop(objects); lit = false; }
                    Event.current.Use();
                }
            }
            if (lit) Section.DrawDropLight(GUILayoutUtility.GetLastRect());
            if (previous != lit) RepaintUtility.Request();
        }
    }
}