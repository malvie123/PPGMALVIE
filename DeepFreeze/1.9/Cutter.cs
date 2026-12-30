using System;
using System.Collections.Generic;
using UnityEngine;

namespace DeepFreeze
{
    public class Body
    {
        public int Columns, Rows;
        public float Detail = 3f;
        public Color32[] Skin;
        public Color32[] Flesh, Bone;
        public bool[] Clothes;
        public bool[] Dressed;
    }

    public class Cutter
    {
        public class Piece
        {
            public int X, Y, Width, Height, Area;
            public Color32[] Pixels;
            public Vector2[] Outline;
        }

        private class Tip
        {
            public Vector2 Place;
            public float Angle;
            public float Energy;
            public bool Hair;
            public bool Split;
            public int Last;
        }

        private const float ChunkSize = 32f;
        private const float ForkChance = 0.055f;
        private const float BoneStray = 4f;
        private const float WoundGap = 2.2f;
        private const float Veil = 0.55f;
        private const float RawLeast = 0.4f, RawMost = 1.6f;

        private readonly Body limb;
        private readonly System.Random random;
        private readonly bool[] solid, gone, open;
        private readonly bool[] hurt;
        private readonly bool[] shy;
        private readonly float[] scorch;
        private readonly bool tinted;
        private readonly byte[] crack;
        private readonly float[] weak, glint;
        private readonly float[] lattice = new float[1024];
        private readonly List<Tip> tips = new List<Tip>();
        private readonly List<int> path = new List<int>();
        private readonly List<Vector2> marks = new List<Vector2>(), struck = new List<Vector2>();
        private int freshVersion;
        private bool skinned, fleshed;
        private readonly int size;
        private int left;
        private Color32[] painted;
        private float paintedCold = -1f;

        public Cutter(Body limb, System.Random random, bool tinted)
        {
            this.tinted = tinted;
            this.limb = limb;
            this.random = random;
            for (int i = 0; i < lattice.Length; i++) lattice[i] = Chance();
            int count = limb.Skin.Length;
            solid = new bool[count]; gone = new bool[count]; open = new bool[count]; hurt = new bool[count]; shy = new bool[count]; scorch = new float[count];
            crack = new byte[count]; weak = new float[count]; glint = new float[count];
            for (int i = 0; i < count; i++)
            {
                solid[i] = Solid(limb.Skin[i]) || Solid(limb.Flesh[i]) || Solid(limb.Bone[i]);
                if (solid[i]) size++;
                Vector2 place = Place(i) / limb.Detail;
                weak[i] = Noise(place * 0.55f, 11) * 0.65f + Noise(place * 1.7f, 71) * 0.35f + (Solid(limb.Bone[i]) ? 0.18f : 0f);
                glint[i] = Chance();
            }
            left = size;
        }

        public float Left { get { return size == 0 ? 0f : (float)left / size; } }
        public float Area { get { return size / (limb.Detail * limb.Detail); } }
        public bool Running { get { return tips.Count > 0; } }

        private float Chance() { return (float)random.NextDouble(); }
        private static bool Solid(Color32 c) { return c.a > 100; }
        private bool Here(int i) { return solid[i] && !gone[i]; }
        private Vector2 Place(int i) { return new Vector2(i % limb.Columns + 0.5f, i / limb.Columns + 0.5f); }

        private int Cell(Vector2 place)
        {
            int x = Mathf.FloorToInt(place.x), y = Mathf.FloorToInt(place.y);
            return x < 0 || y < 0 || x >= limb.Columns || y >= limb.Rows ? -1 : y * limb.Columns + x;
        }

        private int Next(int i, int side)
        {
            int x = i % limb.Columns, y = i / limb.Columns;
            if (side == 0) return x + 1 < limb.Columns ? i + 1 : -1;
            if (side == 1) return y + 1 < limb.Rows ? i + limb.Columns : -1;
            if (side == 2) return x > 0 ? i - 1 : -1;
            return y > 0 ? i - limb.Columns : -1;
        }

