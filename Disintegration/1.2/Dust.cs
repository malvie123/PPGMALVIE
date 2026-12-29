using UnityEngine;

namespace Disintegration
{
    public class Dust : MonoBehaviour
    {
        private const int MostGrains = 5000;
        private const int GrainsPerLimb = 130;
        private const float Pixel = 1f / 35f;
        private const float ShortestLife = 2.6f, LongestLife = 3f;
        private const float Volume = 0.45f;

        private static readonly Color[] ash =
        {
            new Color(0.13f, 0.12f, 0.12f), new Color(0.22f, 0.21f, 0.20f), new Color(0.34f, 0.32f, 0.31f),
            new Color(0.48f, 0.46f, 0.44f), new Color(0.66f, 0.64f, 0.61f)
        };

        private static AudioClip[] sounds;

        private ParticleSystem grains, haze;
        private AudioSource[] speakers;
        private Material grainMaterial, hazeMaterial;
        private int nextSpeaker;
        private float nextSound;

        public static void LoadSounds()
        {
            sounds = new[] { ModAPI.LoadSound("sounds/crumble1.wav"), ModAPI.LoadSound("sounds/crumble2.wav"), ModAPI.LoadSound("sounds/crumble3.wav") };
        }

        private void Awake()
        {
            var sample = new GameObject("Dust sample");
            Material plain = sample.AddComponent<SpriteRenderer>().sharedMaterial;
            grainMaterial = new Material(plain) { mainTexture = Texture2D.whiteTexture };
            hazeMaterial = new Material(plain) { mainTexture = Puff() };
            Destroy(sample);

            grains = Create("Ash", grainMaterial, MostGrains);
            ParticleSystem.MainModule main = grains.main;
            main.gravityModifier = 0.7f;
            ParticleSystem.CollisionModule ground = grains.collision;
            ground.enabled = true;
            ground.type = ParticleSystemCollisionType.World;
            ground.mode = ParticleSystemCollisionMode.Collision2D;
            ground.collidesWith = LayerMask.GetMask("Objects", "Bounds");
            ground.dampen = 0.7f;
            ground.bounce = 0.08f;
            ground.lifetimeLoss = 0f;
            ground.radiusScale = 0.5f;
            Resize(grains, 1f, 0f);

            haze = Create("Haze", hazeMaterial, 300);
            main = haze.main;
            main.gravityModifier = -0.01f;
            Resize(haze, 0.4f, 1f);
            Fade(haze);
        }

        private void Start()
        {
            speakers = new AudioSource[4];
            for (int i = 0; i < speakers.Length; i++)
            {
                var holder = new GameObject("Crumble");
                holder.transform.SetParent(transform);
                AudioSource speaker = speakers[i] = holder.AddComponent<AudioSource>();
                speaker.playOnAwake = false;
                speaker.spatialBlend = 1f;
                speaker.dopplerLevel = 0f;
                speaker.minDistance = 4f;
                speaker.maxDistance = 45f;
                if (Global.main != null) Global.main.AddAudioSource(speaker);
            }
        }

        private void OnDestroy()
        {
            if (hazeMaterial != null) Destroy(hazeMaterial.mainTexture);
            Destroy(grainMaterial);
            Destroy(hazeMaterial);
        }

        public void Burst(LimbBehaviour limb)
        {
            Bounds bounds = limb.Collider.bounds;
            int count = Mathf.Clamp(Mathf.RoundToInt(bounds.size.x * bounds.size.y / (Pixel * Pixel) * 0.6f), 40, GrainsPerLimb);
            Settle(limb);
            for (int i = 0; i < count; i++) Grain(limb, bounds, 0.45f);
            for (int i = 0; i < 4; i++)
                haze.Emit(new ParticleSystem.EmitParams
                {
                    position = Inside(limb, bounds),
                    velocity = limb.PhysicalBehaviour.rigidbody.velocity * 0.15f + Random.insideUnitCircle * 0.25f,
                    startSize = Random.Range(0.5f, 1f),
                    startLifetime = Random.Range(1.2f, 2.4f),
                    rotation = Random.Range(0f, 360f),
                    startColor = Tint(ash[3], 0.22f)
                }, 1);
            Sound(limb.transform.position);
        }

