using UnityEngine;

namespace HotLaps.Vehicle
{
    /// <summary>
    /// La recta de pruebas mide 3 km y la corrida de velocidad máxima recorre más: al pasar From el auto y la cámara
    /// vuelven Length hacia atrás sin perder velocidad. Todo lo que se ve se repite cada Length, así que no se nota;
    /// los carteles de distancia suman lo descontado.
    /// </summary>
    [DefaultExecutionOrder(110)]
    public sealed class RunwayLoop : MonoBehaviour
    {
        public CarController Car;
        public float From = 1500f;     // m: posición z que dispara la vuelta atrás
        public float Length = 500f;    // m: período de todo lo que hay en la escena
        /// <summary>Carteles de distancia; el valor de cada uno es su posición z más lo descontado.</summary>
        public TextMesh[] Signs = new TextMesh[0];

        public int Loops { get; private set; }

        private void OnEnable()
        {
            if (Car != null) Car.ResetByPlayer += Clear;
            Label();
        }

        private void OnDisable()
        {
            if (Car != null) Car.ResetByPlayer -= Clear;
        }

        /// <summary>El auto volvió al inicio.</summary>
        public void Clear()
        {
            Loops = 0;
            Label();
        }

        private void FixedUpdate()
        {
            if (Car == null || Car.Body.position.z < From) return;
            Vector3 back = new Vector3(0f, 0f, -Length);
            Car.Body.position += back;
            Car.transform.position = Car.Body.position;
            Camera main = Camera.main;
            if (main != null) main.transform.position += back;
            Loops++;
            Label();
        }

        private void Label()
        {
            foreach (TextMesh sign in Signs)
                if (sign != null) sign.text = $"{Mathf.RoundToInt(sign.transform.position.z + Loops * Length)} m";
        }
    }
}