        private float Noise(Vector2 p, int offset)
        {
            int x = Mathf.FloorToInt(p.x), y = Mathf.FloorToInt(p.y);
            float u = p.x - x, v = p.y - y;
            u = u * u * (3f - 2f * u); v = v * v * (3f - 2f * v);
            float a = Knot(x, y, offset), b = Knot(x + 1, y, offset), c = Knot(x, y + 1, offset), d = Knot(x + 1, y + 1, offset);
            return (a + (b - a) * u) * (1f - v) + (c + (d - c) * u) * v;
        }

        private float Knot(int x, int y, int offset) { return lattice[(x * 73 + y * 179 + offset) & 1023]; }

        private int Closest(Vector2 point, float reach)
        {
            int best = -1;
            float distance = reach * reach;
            for (int i = 0; i < solid.Length; i++)
            {
                if (!Here(i)) continue;
                float away = (Place(i) - point).sqrMagnitude;
                if (away < distance) { distance = away; best = i; }
            }
            return best;
        }

        public bool Holds(Vector2 point)
        {
            float reach = 2.5f * limb.Detail;
            bool lost = false;
            for (int i = 0; i < solid.Length; i++)
            {
                if (!solid[i] || (Place(i) - point).sqrMagnitude > reach * reach) continue;
                if (!gone[i]) return true;
                lost = true;
            }
            return !lost;
        }

        public void Hit(Vector2 point, float length)
        {
            int start = Closest(point, float.MaxValue);
            if (start < 0) return;
            float energy = length * limb.Detail;
            int count = Mathf.Clamp(Mathf.RoundToInt(1.2f + length * 0.16f + Chance()), 1, 5);
            Vector2 inward = Middle() - Place(start);
            float toward = Mathf.Atan2(inward.y, inward.x), fan = count == 1 ? 0f : 1.7f / (count - 1);
            int main = count / 2;
            for (int n = 0; n < count; n++)
                tips.Add(new Tip
                {
                    Place = Place(start), Last = start,
                    Angle = toward + (n == main ? 0f : n * fan - 0.85f) + (Chance() - 0.5f) * 0.7f,
                    Energy = energy * (n == main ? 0.6f : 0.4f / Mathf.Max(1, count - 1)) * (0.8f + 0.4f * Chance())
                });
            Mark(start, false);
        }

        private Vector2 Middle()
        {
            Vector2 sum = Vector2.zero;
            int count = 0;
            for (int i = 0; i < solid.Length; i++) if (Here(i)) { sum += Place(i); count++; }
            return count == 0 ? sum : sum / count;
        }

        private void Mark(int i, bool hair)
        {
            if (crack[i] == 0) path.Add(i);
            crack[i] = Math.Max(crack[i], (byte)(hair ? 1 : 2));
        }

        public bool Grow(int steps)
        {
            if (tips.Count == 0) return false;
            float sideways = limb.Rows > limb.Columns * 1.6f ? 0.3f : 0f, lengthways = limb.Columns > limb.Rows * 1.6f ? 0.3f : 0f;
            for (int step = 0; step < steps; step++)
                for (int t = tips.Count - 1; t >= 0; t--)
                {
                    Tip tip = tips[t];
                    float best = float.MaxValue, turn = 0f;
                    for (int k = -2; k <= 2; k++)
                    {
                        float angle = tip.Angle + k * 0.26f;
                        var way = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                        int ahead = Cell(tip.Place + way * 2f);
                        float cost = (ahead >= 0 && Here(ahead) ? weak[ahead] : 0.95f) + Math.Abs(k) * 0.06f + Chance() * 0.25f + Math.Abs(way.y) * sideways + Math.Abs(way.x) * lengthways;
                        if (cost < best) { best = cost; turn = k * 0.26f; }
                    }
                    tip.Angle += turn * 0.8f;
                    tip.Place += new Vector2(Mathf.Cos(tip.Angle), Mathf.Sin(tip.Angle));
                    tip.Energy -= 1f;
                    int cell = Cell(tip.Place);
                    if (cell == tip.Last) continue;
                    bool through = cell < 0 || !Here(cell), met = !through && crack[cell] == 2;
                    if (met && tip.Split && path.Count > 0 && path[path.Count - 1] == cell) met = false;
                    if (!through) { Mark(cell, tip.Hair); tip.Last = cell; }
                    if (through || met || tip.Energy <= 0f)
                    {
                        tips.RemoveAt(t);
                        if (!tip.Split) Reroute(tip.Energy * 0.85f, tip.Hair);
                    }
                    else if (Chance() < ForkChance && tip.Energy > 3f)
                    {
                        float share = 0.25f + 0.25f * Chance();
                        tips.Add(new Tip
                        {
                            Place = tip.Place, Last = cell, Hair = tip.Hair || tip.Split || Chance() < 0.55f, Energy = tip.Split ? 8f : tip.Energy * share,
                            Angle = tip.Angle + (Chance() < 0.5f ? -1f : 1f) * (0.6f + 0.6f * Chance())
                        });
                        if (!tip.Split) tip.Energy *= 1f - share;
                    }
                }
            return true;
        }

