using System.Collections.Generic;
using UnityEngine;

namespace DeepFreeze
{
    public class Ice : MonoBehaviour
    {
        private const float ThawTemperature = -10f;
        private const float HotTemperature = 60f;
        private const float FreezeSeconds = 4f;
        private const float ThawSeconds = 4f;
        private const float BreakForce = 3.3f;
        private const float BulletStress = 0.4f, StabStress = 0.22f, BluntStress = 0.05f;
        private const float ExitShare = 0.2f;
        private const float HeadStrength = 3f, TorsoStrength = 4f, LimbStrength = 2f;
        private const float CrackLength = 0.9f;
        private const float ShortestCrack = 5f;
        private const int CrackSpeed = 3;
        private const float BlastForce = 8.5f;
        private const float SnapChance = 0.3f;
        private const float SpreadLeast = 0.1f, SpreadMost = 0.38f;

        private const float EdgeWound = 0.42f;
        private const int MostEdgeWounds = 44;

        private const float Solid = 54321f;

        private static readonly Color iceColour = new Color(0.54f, 0.87f, 1.21f);

        private class State
        {
            public float Amount;
            public bool Brittle;
            public Color Colour;
            public float Toughness;
            public PhysicalProperties Material;
            public Vector2 Velocity;
            public float Spin;
            public int Wounds;
            public float Strength;
            public float Stress;
            public float NextKnock;
            public Vector2 Impact;
            public float Violence;
            public bool RecolourWhenCold;
            public Pieces.Copy Copy;
            public Cutter Cutter;
            public SpriteRenderer Shell;
            public CutLimb Cut;
            public Color FreezeColour;
            public bool Tinted;
            public float Drawn = -1f;
            public bool Changed;
            public int Ticks;
            public int Version;
            public int EdgeWounds;
            public int Harmed = -1;
        }

        private readonly Dictionary<LimbBehaviour, State> states = new Dictionary<LimbBehaviour, State>();
        private readonly List<LimbBehaviour> gone = new List<LimbBehaviour>();
        private readonly ContactPoint2D[] contacts = new ContactPoint2D[4];
        private readonly System.Random random = new System.Random();
        private PhysicalProperties limbIce;
        private int shellsThisStep;
        private Pieces pieces;
        private Effects effects;

        private void Awake()
        {
            effects = gameObject.AddComponent<Effects>();
            pieces = gameObject.AddComponent<Pieces>();
        }

        private void OnDestroy()
        {
            if (limbIce != null) Destroy(limbIce);
        }

        private void FixedUpdate()
        {
            shellsThisStep = 0;
            List<LimbBehaviour> limbs = LimbBehaviourManager.Limbs;
            for (int i = limbs.Count - 1; i >= 0; i--)
            {
                LimbBehaviour limb = limbs[i];
                if (limb != null && CanFreeze(limb)) Look(limb);
            }

            foreach (LimbBehaviour limb in states.Keys)
                if (limb == null || limb.PhysicalBehaviour == null || limb.PhysicalBehaviour.isDisintegrated) gone.Add(limb);
            foreach (LimbBehaviour limb in gone) states.Remove(limb);
            gone.Clear();
        }

        private static bool CanFreeze(LimbBehaviour limb)
        {
            PhysicalBehaviour phys = limb.PhysicalBehaviour;
            return !limb.IsAndroid && limb.SpeciesIdentity != "Android" && phys != null && phys.rigidbody != null && phys.Properties != null
                && !phys.isDisintegrated && phys.Disintegratable && phys.Deletable
                && limb.SkinMaterialHandler != null && limb.SkinMaterialHandler.renderer != null && limb.SkinMaterialHandler.renderer.sprite != null && limb.Collider != null;
        }

        private static bool IsAsh(LimbBehaviour limb)
        {
            return limb.PhysicalBehaviour.BurnProgress > 0.95f && limb.SkinMaterialHandler.AcidProgress > 0.95f;
        }