        public void Shed(LimbBehaviour limb)
        {
            Settle(limb);
            Grain(limb, limb.Collider.bounds, 0.1f);
        }


        private void Grain(LimbBehaviour limb, Bounds bounds, float spread)
        {
            grains.Emit(new ParticleSystem.EmitParams
            {
                position = Inside(limb, bounds),
                velocity = limb.PhysicalBehaviour.rigidbody.velocity * Random.Range(0.3f, 0.8f) + Random.insideUnitCircle * spread,
                startSize = Pixel * Random.Range(0.7f, 1.7f),
                startLifetime = Random.Range(ShortestLife, LongestLife),
                startColor = Tint(ash[Random.Range(0, ash.Length)], 1f)
            }, 1);
        }

        private static Color32 Tint(Color color, float alpha)
        {
            color.a = alpha;
            return color;
        }

        private static Vector3 Inside(LimbBehaviour limb, Bounds bounds)
        {
            Vector2 point = bounds.center;
            for (int i = 0; i < 8; i++)
            {
                point = new Vector2(Random.Range(bounds.min.x, bounds.max.x), Random.Range(bounds.min.y, bounds.max.y));
                if (limb.Collider.OverlapPoint(point)) return point;
            }
            return Vector2.Lerp(point, bounds.center, 0.7f);
        }

        private void Settle(LimbBehaviour limb)
        {
            SpriteRenderer picture = limb.SkinMaterialHandler.renderer;
            if (picture == null) return;
            Layer(grains, picture, 1);
            Layer(haze, picture, 2);
        }

        private static void Layer(ParticleSystem system, SpriteRenderer picture, int above)
        {
            var renderer = system.GetComponent<ParticleSystemRenderer>();
            renderer.sortingLayerID = picture.sortingLayerID;
            renderer.sortingOrder = picture.sortingOrder + above;
        }

        private void Sound(Vector3 position)
        {
            if (speakers == null || sounds == null || Time.time < nextSound) return;
            nextSound = Time.time + 0.06f;
            AudioSource speaker = speakers[nextSpeaker];
            nextSpeaker = (nextSpeaker + 1) % speakers.Length;
            speaker.transform.position = position;
            speaker.PlayOneShot(sounds[Random.Range(0, sounds.Length)], Volume * Random.Range(0.7f, 1f));
        }

        private ParticleSystem Create(string title, Material material, int most)
        {
            var holder = new GameObject(title);
            holder.transform.SetParent(transform);
            var system = holder.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = system.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = most;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            ParticleSystem.EmissionModule emission = system.emission;
            emission.enabled = false;
            ParticleSystem.ShapeModule shape = system.shape;
            shape.enabled = false;
            var renderer = holder.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.minParticleSize = 0f;
            renderer.maxParticleSize = 10f;
            system.Play();
            return system;
        }

        private static void Resize(ParticleSystem system, float from, float to)
        {
            ParticleSystem.SizeOverLifetimeModule size = system.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, from, 1f, to));
        }

        private static void Fade(ParticleSystem system)
        {
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.1f), new GradientAlphaKey(1f, 0.35f), new GradientAlphaKey(0f, 1f) });
            ParticleSystem.ColorOverLifetimeModule color = system.colorOverLifetime;
            color.enabled = true;
            color.color = new ParticleSystem.MinMaxGradient(gradient);
        }

        private static Texture2D Puff()
        {
            const int Size = 32;
            var texture = new Texture2D(Size, Size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                {
                    float away = new Vector2(x - 15.5f, y - 15.5f).magnitude / 15.5f;
                    texture.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.SmoothStep(1f, 0f, away)));
                }
            texture.Apply();
            return texture;
        }
    }
}
