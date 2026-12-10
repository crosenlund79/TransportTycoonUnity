using System;
using System.Collections.Generic;
using UnityEngine;

namespace TT.Sim
{
    /// <summary>Tile edge / travel direction. N = +y (world +Z), E = +x (world +X).</summary>
    public enum Dir : byte { N = 0, E = 1, S = 2, W = 3 }

    public static class DirUtil
    {
        public static readonly int[] DX = { 0, 1, 0, -1 };
        public static readonly int[] DY = { 1, 0, -1, 0 };
        public static Dir Opp(this Dir d) => (Dir)(((int)d + 2) & 3);
        public static Dir Right(this Dir d) => (Dir)(((int)d + 1) & 3);
        public static Dir Left(this Dir d) => (Dir)(((int)d + 3) & 3);
        public static bool IsNS(this Dir d) => d == Dir.N || d == Dir.S;
        /// <summary>Local midpoint of an edge within the unit tile (x,y in 0..1).</summary>
        public static Vector2 EdgeMid(Dir d)
        {
            switch (d)
            {
                case Dir.N: return new Vector2(0.5f, 1f);
                case Dir.E: return new Vector2(1f, 0.5f);
                case Dir.S: return new Vector2(0.5f, 0f);
                default: return new Vector2(0f, 0.5f);
            }
        }
        public static Vector2 Vec(Dir d) => new Vector2(DX[(int)d], DY[(int)d]);
        public static Dir FromDelta(int dx, int dy)
        {
            if (Math.Abs(dx) >= Math.Abs(dy)) return dx >= 0 ? Dir.E : Dir.W;
            return dy >= 0 ? Dir.N : Dir.S;
        }
        public static string Name(Dir d) => d switch { Dir.N => "north", Dir.E => "east", Dir.S => "south", _ => "west" };
    }

    /// <summary>Deterministic, serialisable PRNG (xorshift64*).</summary>
    public sealed class Rng
    {
        public ulong State;
        public Rng(ulong seed) { State = seed == 0 ? 0x9E3779B97F4A7C15UL : seed; Next(); Next(); }
        public ulong Next()
        {
            ulong x = State;
            x ^= x >> 12; x ^= x << 25; x ^= x >> 27;
            State = x;
            return x * 0x2545F4914F6CDD1DUL;
        }
        public int Range(int minInclusive, int maxExclusive)
        {
            if (maxExclusive <= minInclusive) return minInclusive;
            return minInclusive + (int)(Next() % (ulong)(maxExclusive - minInclusive));
        }
        public float Value() => (Next() >> 40) / (float)(1UL << 24);
        public float Range(float a, float b) => a + (b - a) * Value();
        public bool Chance(float p) => Value() < p;
        public T Pick<T>(IList<T> list) => list[Range(0, list.Count)];
        public void Shuffle<T>(IList<T> list)
        {
            for (int i = list.Count - 1; i > 0; i--) { int j = Range(0, i + 1); (list[i], list[j]) = (list[j], list[i]); }
        }
    }