        private void Reroute(float energy, bool hair)
        {
            if (energy < 1.5f * limb.Detail || path.Count == 0 || tips.Count > 12) return;
            for (int attempt = 0; attempt < 6; attempt++)
            {
                int from = path[Math.Max(0, path.Count - 1 - random.Next(Math.Min(path.Count, 160)))];
                if (!Here(from)) continue;
                tips.Add(new Tip { Place = Place(from), Last = from, Angle = Chance() * 6.283f, Energy = energy, Hair = hair });
                return;
            }
        }

        public List<Piece> Loosen(float largest)
        {
            var pieces = new List<Piece>();
            List<int> sizes;
            int[] region = Regions(out sizes);
            if (sizes.Count < 2) return pieces;
            int core = 0;
            for (int r = 1; r < sizes.Count; r++) if (sizes[r] > sizes[core]) core = r;
            for (int r = 0; r < sizes.Count; r++)
            {
                if (r == core || sizes[r] > largest * size) continue;
                float[] depth = Depth(region, r);
                for (int i = 0; i < region.Length; i++)
                    if (region[i] == r && Solid(limb.Bone[i]) && depth[i] / limb.Detail < Noise(Place(i) / limb.Detail * 0.25f, 307) * BoneStray - 1f) region[i] = core;
                Lift(region, r, pieces);
            }
            return pieces;
        }

        public List<Piece> Chip(Vector2 point, float radius)
        {
            var pieces = new List<Piece>();
            int start = Closest(point, float.MaxValue);
            if (start < 0) return pieces;
            var region = new int[solid.Length];
            for (int i = 0; i < region.Length; i++)
            {
                region[i] = -1;
                if (!Here(i)) continue;
                Vector2 place = Place(i);
                float away = (place - Place(start)).magnitude / limb.Detail;
                region[i] = away < radius * (0.45f + 1.1f * Noise(place / limb.Detail * 1.1f, 503)) ? 1 : 0;
            }
            Lift(region, 1, pieces);
            Skin(Place(start), radius * 1.7f);
            return pieces;
        }

        public void Skin(Vector2 point, float radius)
        {
            for (int i = 0; i < open.Length; i++)
            {
                Vector2 place = Place(i);
                if (Here(i) && !limb.Clothes[i] && (place - point).magnitude / limb.Detail < radius * (0.6f + 0.8f * Noise(place / limb.Detail * 1.5f, 809))) open[i] = true;
            }
            struck.Add(point);
            painted = null;
        }

