using System.Collections.Generic;
using UnityEngine;

namespace HotLaps.Track
{
    /// <summary>Mallas creadas en el momento (piloto horneado en el fantasma y la repetición): se borran con el objeto.</summary>
    public sealed class BakedMeshes : MonoBehaviour
    {
        public readonly List<Mesh> Meshes = new List<Mesh>();

        private void OnDestroy()
        {
            foreach (Mesh mesh in Meshes)
                if (mesh != null) Destroy(mesh);
        }
    }
}
