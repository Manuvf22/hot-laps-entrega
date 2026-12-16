using System.Collections.Generic;
using HotLaps.Physics;
using UnityEngine;

namespace HotLaps.Vehicle
{
    /// <summary>
    /// Detalles del interior (D14): la palanca y los tres pedales se separan de la malla del modelo; la palanca va a la
    /// posición de cada marcha y los pedales se hunden con la entrada. Ni el MX-5 NA ni el M3 E30 de serie
    /// tenían luz de cambio, así que no se agrega.
    /// </summary>
    public sealed class CarInterior : MonoBehaviour
    {
        private const float LeverPitch = 11f, LeverRoll = 9f;   // grados a fondo, adelante/atrás y a los lados
        private const float LeverSpeed = 6f;                    // recorridos por segundo
        private const float PedalAngle = 16f;                   // grados que gira un pedal pisado a fondo

        public CarController Car;

        /// <summary>Pomo de la palanca (lo agarra la mano derecha del piloto).</summary>
        public Transform LeverKnob { get; private set; }
        /// <summary>Acelerador, freno y embrague.</summary>
        public Transform ThrottlePedal { get; private set; }
        public Transform BrakePedal { get; private set; }
        public Transform ClutchPedal { get; private set; }

        private Transform lever;
        private Vector2 leverPosition;
        private float clutch;

        /// <summary>
        /// Posición de la palanca para cada marcha: x = derecha (−1..1), y = adelante (−1..1). Punto muerto (0) al centro.
        /// El M3 E30 europeo usa la caja Getrag 265 "dogleg": primera abajo a la izquierda y atrás arriba a la izquierda.
        /// </summary>
        public static Vector2 LeverPosition(int gear, bool dogleg)
        {
            if (gear == 0) return Vector2.zero;
            if (dogleg)
            {
                if (gear < 0) return new Vector2(-1f, 1f);
                if (gear == 1) return new Vector2(-1f, -1f);
                return new Vector2(gear <= 3 ? 0f : 1f, gear % 2 == 0 ? 1f : -1f);
            }
            if (gear < 0) return new Vector2(1f, -1f);
            return new Vector2(gear <= 2 ? -1f : gear <= 4 ? 0f : 1f, gear % 2 == 1 ? 1f : -1f);
        }

        private void Start()
        {
            if (Car == null) Car = GetComponent<CarController>();
            bool e30 = CarSpecs.Current.Id == "e30";

            // Caja (espacio del auto, m) que encierra la pieza suelta de la palanca en cada modelo
            Bounds box = e30
                ? new Bounds(new Vector3(0.001f, 0.577f, 0.279f), new Vector3(0.135f, 0.195f, 0.170f))
                : new Bounds(new Vector3(-0.039f, 0.421f, 0.085f), new Vector3(0.040f, 0.112f, 0.042f));
            lever = SplitFromBody(box, "GearLever", new Vector3(box.center.x, box.min.y, box.center.z));
            LeverKnob = new GameObject("GearKnob").transform;
            if (lever != null)
            {
                LeverKnob.SetParent(lever, false);
                LeverKnob.localPosition = new Vector3(0f, box.size.y - 0.02f, 0f);
            }
            else
            {
                LeverKnob.SetParent(transform, false);
                LeverKnob.localPosition = new Vector3(0f, box.max.y, box.center.z);
            }

            // Pedales: cajas que encierran cada uno (pastilla y brazo); giran sobre el extremo de arriba del brazo
            ClutchPedal = Pedal("Pedal_Clutch", e30 ? new Bounds(new Vector3(-0.452f, 0.455f, 0.840f), new Vector3(0.068f, 0.23f, 0.140f))
                : new Bounds(new Vector3(-0.563f, 0.425f, 0.440f), new Vector3(0.066f, 0.155f, 0.165f)));
            BrakePedal = Pedal("Pedal_Brake", e30 ? new Bounds(new Vector3(-0.337f, 0.455f, 0.840f), new Vector3(0.068f, 0.23f, 0.140f))
                : new Bounds(new Vector3(-0.449f, 0.425f, 0.440f), new Vector3(0.066f, 0.155f, 0.165f)));
            ThrottlePedal = Pedal("Pedal_Throttle", e30 ? new Bounds(new Vector3(-0.249f, 0.352f, 0.775f), new Vector3(0.086f, 0.19f, 0.150f))
                : new Bounds(new Vector3(-0.325f, 0.430f, 0.440f), new Vector3(0.066f, 0.165f, 0.165f)));
        }

        /// <summary>Pedal separado del modelo; si no se pudo, un punto en su lugar (para los pies del piloto).</summary>
        private Transform Pedal(string name, Bounds box)
        {
            var pivot = new Vector3(box.center.x, box.max.y, box.max.z - 0.02f);
            Transform pedal = SplitFromBody(box, name, pivot);
            if (pedal != null) return pedal;
            pedal = new GameObject(name).transform;
            pedal.SetParent(transform, false);
            pedal.localPosition = pivot;
            return pedal;
        }