        public List<Piece> Burst(Vector2 point, float violence)
        {
            int wanted = Mathf.Clamp(Mathf.RoundToInt(Area * Left / ChunkSize + violence * 0.9f + Chance()), 2, 8);
            List<int> sizes;
            int[] region = Regions(out sizes);
            for (int attempt = 0; attempt < 24 && sizes.Count > 0 && Large(sizes) < wanted; attempt++)
            {
                int biggest = 0;
                for (int r = 1; r < sizes.Count; r++) if (sizes[r] > sizes[biggest]) biggest = r;
                Vector2 middle = Vector2.zero;
                for (int i = 0; i < region.Length; i++) if (region[i] == biggest) middle += Place(i);
                middle /= Mathf.Max(1, sizes[biggest]);
                if (attempt == 0) middle = Vector2.Lerp(middle, point, 0.5f);
                int start = -1;
                float closest = float.MaxValue;
                for (int k = 0; k < 40; k++)
                {
                    int i = random.Next(region.Length);
                    if (region[i] != biggest || crack[i] == 2) continue;
                    float away = (Place(i) - middle).sqrMagnitude * (0.4f + Chance());
                    if (away < closest) { closest = away; start = i; }
                }
                if (start < 0) continue;
                float angle = Chance() * 6.283f;
                if (limb.Rows > limb.Columns * 1.6f) angle = (Chance() - 0.5f) * 1.1f;
                else if (limb.Columns > limb.Rows * 1.6f) angle = 1.571f + (Chance() - 0.5f) * 1.1f;
                for (int side = 0; side < 2; side++)
                    tips.Add(new Tip { Place = Place(start), Last = start, Angle = angle + side * 3.1416f + (Chance() - 0.5f) * 0.5f, Energy = 2f * (limb.Columns + limb.Rows), Split = true });
                Mark(start, false);
                for (int guard = 0; guard < 60 && tips.Count > 0; guard++) Grow(4);
                tips.Clear();
                region = Regions(out sizes);
            }
            var pieces = new List<Piece>();
            for (int r = 0; r < sizes.Count; r++) Lift(region, r, pieces);
            return pieces;
        }

        private int Large(List<int> sizes)
        {
            int count = 0;
            foreach (int lump in sizes) if (lump > 0.07f * size) count++;
            return count;
        }

        private int[] Regions(out List<int> sizes)
        {
            var region = new int[solid.Length];
            for (int i = 0; i < region.Length; i++) region[i] = -1;
            sizes = new List<int>();
            var stack = new Stack<int>();
            for (int first = 0; first < region.Length; first++)
            {
                if (region[first] >= 0 || !Here(first) || crack[first] == 2) continue;
                int id = sizes.Count, count = 0;
                region[first] = id;
                stack.Push(first);
                while (stack.Count > 0)
                {
                    int i = stack.Pop();
                    count++;
                    for (int side = 0; side < 4; side++)
                    {
                        int next = Next(i, side);
                        if (next >= 0 && region[next] < 0 && Here(next) && crack[next] != 2) { region[next] = id; stack.Push(next); }
                    }
                }
                sizes.Add(count);
            }
            if (sizes.Count == 0)
            {
                for (int i = 0; i < region.Length; i++) if (Here(i)) region[i] = 0;
                if (left > 0) sizes.Add(left);
                return region;
            }

            for (bool changed = true; changed;)
            {
                changed = false;
                foreach (int i in path)
                {
                    if (region[i] >= 0 || !Here(i)) continue;
                    int offset = random.Next(4);
                    for (int side = 0; side < 4; side++)
                    {
                        int next = Next(i, (side + offset) % 4);
                        if (next < 0 || region[next] < 0) continue;
                        region[i] = region[next];
                        sizes[region[i]]++;
                        changed = true;
                        break;
                    }
                }
            }
            for (int i = 0; i < region.Length; i++) if (region[i] < 0 && Here(i)) { region[i] = 0; sizes[0]++; }
            return region;
        }

