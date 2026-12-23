using UnityEngine;

namespace RiseOn.Bootstrap {
    // Added only to the first built scene; authored scenes and settings are never rewritten.
    internal sealed class BootSceneProfileMap : MonoBehaviour {
        [SerializeField] internal int[] indices;
        [SerializeField] internal string[] profiles;
        [SerializeField] internal bool hasAddressables;
        // A player cannot ask the project, so the build writes the answer here.
        internal static bool HasAddressables { get; private set; } = true;
        private void Awake() {
            HasAddressables = hasAddressables;
            BootSettings.InstallSceneProfiles(indices, profiles);
            Destroy(gameObject);
        }
    }
}