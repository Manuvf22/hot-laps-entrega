using UnityEngine;

namespace HotLaps.Vehicle
{
    /// <summary>
    /// Fase 9i: el auto de la escena trae un modelo por auto (hijos "Model_mx5", "Model_e30"). Al arrancar deja solo
    /// el del auto elegido (CarSpecs.Current), ajusta la caja de colisión a sus medidas y reasigna las partes de
    /// CarVisual. Corre antes que CarVisual y CarLights, que buscan las piezas y las ópticas en Awake.
    /// </summary>
    [DefaultExecutionOrder(-200)]
    public sealed class CarModelSwitch : MonoBehaviour
    {
        private void Awake()
        {
            string id = Physics.CarSpecs.Current.Id;
            Transform keep = transform.Find("Model_" + id);
            if (keep == null) return;   // el auto no tiene modelo propio: queda el que haya (el del MX-5)
            foreach (Transform child in transform)
                if (child != keep && child.name.StartsWith("Model_")) DestroyImmediate(child.gameObject);
            keep.gameObject.SetActive(true);

            // Caja del chasis: ancho y largo del auto real, alto del habitáculo (m)
            var box = GetComponent<BoxCollider>();
            if (box != null && id == "e30")
            {
                // Modelo de 4,36 m: paragolpes delantero en z = 2,09 y trasero en z = −2,27 (m)
                box.size = new Vector3(1.68f, 0.75f, 4.35f);
                box.center = new Vector3(0f, 0.5f, -0.09f);
            }

            var visual = GetComponent<CarVisual>();
            if (visual != null) visual.AutoAssign();
        }
    }
}
