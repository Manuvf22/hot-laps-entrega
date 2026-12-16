using System.Collections;
using System.IO;
using HotLaps.UI;
using HotLaps.Vehicle;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace HotLaps.Tests
{
    /// <summary>En la pantalla Piloto el color elegido se ve: tilde y borde grueso en su muestra, y su nombre.</summary>
    public class PilotPanelPlayModeTests
    {
        [UnitySetUp]
        public IEnumerator SetUp()
        {
            UserData.Isolate(Path.Combine(Application.temporaryCachePath, "pilot-panel"));
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            yield return SceneManager.LoadSceneAsync("Menu");
            UserData.Restore();
        }

        [UnityTest]
        public IEnumerator ChosenColorIsMarkedAndNamed()
        {
            PilotSettings.SuitMain = new Color32(0xB8, 0x0F, 0x14, 0xFF);   // rojo, el 4.º de la paleta
            yield return SceneManager.LoadSceneAsync("Menu");
            yield return null;
            var menu = Object.FindFirstObjectByType<MenuScreen>();
            menu.Open("pilot");
            yield return null;
            yield return null;
            VisualElement root = menu.GetComponent<UIDocument>().rootVisualElement;

            Assert.AreEqual("Rojo", root.Q<Label>("pilot-suit-0-name").text);
            for (int i = 0; i < PilotSettings.Palette.Length; i++)
            {
                var swatch = root.Q<Button>("pilot-suit-0-" + i);
                Assert.AreEqual(i == 3 ? 4f : 1f, swatch.resolvedStyle.borderTopWidth, "borde de la muestra " + i);
                Assert.AreEqual(i == 3 ? DisplayStyle.Flex : DisplayStyle.None, swatch.Q<Label>().resolvedStyle.display, "tilde " + i);
            }
        }
    }
}
