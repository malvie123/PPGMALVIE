using System.Collections.Generic;
using UnityEngine;

namespace DeepFreeze
{
    public class Pieces : MonoBehaviour
    {
        private const int MostPieces = 300;
        private const float GamePixels = 35f;
        private const float Coarsest = 3f, Finest = 6f;
        private const int MostCells = 14000;

        private class Picture
        {
            public Color32[] Pixels;
            public int Width, Height;
            public Rect Part;

            public Color32 At(float u, float v)
            {
                int x = Mathf.Clamp((int)((Part.x + u * Part.width) * Width), 0, Width - 1), y = Mathf.Clamp((int)((Part.y + v * Part.height) * Height), 0, Height - 1);
                return Pixels[y * Width + x];
            }
        }

        public class Copy
        {
            public Body Body;
            public Vector2 Corner;
            public float CellsPerUnit;
            public readonly List<SpriteRenderer> Worn = new List<SpriteRenderer>();

            public Vector2 ToCells(Vector2 local) { return (local - Corner) * CellsPerUnit; }
            public Vector2 ToLocal(Vector2 cells) { return Corner + cells / CellsPerUnit; }
        }

        private static readonly Dictionary<Texture2D, Color32[]> read = new Dictionary<Texture2D, Color32[]>();

        private static readonly Dictionary<int, Material> frostMaterials = new Dictionary<int, Material>();

        private readonly Queue<GameObject> made = new Queue<GameObject>();
        private PhysicalProperties material;

        private void Awake() { read.Clear(); }
        private void OnDestroy()
        {
            if (material != null) Destroy(material);
            foreach (Material frost in frostMaterials.Values) Destroy(frost);
            frostMaterials.Clear();
        }

