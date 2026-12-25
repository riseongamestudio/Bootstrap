using UnityEngine;

namespace RiseOn.Bootstrap {
    // Added only to the first built scene; authored scenes and settings are never rewritten.
    internal sealed class BootSceneProfileMap : MonoBehaviour {
        [SerializeField] internal int[] indices;
        [SerializeField] internal string[] profiles;
        private void Awake() {
            BootSettings.InstallSceneProfiles(indices, profiles);
            Destroy(gameObject);
        }
    }
}