        private void Lift(int[] region, int id, List<Piece> pieces)
        {
            int west = limb.Columns, east = -1, south = limb.Rows, north = -1, area = 0;
            for (int i = 0; i < region.Length; i++)
            {
                if (region[i] != id || !Here(i)) continue;
                int x = i % limb.Columns, y = i / limb.Columns;
                area++;
                west = Math.Min(west, x); east = Math.Max(east, x);
                south = Math.Min(south, y); north = Math.Max(north, y);
            }
            if (area == 0) return;
            painted = null;
            Version++;
            left -= area;
            float[] depth = area < 0.8f * limb.Detail * limb.Detail ? null : Depth(region, id);
            Piece piece = null;
            var corners = new List<Vector2>();
            if (depth != null) piece = new Piece { X = west, Y = south, Width = east - west + 1, Height = north - south + 1, Area = area, Pixels = new Color32[(east - west + 1) * (north - south + 1)] };
            for (int i = 0; i < region.Length; i++)
            {
                if (region[i] != id || !Here(i)) continue;
                if (piece != null)
                {
                    int x = i % limb.Columns - west, y = i / limb.Columns - south;
                    piece.Pixels[y * piece.Width + x] = Line(i, Paint(i, depth[i] / limb.Detail, 1f, true), depth[i] > 1f ? 1f : 0f);
                    for (int c = 0; c < 4; c++) corners.Add(new Vector2(x + (c & 1) - piece.Width * 0.5f, y + (c >> 1) - piece.Height * 0.5f));
                }
            }
            for (int i = 0; i < region.Length; i++) if (region[i] == id) gone[i] = true;
            if (piece == null) return;
            piece.Outline = Hull(corners);
            pieces.Add(piece);
        }

        public void Harm(float burnt, bool skinned, bool fleshed, List<Vector4> wounds)
        {
            this.skinned = skinned;
            this.fleshed = fleshed;
            for (int i = 0; i < scorch.Length; i++)
            {
                scorch[i] = burnt;
                hurt[i] = shy[i] = false;
            }
            foreach (Vector4 wound in wounds)
                for (int i = 0; i < scorch.Length; i++)
                {
                    float away = (Place(i) - (Vector2)wound).magnitude;
                    if (wound.w == 0f && away < 3f * limb.Detail) shy[i] = true;
                    if (away > wound.z * 1.4f || !Here(i) || limb.Clothes[i]) continue;
                    float rough = wound.z * (0.6f + 0.8f * Noise(Place(i) / limb.Detail * 1.5f, 809));
                    if (away > rough) continue;
                    if (wound.w > 0f) scorch[i] = Mathf.Max(scorch[i], wound.w * (1f - 0.5f * away / rough));
                    else hurt[i] = true;
                }
            painted = null;
        }

        public bool IsGone(int i) { return gone[i]; }

        public int Version { get; private set; }

        public List<Vector2> Fresh()
        {
            var fresh = new List<Vector2>();
            if (freshVersion == Version && struck.Count == 0) return fresh;
            foreach (Vector2 spot in struck) Mark(spot, fresh);
            struck.Clear();
            freshVersion = Version;
            for (int i = 0; i < solid.Length; i++)
            {
                if (!Here(i) || limb.Clothes[i]) continue;
                bool edge = false;
                for (int side = 0; side < 4 && !edge; side++)
                {
                    int next = Next(i, side);
                    edge = next >= 0 && gone[next];
                }
                if (edge) Mark(Place(i), fresh);
            }
            return fresh;
        }

        private void Mark(Vector2 spot, List<Vector2> fresh)
        {
            float apart = WoundGap * limb.Detail;
            foreach (Vector2 other in marks) if ((other - spot).sqrMagnitude < apart * apart) return;
            marks.Add(spot);
            fresh.Add(spot);
        }

        private float Raw(int i, float depth)
        {
            Vector2 place = Place(i) / limb.Detail;
            return depth > 10f ? 0f : Mathf.Lerp(RawLeast, RawMost, Noise(place * 0.7f, 613)) + (Noise(place * 2.3f, 701) - 0.5f) * 0.6f;
        }

