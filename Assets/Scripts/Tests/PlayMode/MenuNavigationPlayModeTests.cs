using System.Collections;
using System.Collections.Generic;
using HotLaps.Track;
using HotLaps.UI;
using HotLaps.Vehicle;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace HotLaps.Tests
{
    /// <summary>Bloque D: foco, memoria, ajuste de valores y B en el menú, las opciones, el setup y la pausa.</summary>
    public class MenuNavigationPlayModeTests
    {
        private static IEnumerator Frames(int n = 6)
        {
            for (int i = 0; i < n; i++) yield return null;
        }

        private static IEnumerator Load(string scene)
        {
            yield return SceneManager.LoadSceneAsync(scene);
            yield return Frames(10);
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Time.timeScale = 1f;
            AudioListener.pause = false;
            yield return SceneManager.LoadSceneAsync("Menu");
        }

        [UnityTest]
        public IEnumerator MenuKeepsFocusAndAdjustsOptions()
        {
            GamepadNavigator.Forget();
            yield return Load("Menu");
            GamepadNavigator nav = Object.FindFirstObjectByType<MenuScreen>().Navigator;
            Assert.AreEqual("menu-jugar", nav.Current?.name, "al abrir, el foco está en Jugar");

            nav.Submit();
            yield return Frames();
            StringAssert.StartsWith("car-", nav.Current?.name, "Jugar abre los autos con foco en una tarjeta");
            nav.Move(Vector2.right);
            Assert.AreEqual("car-" + Physics.CarData.All[1].Id, nav.Current.name);
            nav.Back();
            yield return Frames();
            Assert.AreEqual("menu-jugar", nav.Current?.name, "B vuelve y recuerda el botón");

            for (int i = 0; i < 4; i++) nav.Move(Vector2.down);
            Assert.AreEqual("menu-opciones", nav.Current.name);
            nav.Submit();
            yield return Frames();
            Assert.AreEqual("options-volume", nav.Current?.name);
            float volume = GameSettings.EngineVolume;
            nav.Move(Vector2.right);
            Assert.AreEqual(volume + 0.01f, GameSettings.EngineVolume, 1e-4f);
            nav.ResetValue();
            Assert.AreEqual(0.5f, GameSettings.EngineVolume, 1e-4f, "X vuelve a fábrica");

            string[] order =
            {
                "options-engine", "options-steer", "options-units", "options-quality", "options-head", "options-fov",
                "options-seat", "options-seat-height", "options-line", "options-balance",
                "options-rumble", "options-screen", "options-close",
            };
            foreach (string name in order)
            {
                nav.Move(Vector2.down);
                Assert.AreEqual(name, nav.Current.name, "bajando no salta opciones");
            }
            nav.Submit();
            yield return Frames();
            Assert.AreEqual("menu-opciones", nav.Current?.name);
        }

        [UnityTest]
        public IEnumerator EveryMenuButtonIsReachableWithThePad()
        {
            GamepadNavigator.Forget();
            yield return Load("Menu");
            var menu = Object.FindFirstObjectByType<MenuScreen>();
            GamepadNavigator nav = menu.Navigator;
            foreach (string screen in new[] { "home", "cars", "tracks", "controls", "options", "times", "pilot", "welcome" })
            {
                menu.Open(screen);
                yield return Frames(20);
                Assert.IsNotNull(nav.Current, screen + ": sin foco");

                // Recorrido completo desde el foco inicial: arriba/abajo siempre, izquierda/derecha solo sobre botones
                var reached = new HashSet<VisualElement> { nav.Current };
                var pending = new Queue<VisualElement>(reached);
                while (pending.Count > 0)
                {
                    VisualElement from = pending.Dequeue();
                    foreach (Vector2 dir in new[] { Vector2.up, Vector2.down, Vector2.left, Vector2.right })
                    {
                        nav.FocusOn(from);
                        if (dir.x != 0f && from.userData is NavValue) continue;
                        nav.Move(dir);
                        if (reached.Add(nav.Current)) pending.Enqueue(nav.Current);
                    }
                }
                foreach (VisualElement item in nav.Focusables)
                    Assert.IsTrue(reached.Contains(item), $"{screen}: no se llega con el mando a '{item.name}'");

                if (screen == "home") continue;
                nav.Back();
                yield return Frames();
                Assert.AreNotEqual(null, nav.Current, screen + ": B dejó sin foco");
                Assert.IsFalse(reached.Contains(nav.Current), screen + ": B no salió de la pantalla");
            }
        }

        [UnityTest]
        public IEnumerator SetupAndPauseWorkWithThePad()
        {
            GamepadNavigator.Forget();
            yield return Load("Circuit");
            var panel = Object.FindFirstObjectByType<SetupPanel>();
            var pits = Object.FindFirstObjectByType<Pits>();
            Assert.IsTrue(pits.InPits);
            GamepadNavigator nav = panel.Navigator;
            var slider = nav.Current as Slider;
            Assert.IsNotNull(slider, "el setup abre con un parámetro elegido");

            float before = slider.value;
            nav.Move(Vector2.right);
            Assert.Greater(slider.value, before, "derecha sube el valor");
            nav.ResetValue();
            Assert.AreEqual(before, slider.value, 1e-3f, "X vuelve a fábrica");

            string first = slider.name;
            nav.Tab(1);
            yield return Frames();
            Assert.AreNotEqual(first, nav.Current?.name, "RB cambia de pestaña");
            nav.Tab(-1);
            yield return Frames();
            Assert.AreEqual(first, nav.Current?.name, "cada pestaña recuerda su parámetro");

            // Bajando por los parámetros el foco no se va a la columna izquierda
            for (int i = 0; i < 20; i++) nav.Move(Vector2.down);
            StringAssert.DoesNotStartWith("setup-", nav.Current.name);

            nav.Back();
            Assert.AreEqual("setup-exit", nav.Current?.name, "B lleva a Salir a pista");
            nav.Back();
            yield return Frames();
            Assert.IsFalse(pits.InPits);

            var pause = Object.FindFirstObjectByType<PauseMenu>();
            pause.Pause();
            yield return Frames();
            Assert.AreEqual("pause-resume", pause.Navigator.Current?.name);
            pause.Navigator.Move(Vector2.down);
            Assert.AreEqual("pause-restart", pause.Navigator.Current.name);
            pause.Navigator.Back();
            yield return Frames();
            Assert.IsFalse(pause.Paused, "B reanuda");
            pause.Pause();
            yield return Frames();
            Assert.AreEqual("pause-restart", pause.Navigator.Current?.name, "recuerda el último");
            pause.Resume();
        }
    }
}
