using System.Collections.Generic;
using UnityEngine;

namespace HotLaps.Vehicle
{
    /// <summary>
    /// El piloto en 3D (bloque F): carga el modelo y el casco elegidos, los pinta y deja los huesos a mano para
    /// posarlo. Lo usan el muñeco del auto y la vista previa del menú. Sin colliders ni física.
    /// </summary>
    public sealed class PilotModel
    {
        private const float SkullAboveHead = 0.095f, SkullAhead = 0.02f;   // m del hueso Head al centro del casco
        private const float HelmetScale = 0.93f;                          // 25 cm de ancho sobre estos modelos
        private static readonly string[] HelmetFiles =
            { "helmet_integral", "helmet_f1_liviano", "helmet_f1", "helmet_f1", "helmet_verstappen" };

        /// <summary>Raíz del modelo: queda en el origen del padre, mirando a +Z.</summary>
        public Transform Root { get; private set; }
        public Transform Helmet { get; private set; }

        private sealed class BoneRest
        {
            public Vector3 Position;            // espacio de la raíz
            public Quaternion Rotation, Local;  // en la raíz y en el padre
        }

        private readonly Dictionary<string, Transform> bones = new Dictionary<string, Transform>();
        private readonly Dictionary<Transform, BoneRest> rest = new Dictionary<Transform, BoneRest>();
        private readonly List<(SkinnedMeshRenderer renderer, Mesh full, Mesh inside)> skins =
            new List<(SkinnedMeshRenderer, Mesh, Mesh)>();
        private readonly List<Object> created = new List<Object>();
        // Qué materiales pinta cada color elegible, para resaltar la pieza en la vista previa
        private readonly List<(string part, Material material, int property, Color color)> parts =
            new List<(string, Material, int, Color)>();
        private Vector3 headScale;
        private bool insideNow;

        public Transform this[string bone] => bones[bone];
        public Vector3 RestPosition(string bone) => rest[bones[bone]].Position;
        public float Length(string from, string to) => Vector3.Distance(RestPosition(from), RestPosition(to));

        public static PilotModel Create(Transform parent)
        {
            var prefab = Resources.Load<GameObject>(PilotSettings.Female ? "Pilot/Woman/Woman" : "Pilot/Man/Man");
            if (prefab == null) return null;
            var pilot = new PilotModel();
            pilot.Build(Object.Instantiate(prefab, parent, false));
            return pilot;
        }

        private void Build(GameObject model)
        {
            model.name = "Pilot";
            Root = model.transform;
            foreach (Animator a in model.GetComponentsInChildren<Animator>()) a.enabled = false;
            foreach (Transform t in model.GetComponentsInChildren<Transform>())
            {
                if (!bones.ContainsKey(t.name)) bones[t.name] = t;
                rest[t] = new BoneRest
                {
                    Position = Root.InverseTransformPoint(t.position),
                    Rotation = Quaternion.Inverse(Root.rotation) * t.rotation,
                    Local = t.localRotation
                };
            }
            headScale = bones["Head"].localScale;

            var painted = Resources.Load<Shader>("Pilot/Painted");
            string folder = PilotSettings.Female ? "Pilot/Woman/" : "Pilot/Man/";
            foreach (SkinnedMeshRenderer r in model.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                r.updateWhenOffscreen = true;   // las poses se salen de la caja original
                string mask = r.name.Contains("Outfit_Top") ? "mask_top" : r.name.Contains("Outfit_Bottom") ? "mask_bottom"
                    : r.name.Contains("Footwear") ? "mask_boots" : null;
                if (mask != null)
                {
                    bool boots = mask == "mask_boots";
                    var m = Keep(new Material(painted));
                    m.SetTexture("_BaseMap", r.sharedMaterial.mainTexture);
                    m.SetTexture("_MaskMap", Resources.Load<Texture2D>(folder + mask));
                    Texture2D seams = boots ? null : Resources.Load<Texture2D>(folder + "seams_" + mask.Substring(5) + "-N");
                    if (seams != null) m.SetTexture("_BumpMap", seams);
                    m.SetColor("_Color0", boots ? PilotSettings.Boots : PilotSettings.SuitMain);
                    m.SetColor("_Color1", PilotSettings.SuitSecond);
                    m.SetColor("_Color2", PilotSettings.SuitDetail);
                    m.SetFloat("_Smoothness", boots ? 0.35f : 0.15f);
                    r.sharedMaterial = m;
                    if (boots) Track("pilot-boots", m, "_Color0");
                    else for (int c = 0; c < 3; c++) Track("pilot-suit-" + c, m, "_Color" + c);
                }
                else if (r.name.Contains("Wolf3D_Body")) GlovesAndSleeves(r);   // manos y, en la mujer, los brazos
                else if (r.name.Contains("Headwear")) r.enabled = false;   // el casco que traía: se usa el elegido
                else if (Equipment(r.name) is Material equipment) r.sharedMaterial = equipment;

                skins.Add((r, r.sharedMesh, WithoutTorso(r)));
            }
            AddHelmet(painted);
        }