        private void Look(LimbBehaviour limb)
        {
            float temperature = limb.PhysicalBehaviour.Temperature;
            State state;
            if (!states.TryGetValue(limb, out state))
            {
                bool saved = limb.BreakingThreshold == Solid;
                if (!saved && (limb.ImmuneToDamage || IsAsh(limb) || temperature > limb.FreezingTemperature)) return;
                states[limb] = state = new State
                {
                    Colour = saved ? Color.white : limb.SkinMaterialHandler.renderer.color,
                    Toughness = saved ? UsualToughness(limb) : limb.BreakingThreshold,
                    Material = limb.PhysicalBehaviour.Properties,
                    RecolourWhenCold = saved || limb.SkinMaterialHandler.ShouldRecolourWhenCold
                };
                Material look = limb.SkinMaterialHandler.renderer.sharedMaterial;
                state.Tinted = look != null && look.HasProperty("_FreezeColour");
                limb.SkinMaterialHandler.ShouldRecolourWhenCold = state.Tinted;
                if (state.Tinted)
                {
                    state.FreezeColour = look.GetColor("_FreezeColour");
                    look.SetColor("_FreezeColour", iceColour);
                }
                if (saved) { state.Amount = 1f; Harden(limb, state); }
            }

            if (state.Amount > 0f && (state.Brittle || limb.InternalTemperature < temperature)) limb.InternalTemperature = temperature;

            if (IsAsh(limb))
            {
                limb.PhysicalBehaviour.Properties = state.Material;
                Mend(limb, state);
                states.Remove(limb);
                return;
            }

            if (temperature > HotTemperature) state.Amount -= Time.fixedDeltaTime / ThawSeconds * Mathf.Min(temperature / HotTemperature, 3f);
            else if (temperature <= limb.FreezingTemperature)
                state.Amount += Time.fixedDeltaTime / FreezeSeconds * Mathf.Clamp(temperature / limb.FreezingTemperature, 1f, 4f);
            else if (temperature > ThawTemperature) state.Amount -= Time.fixedDeltaTime / ThawSeconds;
            state.Amount = Mathf.Clamp01(state.Amount);

            if (state.Amount <= 0f)
            {
                Soften(limb, state);
                if (state.Cutter == null || state.Cutter.Left >= 1f) { Mend(limb, state); states.Remove(limb); return; }
                if (state.Drawn > 0f)
                {
                    state.Cutter.Melt();
                    state.Stress = 0f;
                }
            }
            else if (state.Amount >= 1f && !state.Brittle) Harden(limb, state);
            else if (state.Brittle && state.Amount < 0.5f) Soften(limb, state);
            else if (state.Brittle) Watch(limb, state);

            if (states.ContainsKey(limb)) Show(limb, state);
        }

        private void Show(LimbBehaviour limb, State state)
        {
            if (state.Shell == null)
            {
                if (state.Amount < 0.02f || shellsThisStep >= 2) return;
                shellsThisStep++;
                Prepare(limb, state);
            }
            Wound(limb, state);
            float cold = Mathf.Ceil(state.Amount * 32f) / 32f;
            if (Harm(limb, state)) state.Changed = true;
            if (cold == state.Drawn && !(state.Changed && (state.Ticks % 2 == 0 || !state.Brittle))) return;
            if (state.Cutter.Version != state.Version)
            {
                state.Version = state.Cutter.Version;
                state.Cut = Pieces.Cut(limb, state.Copy, state.Cutter, state.Cut);
            }
            Pieces.Paint(state.Shell, state.Cutter.Draw(cold));
            state.Drawn = cold;
            state.Changed = false;
        }

