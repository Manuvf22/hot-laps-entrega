using System.Collections;
using System.Collections.Generic;
using HotLaps.UI;
using HotLaps.Vehicle;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace HotLaps.Tests
{
    /// <summary>
    /// Vuelta completa por cada lista, en los dos sentidos: el elemento con foco siempre se ve (dentro de la pantalla
    /// y de la lista que lo contiene) y desde un extremo se pasa al otro.
    /// </summary>
    public class ScrollNavigationPlayModeTests
    {
        private static IEnumerator Frames(int n = 6)
        {
            for (int i = 0; i < n; i++) yield return null;
        }

        private static IEnumerator Settle()
        {
            yield return Frames(3);
            yield return new WaitForSecondsRealtime(GamepadNavigator.ScrollTime + 0.05f);
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Time.timeScale = 1f;
            AudioListener.pause = false;
            yield return SceneManager.LoadSceneAsync("Menu");
        }

        private static void AssertVisible(VisualElement e, string screen)
        {
            Assert.IsNotNull(e, screen + ": no hay foco");
            Rect r = e.worldBound;
            Rect panel = e.panel.visualTree.worldBound;
            Assert.IsTrue(r.yMin >= panel.yMin - 1f && r.yMax <= panel.yMax + 1f && r.xMin >= panel.xMin - 1f && r.xMax <= panel.xMax + 1f,
                $"{screen}: {e.name} fuera de la pantalla ({r} en {panel})");
            for (VisualElement p = e.parent; p != null; p = p.parent)
            {
                if (!(p is ScrollView s) || !s.contentContainer.Contains(e)) continue;
                Rect view = s.contentViewport.worldBound;
                Assert.IsTrue(r.yMin >= view.yMin - 1f && r.yMax <= view.yMax + 1f,
                    $"{screen}: {e.name} fuera de la lista ({r} en {view})");
            }
        }

        private static IEnumerator Loop(GamepadNavigator nav, string screen)
        {
            yield return Settle();
            AssertVisible(nav.Current, screen);
            foreach (Vector2 direction in new[] { Vector2.down, Vector2.up })
            {
                int steps = nav.Focusables.Count + 3;
                var seen = new HashSet<VisualElement> { nav.Current };
                bool wrapped = false;
                for (int i = 0; i < steps; i++)
                {
                    VisualElement before = nav.Current;
                    nav.Move(direction);
                    yield return Settle();
                    AssertVisible(nav.Current, screen);
                    if (nav.Current != before && !seen.Add(nav.Current)) wrapped = true;
                }
                if (seen.Count > 1) Assert.IsTrue(wrapped, $"{screen}: moviendo {direction} no da la vuelta");
            }
        }

        [UnityTest]
        public IEnumerator MenuListsKeepTheFocusInView()
        {
            GamepadNavigator.Forget();
            yield return SceneManager.LoadSceneAsync("Menu");
            yield return Frames(10);
            var menu = Object.FindFirstObjectByType<MenuScreen>();
            foreach (string screen in new[] { "home", "cars", "tracks", "controls", "options", "times", "pilot" })
            {
                menu.Open(screen);
                yield return Frames();
                yield return Loop(menu.Navigator, screen);
            }
        }

        [UnityTest]
        public IEnumerator TrackListsKeepTheFocusInView()
        {
            GamepadNavigator.Forget();
            yield return SceneManager.LoadSceneAsync("Circuit");
            yield return Frames(10);
            var panel = Object.FindFirstObjectByType<SetupPanel>();
            GamepadNavigator nav = panel.Navigator;
            int tabs = 0;
            var titles = new HashSet<string>();
            while (nav.Current != null && titles.Add(nav.Current.name) && tabs++ < 12)
            {
                yield return Loop(nav, "setup " + tabs);
                nav.Tab(1);
                yield return Frames();
            }
            Assert.Greater(tabs, 5, "recorrió las pestañas");

            var pause = Object.FindFirstObjectByType<PauseMenu>();
            pause.Pause();
            yield return Frames();
            yield return Loop(pause.Navigator, "pausa");
            pause.Resume();
        }

        [UnityTest]
        public IEnumerator ResultsAndValidationKeepTheFocusInView()
        {
            GamepadNavigator.Forget();
            yield return SceneManager.LoadSceneAsync("Circuit");
            yield return Frames(10);
            var results = Object.FindFirstObjectByType<ResultsScreen>();
            results.OpenSession();
            yield return Frames();
            yield return Loop(results.Navigator, "resultados");

            yield return SceneManager.LoadSceneAsync("Validation");
            yield return Frames(10);
            yield return Loop(Object.FindFirstObjectByType<ValidationScreen>().Navigator, "validación");
        }
    }
}
