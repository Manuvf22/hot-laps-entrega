using UnityEditor;
using UnityEngine;

namespace HotLaps.EditorTools
{
    /// <summary>
    /// Ajustes de importación de los modelos del piloto (bloque F): rig Humanoid, mallas legibles (se separan los
    /// brazos al jugar), escala para que el hombre mida 1,78 m y la mujer 1,68 m, y texturas de 1K como máximo.
    /// </summary>
    public sealed class PilotImporter : AssetPostprocessor
    {
        private const string Folder = "Assets/Resources/Pilot/";
        // Altura de la coronilla en cada FBX (m), medida en Blender
        private const float ManModelHeight = 1.83f, WomanModelHeight = 1.74f;

        private void OnPreprocessModel()
        {
            if (!assetPath.StartsWith(Folder)) return;
            var model = (ModelImporter)assetImporter;
            model.isReadable = true;
            model.importAnimation = false;
            model.addCollider = false;
            model.useFileScale = true;
            if (assetPath.EndsWith("Man.fbx") && !assetPath.EndsWith("Woman.fbx")) model.globalScale = 1.78f / ManModelHeight;
            if (assetPath.EndsWith("Woman.fbx")) model.globalScale = 1.68f / WomanModelHeight;
            model.animationType = assetPath.Contains("/Helmets/") ? ModelImporterAnimationType.None : ModelImporterAnimationType.Human;
        }

        private void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(Folder)) return;
            var texture = (TextureImporter)assetImporter;
            texture.maxTextureSize = 1024;
            if (assetPath.EndsWith("-N.jpg")) texture.textureType = TextureImporterType.NormalMap;
        }
    }
}