        private static void Wound(LimbBehaviour limb, State state)
        {
            SkinMaterialHandler skin = limb.SkinMaterialHandler;
            bool added = false;
            foreach (Vector2 cell in state.Cutter.Fresh())
            {
                int next = skin.currentDamagePointCount;
                if (next >= skin.damagePoints.Length - 24 || state.EdgeWounds >= MostEdgeWounds) break;
                Vector2 place = state.Copy.ToLocal(cell);
                skin.damagePoints[next] = new Vector4(place.x, place.y, EdgeWound * Random.Range(0.8f, 1.25f), (float)DamageType.Stab);
                skin.damagePointTimeStamps[next] = Time.time;
                skin.currentDamagePointCount = next + 1;
                state.EdgeWounds++;
                if (state.Brittle) state.Wounds++;
                added = true;
            }
            if (added) skin.Sync();
        }

        private static bool Harm(LimbBehaviour limb, State state)
        {
            SkinMaterialHandler skin = limb.SkinMaterialHandler;
            float burnt = limb.PhysicalBehaviour.BurnProgress;
            int now = (Mathf.RoundToInt(burnt * 20f) * 1000 + skin.currentDamagePointCount) * 4 + (skin.IsSkinVisible ? 0 : 1) + (skin.AcidProgress < 0.9f ? 0 : 2);
            if (now == state.Harmed) return false;
            state.Harmed = now;
            var wounds = new List<Vector4>();
            for (int i = 0; i < skin.currentDamagePointCount && i < skin.damagePoints.Length; i++)
            {
                Vector4 wound = skin.damagePoints[i];
                var type = (DamageType)(int)wound.w;
                if (wound.z < 0.2f) continue;
                float size = type == DamageType.Bullet || type == DamageType.Stab ? 0.9f : type == DamageType.Dismemberment ? 1.8f : type == DamageType.Burn ? 1.6f : 0f;
                if (size <= 0f) continue;
                Vector2 cell = state.Copy.ToCells(wound);
                wounds.Add(new Vector4(cell.x, cell.y, size * state.Copy.Body.Detail, type == DamageType.Burn ? Mathf.Clamp(wound.z, 0.3f, 0.9f) : type == DamageType.Stab ? -1f : 0f));
            }
            state.Cutter.Harm(burnt, !skin.IsSkinVisible, skin.AcidProgress >= 0.9f, wounds);
            return true;
        }

        private void Prepare(LimbBehaviour limb, State state)
        {
            if (state.Shell != null) return;
            state.Copy = Pieces.Look(limb, state.Colour);
            state.Cutter = new Cutter(state.Copy.Body, random, state.Tinted);
            state.Shell = Pieces.Shell(limb, state.Copy);
            state.Drawn = -1f;
            state.Version = 0;
            state.Harmed = -1;
            state.EdgeWounds = 0;
            Harm(limb, state);
        }

        private void Harden(LimbBehaviour limb, State state)
        {
            PhysicalBehaviour phys = limb.PhysicalBehaviour;
            state.Brittle = true;
            state.Strength = Strength(limb);
            state.Velocity = phys.rigidbody.velocity;
            state.Spin = phys.rigidbody.angularVelocity;

            SkinMaterialHandler skin = limb.SkinMaterialHandler;
            if (skin.currentDamagePointCount > skin.damagePoints.Length - 8) skin.currentDamagePointCount = skin.damagePoints.Length - 8;
            state.Wounds = skin.currentDamagePointCount;

            if (limbIce == null)
            {
                limbIce = ModAPI.FindPhysicalProperties("Ice");
                if (limbIce != null)
                {
                    if (limbIce.ShotImpact == null) { limbIce.ShotImpact = state.Material.ShotImpact; limbIce.IsPoolable = state.Material.IsPoolable; }
                    limbIce.HitVolumeMultiplier = Mathf.Min(limbIce.HitVolumeMultiplier, 0.4f);
                    limbIce.HeatTransferSpeedMultiplier = state.Material.HeatTransferSpeedMultiplier;
                    limbIce.BurningTemperatureThreshold = state.Material.BurningTemperatureThreshold;
                    limbIce.Flammability = state.Material.Flammability;
                    limbIce.Burnrate = state.Material.Burnrate;
                }
            }
            if (limbIce != null) phys.Properties = limbIce;
            limb.BreakingThreshold = Solid;
            effects.Freeze(limb.transform.position);
        }

