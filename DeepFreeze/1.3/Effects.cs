using UnityEngine;

namespace DeepFreeze
{
    public class Effects : MonoBehaviour
    {
        private const int SplintersPerLimb = 18;
        private const float Pixel = 1f / 35f;
        private const float ShatterVolume = 0.5f, CrackVolume = 0.35f, FreezeVolume = 0.3f;

        private static readonly Color[] shards =
        {
            new Color(0.80f, 0.93f, 1f), new Color(0.48f, 0.76f, 1f), new Color(0.34f, 0.60f, 0.92f),
            new Color(0.45f, 0.10f, 0.26f), new Color(0.32f, 0.06f, 0.18f)
        };

        private static AudioClip[] breaking, cracking;
        private static AudioClip freezing;

        private ParticleSystem splinters, mist;
        private AudioSource[] speakers;
        private Material splinterMaterial, mistMaterial;
        private int nextSpeaker;
        private float nextBreak, nextCrack, nextFreeze;

        public static void LoadSounds()
        {
            breaking = new[] { ModAPI.LoadSound("sounds/shatter1.wav"), ModAPI.LoadSound("sounds/shatter2.wav"), ModAPI.LoadSound("sounds/shatter3.wav") };
            cracking = new[] { ModAPI.LoadSound("sounds/crack1.wav"), ModAPI.LoadSound("sounds/crack2.wav") };
            freezing = ModAPI.LoadSound("sounds/freeze.wav");
        }

        private void Awake()
        {
            var sample = new GameObject("Effect sample");
            Material plain = sample.AddComponent<SpriteRenderer>().sharedMaterial;
            splinterMaterial = new Material(plain) { mainTexture = Texture2D.whiteTexture };
            mistMaterial = new Material(plain) { mainTexture = Puff() };
            Destroy(sample);

            splinters = Create("Splinters", splinterMaterial, 1500);
            ParticleSystem.MainModule main = splinters.main;
            main.gravityModifier = 1f;
            ParticleSystem.CollisionModule ground = splinters.collision;
            ground.enabled = true;
            ground.type = ParticleSystemCollisionType.World;
            ground.mode = ParticleSystemCollisionMode.Collision2D;
            ground.collidesWith = LayerMask.GetMask("Bounds");
            ground.dampen = 0.3f;
            ground.bounce = 0.3f;
            ground.lifetimeLoss = 0f;
            ground.radiusScale = 0.5f;
            Resize(splinters, 1f, 0f);

            mist = Create("Mist", mistMaterial, 200);
            main = mist.main;
            main.gravityModifier = 0.02f;
            Resize(mist, 0.4f, 1f);
            Fade(mist);
        }

        private void Start()
        {
            speakers = new AudioSource[4];
            for (int i = 0; i < speakers.Length; i++)
            {
                var holder = new GameObject("Ice sound");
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
            if (mistMaterial != null) Destroy(mistMaterial.mainTexture);
            Destroy(splinterMaterial);
            Destroy(mistMaterial);
        }

        public void Freeze(Vector3 position)
        {
            if (Time.time < nextFreeze || freezing == null) return;
            nextFreeze = Time.time + 0.5f;
            Play(freezing, position, FreezeVolume);
        }

        public void Chip(Vector2 place)
        {
            for (int i = 0; i < 6; i++) Splinter(place + Random.insideUnitCircle * 0.04f, Vector2.zero);
            if (Time.time < nextCrack || cracking == null) return;
            nextCrack = Time.time + 0.07f;
            Play(cracking[Random.Range(0, cracking.Length)], place, CrackVolume * Random.Range(0.6f, 1f));
        }

        public void Shatter(LimbBehaviour limb, float strength)
        {
            SpriteRenderer picture = limb.SkinMaterialHandler.renderer;
            Layer(splinters, picture, 1);
            Layer(mist, picture, 2);

            Bounds bounds = limb.Collider.bounds;
            Vector2 velocity = limb.PhysicalBehaviour.rigidbody.velocity;
            int count = Mathf.RoundToInt(SplintersPerLimb * Mathf.Clamp(strength, 0.6f, 2.5f));
            for (int i = 0; i < count; i++) Splinter(Inside(limb, bounds), velocity);
            for (int i = 0; i < 2; i++)
                mist.Emit(new ParticleSystem.EmitParams
                {
                    position = Inside(limb, bounds),
                    velocity = velocity * 0.15f + Random.insideUnitCircle * 0.3f,
                    startSize = Random.Range(0.5f, 0.9f),
                    startLifetime = Random.Range(1f, 1.8f),
                    rotation = Random.Range(0f, 360f),
                    startColor = Tint(shards[1], 0.16f)
                }, 1);

            if (Time.time < nextBreak || breaking == null) return;
            nextBreak = Time.time + 0.05f;
            Play(breaking[Random.Range(0, breaking.Length)], limb.transform.position, ShatterVolume * Random.Range(0.7f, 1f));
        }

        private void Splinter(Vector3 position, Vector2 velocity)
        {
            splinters.Emit(new ParticleSystem.EmitParams
            {
                position = position,
                velocity = velocity * Random.Range(0.5f, 0.95f) + Random.insideUnitCircle * 1.3f + Vector2.up * 0.2f,
                startSize = Pixel * Random.Range(0.3f, 0.9f),
                startLifetime = Random.Range(0.9f, 2f),
                startColor = Tint(shards[Random.Range(0, shards.Length)], 1f)
            }, 1);
        }


        private void Play(AudioClip clip, Vector3 position, float volume)
        {
            if (speakers == null || clip == null) return;
            AudioSource speaker = speakers[nextSpeaker];
            nextSpeaker = (nextSpeaker + 1) % speakers.Length;
            speaker.transform.position = position;
            speaker.PlayOneShot(clip, volume);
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

        private static void Layer(ParticleSystem system, SpriteRenderer picture, int above)
        {
            var renderer = system.GetComponent<ParticleSystemRenderer>();
            renderer.sortingLayerID = picture.sortingLayerID;
            renderer.sortingOrder = picture.sortingOrder + above;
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
