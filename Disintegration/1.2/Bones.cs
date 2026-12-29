using System.Collections.Generic;
using UnityEngine;

namespace Disintegration
{
    public class Bones : MonoBehaviour
    {
        private const float Heat = 400f;
        private const float BurnSeconds = 12f;
        private const float StillSpeed = 0.35f;
        private const float StillSpin = 25f;
        private const float MoveWear = 2.5f;
        private const float JoltLimit = 0.7f;
        private const float JoltWear = 0.6f;
        private const float NeighbourWear = 0.35f;

        private const float Unbreakable = 1000000f;

        private class State
        {
            public float Char;
            public bool Brittle;
            public float Wear;
            public Vector2 Velocity;
            public int Wounds;
            public float Toughness;
        }

        private readonly Dictionary<LimbBehaviour, State> states = new Dictionary<LimbBehaviour, State>();
        private readonly List<LimbBehaviour> gone = new List<LimbBehaviour>();
        private Dust dust;

        private void Awake()
        {
            dust = gameObject.AddComponent<Dust>();
        }

        private void FixedUpdate()
        {
            List<LimbBehaviour> limbs = LimbBehaviourManager.Limbs;
            for (int i = limbs.Count - 1; i >= 0; i--)
            {
                LimbBehaviour limb = limbs[i];
                if (limb != null && CanBurn(limb)) Look(limb);
            }

            foreach (LimbBehaviour limb in states.Keys)
                if (limb == null || limb.PhysicalBehaviour == null || limb.PhysicalBehaviour.isDisintegrated) gone.Add(limb);
            foreach (LimbBehaviour limb in gone) states.Remove(limb);
            gone.Clear();
        }

        private static bool CanBurn(LimbBehaviour limb)
        {
            PhysicalBehaviour phys = limb.PhysicalBehaviour;
            return !limb.IsAndroid && limb.SpeciesIdentity == "Human" && phys != null && phys.rigidbody != null
                && !phys.isDisintegrated && phys.Disintegratable && phys.Deletable && limb.SkinMaterialHandler != null;
        }

        private void Look(LimbBehaviour limb)
        {
            PhysicalBehaviour phys = limb.PhysicalBehaviour;
            State state;
            if (!states.TryGetValue(limb, out state))
            {
                bool charred = phys.BurnProgress > 0.98f && limb.SkinMaterialHandler.AcidProgress > 0.98f;
                bool saved = charred && limb.Frozen && limb.BreakingThreshold >= Unbreakable;
                if (!saved && (limb.ImmuneToDamage || phys.Temperature < Heat)) return;
                states[limb] = state = new State { Char = Mathf.Min(phys.BurnProgress, limb.SkinMaterialHandler.AcidProgress), Toughness = limb.BreakingThreshold };
                if (saved) { state.Toughness = 5f; TurnBrittle(limb, state); }
            }

            if (state.Brittle) Crack(limb, state);
            else if (phys.Temperature < Heat) states.Remove(limb);
            else Burn(limb, state);
        }

        private void Burn(LimbBehaviour limb, State state)
        {
            PhysicalBehaviour phys = limb.PhysicalBehaviour;
            state.Char += Time.fixedDeltaTime / BurnSeconds * Mathf.Pow(Mathf.Min(phys.Temperature / Heat, 20f), 1.6f);

            phys.BurnProgress = Mathf.Max(phys.BurnProgress, Mathf.Min(1f, state.Char));
            limb.SkinMaterialHandler.AcidProgress = Mathf.Max(limb.SkinMaterialHandler.AcidProgress, state.Char);
            if (state.Char > 0.6f && limb.Health > 0f) limb.Damage(limb.Health + 1f);
            if (state.Char >= 1f) TurnBrittle(limb, state);
        }

        private static void TurnBrittle(LimbBehaviour limb, State state)
        {
            state.Brittle = true;
            state.Velocity = limb.PhysicalBehaviour.rigidbody.velocity;
            state.Wounds = limb.SkinMaterialHandler.currentDamagePointCount = 0;

            limb.PhysicalBehaviour.BurnProgress = 1f;
            limb.SkinMaterialHandler.AcidProgress = 1f;
            limb.RegenerationSpeed = 0f;
            limb.Health = 0f;
            limb.CirculationBehaviour.HealBleeding();
            limb.Frozen = true;
            limb.BreakingThreshold = Unbreakable;
        }

        private void Crack(LimbBehaviour limb, State state)
        {
            if (limb.SkinMaterialHandler.AcidProgress < 0.5f)
            {
                limb.Frozen = false;
                limb.BreakingThreshold = state.Toughness;
                states.Remove(limb);
                return;
            }

            Rigidbody2D body = limb.PhysicalBehaviour.rigidbody;
            Vector2 velocity = body.velocity;
            float jolt = (velocity - state.Velocity).magnitude;
            state.Velocity = velocity;

            float before = state.Wear;
            state.Wear += Mathf.Max(0f, velocity.magnitude - StillSpeed) * MoveWear * Time.fixedDeltaTime;
            state.Wear += Mathf.Max(0f, Mathf.Abs(body.angularVelocity) - StillSpin) * 0.01f * Time.fixedDeltaTime;
            state.Wear += Mathf.Max(0f, jolt - JoltLimit) * JoltWear;

            SkinMaterialHandler skin = limb.SkinMaterialHandler;
            for (int i = state.Wounds; i < skin.currentDamagePointCount && i < skin.damagePoints.Length; i++)
                if ((DamageType)(int)skin.damagePoints[i].w != DamageType.Burn) state.Wear = 1f;
            state.Wounds = skin.currentDamagePointCount;

            if (state.Wear >= 1f) Crumble(limb);
            else if (state.Wear > before && Random.value < 0.35f) dust.Shed(limb);
        }

        private void Crumble(LimbBehaviour limb)
        {
            if (limb.GripBehaviour != null && limb.GripBehaviour.isHolding) limb.GripBehaviour.DropObject();
            foreach (LimbBehaviour other in limb.ConnectedLimbs)
            {
                State state;
                if (other != null && states.TryGetValue(other, out state)) state.Wear = Mathf.Max(state.Wear, Mathf.Min(0.98f, state.Wear + NeighbourWear));
            }
            try { dust.Burst(limb); }
            finally { limb.PhysicalBehaviour.Disintegrate(); }
        }
    }
}