        private static float Strength(LimbBehaviour limb)
        {
            Sprite sprite = limb.SkinMaterialHandler.renderer.sprite;
            Vector2 size = Vector2.Scale(sprite.rect.size / sprite.pixelsPerUnit * 35f, limb.transform.lossyScale);
            size.x = Mathf.Abs(size.x); size.y = Mathf.Abs(size.y);
            float strength = Mathf.Pow(Mathf.Min(size.x, size.y) / 5f, 0.8f) * Mathf.Pow(size.x * size.y / 70f, 0.25f);
            if (limb.RoughClassification == LimbBehaviour.BodyPart.Head) strength *= HeadStrength;
            else if (limb.RoughClassification == LimbBehaviour.BodyPart.Torso) strength *= TorsoStrength;
            else strength *= LimbStrength * (limb.RoughClassification == LimbBehaviour.BodyPart.Legs ? 1.25f : 1f);
            return Mathf.Clamp(strength, 0.8f, 30f);
        }

        private static void Mend(LimbBehaviour limb, State state)
        {
            limb.SkinMaterialHandler.ShouldRecolourWhenCold = state.RecolourWhenCold;
            if (state.Copy != null)
            {
                foreach (SpriteRenderer worn in state.Copy.Worn) if (worn != null) worn.forceRenderingOff = false;
                limb.SkinMaterialHandler.renderer.forceRenderingOff = false;
            }
            if (state.Tinted) limb.SkinMaterialHandler.renderer.sharedMaterial.SetColor("_FreezeColour", state.FreezeColour);
            if (state.Cut != null) Destroy(state.Cut.gameObject);
            state.Cut = null;
            if (state.Shell != null) Destroy(state.Shell.gameObject);
            state.Shell = null;
            state.Cutter = null;
            state.Copy = null;
            state.Stress = 0f;
        }

        private static void Soften(LimbBehaviour limb, State state)
        {
            if (!state.Brittle) return;
            state.Brittle = false;
            limb.BreakingThreshold = state.Toughness;
            limb.PhysicalBehaviour.Properties = state.Material;
        }

        private static float UsualToughness(LimbBehaviour limb)
        {
            SpawnableAsset human = ModAPI.FindSpawnable("Human");
            if (human != null && human.Prefab != null)
                foreach (LimbBehaviour usual in human.Prefab.GetComponentsInChildren<LimbBehaviour>(true))
                    if (usual.name == limb.name) return usual.BreakingThreshold;
            return 5f;
        }