        private float[] Depth(int[] region, int id)
        {
            var depth = new float[region.Length];
            for (int i = 0; i < depth.Length; i++)
            {
                depth[i] = 1000f;
                if (region[i] != id) continue;
                for (int side = 0; side < 4; side++)
                {
                    int next = Next(i, side);
                    if (next >= 0 && solid[next] && region[next] != id) depth[i] = 0f;
                }
            }
            for (int pass = 0; pass < 2; pass++)
                for (int k = 0; k < depth.Length; k++)
                {
                    int i = pass == 0 ? k : depth.Length - 1 - k;
                    if (region[i] != id || depth[i] == 0f) continue;
                    int x = i % limb.Columns, y = i / limb.Columns;
                    for (int dy = -1; dy <= 1; dy++)
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            int nx = x + dx, ny = y + dy;
                            if ((dx == 0 && dy == 0) || nx < 0 || ny < 0 || nx >= limb.Columns || ny >= limb.Rows) continue;
                            int next = ny * limb.Columns + nx;
                            if (region[next] == id) depth[i] = Mathf.Min(depth[i], depth[next] + (dx != 0 && dy != 0 ? 1.41f : 1f));
                        }
                }
            return depth;
        }

        public Color32[] Draw(float cold)
        {
            if (painted == null || cold != paintedCold)
            {
                var region = new int[solid.Length];
                for (int i = 0; i < region.Length; i++) region[i] = Here(i) ? 0 : -1;
                float[] depth = left < size ? Depth(region, 0) : null;
                painted = new Color32[solid.Length];
                for (int i = 0; i < painted.Length; i++) if (Here(i)) painted[i] = Paint(i, depth == null ? 1000f : depth[i] / limb.Detail, cold, false);
                paintedCold = cold;
            }
            var picture = new Color32[painted.Length];
            for (int i = 0; i < picture.Length; i++) picture[i] = painted[i];
            foreach (int i in path) if (Here(i) && !Empty(i)) picture[i] = Line(i, picture[i], Seal(i, cold));
            foreach (int i in path)
            {
                int lit = crack[i] == 2 ? Next(i, 3) : -1;
                if (lit >= 0 && Here(lit) && !Empty(lit) && crack[lit] == 0) picture[lit] = Over(picture[lit], new Color(0.80f, 0.93f, 1f), 0.45f * Seal(i, cold));
            }
            return picture;
        }

        private bool Empty(int i) { return tinted && fleshed && !limb.Clothes[i] && !Solid(limb.Bone[i]); }

        private float Seal(int i, float cold)
        {
            float closes = 0.05f + 0.4f * Noise(Place(i) / limb.Detail * 0.5f, 433) + (crack[i] == 1 ? 0.2f : 0f);
            float open = Mathf.Clamp01((cold - closes) / 0.35f);
            return open * open * (3f - 2f * open);
        }

        public void Melt()
        {
            foreach (int i in path) crack[i] = 0;
            path.Clear();
            tips.Clear();
        }

        private Color32 Line(int i, Color32 colour, float strength)
        {
            if (strength <= 0.01f || crack[i] == 0) return colour;
            return crack[i] == 2 ? Over(colour, new Color(0.055f, 0.165f, 0.36f), 0.85f * strength) : Over(colour, new Color(0.11f, 0.29f, 0.55f), 0.4f * strength);
        }

        private static Color32 Over(Color32 under, Color colour, float strength)
        {
            float below = under.a / 255f * (1f - strength), all = strength + below;
            if (all <= 0.001f) return under;
            Color result = (colour * strength + (Color)under * below) / all;
            result.a = all;
            return result;
        }

