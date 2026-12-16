using UnityEngine;

namespace HotLaps.Track
{
    public enum SurfaceType { Asphalt, Curb, Dirt, Grass }

    /// <summary>Tipo de superficie de un collider. Sin este componente se toma asfalto.</summary>
    public sealed class Surface : MonoBehaviour
    {
        public SurfaceType Type = SurfaceType.Asphalt;

        /// <summary>Factor de agarre: asfalto 1,0 · piano 0,95 · tierra 0,65 · pasto 0,55.</summary>
        public static float GripFactor(SurfaceType type) => type switch
        {
            SurfaceType.Curb => 0.95f,
            SurfaceType.Dirt => 0.65f,
            SurfaceType.Grass => 0.55f,
            _ => 1.0f
        };

        public static SurfaceType TypeOf(Collider collider)
        {
            return collider != null && collider.TryGetComponent(out Surface s) ? s.Type : SurfaceType.Asphalt;
        }

        /// <summary>Asfalto y piano son pista; tierra y pasto, afuera (R5).</summary>
        public static bool IsTrack(SurfaceType type) => type == SurfaceType.Asphalt || type == SurfaceType.Curb;

        public static float GripFactorOf(Collider collider)
        {
            return collider != null && collider.TryGetComponent(out Surface s) ? GripFactor(s.Type) : 1.0f;
        }
    }
}