        private void Watch(LimbBehaviour limb, State state)
        {
            PhysicalBehaviour phys = limb.PhysicalBehaviour;
            if (limb.CirculationBehaviour.BleedingRate > 0f || limb.CirculationBehaviour.BleedingPointCount > 0) limb.CirculationBehaviour.HealBleeding();

            state.Ticks++;
            Rigidbody2D body = phys.rigidbody;
            Vector2 velocity = body.velocity;
            float spin = body.angularVelocity;
            float knock = (velocity - state.Velocity).magnitude + Mathf.Abs(spin - state.Spin) * Mathf.Deg2Rad * 0.15f;
            state.Velocity = velocity;
            state.Spin = spin;

            int touching = knock > BreakForce * 0.4f ? body.GetContacts(contacts) : 0;
            float hit = knock / (BreakForce * state.Strength);
            if (hit > 0.5f && Time.time >= state.NextKnock && (touching > 0 || knock > BlastForce))
            {
                state.NextKnock = Time.time + 0.08f;
                Vector2 where = touching > 0 ? contacts[0].point : (Vector2)limb.transform.position + Random.insideUnitCircle * 0.1f;
                float stress = Mathf.Pow((hit - 0.5f) / 0.8f, 1.4f);
                if (stress > 0.1f && stress < 1.6f && Random.value < SnapChance && SnapJoint(limb)) stress *= 0.4f;
                Strain(limb, state, stress, where, stress > 0.25f ? 0.6f : 0f);
            }

            SkinMaterialHandler skin = limb.SkinMaterialHandler;
            bool shot = false, landed = Time.time < state.NextKnock;
            for (int i = state.Wounds; i < skin.currentDamagePointCount && i < skin.damagePoints.Length; i++)
            {
                Vector4 wound = skin.damagePoints[i];
                if (!IsHere(limb, wound)) continue;
                var type = (DamageType)(int)wound.w;
                float stress = type == DamageType.Bullet ? BulletStress * Mathf.Max(1f, wound.z / 5f)
                    : type == DamageType.Stab ? StabStress
                    : type == DamageType.Blunt && !landed ? BluntStress * Mathf.Max(0f, wound.z - 1f) : 0f;
                float chip = type == DamageType.Bullet ? 0.68f * Mathf.Clamp(wound.z / 5f, 1f, 1.8f) : 0f;
                if (type == DamageType.Bullet)
                {
                    if (shot) { stress *= ExitShare; chip = 0f; }
                    shot = true;
                }
                if (stress > 0f) Strain(limb, state, stress / state.Strength, limb.transform.TransformPoint(wound.x, wound.y, 0f), chip);
            }
            state.Wounds = skin.currentDamagePointCount;
            if (state.Stress <= 0f || state.Cutter == null) return;

            if (state.Stress > 0.6f && velocity.sqrMagnitude > 0.5f) state.Stress += Time.fixedDeltaTime * 0.03f * state.Stress;

            bool running = state.Cutter.Grow(CrackSpeed + Mathf.FloorToInt(state.Stress * 3f));
            if (running)
            {
                state.Changed = true;
                if (state.Ticks % 3 == 0 || !state.Cutter.Running) Loosen(limb, state);
            }
            if (state.Stress >= 1.8f || (state.Stress >= 1f && !state.Cutter.Running) || state.Cutter.Left < 0.35f) Shatter(limb, state);
        }

        private void Strain(LimbBehaviour limb, State state, float stress, Vector2 where, float chip)
        {
            if (stress < 0.004f) return;
            Prepare(limb, state);
            stress *= Random.Range(0.8f, 1.2f) / Mathf.Pow(Mathf.Max(0.3f, state.Cutter.Left), 0.6f);
            state.Impact = limb.transform.InverseTransformPoint(where);
            state.Violence = Mathf.Clamp(0.5f + stress, 0.5f, 4f);
            state.Stress += stress;
            Harm(limb, state);
            Vector2 cell = state.Copy.ToCells(state.Impact);
            if (chip > 0f) pieces.Drop(limb, state.Copy, state.Cutter.Chip(cell, chip), limb.transform.position, 1.6f);
            else state.Cutter.Skin(cell, 0.6f);
            if (stress > 0.015f || Random.value < stress / 0.015f) state.Cutter.Hit(cell, Mathf.Max(ShortestCrack, Mathf.Min(stress, 1.5f) * state.Cutter.Area * CrackLength));
            state.Changed = true;
            effects.Chip(where);
        }

        private void Loosen(LimbBehaviour limb, State state)
        {
            for (int round = 0; round < 3; round++)
            {
                List<Cutter.Piece> chunks = state.Cutter.Loosen(0.03f + 0.45f * Mathf.Min(1f, state.Stress));
                if (chunks.Count == 0) break;
                pieces.Drop(limb, state.Copy, chunks, limb.transform.TransformPoint(state.Impact), state.Violence * 0.6f);
                if (round == 0) effects.Chip(limb.transform.TransformPoint(state.Impact));
            }

            foreach (LimbBehaviour other in limb.ConnectedLimbs.ToArray())
            {
                if (other == null) continue;
                Vector2 joint = Joint(limb, other);
                if (state.Cutter.Holds(state.Copy.ToCells(limb.transform.InverseTransformPoint(joint)))) continue;
                Separate(limb, other);
                effects.Chip(joint);
            }
        }