        /// <summary>
        /// Separa de la malla "Body" las piezas sueltas (triángulos conectados) que caben enteras en la caja y las pasa
        /// a un objeto propio con el pivote pedido, para poder moverlo.
        /// </summary>
        private Transform SplitFromBody(Bounds box, string name, Vector3 pivot)
        {
            MeshFilter body = null;
            foreach (MeshFilter f in GetComponentsInChildren<MeshFilter>())
                if (f.name == "Body") { body = f; break; }
            if (body == null || body.sharedMesh == null || !body.sharedMesh.isReadable) return null;

            Mesh source = body.sharedMesh;
            Vector3[] vertices = source.vertices, normals = source.normals;
            Vector2[] uvs = source.uv;
            var car = new Vector3[vertices.Length];
            for (int i = 0; i < vertices.Length; i++)
                car[i] = transform.InverseTransformPoint(body.transform.TransformPoint(vertices[i]));

            // Unir vértices que están en el mismo lugar (1 mm) y agrupar los triángulos conectados
            var welded = new Dictionary<Vector3Int, int>();
            var id = new int[vertices.Length];
            for (int i = 0; i < vertices.Length; i++)
            {
                Vector3Int key = Vector3Int.RoundToInt(car[i] * 1000f);
                if (!welded.TryGetValue(key, out id[i])) welded[key] = id[i] = welded.Count;
            }
            var parent = new int[welded.Count];
            for (int i = 0; i < parent.Length; i++) parent[i] = i;
            int Find(int a)
            {
                while (parent[a] != a) a = parent[a] = parent[parent[a]];
                return a;
            }
            var submeshes = new int[source.subMeshCount][];
            for (int s = 0; s < submeshes.Length; s++)
            {
                int[] t = submeshes[s] = source.GetTriangles(s);
                for (int i = 0; i < t.Length; i += 3)
                {
                    parent[Find(id[t[i]])] = Find(id[t[i + 1]]);
                    parent[Find(id[t[i + 1]])] = Find(id[t[i + 2]]);
                }
            }
            var outside = new HashSet<int>();   // grupos que se salen de la caja
            for (int i = 0; i < vertices.Length; i++)
                if (!box.Contains(car[i])) outside.Add(Find(id[i]));

            var kept = new List<int>[submeshes.Length];
            var moved = new List<int>[submeshes.Length];
            int count = 0;
            for (int s = 0; s < submeshes.Length; s++)
            {
                kept[s] = new List<int>();
                moved[s] = new List<int>();
                int[] t = submeshes[s];
                for (int i = 0; i < t.Length; i += 3)
                {
                    List<int> list = outside.Contains(Find(id[t[i]])) ? kept[s] : moved[s];
                    list.Add(t[i]);
                    list.Add(t[i + 1]);
                    list.Add(t[i + 2]);
                }
                count += moved[s].Count;
            }
            if (count == 0) return null;

            var part = new Vector3[vertices.Length];
            var partNormals = new Vector3[normals.Length];
            for (int i = 0; i < vertices.Length; i++) part[i] = car[i] - pivot;
            for (int i = 0; i < normals.Length; i++)
                partNormals[i] = transform.InverseTransformDirection(body.transform.TransformDirection(normals[i]));

            var mesh = new Mesh { name = name, indexFormat = source.indexFormat, vertices = part, normals = partNormals, uv = uvs };
            var rest = Instantiate(source);
            mesh.subMeshCount = rest.subMeshCount = submeshes.Length;
            for (int s = 0; s < submeshes.Length; s++)
            {
                mesh.SetTriangles(moved[s], s);
                rest.SetTriangles(kept[s], s);
            }
            mesh.RecalculateBounds();
            body.sharedMesh = rest;

            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = pivot;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterials = body.GetComponent<MeshRenderer>().sharedMaterials;
            return go.transform;
        }

        private void LateUpdate()
        {
            if (Car == null || ThrottlePedal == null) return;
            if (lever != null)
            {
                Vector2 target = LeverPosition(Car.Powertrain.Gear, CarSpecs.Current.Id == "e30");
                leverPosition = Vector2.MoveTowards(leverPosition, target, LeverSpeed * Time.deltaTime);
                lever.localRotation = Quaternion.Euler(leverPosition.y * LeverPitch, 0f, -leverPosition.x * LeverRoll);
            }

            // Embrague: el auto lo maneja solo; el pedal sigue lo desacoplado que está (entero durante un cambio)
            float target01 = Car.Powertrain.IsShifting ? 1f : 1f - Car.Powertrain.ClutchEngagement;
            clutch = Mathf.MoveTowards(clutch, target01, 10f * Time.deltaTime);
            Press(ThrottlePedal, Car.ThrottlePedal);
            Press(BrakePedal, Car.BrakePedal);
            Press(ClutchPedal, clutch);
        }

        /// <summary>El pedal gira sobre su bisagra de arriba: la pastilla va hacia adelante.</summary>
        private static void Press(Transform pedal, float amount)
            => pedal.localRotation = Quaternion.Euler(-PedalAngle * Mathf.Clamp01(amount), 0f, 0f);
    }
}