        /// <summary>Lo agregado sobre el modelo (Tools/prepare_pilot_blender.py): arnés, HANS, puños y cañas.</summary>
        private Material Equipment(string name)
        {
            // Cintas negras sobre buzos claros y rojas sobre buzos oscuros, para que se distingan
            bool dark = PilotSettings.SuitMain.grayscale < 0.25f;
            if (name.StartsWith("Harness")) return Lit(dark ? new Color(0.3f, 0.012f, 0.012f) : new Color(0.02f, 0.02f, 0.025f), 0f, 0.12f);
            if (name.StartsWith("Buckle")) return Lit(new Color(0.6f, 0.6f, 0.63f), 0.9f, 0.7f);
            if (name.StartsWith("Hans")) return Lit(new Color(0.015f, 0.015f, 0.018f), 0.3f, 0.75f);
            if (name.StartsWith("GloveCuffs")) return Track("pilot-gloves", Lit(PilotSettings.Gloves, 0f, 0.3f), "_BaseColor");
            if (name.StartsWith("BootShafts")) return Track("pilot-boots", Lit(PilotSettings.Boots, 0f, 0.35f), "_BaseColor");
            return null;
        }

        private Material Track(string part, Material material, string property)
        {
            int id = Shader.PropertyToID(property);
            parts.Add((part, material, id, material.GetColor(id)));
            return material;
        }

        /// <summary>Mezcla la pieza elegida (nombre de la fila de color) con <paramref name="tint"/>; 0 = color real.</summary>
        public void Highlight(string part, Color tint, float amount)
        {
            foreach ((string name, Material material, int property, Color color) in parts)
                material.SetColor(property, name == part ? Color.Lerp(color, tint, amount) : color);
        }

        /// <summary>
        /// La malla de piel: lo que mueven las manos y los dedos va de guante; el resto (los brazos, que la mujer
        /// trae desnudos) va como manga del color principal del buzo.
        /// </summary>
        private void GlovesAndSleeves(SkinnedMeshRenderer r)
        {
            Mesh mesh = Keep(Object.Instantiate(r.sharedMesh));
            BoneWeight[] weights = mesh.boneWeights;
            var gloves = new List<int>();
            var sleeves = new List<int>();
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                int[] t = mesh.GetTriangles(s);
                for (int i = 0; i < t.Length; i += 3)
                {
                    int hands = 0;
                    for (int k = 0; k < 3; k++)
                        if (r.bones[weights[t[i + k]].boneIndex0].name.Contains("Hand")) hands++;
                    List<int> list = hands >= 2 ? gloves : sleeves;
                    list.Add(t[i]);
                    list.Add(t[i + 1]);
                    list.Add(t[i + 2]);
                }
            }
            mesh.subMeshCount = 2;
            mesh.SetTriangles(gloves, 0);
            mesh.SetTriangles(sleeves, 1);
            r.sharedMesh = mesh;
            r.sharedMaterials = new[] { Lit(PilotSettings.Gloves, 0f, 0.25f), Lit(PilotSettings.SuitMain, 0f, 0.15f) };
            Track("pilot-gloves", r.sharedMaterials[0], "_BaseColor");
            Track("pilot-suit-0", r.sharedMaterials[1], "_BaseColor");
        }