        private static bool IsHere(LimbBehaviour limb, Vector4 wound)
        {
            Vector2 point = limb.transform.TransformPoint(wound.x, wound.y, 0f);
            return (limb.Collider.ClosestPoint(point) - point).sqrMagnitude < 0.06f * 0.06f;
        }

        private void Shatter(LimbBehaviour limb, State state)
        {
            if (limb.GripBehaviour != null && limb.GripBehaviour.isHolding) limb.GripBehaviour.DropObject();

            foreach (LimbBehaviour other in limb.ConnectedLimbs.ToArray())
            {
                State next;
                if (other == null || !states.TryGetValue(other, out next) || !next.Brittle) continue;
                Vector2 joint = Separate(limb, other);
                Strain(other, next, Mathf.Min(state.Stress, 4f) * Random.Range(SpreadLeast, SpreadMost) * Mathf.Min(1f, state.Strength / next.Strength), joint, 0f);
            }

            try
            {
                Prepare(limb, state);
                Harm(limb, state);
                float violence = Mathf.Clamp(state.Stress, 0.6f, 4f);
                pieces.Drop(limb, state.Copy, state.Cutter.Burst(state.Copy.ToCells(state.Impact), violence), limb.transform.TransformPoint(state.Impact), violence);
                effects.Shatter(limb, state.Strength);
                Mend(limb, state);
            }
            finally { limb.PhysicalBehaviour.Disintegrate(); }
        }

        private bool SnapJoint(LimbBehaviour limb)
        {
            if (!limb.HasJoint || limb.Joint == null || limb.Joint.connectedBody == null) return false;
            if (limb.RoughClassification == LimbBehaviour.BodyPart.Torso && Random.value < 0.7f) return false;
            var other = limb.Joint.connectedBody.GetComponent<LimbBehaviour>();
            State next;
            if (other == null || !states.TryGetValue(other, out next) || !next.Brittle) return false;
            effects.Chip(Separate(limb, other));
            return true;
        }

        private Vector2 Separate(LimbBehaviour one, LimbBehaviour two)
        {
            LimbBehaviour child = Child(one, two);
            Vector2 place = Joint(one, two);
            if (child != null)
            {
                if (child.IsLethalToBreak) child.Health = 0f;
                child.IsDismembered = true;
                child.HasJoint = false;
                child.CirculationBehaviour.IsDisconnected = true;
                Destroy(child.Joint);
            }
            one.NodeBehaviour.DisconnectFrom(two.NodeBehaviour);
            one.ConnectedLimbs.Remove(two);
            two.ConnectedLimbs.Remove(one);
            Stump(one, place);
            Stump(two, place);
            return place;
        }

        private static LimbBehaviour Child(LimbBehaviour one, LimbBehaviour two)
        {
            if (one.HasJoint && one.Joint != null && one.Joint.connectedBody == two.PhysicalBehaviour.rigidbody) return one;
            return two.HasJoint && two.Joint != null && two.Joint.connectedBody == one.PhysicalBehaviour.rigidbody ? two : null;
        }

        private static Vector2 Joint(LimbBehaviour one, LimbBehaviour two)
        {
            LimbBehaviour child = Child(one, two);
            return child != null ? (Vector2)child.transform.TransformPoint(child.Joint.anchor) : (Vector2)(one.transform.position + two.transform.position) * 0.5f;
        }

        private void Stump(LimbBehaviour limb, Vector2 place)
        {
            limb.SkinMaterialHandler.AddDamagePoint(DamageType.Dismemberment, place, 25f);
            State state;
            if (!states.TryGetValue(limb, out state) || state.Cutter == null) return;
            state.Cutter.Skin(state.Copy.ToCells(limb.transform.InverseTransformPoint(place)), 1.6f);
            state.Changed = true;
        }
    }
}
