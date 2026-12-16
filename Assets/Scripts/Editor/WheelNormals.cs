using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace HotLaps.EditorTools
{
    /// <summary>
    /// Las ruedas del E30 se diezmaron en Blender y las normales que traía el FBX quedaron mal (unas 220 esquinas
    /// invertidas y 1200 desviadas más de 60° por rueda): al girar, la llanta se aclaraba y oscurecía. Se rehacen
    /// desde la geometría al importar: en cada esquina, el promedio por área de las caras que la tocan y no se apartan
    /// más de SharpAngle de la suya.
    /// </summary>
    public sealed class WheelNormals : AssetPostprocessor
    {
        private const float SharpAngle = 40f;   // grados: más que esto es un borde vivo

        public override uint GetVersion() => 2;

        private void OnPostprocessModel(GameObject model)
        {
            if (assetPath != CarModelImporter.E30ModelPath) return;
            foreach (MeshFilter filter in model.GetComponentsInChildren<MeshFilter>(true))
                if (filter.name.StartsWith("Wheel_")) Rebuild(filter.sharedMesh);
        }

        private static void Rebuild(Mesh mesh)
        {
            Vector3[] source = mesh.vertices;
            Vector2[] sourceUv = mesh.uv;
            int subMeshes = mesh.subMeshCount;
            var triangles = new int[subMeshes][];
            var vertices = new List<Vector3>();
            var uv = new List<Vector2>();
            var faces = new List<Vector3>();   // normal de la cara por área (producto vectorial)
            for (int s = 0; s < subMeshes; s++)
            {
                int[] t = mesh.GetTriangles(s);
                triangles[s] = new int[t.Length];
                for (int i = 0; i < t.Length; i += 3)
                {
                    // En milímetros: Unity da por nulo un vector de menos de 1e-5 y en m² caen ahí las caras chicas
                    Vector3 face = Vector3.Cross((source[t[i + 1]] - source[t[i]]) * 1000f, (source[t[i + 2]] - source[t[i]]) * 1000f);
                    for (int k = 0; k < 3; k++)
                    {
                        triangles[s][i + k] = vertices.Count;
                        vertices.Add(source[t[i + k]]);
                        uv.Add(sourceUv.Length > 0 ? sourceUv[t[i + k]] : Vector2.zero);
                        faces.Add(face);
                    }
                }
            }

            var groups = new Dictionary<Vector3Int, List<int>>();
            for (int i = 0; i < vertices.Count; i++)
            {
                Vector3Int key = Vector3Int.RoundToInt(vertices[i] * 10000f);   // 0,1 mm
                if (!groups.TryGetValue(key, out List<int> list)) groups[key] = list = new List<int>();
                list.Add(i);
            }
            var normals = new Vector3[vertices.Count];
            float limit = Mathf.Cos(SharpAngle * Mathf.Deg2Rad);
            foreach (List<int> list in groups.Values)
                foreach (int i in list)
                {
                    Vector3 sum = Vector3.zero, own = faces[i].normalized;
                    foreach (int j in list)
                        if (Vector3.Dot(own, faces[j].normalized) >= limit) sum += faces[j];
                    normals[i] = sum.sqrMagnitude > 0f ? sum.normalized : own;
                }

            mesh.Clear();
            mesh.indexFormat = vertices.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uv);
            mesh.normals = normals;
            mesh.subMeshCount = subMeshes;
            for (int s = 0; s < subMeshes; s++) mesh.SetTriangles(triangles[s], s);
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
        }
    }
}
