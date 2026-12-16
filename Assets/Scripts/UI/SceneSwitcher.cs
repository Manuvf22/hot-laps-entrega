using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace HotLaps.UI
{
    /// <summary>F1 abre el circuito, F2 la validación (Fase 6) y Esc el menú inicial (Fase 9b). Se crea solo al arrancar.</summary>
    public sealed class SceneSwitcher : MonoBehaviour
    {
        public const string CircuitScene = "Circuit";
        public const string ValidationScene = "Validation";
        public const string MenuScene = "Menu";

        public const float FadeSeconds = 0.3f;   // los sonidos se apagan antes de cambiar de escena

        private static SceneSwitcher instance;
        /// <summary>Hay un cambio de escena en curso.</summary>
        public static bool Loading { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Create()
        {
            var go = new GameObject("SceneSwitcher");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<SceneSwitcher>();
            Loading = false;
            AudioListener.volume = 1f;
        }

        private void Update()
        {
            Keyboard kb = Keyboard.current;
            if (kb == null) return;
            if (kb.f1Key.wasPressedThisFrame) Load(CircuitScene);
            else if (kb.f2Key.wasPressedThisFrame) Load(ValidationScene);
            // Esc: en las escenas con pausa la maneja PauseMenu; en el menú no hace nada
            else if (kb.escapeKey.wasPressedThisFrame && FindFirstObjectByType<PauseMenu>() == null
                     && FindFirstObjectByType<MenuScreen>() == null) Load(MenuScene);
        }

        /// <summary>Funde el sonido, carga la escena en segundo plano (el juego sigue dibujando) y lo devuelve.</summary>
        public static void Load(string scene)
        {
            if (Loading || SceneManager.GetActiveScene().name == scene || !Application.CanStreamedLevelBeLoaded(scene)) return;
            if (AudioListener.pause) AudioListener.volume = 0f;   // en pausa ya no suena nada: que no vuelva al salir
            Time.timeScale = 1f;
            AudioListener.pause = false;
            if (instance == null) { SceneManager.LoadScene(scene); return; }
            Loading = true;
            instance.StartCoroutine(instance.LoadAsync(scene));
        }

        private IEnumerator LoadAsync(string scene)
        {
            yield return Fade(0f);
            yield return SceneManager.LoadSceneAsync(scene);
            yield return null;
            Loading = false;
            yield return Fade(1f);
        }

        private static IEnumerator Fade(float target)
        {
            float from = AudioListener.volume;
            for (float t = 0f; t < FadeSeconds && !Mathf.Approximately(from, target); t += Time.unscaledDeltaTime)
            {
                AudioListener.volume = Mathf.Lerp(from, target, t / FadeSeconds);
                yield return null;
            }
            AudioListener.volume = target;
        }
    }
}