        private Color32 Paint(int i, float depth, float cold, bool loose)
        {
            Vector2 place = Place(i) / limb.Detail;
            bool clothes = limb.Clothes[i];
            float raw = Raw(i, depth);
            bool broken = !clothes && (depth < raw || open[i] || (loose && (hurt[i] || skinned))), bare = broken || (!clothes && !Solid(limb.Skin[i]));

            Color warm, chilled;
            if (!bare)
            {
                warm = limb.Skin[i];
                chilled = Chill(limb.Skin[i], 0.50f, 0.72f, 0.92f, 0.03f, 0.11f, 0.22f);
                if (!clothes && depth < raw + 0.4f) chilled = Color.Lerp(chilled, new Color(0.62f, 0.80f, 0.98f), 0.6f);
            }
            else if (Solid(limb.Bone[i]))
            {
                warm = limb.Bone[i];
                chilled = Chill(limb.Bone[i], 0.86f, 0.95f, 1.08f, 0f, 0.02f, 0.10f);
                if (depth < 0.45f) chilled = Color.Lerp(chilled, new Color(0.50f, 0.22f, 0.26f), 0.35f);
            }
            else
            {
                Color32 flesh = Solid(limb.Flesh[i]) ? limb.Flesh[i] : new Color32(128, 16, 20, 255);
                float grain = 0.78f + 0.44f * Noise(place * 1.4f, 907);
                warm = (Color)flesh * grain;
                chilled = Chill(flesh, 0.80f, 0.8f, 1f, 0.02f, 0.03f, 0.17f) * grain;
            }

            float ice = Noise(place * 0.45f, 53) * 0.7f + Noise(place * 1.6f, 97) * 0.3f;
            if (ice > 0.55f) chilled = Color.Lerp(chilled, new Color(0.45f, 0.76f, 1f), Mathf.Min(0.5f, (ice - 0.55f) * (bare ? 1.5f : 2.6f)));
            if (glint[i] < 0.014f) chilled = Color.Lerp(chilled, new Color(0.85f, 0.95f, 1f), 0.7f);
            float frost = Mathf.Clamp01(cold * 1.6f - 0.6f * Noise(place * 0.4f, 151));

            if (Empty(i) && !loose) return new Color32(0, 0, 0, 0);
            if (tinted && !loose && broken && !limb.Dressed[i])
                return ice > 0.6f ? Over(new Color32(0, 0, 0, 0), new Color(0.45f, 0.76f, 1f), Mathf.Min(0.3f, (ice - 0.6f) * 1.5f) * frost) : new Color32(0, 0, 0, 0);

            if (loose || broken || (limb.Dressed[i] && Version > 0))
            {
                Color colour = Color.Lerp(warm, chilled, frost) * (1f - 0.75f * scorch[i]);
                colour.a = 1f;
                return colour;
            }
            if (shy[i]) return new Color32(0, 0, 0, 0);
            if (tinted)
            {
                Color32 rime = new Color32(0, 0, 0, 0);
                if (ice > 0.55f) rime = Over(rime, new Color(0.45f, 0.76f, 1f), Mathf.Min(0.5f, (ice - 0.55f) * 2.6f) * frost * (1f - 0.7f * scorch[i]));
                if (!clothes && depth < raw + 0.4f) rime = Over(rime, new Color(0.62f, 0.80f, 0.98f), 0.6f * frost);
                if (glint[i] < 0.014f) rime = Over(rime, new Color(0.85f, 0.95f, 1f), 0.7f * frost);
                return rime;
            }
            Color veil = (chilled - warm * (1f - Veil)) / Veil * (1f - 0.7f * scorch[i]);
            return new Color(Mathf.Clamp01(veil.r), Mathf.Clamp01(veil.g), Mathf.Clamp01(veil.b), Veil * frost);
        }

        private static Color Chill(Color32 c, float r, float g, float b, float addR, float addG, float addB)
        {
            return new Color(c.r / 255f * r + addR, c.g / 255f * g + addG, Mathf.Min(1f, c.b / 255f * b + addB));
        }

        private static Vector2[] Hull(List<Vector2> points)
        {
            points.Sort((a, b) => a.x != b.x ? a.x.CompareTo(b.x) : a.y.CompareTo(b.y));
            var hull = new List<Vector2>();
            for (int pass = 0; pass < 2; pass++)
            {
                int start = hull.Count;
                foreach (Vector2 point in points)
                {
                    while (hull.Count >= start + 2 && Turn(hull[hull.Count - 2], hull[hull.Count - 1], point) <= 0.0001f) hull.RemoveAt(hull.Count - 1);
                    hull.Add(point);
                }
                hull.RemoveAt(hull.Count - 1);
                points.Reverse();
            }
            return hull.ToArray();
        }

        private static float Turn(Vector2 a, Vector2 b, Vector2 c) { return (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x); }
    }
}