        public static Copy Look(LimbBehaviour limb, Color tint)
        {
            SpriteRenderer main = limb.SkinMaterialHandler.renderer;
            Sprite sprite = main.sprite;
            Material look = main.sharedMaterial;
            Picture skin = Read(sprite);
            Rect part = Part(sprite);
            Picture flesh = Read(look, "_FleshTex", part), bone = Read(look, "_BoneTex", part);
            var shards = limb.GetComponent<ShatteredObjectSpriteInitialiser>();
            if (shards != null)
            {
                if (flesh == null && shards.FleshGenerator != null) flesh = Read(shards.FleshGenerator.Sprite);
                if (bone == null && shards.BoneGenerator != null) bone = Read(shards.BoneGenerator.Sprite);
            }

            Vector2 size = sprite.rect.size / sprite.pixelsPerUnit, corner = -sprite.pivot / sprite.pixelsPerUnit;
            Vector2 low = corner, high = corner + size;

            var over = new List<SpriteRenderer>();
            var under = new List<SpriteRenderer>();
            foreach (SpriteRenderer worn in limb.GetComponentsInChildren<SpriteRenderer>())
            {
                if (worn == main || !worn.enabled || worn.sprite == null || worn.color.a < 0.4f || worn.gameObject.layer != limb.gameObject.layer) continue;
                if (worn.name == ShellName || worn.GetComponentInParent<LimbBehaviour>() != limb || Read(worn.sprite) == null) continue;
                bool behind = worn.sortingLayerID == main.sortingLayerID && worn.sortingOrder < main.sortingOrder;
                (behind ? under : over).Add(worn);
                Bounds bounds = worn.sprite.bounds;
                for (int c = 0; c < 4; c++)
                {
                    Vector2 point = limb.transform.InverseTransformPoint(worn.transform.TransformPoint(
                        bounds.center + Vector3.Scale(bounds.extents, new Vector3((c & 1) * 2 - 1, (c >> 1) * 2 - 1, 0f))));
                    low = Vector2.Max(corner - size, Vector2.Min(low, point));
                    high = Vector2.Min(corner + size * 2f, Vector2.Max(high, point));
                }
            }
            over.Sort((a, b) => b.sortingOrder.CompareTo(a.sortingOrder));
            under.Sort((a, b) => b.sortingOrder.CompareTo(a.sortingOrder));

            float cells = sprite.pixelsPerUnit * Mathf.Max(1f, Mathf.Ceil(Coarsest * GamePixels / sprite.pixelsPerUnit));
            cells = Mathf.Min(cells, Finest * GamePixels);
            Vector2 span = high - low;
            cells = Mathf.Min(cells, Mathf.Sqrt(MostCells / Mathf.Max(0.0001f, span.x * span.y)));

            var body = new Body
            {
                Columns = Mathf.Max(1, Mathf.RoundToInt(span.x * cells)),
                Rows = Mathf.Max(1, Mathf.RoundToInt(span.y * cells)),
                Detail = cells / GamePixels
            };
            int count = body.Columns * body.Rows;
            body.Skin = new Color32[count];
            body.Flesh = new Color32[count];
            body.Bone = new Color32[count];
            body.Clothes = new bool[count];
            body.Dressed = new bool[count];
            var copy = new Copy { Body = body, Corner = low, CellsPerUnit = cells };
            copy.Worn.AddRange(over);
            copy.Worn.AddRange(under);

            bool skinLeft = limb.SkinMaterialHandler.IsSkinVisible, fleshLeft = limb.SkinMaterialHandler.IsFleshVisible;
            for (int i = 0; i < count; i++)
            {
                Vector2 local = copy.ToLocal(new Vector2(i % body.Columns + 0.5f, i / body.Columns + 0.5f));
                Vector3 world = limb.transform.TransformPoint(local);
                float u = (local.x - corner.x) / size.x, v = (local.y - corner.y) / size.y;
                bool inside = u >= 0f && v >= 0f && u < 1f && v < 1f;
                if (main.flipX) u = 1f - u;
                if (main.flipY) v = 1f - v;
                if (inside)
                {
                    if (skin != null) body.Skin[i] = Times(skin.At(u, v), tint);
                    else if (limb.Collider.OverlapPoint(world)) body.Skin[i] = new Color32(190, 188, 186, 255);
                    if (flesh != null && fleshLeft) body.Flesh[i] = flesh.At(u, v);
                    if (bone != null) body.Bone[i] = bone.At(u, v);
                    if (!skinLeft)
                    {
                        if (fleshLeft && body.Flesh[i].a < 100 && body.Skin[i].a > 100 && flesh == null) body.Flesh[i] = new Color32(128, 16, 20, 255);
                        body.Skin[i] = new Color32(0, 0, 0, 0);
                    }
                }
                bool bare = body.Skin[i].a <= 100 && body.Flesh[i].a <= 100 && body.Bone[i].a <= 100;
                Color32 cloth;
                if (Worn(over, world, out cloth) || (bare && Worn(under, world, out cloth)))
                {
                    body.Skin[i] = cloth;
                    body.Clothes[i] = bare;
                    body.Dressed[i] = true;
                }
            }
            return copy;
        }

        private static bool Worn(List<SpriteRenderer> items, Vector3 world, out Color32 colour)
        {
            foreach (SpriteRenderer item in items)
            {
                Sprite sprite = item.sprite;
                Vector2 point = ((Vector2)item.transform.InverseTransformPoint(world) * sprite.pixelsPerUnit + sprite.pivot) / sprite.rect.size;
                if (item.flipX) point.x = 1f - point.x;
                if (item.flipY) point.y = 1f - point.y;
                if (point.x < 0f || point.y < 0f || point.x >= 1f || point.y >= 1f) continue;
                colour = Times(Read(sprite).At(point.x, point.y), item.color);
                if (colour.a > 100) return true;
            }
            colour = new Color32(0, 0, 0, 0);
            return false;
        }

        private static Color32 Times(Color32 colour, Color tint) { return (Color)colour * tint; }

        private static Rect Part(Sprite sprite)
        {
            Texture2D texture = sprite.texture;
            return new Rect(sprite.rect.x / texture.width, sprite.rect.y / texture.height, sprite.rect.width / texture.width, sprite.rect.height / texture.height);
        }

        private static Picture Read(Sprite sprite) { return sprite == null ? null : Read(sprite.texture, Part(sprite)); }

