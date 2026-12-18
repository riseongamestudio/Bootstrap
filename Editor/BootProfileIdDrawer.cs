using System;
using System.Linq;
using RiseOn.Core.Editor;
using Sirenix.OdinInspector.Editor;
using UnityEditor;
using UnityEngine;

namespace RiseOn.Bootstrap.Editor {
    internal static class BootProfileField {
        internal static void Draw(Rect rect, GUIContent label, string guid, Action<string> set) {
            var choices = BootSettings.Current.profiles.Select(x => (x.name, x.id)).ToList();
            var missing = !choices.Any(x => x.id == guid);
            if (missing) choices.Add(("Missing profile: " + (guid ?? "<empty>"), guid));
            var previous = GUI.color;
            if (missing) GUI.color = new Color(1, .4f, .4f);
            ChoiceFieldUtility.Value(EditorGUI.PrefixLabel(rect, label), choices, guid, set);
            GUI.color = previous;
        }
    }
    [CustomPropertyDrawer(typeof(BootProfileId))]
    internal sealed class BootProfileIdDrawer : PropertyDrawer {
        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label) {
            var field = property.FindPropertyRelative("guid");
            EditorGUI.BeginProperty(position, label, property);
            BootProfileField.Draw(position, label, field.stringValue, value => { field.stringValue = value; property.serializedObject.ApplyModifiedProperties(); DeferredSave.Request(property.serializedObject.targetObject); });
            EditorGUI.EndProperty();
        }
    }
    internal sealed class BootProfileIdOdinDrawer : OdinValueDrawer<BootProfileId> {
        protected override void DrawPropertyLayout(GUIContent label) {
            BootProfileField.Draw(EditorGUILayout.GetControlRect(), label ?? GUIContent.none, ValueEntry.SmartValue.Guid, value => ValueEntry.SmartValue = new BootProfileId(value));
        }
    }
}