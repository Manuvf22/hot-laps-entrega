using UnityEditor;
using UnityEditor.SceneManagement;

namespace HotLaps.EditorTools
{
    /// <summary>
    /// En el editor, Play arranca desde el menú inicial, igual que el build (Fase 9b), sin importar qué escena
    /// esté abierta. HotLaps/Play desde el menú lo apaga para probar una escena suelta.
    /// Se decide justo al salir del modo edición: si es el test runner (escena InitTestScene) no se toca,
    /// porque la escena de prueba tiene que arrancar ella misma.
    /// </summary>
    [InitializeOnLoad]
    public static class PlayFromMenu
    {
        private const string MenuPath = "HotLaps/Play desde el menú";
        private const string PrefKey = "HotLaps.PlayFromMenu";

        static PlayFromMenu()
        {
            EditorSceneManager.playModeStartScene = null;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
        }

        private static void OnPlayModeChanged(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.ExitingEditMode)
            {
                bool testRun = EditorSceneManager.GetActiveScene().name.StartsWith("InitTestScene");
                EditorSceneManager.playModeStartScene = Enabled && !testRun
                    ? AssetDatabase.LoadAssetAtPath<SceneAsset>(MenuSceneBuilder.ScenePath)
                    : null;
            }
            else if (change == PlayModeStateChange.EnteredEditMode)
            {
                EditorSceneManager.playModeStartScene = null;
            }
        }

        private static bool Enabled
        {
            get => EditorPrefs.GetBool(PrefKey, true);
            set => EditorPrefs.SetBool(PrefKey, value);
        }

        [MenuItem(MenuPath)]
        private static void Toggle()
        {
            Enabled = !Enabled;
        }

        [MenuItem(MenuPath, true)]
        private static bool ToggleValidate()
        {
            Menu.SetChecked(MenuPath, Enabled);
            return true;
        }
    }
}