        private static Picture Read(Material look, string layer, Rect part)
        {
            return look != null && look.HasProperty(layer) ? Read(look.GetTexture(layer) as Texture2D, part) : null;
        }

        private static Picture Read(Texture2D texture, Rect part)
        {
            if (texture == null || !texture.isReadable) return null;
            Color32[] pixels;
            if (!read.TryGetValue(texture, out pixels)) read[texture] = pixels = texture.GetPixels32();
            return new Picture { Pixels = pixels, Width = texture.width, Height = texture.height, Part = part };
        }

        private const string ShellName = "Ice shell";

        public static SpriteRenderer Shell(LimbBehaviour limb, Copy copy)
        {
            var texture = new Texture2D(copy.Body.Columns, copy.Body.Rows, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            var item = new GameObject(ShellName, typeof(SpriteRenderer), typeof(Optout));
            item.layer = limb.gameObject.layer;
            item.transform.SetParent(limb.transform, false);
            item.transform.localPosition = copy.ToLocal(new Vector2(copy.Body.Columns, copy.Body.Rows) * 0.5f);
            item.AddComponent<PieceArt>().Texture = texture;
            var shell = item.GetComponent<SpriteRenderer>();
            shell.sprite = Sprite.Create(texture, new Rect(0f, 0f, texture.width, texture.height), new Vector2(0.5f, 0.5f), copy.CellsPerUnit, 0u, SpriteMeshType.FullRect);
            SpriteRenderer main = limb.SkinMaterialHandler.renderer;
            shell.sortingLayerID = main.sortingLayerID;
            shell.sortingOrder = main.sortingOrder;
            int queue = main.sharedMaterial.renderQueue + 1;
            Material frost;
            if (!frostMaterials.TryGetValue(queue, out frost) || frost == null) frostMaterials[queue] = frost = new Material(shell.sharedMaterial) { renderQueue = queue };
            shell.sharedMaterial = frost;
            foreach (SpriteRenderer worn in copy.Worn)
                if (worn.sortingLayerID == main.sortingLayerID) shell.sortingOrder = Mathf.Max(shell.sortingOrder, worn.sortingOrder);
            return shell;
        }

        public static void Paint(SpriteRenderer shell, Color32[] picture)
        {
            Texture2D texture = shell.sprite.texture;
            texture.SetPixels32(picture);
            texture.Apply();
        }

        public static CutLimb Cut(LimbBehaviour limb, Copy copy, Cutter cutter, CutLimb cut)
        {
            SpriteRenderer main = limb.SkinMaterialHandler.renderer;
            Sprite sprite = main.sprite;
            Vector2 sheet = new Vector2(sprite.texture.width, sprite.texture.height);
            var corners = new List<Vector3>();
            var places = new List<Vector2>();
            var triangles = new List<int>();
            var above = new Dictionary<int, int>();
            for (int y = 0; y < copy.Body.Rows; y++)
            {
                var strips = new Dictionary<int, int>();
                for (int x = 0; x < copy.Body.Columns; x++)
                {
                    if (cutter.IsGone(y * copy.Body.Columns + x)) continue;
                    int start = x;
                    while (x + 1 < copy.Body.Columns && !cutter.IsGone(y * copy.Body.Columns + x + 1)) x++;
                    Vector2 low = Inside(sprite, copy.ToLocal(new Vector2(start, y))), high = Inside(sprite, copy.ToLocal(new Vector2(x + 1, y + 1)));
                    if (high.x - low.x < 0.0001f || high.y - low.y < 0.0001f) continue;
                    int key = start * 1000 + x, first;
                    if (above.TryGetValue(key, out first))
                    {
                        corners[first + 2] = high;
                        corners[first + 3] = new Vector2(low.x, high.y);
                    }
                    else
                    {
                        first = corners.Count;
                        corners.Add(low);
                        corners.Add(new Vector2(high.x, low.y));
                        corners.Add(high);
                        corners.Add(new Vector2(low.x, high.y));
                        triangles.AddRange(new[] { first, first + 2, first + 1, first, first + 3, first + 2 });
                    }
                    strips[key] = first;
                }
                above = strips;
            }
            var colours = new List<Color>();
            foreach (Vector3 corner in corners)
            {
                Vector2 local = corner;
                if (main.flipX) local.x = -local.x;
                if (main.flipY) local.y = -local.y;
                Vector2 pixel = local * sprite.pixelsPerUnit + sprite.pivot + sprite.rect.position;
                places.Add(new Vector2(pixel.x / sheet.x, pixel.y / sheet.y));
                colours.Add(main.color);
            }

            if (cut == null)
            {
                var item = new GameObject("Ice cut", typeof(MeshFilter), typeof(MeshRenderer), typeof(Optout));
                item.layer = limb.gameObject.layer;
                item.transform.SetParent(limb.transform, false);
                cut = item.AddComponent<CutLimb>();
                cut.Limb = limb;
                cut.Mesh = new Mesh();
                item.GetComponent<MeshFilter>().sharedMesh = cut.Mesh;
                var renderer = item.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = main.sharedMaterial;
                cut.Blood = limb.SkinMaterialHandler.SmoothedBloodColour;
                renderer.sortingLayerID = main.sortingLayerID;
                renderer.sortingOrder = main.sortingOrder;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                var block = new MaterialPropertyBlock();
                block.SetTexture("_MainTex", sprite.texture);
                renderer.SetPropertyBlock(block);
            }
            cut.Mesh.Clear();
            cut.Mesh.SetVertices(corners);
            cut.Mesh.SetUVs(0, places);
            cut.Mesh.SetColors(colours);
            cut.Mesh.SetTriangles(triangles, 0);
            cut.Mesh.RecalculateBounds();
            main.forceRenderingOff = true;
            foreach (SpriteRenderer worn in copy.Worn) if (worn != null) worn.forceRenderingOff = true;
            return cut;
        }

        private static Vector2 Inside(Sprite sprite, Vector2 local)
        {
            Vector2 low = -sprite.pivot / sprite.pixelsPerUnit, high = low + sprite.rect.size / sprite.pixelsPerUnit;
            return new Vector2(Mathf.Clamp(local.x, low.x, high.x), Mathf.Clamp(local.y, low.y, high.y));
        }

        public void Drop(LimbBehaviour limb, Copy copy, List<Cutter.Piece> cut, Vector2 impact, float violence)
        {
            float whole = copy.Body.Columns * copy.Body.Rows * 0.85f;
            foreach (Cutter.Piece piece in cut) Make(limb, copy, piece, Mathf.Clamp01(piece.Area / whole), impact, violence);
        }

        private void Make(LimbBehaviour limb, Copy copy, Cutter.Piece piece, float share, Vector2 impact, float violence)
        {
            var texture = new Texture2D(piece.Width, piece.Height, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            texture.SetPixels32(piece.Pixels);
            texture.Apply();

            var item = new GameObject("Frozen " + limb.name, typeof(SpriteRenderer), typeof(AudioSourceTimeScaleBehaviour), typeof(Optout));
            item.AddComponent<PieceArt>().Texture = texture;
            item.layer = LayerMask.NameToLayer("Debris");
            Vector2 local = copy.ToLocal(new Vector2(piece.X + piece.Width * 0.5f, piece.Y + piece.Height * 0.5f));
            item.transform.SetPositionAndRotation(limb.transform.TransformPoint(local), limb.transform.rotation);
            item.transform.localScale = limb.transform.lossyScale;

            SpriteRenderer main = limb.SkinMaterialHandler.renderer;
            var renderer = item.GetComponent<SpriteRenderer>();
            renderer.sprite = Sprite.Create(texture, new Rect(0f, 0f, piece.Width, piece.Height), new Vector2(0.5f, 0.5f), copy.CellsPerUnit, 0u, SpriteMeshType.FullRect);
            renderer.sortingLayerID = main.sortingLayerID;
            renderer.sortingOrder = main.sortingOrder;

            var outline = new Vector2[piece.Outline.Length];
            for (int i = 0; i < outline.Length; i++) outline[i] = piece.Outline[i] / copy.CellsPerUnit;
            item.AddComponent<PolygonCollider2D>().SetPath(0, outline);

            Rigidbody2D limbBody = limb.PhysicalBehaviour.rigidbody;
            var body = item.AddComponent<Rigidbody2D>();
            body.mass = Mathf.Max(0.01f, limbBody.mass * share);
            Vector2 place = item.transform.position, away = place - impact;
            float near = 1f / (1f + away.magnitude * 5f), light = Mathf.Lerp(1.5f, 0.6f, share);
            body.velocity = limbBody.GetPointVelocity(place) * 0.9f
                + away.normalized * violence * near * light * Random.Range(0.5f, 1.1f) + Random.insideUnitCircle * 0.12f * violence;
            body.angularVelocity = limbBody.angularVelocity * 0.8f + Random.Range(-90f, 90f) * violence * light;

            var phys = item.AddComponent<PhysicalBehaviour>();
            phys.Properties = Material();
            phys.SpawnSpawnParticles = false;
            phys.HasOutline = false;
            phys.PlaySliderSound = false;
            phys.OverrideShotSounds = new AudioClip[0];
            phys.OverrideImpactSounds = new AudioClip[0];
            phys.Temperature = Mathf.Min(limb.PhysicalBehaviour.Temperature, -30f);
            item.AddComponent<DebrisComponent>();

            if (piece.Area < 5f * copy.Body.Detail * copy.Body.Detail) Destroy(item, Random.Range(15f, 25f));
            made.Enqueue(item);
            while (made.Count > MostPieces)
            {
                GameObject oldest = made.Dequeue();
                if (oldest != null) Destroy(oldest);
            }
        }

        private PhysicalProperties Material()
        {
            if (material == null)
            {
                material = ModAPI.FindPhysicalProperties("Ice") ?? ModAPI.FindPhysicalProperties("Rock");
                material.HitVolumeMultiplier *= 0.35f;
            }
            return material;
        }
    }

    public class CutLimb : MonoBehaviour
    {
        public LimbBehaviour Limb;
        public Mesh Mesh;
        public Color Blood;

        private float fire;

        private void OnWillRenderObject()
        {
            if (Limb == null || Limb.PhysicalBehaviour == null) return;
            PhysicalBehaviour phys = Limb.PhysicalBehaviour;
            SkinMaterialHandler skin = Limb.SkinMaterialHandler;
            Material look = skin.renderer.sharedMaterial;
            float heat = 0f;
            if (phys.Temperature > 0f) { if (skin.ShouldGlowWhenHot) heat = Mathf.Pow(Mathf.Clamp01(phys.Temperature / skin.MaxGlowTemperature), 2f); }
            else if (skin.ShouldRecolourWhenCold) heat = -Mathf.Clamp01(phys.Temperature / skin.MinFreezeTemperature);
            fire = Mathf.Lerp(fire, phys.BurnIntensity, Mathf.Clamp01(Time.deltaTime * 5f));
            Color blood = Limb.CirculationBehaviour.GetComputedColor(Limb.GetOriginalBloodType().Color);
            Blood = Color.Lerp(Blood, blood, 1f - Mathf.Pow(0.5f, Time.deltaTime));
            Blood = new Color(Mathf.Clamp01(Blood.r), Mathf.Clamp01(Blood.g), Mathf.Clamp01(Blood.b), 1f);
            look.SetColor("_BloodColor", Blood);
            look.SetFloat("_Temperature", heat);
            look.SetFloat("_BurnProgress", phys.BurnProgress);
            look.SetFloat("_BurnIntensity", fire);
            look.SetFloat("_ElectrocutionIntensity", phys.Charge / 25f);
        }

        private void OnDestroy()
        {
            if (Mesh != null) Destroy(Mesh);
        }
    }

    public class PieceArt : MonoBehaviour
    {
        public Texture2D Texture;

        private void OnDestroy()
        {
            var renderer = GetComponent<SpriteRenderer>();
            if (renderer != null && renderer.sprite != null) Destroy(renderer.sprite);
            if (Texture != null) Destroy(Texture);
        }
    }
}
