using UnityEditor;
using UnityEngine;

namespace HotLaps.EditorTools
{
    /// <summary>
    /// Atlas de marcas de Assets/Art/Branding (lo arma TrackData/LagunaSeca/branding.py): 2 columnas × 4 filas de
    /// baldosas 4:1. BrandingReal.png tiene los logos y BrandingNeutral.png carteles lisos con la misma grilla,
    /// así el interruptor useRealBranding solo cambia el material.
    /// </summary>
    public static class BrandingAtlas
    {
        public const int WeatherTech = 0, Mazda = 1, Bosch = 2, Yokohama = 3, Yamaha = 4, GoPro = 5, RoadTrack = 6, RedStripe = 7;
        private const string Folder = "Assets/Art/Branding";

        public static Material RealMaterial() => Atlas("BrandingReal");
        public static Material NeutralMaterial() => Atlas("BrandingNeutral");

        private static Material Atlas(string name)
        {
            string texPath = $"{Folder}/{name}.png";
            if (AssetImporter.GetAtPath(texPath) is TextureImporter imp && (imp.anisoLevel != 8 || imp.maxTextureSize != 2048))
            {
                imp.anisoLevel = 8;
                imp.maxTextureSize = 2048;
                imp.wrapMode = TextureWrapMode.Clamp;
                imp.SaveAndReimport();
            }
            Material m = LagunaEnvironment.Lit(name, Color.white, 0.25f);
            m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(texPath));
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>UV de la baldosa k (fila 0 arriba), con un margen chico para que el filtrado no mezcle vecinas.</summary>
        public static void TileUV(int k, out Vector2 min, out Vector2 max)
        {
            const float e = 0.003f;
            int col = k % 2, row = k / 2;
            min = new Vector2(col * 0.5f + e, 1f - (row + 1) * 0.25f + e);
            max = new Vector2(col * 0.5f + 0.5f - e, 1f - row * 0.25f - e);
        }

        /// <summary>
        /// Cartel de ancho w y alto h con su cara mirando hacia 'facing'. 'bottomCenter' es el pie del cartel en el
        /// suelo; la cara empieza 'elevation' m más arriba (con patas si es mayor que cero). El dorso y las patas van
        /// a 'frames', que no lleva marcas.
        /// </summary>
        public static void Board(MeshKit brands, MeshKit frames, Vector3 bottomCenter, Vector3 facing, float w, float h,
            int tile, float elevation, bool back = true)
        {
            TileUV(tile, out Vector2 a, out Vector2 b);
            Panel(brands, frames, bottomCenter, facing, w, h, a, b, elevation, back);
        }

        /// <summary>Lo mismo que Board con un rectángulo UV cualquiera (lo usan los carteles de pista).</summary>
        public static void Panel(MeshKit brands, MeshKit frames, Vector3 bottomCenter, Vector3 facing, float w, float h,
            Vector2 a, Vector2 b, float elevation, bool back = true)
        {
            facing.y = 0f;
            facing.Normalize();
            // Quien mira el cartel mira hacia −facing: su derecha es up × (−facing).
            Vector3 right = Vector3.Cross(Vector3.up, -facing).normalized;
            Vector3 bl = bottomCenter + Vector3.up * elevation - right * w * 0.5f;
            Vector3 up = Vector3.up * h, across = right * w;
            brands.Quad(bl, bl + up, bl + up + across, bl + across,
                new Vector2(a.x, a.y), new Vector2(a.x, b.y), new Vector2(b.x, b.y), new Vector2(b.x, a.y));
            if (!back) return;
            Vector3 o = -facing * 0.06f;
            frames.Quad(bl + across + o, bl + up + across + o, bl + up + o, bl + o, w, h);
            if (elevation <= 0.05f) return;
            for (int s = -1; s <= 1; s += 2)
            {
                Vector3 foot = bottomCenter + right * s * (w * 0.5f - 0.4f) + o * 2f + Vector3.down * 0.3f;
                frames.Box(foot + Vector3.up * (elevation + h) * 0.5f, new Vector3(0.08f, (elevation + h + 0.3f) * 0.5f, 0.08f),
                    right, Vector3.up, facing);
            }
        }
    }
}