        private void AddHelmet(Shader painted)
        {
            int choice = PilotSettings.Helmet;
            var prefab = Resources.Load<GameObject>("Pilot/Helmets/" + HelmetFiles[choice]);
            if (prefab == null) return;
            GameObject go = Object.Instantiate(prefab);
            go.name = "Helmet";
            Helmet = go.transform;
            Helmet.localScale *= HelmetScale;
            Vector3 center = RestPosition("Head") + new Vector3(0f, SkullAboveHead, SkullAhead);
            Helmet.SetPositionAndRotation(Root.TransformPoint(center), Root.rotation * Helmet.rotation);
            Helmet.SetParent(bones["Head"], true);

            bool replica = PilotSettings.IsReplica(choice);
            Material visor = PilotSettings.DarkVisor ? Lit(new Color(0.03f, 0.035f, 0.05f), 0.9f, 0.95f)
                : Lit(new Color(0.3f, 0.42f, 0.55f), 0.4f, 0.95f);
            foreach (Renderer r in go.GetComponentsInChildren<Renderer>())
            {
                Material[] mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    string name = mats[i] != null ? mats[i].name : "";
                    bool separateVisor = choice == 0 ? name == "Material" : choice == 1 && name.Contains("Visor");
                    bool shell = choice != 0 || name == "Material.001";
                    if (separateVisor) { mats[i] = visor; continue; }
                    if (!shell) continue;   // interior, HANS y herrajes del integral: como vienen

                    var m = Keep(new Material(painted));
                    m.SetFloat("_Mode", replica ? 2f : 1f);
                    m.SetFloat("_Design", PilotSettings.Design);
                    m.SetColor("_Color0", PilotSettings.HelmetMain);
                    m.SetColor("_Color1", PilotSettings.HelmetSecond);
                    m.SetColor("_Color2", PilotSettings.HelmetDetail);
                    m.SetFloat("_Smoothness", 0.85f);
                    m.SetFloat("_Visor", choice == 0 || choice == 1 ? -1f : PilotSettings.DarkVisor ? 1f : 0f);
                    if (replica)
                        m.SetTexture("_BaseMap", Resources.Load<Texture2D>(
                            choice == 3 ? "Pilot/Helmets/helmet_f1_0" : "Pilot/Helmets/helmet_verstappen_" + i));
                    mats[i] = m;
                    if (!replica) for (int c = 0; c < 3; c++) Track("pilot-helmet-" + c, m, "_Color" + c);
                }
                r.sharedMaterials = mats;
            }
        }

        private Material Lit(Color color, float metallic, float smoothness)
        {
            var m = Keep(new Material(Shader.Find("Universal Render Pipeline/Lit")));
            m.SetColor("_BaseColor", color);
            m.SetFloat("_Metallic", metallic);
            m.SetFloat("_Smoothness", smoothness);
            return m;
        }

        private T Keep<T>(T item) where T : Object
        {
            created.Add(item);
            return item;
        }

        /// <summary>La malla sin lo que se mueve con la columna, el cuello o la cabeza: quedan brazos, manos y piernas.</summary>
        private Mesh WithoutTorso(SkinnedMeshRenderer r)
        {
            Mesh source = r.sharedMesh;
            var hidden = new bool[r.bones.Length];
            for (int i = 0; i < r.bones.Length; i++)
            {
                Transform bone = r.bones[i];
                if (bone == null) continue;
                hidden[i] = bone.name.StartsWith("Spine") || bone.name == "Neck" || bone.name.EndsWith("Shoulder")
                    || bone.IsChildOf(bones["Head"]);
            }
            BoneWeight[] weights = source.boneWeights;
            Mesh mesh = Keep(Object.Instantiate(source));
            for (int s = 0; s < source.subMeshCount; s++)
            {
                int[] t = source.GetTriangles(s);
                var kept = new List<int>(t.Length);
                for (int i = 0; i < t.Length; i += 3)
                {
                    int count = 0;
                    for (int k = 0; k < 3; k++)
                        if (hidden[weights[t[i + k]].boneIndex0]) count++;
                    if (count >= 2) continue;
                    kept.Add(t[i]);
                    kept.Add(t[i + 1]);
                    kept.Add(t[i + 2]);
                }
                mesh.SetTriangles(kept, s);
            }
            return mesh;
        }

        /// <summary>En la cabina se ocultan cabeza, casco y torso; se ven brazos, guantes y piernas.</summary>
        public void SetInside(bool inside)
        {
            if (inside == insideNow) return;
            insideNow = inside;
            foreach ((SkinnedMeshRenderer r, Mesh full, Mesh cut) in skins) r.sharedMesh = inside ? cut : full;
            // El casco no alcanza con achicarlo: queda como una mota justo debajo del ojo
            if (Helmet != null)
                foreach (Renderer r in Helmet.GetComponentsInChildren<Renderer>()) r.enabled = !inside;
            bones["Head"].localScale = inside ? headScale * 0.001f : headScale;
        }

        /// <summary>Vuelve a la pose del modelo (menos los dedos que ya se cerraron).</summary>
        public void ResetPose()
        {
            foreach (KeyValuePair<Transform, BoneRest> kv in rest)
                if (kv.Key != Root) kv.Key.localRotation = kv.Value.Local;
        }

        /// <summary>
        /// Gira un hueso para que el segmento hacia <paramref name="child"/> apunte a <paramref name="direction"/>.
        /// El segundo eje fija el giro sobre sí mismo: <paramref name="restSide"/> en la pose original pasa a
        /// <paramref name="side"/>. Todo en el espacio de la raíz del modelo (el del auto):
        /// q = R(dirección, lado) · R(dirección_reposo, lado_reposo)⁻¹ · q_reposo.
        /// </summary>
        public void Aim(string bone, string child, Vector3 direction, Vector3 side, Vector3 restSide)
        {
            Transform t = bones[bone];
            Vector3 restDirection = RestPosition(child) - RestPosition(bone);
            Quaternion turn = Quaternion.LookRotation(direction, side) * Quaternion.Inverse(Quaternion.LookRotation(restDirection, restSide));
            t.rotation = Root.rotation * turn * rest[t].Rotation;
        }

        /// <summary>Orienta un hueso como en reposo y encima le aplica un giro (espacio de la raíz).</summary>
        public void Orient(string bone, Quaternion turn)
            => bones[bone].rotation = Root.rotation * turn * rest[bones[bone]].Rotation;

        /// <summary>Palma en reposo: hacia dónde mira, para orientar la mano.</summary>
        public Vector3 RestPalm(string side)
        {
            Vector3 fingers = RestPosition(side + "HandMiddle1") - RestPosition(side + "Hand");
            Vector3 knuckles = RestPosition(side + "HandPinky1") - RestPosition(side + "HandIndex1");
            Vector3 palm = Vector3.Cross(fingers, knuckles).normalized;
            float inward = side == "Left" ? 1f : -1f;   // en reposo mira hacia el cuerpo y hacia abajo
            return Vector3.Dot(palm, new Vector3(inward, -1f, 0f)) < 0f ? -palm : palm;
        }

        /// <summary>Cierra los dedos sobre el aro (queda como pose de reposo de las manos).</summary>
        public void CurlFingers()
        {
            foreach (string side in new[] { "Left", "Right" })
            {
                Vector3 palm = RestPalm(side);
                foreach (string finger in new[] { "Thumb", "Index", "Middle", "Ring", "Pinky" })
                    for (int joint = 1; joint <= 3; joint++)
                    {
                        if (!bones.TryGetValue($"{side}Hand{finger}{joint}", out Transform bone) || bone.childCount == 0) continue;
                        Vector3 along = bone.GetChild(0).position - bone.position;
                        Vector3 axis = Vector3.Cross(along, Root.TransformDirection(palm)).normalized;
                        float angle = finger == "Thumb" ? 18f : joint == 1 ? 50f : 60f;
                        bone.rotation = Quaternion.AngleAxis(angle, axis) * bone.rotation;
                        rest[bone].Local = bone.localRotation;
                    }
            }
        }

        public void Destroy()
        {
            if (Root != null) Object.Destroy(Root.gameObject);
            foreach (Object o in created)
                if (o != null) Object.Destroy(o);
            created.Clear();
        }
    }
}
