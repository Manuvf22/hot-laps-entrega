using UnityEngine;

namespace HotLaps.Vehicle
{
    /// <summary>El piloto elegido (bloque F): persona, casco y colores. Se guarda y vale para los dos autos.</summary>
    public static class PilotSettings
    {
        public static readonly string[] HelmetNames =
            { "Integral", "F1 liviano", "F1 detallado", "Réplica Schumacher 2002", "Réplica Verstappen" };
        public static readonly string[] DesignNames = { "Liso", "Franja central", "Dos tonos", "Estrellas", "Retro 80" };

        /// <summary>Paleta de 16 colores para el casco, el buzo, los guantes y las botas.</summary>
        public static readonly string[] Palette =
        {
            "#F2F2EE", "#15161A", "#6E737B", "#B80F14", "#E8601A", "#F2C40F", "#7AC143", "#0E7A3B",
            "#12B5B0", "#4AA8F0", "#1747B5", "#0B1A4A", "#6A2AA8", "#E0468C", "#7A4A24", "#C9A45C"
        };

        public static readonly string[] PaletteNames =
        {
            "Blanco", "Negro", "Gris", "Rojo", "Naranja", "Amarillo", "Verde lima", "Verde",
            "Turquesa", "Celeste", "Azul", "Azul marino", "Violeta", "Rosa", "Marrón", "Dorado"
        };

        /// <summary>Nombre del color si es de la paleta; si no, su código.</summary>
        public static string ColorName(Color color)
        {
            string html = "#" + ColorUtility.ToHtmlStringRGB(color);
            int i = System.Array.IndexOf(Palette, html);
            return i >= 0 ? PaletteNames[i] : html;
        }

        /// <summary>Los cascos réplica llevan su pintura original: no se eligen diseño ni colores.</summary>
        public static bool IsReplica(int helmet) => helmet >= 3;

        public static bool Female { get => Int("Female", 0) == 1; set => SetInt("Female", value ? 1 : 0); }
        public static int Helmet { get => Mathf.Clamp(Int("Helmet", 0), 0, HelmetNames.Length - 1); set => SetInt("Helmet", value); }
        public static int Design { get => Mathf.Clamp(Int("Design", 1), 0, DesignNames.Length - 1); set => SetInt("Design", value); }
        public static bool DarkVisor { get => Int("DarkVisor", 1) == 1; set => SetInt("DarkVisor", value ? 1 : 0); }

        public static Color HelmetMain { get => Get("Helmet0", "#F2F2EE"); set => Set("Helmet0", value); }
        public static Color HelmetSecond { get => Get("Helmet1", "#1747B5"); set => Set("Helmet1", value); }
        public static Color HelmetDetail { get => Get("Helmet2", "#B80F14"); set => Set("Helmet2", value); }
        public static Color SuitMain { get => Get("Suit0", "#0B1A4A"); set => Set("Suit0", value); }
        public static Color SuitSecond { get => Get("Suit1", "#B80F14"); set => Set("Suit1", value); }
        public static Color SuitDetail { get => Get("Suit2", "#F2F2EE"); set => Set("Suit2", value); }
        public static Color Gloves { get => Get("Gloves", "#B80F14"); set => Set("Gloves", value); }
        public static Color Boots { get => Get("Boots", "#15161A"); set => Set("Boots", value); }

        private static int Int(string key, int fallback) => UserData.GetInt("HotLaps.Pilot." + key, fallback);
        private static void SetInt(string key, int value) => UserData.SetInt("HotLaps.Pilot." + key, value);

        private static Color Get(string key, string fallback)
        {
            string html = UserData.GetString("HotLaps.Pilot." + key, fallback);
            return ColorUtility.TryParseHtmlString(html, out Color c) || ColorUtility.TryParseHtmlString(fallback, out c)
                ? c : Color.white;
        }

        private static void Set(string key, Color value)
            => UserData.SetString("HotLaps.Pilot." + key, "#" + ColorUtility.ToHtmlStringRGB(value));
    }
}
