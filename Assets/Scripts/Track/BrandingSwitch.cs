using UnityEngine;

namespace HotLaps.Track
{
    /// <summary>
    /// Interruptor de marcas: todos los carteles con logos cuelgan de este objeto y usan uno de dos materiales con el
    /// mismo atlas (misma grilla): el de marcas reales o el de carteles neutros, para una versión pública.
    /// </summary>
    [ExecuteAlways]
    public sealed class BrandingSwitch : MonoBehaviour
    {
        public bool useRealBranding = true;
        public Material Real, Neutral;

        private void OnEnable() => Apply();
        private void OnValidate() => Apply();

        public void Apply()
        {
            Material m = useRealBranding ? Real : Neutral;
            if (m == null) return;
            foreach (Renderer r in GetComponentsInChildren<Renderer>(true))
                if (r.sharedMaterial == Real || r.sharedMaterial == Neutral) r.sharedMaterial = m;
        }
    }
}
