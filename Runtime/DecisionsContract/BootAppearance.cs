using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using UnityEngine;

namespace RiseOn.Bootstrap {
    internal static class BootAppearance {
        [DllImport("advapi32.dll", EntryPoint = "RegGetValueW", CharSet = CharSet.Unicode)]
        private static extern int ReadRegistry(IntPtr key, string path, string value, uint flags, IntPtr type, out int data, ref uint size);
        internal static Func<bool> readDark;
        internal static bool? Read() {
            switch (Application.platform) {
#if UNITY_EDITOR
                case RuntimePlatform.WindowsEditor:
                case RuntimePlatform.OSXEditor:
                case RuntimePlatform.LinuxEditor:
                    return UnityEditor.EditorGUIUtility.isProSkin;
#endif
                case RuntimePlatform.Android:
                case RuntimePlatform.IPhonePlayer:
                    return (readDark ?? throw new InvalidOperationException("Bootstrap mobile appearance bridge is not installed."))();
                case RuntimePlatform.WindowsPlayer:
                    uint size = 4;
                    var error = ReadRegistry(new IntPtr(unchecked((int)0x80000001)), @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 0x10, IntPtr.Zero, out var light, ref size);
                    // Windows uses light mode until an app appearance preference is set.
                    if (error is 2) return false;
                    if (error is not 0) throw new Win32Exception(error);
                    return light is 0;
                case RuntimePlatform.OSXPlayer:
                case RuntimePlatform.LinuxPlayer:
                case RuntimePlatform.WebGLPlayer:
                    // These views own their authored appearance unless they supply a theme reader.
                    return null;
                default:
                    throw new ArgumentOutOfRangeException(nameof(Application.platform), Application.platform, "Bootstrap appearance is not configured for this platform.");
            }
        }
    }
}