    /// <summary>Seeded gradient noise (deterministic across platforms).</summary>
    public sealed class Noise2D
    {
        readonly int[] perm = new int[512];
        public Noise2D(int seed)
        {
            var r = new Rng((ulong)seed * 2654435761UL + 12345);
            var p = new int[256];
            for (int i = 0; i < 256; i++) p[i] = i;
            for (int i = 255; i > 0; i--) { int j = r.Range(0, i + 1); (p[i], p[j]) = (p[j], p[i]); }
            for (int i = 0; i < 512; i++) perm[i] = p[i & 255];
        }
        static float Fade(float t) => t * t * t * (t * (t * 6 - 15) + 10);
        static float Grad(int h, float x, float y)
        {
            switch (h & 7)
            {
                case 0: return x + y; case 1: return -x + y; case 2: return x - y; case 3: return -x - y;
                case 4: return x; case 5: return -x; case 6: return y; default: return -y;
            }
        }
        public float Sample(float x, float y)
        {
            int xi = (int)Math.Floor(x), yi = (int)Math.Floor(y);
            float xf = x - xi, yf = y - yi;
            xi &= 255; yi &= 255;
            float u = Fade(xf), v = Fade(yf);
            int aa = perm[perm[xi] + yi], ab = perm[perm[xi] + yi + 1];
            int ba = perm[perm[xi + 1] + yi], bb = perm[perm[xi + 1] + yi + 1];
            float x1 = Lerp(Grad(aa, xf, yf), Grad(ba, xf - 1, yf), u);
            float x2 = Lerp(Grad(ab, xf, yf - 1), Grad(bb, xf - 1, yf - 1), u);
            return Lerp(x1, x2, v) * 0.7f; // ~[-1,1]
        }
        static float Lerp(float a, float b, float t) => a + (b - a) * t;
        public float Fbm(float x, float y, int octaves, float lacunarity = 2f, float gain = 0.5f)
        {
            float sum = 0, amp = 1, norm = 0;
            for (int i = 0; i < octaves; i++)
            {
                sum += Sample(x, y) * amp; norm += amp; amp *= gain; x *= lacunarity; y *= lacunarity;
            }
            return sum / norm;
        }
    }

    /// <summary>Simple binary min-heap keyed on float priority, reused by path finders.</summary>
    public sealed class MinHeap
    {
        int[] items = new int[256];
        float[] keys = new float[256];
        public int Count;
        public void Clear() => Count = 0;
        public void Push(int item, float key)
        {
            if (Count == items.Length) { Array.Resize(ref items, Count * 2); Array.Resize(ref keys, Count * 2); }
            int i = Count++;
            while (i > 0)
            {
                int p = (i - 1) >> 1;
                if (keys[p] <= key) break;
                items[i] = items[p]; keys[i] = keys[p]; i = p;
            }
            items[i] = item; keys[i] = key;
        }
        public int Pop(out float key)
        {
            int result = items[0]; key = keys[0];
            int last = --Count;
            if (last > 0)
            {
                int it = items[last]; float k = keys[last];
                int i = 0;
                while (true)
                {
                    int c = 2 * i + 1;
                    if (c >= last) break;
                    if (c + 1 < last && keys[c + 1] < keys[c]) c++;
                    if (keys[c] >= k) break;
                    items[i] = items[c]; keys[i] = keys[c]; i = c;
                }
                items[i] = it; keys[i] = k;
            }
            return result;
        }
    }

    public static class Money
    {
        public static string Format(long v) => (v < 0 ? "-$" : "$") + Math.Abs(v).ToString("N0", System.Globalization.CultureInfo.InvariantCulture);
    }

    public static class NameGen
    {
        static readonly string[] Pre = { "Ash", "Bram", "Cal", "Dun", "Elm", "Fen", "Glen", "Hart", "Ivy", "Kel", "Lark", "Marl", "Nor", "Oak", "Pen", "Quen", "Rook", "Sal", "Thorn", "Up", "Vale", "Wil", "Yar", "Bel", "Cor", "Dray", "Fal", "Hol", "Lin", "Mor", "Ral", "Stan", "Wex", "Brack", "Clun" };
        static readonly string[] Suf = { "ford", "ton", "bury", "field", "wick", "mouth", "ley", "stead", "by", "worth", "combe", "dale", "brook", "ham", "well", "minster", "haven", "gate", "more", "cross" };
        public static string Town(Rng r, HashSet<string> used)
        {
            for (int i = 0; i < 100; i++)
            {
                string n = r.Pick(Pre) + r.Pick(Suf);
                if (r.Chance(0.15f)) n = (r.Chance(0.5f) ? "Great " : "Little ") + n;
                if (used.Add(n)) return n;
            }
            return "Town " + used.Count;
        }
    }
}
