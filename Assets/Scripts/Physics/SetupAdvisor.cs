namespace HotLaps.Physics
{
    /// <summary>Un cambio de un parámetro: se suma Delta a los numéricos; en los de opciones Delta es el valor nuevo.</summary>
    public readonly struct SetupStep
    {
        public readonly ParamId Id;
        public readonly float Delta;
        public SetupStep(ParamId id, float delta) { Id = id; Delta = delta; }
    }

    /// <summary>Un síntoma al manejar, por qué pasa y qué probar.</summary>
    public sealed class SetupAdvice
    {
        public readonly string Symptom, Why;
        public readonly SetupStep[] Changes;
        public SetupAdvice(string symptom, string why, params SetupStep[] changes) { Symptom = symptom; Why = why; Changes = changes; }

        public void Apply(CarSetup setup)
        {
            foreach (SetupStep c in Changes)
                setup.Set(c.Id, CarSetup.Def(c.Id).Kind == ParamKind.Number ? setup.Get(c.Id) + c.Delta : c.Delta);
        }
    }

    /// <summary>Ayuda de boxes: cada consejo es un paso chico, para probarlo y volver a decidir.</summary>
    public static class SetupAdvisor
    {
        public static readonly SetupAdvice[] All =
        {
            new SetupAdvice("Se me va de atrás al frenar",
                "Al frenar el peso pasa adelante y las traseras quedan livianas. Con más freno adelante les queda agarre para sostener la cola.",
                new SetupStep(ParamId.BrakeBias, 3f)),
            new SetupAdvice("Se me va de atrás al acelerar",
                "Atrás más blando transfiere menos carga entre las ruedas traseras: el eje agarra más al salir.",
                new SetupStep(ParamId.AntiRollRear, -0.25f), new SetupStep(ParamId.SpringRear, -3f)),
            new SetupAdvice("Se me va de atrás en plena curva",
                "Más barra adelante y menos atrás: la transferencia de carga se la lleva el eje delantero.",
                new SetupStep(ParamId.AntiRollFront, 0.25f), new SetupStep(ParamId.AntiRollRear, -0.25f)),
            new SetupAdvice("No quiere doblar, sigue derecho",
                "Menos barra adelante y más atrás: el eje delantero recupera agarre.",
                new SetupStep(ParamId.AntiRollFront, -0.25f), new SetupStep(ParamId.AntiRollRear, 0.25f)),
            new SetupAdvice("Patina una rueda al salir",
                "Con diferencial abierto el torque se escapa por la rueda de adentro. El autoblocante lo manda a la que agarra.",
                new SetupStep(ParamId.DifferentialType, 1f), new SetupStep(ParamId.DifferentialLock, 15f)),
            new SetupAdvice("Se bloquean las ruedas al frenar",
                "Menos torque de freno: la goma no llega a pasarse de su pico de agarre. Sin tocar esto, la otra opción es el ABS.",
                new SetupStep(ParamId.BrakeForce, -10f)),
            new SetupAdvice("Se mece mucho y tarda en responder",
                "Resortes y amortiguadores más duros: menos rolido y cabeceo, el auto reacciona antes. En los pianos se siente más.",
                new SetupStep(ParamId.SpringFront, 4f), new SetupStep(ParamId.SpringRear, 3f),
                new SetupStep(ParamId.DamperFront, 0.2f), new SetupStep(ParamId.DamperRear, 0.2f)),
        };
    }
}
