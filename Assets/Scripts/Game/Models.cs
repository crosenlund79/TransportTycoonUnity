using System.Collections.Generic;
using TT.Sim;
using UnityEngine;

namespace TT.Game
{
    public static class Pal
    {
        public static Color32 H(uint rgb) => MeshBuilder.Hex(rgb);
        public static readonly Color32 Grass = H(0x5E8C3A), Grass2 = H(0x679440), GrassDry = H(0x86994A);
        public static readonly Color32 Sand = H(0xD9C893), Rock = H(0x8E8A84), Rough = H(0x75804A), Paved = H(0xB2ADA3);
        public static readonly Color32 FieldA = H(0xCDB65A), FieldB = H(0x98A94C), FieldC = H(0xB98F52);
        public static readonly Color32 RiverBed = H(0x6E7A5A), Cliff = H(0x7D6E58);
        public static readonly Color32 Asphalt = H(0x4B4C52), AsphaltTown = H(0x55565C), Marking = H(0xE9E3C9), Kerb = H(0xBDB7AA), Pavement = H(0xA9A398);
        public static readonly Color32 Ballast = H(0x8A8172), Sleeper = H(0x5B4634), RailSteel = H(0xC3C7CF), RailSide = H(0x6E6A66);
        public static readonly Color32 Concrete = H(0xBDB9B0), ConcreteDark = H(0x8F8B84), Window = H(0x2D3A4A), Glass = H(0x6F93AE);
        public static readonly Color32 Steel = H(0x7B8189), SteelDark = H(0x4F545B), Rust = H(0x8E4F33), Coal = H(0x2A2A2D), Ore = H(0x8B4A30), Wood = H(0x9A6A3E), Planks = H(0xC9A06A);
        public static readonly Color32 Brick = H(0xA35A44), BrickDark = H(0x7F4334), Cream = H(0xE7DCC2), Yellow = H(0xE8B92E), Red = H(0xC23B2E), White = H(0xEDEDE6), Black = H(0x222225);
        public static readonly Color32[] Walls = { H(0xE8DCC4), H(0xD9A47A), H(0xCFC8B8), H(0xB36A52), H(0xE3CF9C), H(0xA9B8C4), H(0xD8B9A0), H(0xC4A882) };
        public static readonly Color32[] Roofs = { H(0x8E3D2F), H(0x5B606C), H(0x7A4C35), H(0x45503F), H(0x9A5A3A), H(0x4A4E58) };
        public static readonly Color32[] Leaves = { H(0x3F7A36), H(0x4E8A3A), H(0x5F9441), H(0x356B33), H(0x6C9B3E) };
        public static readonly Color32[] Conifer = { H(0x2E5E3A), H(0x36693F), H(0x2B5534) };
        public static readonly Color32 Trunk = H(0x6A4A30);
        public static readonly Color32[] Liveries = { H(0xC8402F), H(0x2F6FB0), H(0x3D8A4E), H(0xE0A52A), H(0x7D4FA0), H(0xE6E1D3), H(0x2B2F38), H(0xD86A2C) };
    }

    /// <summary>Procedural model library. Local space: tile spans x,z in [0,1], y up from ground.</summary>
    public static class Models
    {
        static readonly Vector2 NoEmit = Vector2.zero;
        public static readonly Vector2 WinEmit = new Vector2(1, 1f), LampEmit = new Vector2(2, 1.4f), NightLamp = new Vector2(3, 1.2f), Glow = new Vector2(2, 0.9f);

        public static float FaceYaw(Dir d) => d switch { Dir.N => 180f, Dir.E => 270f, Dir.S => 0f, _ => 90f };
        public static void PushTile(MeshBuilder mb, Vector3 origin, float yaw)
        {
            mb.Push(Matrix4x4.Translate(origin + new Vector3(0.5f, 0, 0.5f)) * Matrix4x4.Rotate(Quaternion.Euler(0, yaw, 0)) * Matrix4x4.Translate(new Vector3(-0.5f, 0, -0.5f)));
        }

        static uint Hash(uint x) { x ^= x >> 16; x *= 0x7feb352d; x ^= x >> 15; x *= 0x846ca68b; x ^= x >> 16; return x; }
        public static float Rand(uint seed, int k) => (Hash(seed * 31 + (uint)k * 1013) & 0xFFFF) / 65535f;

        // ---------------- windows ----------------
        /// <summary>Row of windows on a facade plane. o = lower-left of the facade, r/u = unit right/up, n = outward normal.</summary>
        public static void Windows(MeshBuilder mb, Vector3 o, Vector3 r, Vector3 u, Vector3 n, float width, float height, int cols, int rows, float ww, float wh, uint seed, float litChance = 0.7f)
        {
            float sx = width / cols, sy = height / rows;
            for (int row = 0; row < rows; row++)
                for (int c = 0; c < cols; c++)
                {
                    bool lit = Rand(seed, row * 17 + c) < litChance;
                    mb.Emit = lit ? new Vector2(1, 0.55f + 0.5f * Rand(seed, row * 5 + c * 3 + 99)) : NoEmit;
                    Vector3 center = o + r * (sx * (c + 0.5f)) + u * (sy * (row + 0.55f)) + n * 0.006f;
                    Vector3 hr = r * ww * 0.5f, hu = u * wh * 0.5f;
                    mb.Quad(center - hr - hu, center - hr + hu, center + hr + hu, center + hr - hu, Pal.Window);
                }
            mb.Emit = NoEmit;
        }
        /// <summary>Windows on all four sides of a box.</summary>
        public static void BoxWindows(MeshBuilder mb, Vector3 min, Vector3 max, int colsX, int colsZ, int rows, float yStart, uint seed, float ww = 0.07f, float wh = 0.08f, float lit = 0.7f)
        {
            float h = max.y - yStart;
            float wx = max.x - min.x, wz = max.z - min.z;
            Windows(mb, new Vector3(min.x, yStart, min.z), Vector3.right, Vector3.up, Vector3.back, wx, h, colsX, rows, ww, wh, seed, lit);
            Windows(mb, new Vector3(max.x, yStart, max.z), Vector3.left, Vector3.up, Vector3.forward, wx, h, colsX, rows, ww, wh, seed + 1, lit);
            Windows(mb, new Vector3(max.x, yStart, min.z), Vector3.forward, Vector3.up, Vector3.right, wz, h, colsZ, rows, ww, wh, seed + 2, lit);
            Windows(mb, new Vector3(min.x, yStart, max.z), Vector3.back, Vector3.up, Vector3.left, wz, h, colsZ, rows, ww, wh, seed + 3, lit);
        }

        // ---------------- trees ----------------
        static readonly MeshBuilder[] treeProtos = new MeshBuilder[6];
        static MeshBuilder TreeProto(int k)
        {
            if (treeProtos[k] != null) return treeProtos[k];
            var mb = new MeshBuilder();
            switch (k)
            {
                case 0: case 1: // round deciduous
                    mb.Cylinder(Vector3.zero, 0.018f, 0.12f, 5, Pal.Trunk, false);
                    mb.Blob(new Vector3(0, 0.17f, 0), new Vector3(0.09f, 0.1f, 0.09f), Pal.Leaves[k], Pal.Leaves[k + 2]);
                    if (k == 1) mb.Blob(new Vector3(0.03f, 0.25f, 0.01f), new Vector3(0.06f, 0.07f, 0.06f), Pal.Leaves[k + 1], Pal.Leaves[k + 3]);
                    break;
                case 2: case 3: // conifer
                    mb.Cylinder(Vector3.zero, 0.015f, 0.06f, 5, Pal.Trunk, false);
                    mb.Cone(new Vector3(0, 0.05f, 0), 0.085f, 0.16f, 7, Pal.Conifer[k - 2]);
                    mb.Cone(new Vector3(0, 0.13f, 0), 0.065f, 0.14f, 7, Pal.Conifer[k - 1]);
                    mb.Cone(new Vector3(0, 0.21f, 0), 0.042f, 0.12f, 7, Pal.Conifer[k - 2]);
                    break;
                case 4: // poplar
                    mb.Cylinder(Vector3.zero, 0.014f, 0.08f, 5, Pal.Trunk, false);
                    mb.Blob(new Vector3(0, 0.2f, 0), new Vector3(0.05f, 0.15f, 0.05f), Pal.Leaves[1], Pal.Leaves[4]);
                    break;
                default: // bush
                    mb.Blob(new Vector3(0, 0.03f, 0), new Vector3(0.06f, 0.045f, 0.06f), Pal.Leaves[3], Pal.Leaves[2]);
                    break;
            }
            return treeProtos[k] = mb;
        }
        public static float TreeScale = 1f;
        public static void Tree(MeshBuilder mb, Vector3 pos, uint seed, bool conifers)
        {
            int k = conifers ? 2 + (int)(Rand(seed, 1) * 2.99f) : (int)(Rand(seed, 2) * 5.99f);
            if (k == 5 && conifers) k = 2;
            float s = (1.25f + Rand(seed, 3) * 0.7f) * TreeScale;
            mb.Push(Matrix4x4.TRS(pos, Quaternion.Euler(0, Rand(seed, 4) * 360f, 0), new Vector3(s, s * (0.9f + Rand(seed, 5) * 0.3f), s)));
            mb.AppendTransformed(TreeProto(k));
            mb.Pop();
        }

        // ---------------- houses ----------------
        public static void House(MeshBuilder mb, int type, uint seed)
        {
            Color32 wall = Pal.Walls[(int)(Rand(seed, 1) * Pal.Walls.Length) % Pal.Walls.Length];
            Color32 roof = Pal.Roofs[(int)(Rand(seed, 2) * Pal.Roofs.Length) % Pal.Roofs.Length];
            float fh = 0.13f; // floor height
            // small front garden / paving
            switch (type)
            {
                case 0: // cottage
                {
                    float w = 0.42f + Rand(seed, 3) * 0.1f, d = 0.32f;
                    float x0 = 0.5f - w / 2, z0 = 0.18f;
                    mb.Box(new Vector3(x0, 0, z0), new Vector3(x0 + w, fh, z0 + d), wall);
                    mb.GableRoof(x0, x0 + w, z0, z0 + d, fh, fh + 0.13f, roof, wall);
                    mb.Box(new Vector3(x0 + w * 0.7f, fh, z0 + d * 0.6f), new Vector3(x0 + w * 0.7f + 0.05f, fh + 0.16f, z0 + d * 0.6f + 0.05f), Pal.Brick);
                    Windows(mb, new Vector3(x0, 0, z0), Vector3.right, Vector3.up, Vector3.back, w, fh, 2, 1, 0.07f, 0.06f, seed);
                    mb.Box(new Vector3(x0 + w * 0.45f, 0, z0 - 0.005f), new Vector3(x0 + w * 0.55f, 0.09f, z0), Pal.Wood);
                    // garden hedge
                    mb.Box(new Vector3(0.08f, 0, 0.72f), new Vector3(0.92f, 0.04f, 0.78f), Pal.Leaves[3]);
                    break;
                }
                case 1: // family house, 2 floors
                {
                    float w = 0.5f, d = 0.4f, x0 = 0.25f, z0 = 0.16f;
                    mb.Box(new Vector3(x0, 0, z0), new Vector3(x0 + w, fh * 2, z0 + d), wall);
                    mb.GableRoof(x0, x0 + w, z0, z0 + d, fh * 2, fh * 2 + 0.15f, roof, wall);
                    BoxWindows(mb, new Vector3(x0, 0, z0), new Vector3(x0 + w, fh * 2, z0 + d), 3, 2, 2, 0, seed);
                    mb.Box(new Vector3(0.7f, 0, 0.6f), new Vector3(0.88f, 0.09f, 0.82f), Pal.Concrete, false, roof); // shed
                    break;
                }
                case 2: // terraced row
                {
                    for (int i = 0; i < 3; i++)
                    {
                        Color32 wc = Pal.Walls[(int)(Rand(seed, 10 + i) * Pal.Walls.Length) % Pal.Walls.Length];
                        float x0 = 0.08f + i * 0.28f;
                        mb.Box(new Vector3(x0, 0, 0.14f), new Vector3(x0 + 0.28f, fh * 2, 0.56f), wc);
                        Windows(mb, new Vector3(x0, 0, 0.14f), Vector3.right, Vector3.up, Vector3.back, 0.28f, fh * 2, 2, 2, 0.06f, 0.07f, seed + (uint)i * 7);
                        Windows(mb, new Vector3(x0 + 0.28f, 0, 0.56f), Vector3.left, Vector3.up, Vector3.forward, 0.28f, fh * 2, 2, 2, 0.06f, 0.07f, seed + (uint)i * 9);
                        mb.Box(new Vector3(x0 + 0.2f, fh * 2, 0.33f), new Vector3(x0 + 0.24f, fh * 2 + 0.17f, 0.37f), Pal.BrickDark);
                    }
                    mb.GableRoof(0.08f, 0.92f, 0.14f, 0.56f, fh * 2, fh * 2 + 0.14f, roof, Pal.Walls[0]);
                    break;
                }
                case 3: // shops with flats above
                {
                    float x0 = 0.1f, z0 = 0.1f, x1 = 0.9f, z1 = 0.7f;
                    mb.Box(new Vector3(x0, 0, z0), new Vector3(x1, fh * 3, z1), wall, false, Pal.ConcreteDark);
                    // shop windows (always lit in evening)
                    mb.Emit = new Vector2(1, 1.3f);
                    mb.Quad(new Vector3(x0 + 0.05f, 0.02f, z0 - 0.006f), new Vector3(x0 + 0.05f, 0.1f, z0 - 0.006f), new Vector3(x1 - 0.05f, 0.1f, z0 - 0.006f), new Vector3(x1 - 0.05f, 0.02f, z0 - 0.006f), Pal.Glass);
                    mb.Emit = Vector2.zero;
                    Color32 awning = Pal.Liveries[(int)(Rand(seed, 6) * 7.99f)];
                    mb.Quad(new Vector3(x0, 0.12f, z0), new Vector3(x0, 0.13f, z0 - 0.08f), new Vector3(x1, 0.13f, z0 - 0.08f), new Vector3(x1, 0.12f, z0), awning);
                    BoxWindows(mb, new Vector3(x0, fh, z0), new Vector3(x1, fh * 3, z1), 4, 3, 2, fh, seed);
                    mb.Box(new Vector3(x0 - 0.01f, fh * 3, z0 - 0.01f), new Vector3(x1 + 0.01f, fh * 3 + 0.025f, z1 + 0.01f), Pal.Concrete);
                    break;
                }
                case 4: // apartment block
                {
                    float x0 = 0.12f, z0 = 0.12f, x1 = 0.88f, z1 = 0.82f, h = fh * 5;
                    mb.Box(new Vector3(x0, 0, z0), new Vector3(x1, h, z1), wall, false, Pal.ConcreteDark);
                    BoxWindows(mb, new Vector3(x0, 0, z0), new Vector3(x1, h, z1), 4, 4, 5, 0.01f, seed, 0.08f, 0.075f, 0.6f);
                    mb.Box(new Vector3(0.6f, h, 0.5f), new Vector3(0.75f, h + 0.07f, 0.65f), Pal.ConcreteDark);
                    mb.Box(new Vector3(x0 - 0.01f, h, z0 - 0.01f), new Vector3(x1 + 0.01f, h + 0.02f, z1 + 0.01f), Pal.Concrete);
                    break;
                }
                case 5: // office tower
                {
                    float x0 = 0.18f, z0 = 0.18f, x1 = 0.82f, z1 = 0.82f, h = fh * 8;
                    Color32 body = Rand(seed, 7) < 0.5f ? Pal.H(0x7C8EA0) : Pal.H(0xA8A396);
                    mb.Box(new Vector3(0.1f, 0, 0.1f), new Vector3(0.9f, fh, 0.9f), Pal.ConcreteDark);
                    mb.Box(new Vector3(x0, fh, z0), new Vector3(x1, h, z1), body, false, Pal.SteelDark);
                    BoxWindows(mb, new Vector3(x0, fh, z0), new Vector3(x1, h, z1), 5, 5, 7, fh, seed, 0.09f, 0.08f, 0.55f);
                    mb.Box(new Vector3(0.4f, h, 0.4f), new Vector3(0.6f, h + 0.1f, 0.6f), Pal.Steel);
                    mb.Emit = LampEmit;
                    mb.Box(new Vector3(0.48f, h + 0.1f, 0.48f), new Vector3(0.52f, h + 0.14f, 0.52f), Pal.Red);
                    mb.Emit = Vector2.zero;
                    break;
                }
                case 6: // church
                {
                    mb.Box(new Vector3(0.22f, 0, 0.12f), new Vector3(0.62f, 0.2f, 0.88f), Pal.H(0xC9C0AE));
                    mb.GableRoof(0.22f, 0.62f, 0.12f, 0.88f, 0.2f, 0.36f, Pal.H(0x5B606C), Pal.H(0xC9C0AE));
                    mb.Box(new Vector3(0.62f, 0, 0.12f), new Vector3(0.82f, 0.42f, 0.32f), Pal.H(0xC9C0AE));
                    mb.Cone(new Vector3(0.72f, 0.42f, 0.22f), 0.11f, 0.3f, 4, Pal.H(0x4E6A63));
                    mb.Emit = new Vector2(1, 1.1f);
                    for (int i = 0; i < 3; i++) mb.Quad(new Vector3(0.219f, 0.05f, 0.25f + i * 0.2f), new Vector3(0.219f, 0.16f, 0.25f + i * 0.2f), new Vector3(0.219f, 0.16f, 0.3f + i * 0.2f), new Vector3(0.219f, 0.05f, 0.3f + i * 0.2f), Pal.H(0x6A4E8A));
                    mb.Emit = Vector2.zero;
                    break;
                }
                default: // town hall
                {
                    mb.Box(new Vector3(0.08f, 0, 0.2f), new Vector3(0.92f, fh * 2.4f, 0.8f), Pal.H(0xD8CDB2), false, Pal.ConcreteDark);
                    BoxWindows(mb, new Vector3(0.08f, 0, 0.2f), new Vector3(0.92f, fh * 2.4f, 0.8f), 6, 4, 2, 0.02f, seed, 0.06f, 0.09f, 0.8f);
                    for (int i = 0; i < 5; i++) mb.Cylinder(new Vector3(0.22f + i * 0.14f, 0, 0.15f), 0.018f, fh * 2.2f, 6, Pal.White);
                    mb.Box(new Vector3(0.14f, fh * 2.2f, 0.1f), new Vector3(0.86f, fh * 2.4f, 0.2f), Pal.White);
                    mb.Box(new Vector3(0.42f, fh * 2.4f, 0.42f), new Vector3(0.58f, fh * 4f, 0.58f), Pal.H(0xD8CDB2));
                    mb.HipRoof(0.42f, 0.58f, 0.42f, 0.58f, fh * 4f, fh * 4.9f, Pal.H(0x4E6A63));
                    mb.Emit = new Vector2(1, 1.4f);
                    mb.Quad(new Vector3(0.45f, fh * 3.2f, 0.419f), new Vector3(0.45f, fh * 3.8f, 0.419f), new Vector3(0.55f, fh * 3.8f, 0.419f), new Vector3(0.55f, fh * 3.2f, 0.419f), Pal.White);
                    mb.Emit = Vector2.zero;
                    break;
                }
            }
        }

        // ---------------- industries ----------------
        public static void Industry(MeshBuilder mb, IndustryType type, int w, int h, uint seed, List<Vector3> chimneys)
        {
            // yard ground
            Color32 yard = type == IndustryType.Forest ? Pal.H(0x6E8A45) : type == IndustryType.IronMine ? Pal.H(0x9C6A4E) : type == IndustryType.CoalMine ? Pal.H(0x6A665E) : Pal.H(0x9D978A);
            mb.Box(new Vector3(0.05f, 0, 0.05f), new Vector3(w - 0.05f, 0.012f, h - 0.05f), yard);
            switch (type)
            {
                case IndustryType.CoalMine:
                {
                    // headframe
                    Vector3 hf = new Vector3(1.1f, 0, 1.6f);
                    foreach (var o in new[] { new Vector3(-0.12f, 0, -0.12f), new Vector3(0.12f, 0, -0.12f), new Vector3(-0.12f, 0, 0.12f), new Vector3(0.12f, 0, 0.12f) })
                        mb.Box(hf + o + new Vector3(-0.015f, 0, -0.015f), hf + o * 0.5f + new Vector3(0.015f, 0.9f, 0.015f), Pal.Rust);
                    mb.Box(hf + new Vector3(-0.1f, 0.88f, -0.1f), hf + new Vector3(0.1f, 0.92f, 0.1f), Pal.Rust);
                    mb.CylinderZ(hf + new Vector3(0, 0.98f, 0), 0.08f, 0.03f, 10, Pal.SteelDark, Pal.Steel);
                    mb.Box(new Vector3(0.3f, 0, 0.4f), new Vector3(0.9f, 0.3f, 0.9f), Pal.Brick);
                    mb.GableRoof(0.3f, 0.9f, 0.4f, 0.9f, 0.3f, 0.45f, Pal.SteelDark, Pal.Brick);
                    BoxWindows(mb, new Vector3(0.3f, 0, 0.4f), new Vector3(0.9f, 0.3f, 0.9f), 3, 3, 1, 0.08f, seed, 0.07f, 0.09f, 0.9f);
                    mb.Box(new Vector3(1.6f, 0, 0.3f), new Vector3(2.7f, 0.22f, 0.9f), Pal.H(0x6B6E74));
                    mb.GableRoof(1.6f, 2.7f, 0.3f, 0.9f, 0.22f, 0.34f, Pal.H(0x4F545B), Pal.H(0x6B6E74));
                    // conveyor to heaps
                    mb.Push(Matrix4x4.TRS(new Vector3(1.6f, 0.45f, 1.9f), Quaternion.Euler(-14, 90, 0), Vector3.one));
                    mb.Box(new Vector3(-0.04f, 0, 0), new Vector3(0.04f, 0.04f, 0.9f), Pal.SteelDark);
                    mb.Pop();
                    mb.Cone(new Vector3(2.45f, 0, 2.2f), 0.42f, 0.32f, 9, Pal.Coal);
                    mb.Cone(new Vector3(1.9f, 0, 2.55f), 0.3f, 0.2f, 8, Pal.Coal);
                    mb.Cylinder(new Vector3(0.45f, 0, 2.5f), 0.07f, 0.85f, 8, Pal.Brick, true, Pal.BrickDark);
                    chimneys.Add(new Vector3(0.45f, 0.88f, 2.5f));
                    Lamp(mb, new Vector3(1.5f, 0, 1.2f)); Lamp(mb, new Vector3(2.6f, 0, 1.4f));
                    break;
                }
                case IndustryType.IronMine:
                {
                    // terraced pit
                    mb.Box(new Vector3(0.3f, 0, 1.3f), new Vector3(2.7f, 0.015f, 2.7f), Pal.H(0x7E4C35));
                    mb.Box(new Vector3(0.5f, 0, 1.5f), new Vector3(2.5f, 0.02f, 2.5f), Pal.H(0x6A3C2A));
                    mb.Box(new Vector3(0.75f, 0, 1.75f), new Vector3(2.25f, 0.025f, 2.25f), Pal.H(0x5A3122));
                    mb.Cone(new Vector3(0.6f, 0, 0.6f), 0.36f, 0.3f, 8, Pal.Ore);
                    mb.Cone(new Vector3(1.1f, 0, 0.45f), 0.26f, 0.2f, 8, Pal.H(0x9A5A3A));
                    // crusher
                    mb.Box(new Vector3(1.7f, 0, 0.25f), new Vector3(2.6f, 0.38f, 0.95f), Pal.H(0x8A8E93));
                    mb.Box(new Vector3(2.0f, 0.38f, 0.45f), new Vector3(2.4f, 0.55f, 0.8f), Pal.H(0x6D7177));
                    BoxWindows(mb, new Vector3(1.7f, 0, 0.25f), new Vector3(2.6f, 0.38f, 0.95f), 4, 3, 1, 0.18f, seed, 0.08f, 0.07f, 0.9f);
                    mb.Push(Matrix4x4.TRS(new Vector3(1.75f, 0.5f, 0.6f), Quaternion.Euler(-12, -90, 0), Vector3.one));
                    mb.Box(new Vector3(-0.04f, 0, 0), new Vector3(0.04f, 0.04f, 0.8f), Pal.SteelDark);
                    mb.Pop();
                    // excavator
                    mb.Box(new Vector3(1.3f, 0.02f, 1.9f), new Vector3(1.6f, 0.14f, 2.1f), Pal.Yellow);
                    mb.Push(Matrix4x4.TRS(new Vector3(1.55f, 0.13f, 2.0f), Quaternion.Euler(0, 0, -35), Vector3.one));
                    mb.Box(new Vector3(0, -0.02f, -0.02f), new Vector3(0.35f, 0.02f, 0.02f), Pal.Yellow);
                    mb.Pop();
                    Lamp(mb, new Vector3(1.5f, 0, 1.1f));
                    chimneys.Add(new Vector3(2.2f, 0.56f, 0.6f));
                    break;
                }
                case IndustryType.Forest:
                {
                    for (int i = 0; i < 26; i++)
                    {
                        float x = 0.2f + Rand(seed, i * 3) * (w - 0.4f), z = 0.2f + Rand(seed, i * 3 + 1) * (h - 0.4f);
                        if (x > 1.2f && x < 2.8f && z < 1.4f) continue;
                        Tree(mb, new Vector3(x, 0, z), seed + (uint)i * 13, true);
                    }
                    // lumber camp
                    mb.Box(new Vector3(1.4f, 0, 0.3f), new Vector3(2.0f, 0.18f, 0.7f), Pal.Wood);
                    mb.GableRoof(1.4f, 2.0f, 0.3f, 0.7f, 0.18f, 0.3f, Pal.H(0x4A3A2C), Pal.Wood);
                    Windows(mb, new Vector3(1.4f, 0, 0.3f), Vector3.right, Vector3.up, Vector3.back, 0.6f, 0.18f, 2, 1, 0.07f, 0.06f, seed, 0.9f);
                    for (int i = 0; i < 3; i++) LogPile(mb, new Vector3(2.3f + i * 0.35f, 0, 0.5f), 0.3f);
                    Lamp(mb, new Vector3(2.1f, 0, 0.85f));
                    break;
                }
                case IndustryType.Sawmill:
                {
                    mb.Box(new Vector3(0.2f, 0, 0.9f), new Vector3(2.4f, 0.3f, 1.8f), Pal.H(0xA9784E));
                    mb.GableRoof(0.2f, 2.4f, 0.9f, 1.8f, 0.3f, 0.52f, Pal.H(0x5E4A3A), Pal.H(0xA9784E));
                    BoxWindows(mb, new Vector3(0.2f, 0, 0.9f), new Vector3(2.4f, 0.3f, 1.8f), 8, 3, 1, 0.12f, seed, 0.1f, 0.09f, 0.85f);
                    mb.Cylinder(new Vector3(2.6f, 0, 2.5f), 0.07f, 0.9f, 8, Pal.Brick, true, Pal.BrickDark);
                    chimneys.Add(new Vector3(2.6f, 0.93f, 2.5f));
                    for (int i = 0; i < 4; i++) LogPile(mb, new Vector3(0.4f + i * 0.4f, 0, 0.35f), 0.32f);
                    for (int i = 0; i < 3; i++) mb.Box(new Vector3(0.3f + i * 0.4f, 0, 2.2f), new Vector3(0.6f + i * 0.4f, 0.1f + i * 0.02f, 2.6f), Pal.Planks);
                    Lamp(mb, new Vector3(1.9f, 0, 0.5f)); Lamp(mb, new Vector3(2.7f, 0, 1.5f));
                    break;
                }
                case IndustryType.SteelMill:
                {
                    // blast furnaces
                    for (int i = 0; i < 2; i++)
                    {
                        Vector3 b = new Vector3(0.6f + i * 0.8f, 0, 2.2f);
                        mb.Cylinder(b, 0.24f, 0.55f, 12, Pal.H(0x6B5A50), true, Pal.SteelDark, 0.18f);
                        mb.Cylinder(b + new Vector3(0, 0.55f, 0), 0.16f, 0.35f, 10, Pal.SteelDark, true, Pal.SteelDark, 0.1f);
                        mb.Emit = Glow;
                        mb.Box(b + new Vector3(-0.08f, 0, -0.25f), b + new Vector3(0.08f, 0.08f, -0.22f), Pal.H(0xFF7A2A));
                        mb.Emit = Vector2.zero;
                        chimneys.Add(b + new Vector3(0, 0.92f, 0));
                    }
                    // stoves
                    for (int i = 0; i < 3; i++) mb.Cylinder(new Vector3(2.3f + i * 0.35f, 0, 2.4f), 0.13f, 0.7f, 10, Pal.H(0x8E8780), true, Pal.SteelDark);
                    mb.Cylinder(new Vector3(3.5f, 0, 2.5f), 0.09f, 1.3f, 8, Pal.H(0x9E9890), true, Pal.SteelDark);
                    chimneys.Add(new Vector3(3.5f, 1.32f, 2.5f));
                    // rolling mill hall
                    mb.Box(new Vector3(0.2f, 0, 0.25f), new Vector3(3.6f, 0.34f, 1.3f), Pal.H(0x7F858D));
                    mb.GableRoof(0.2f, 3.6f, 0.25f, 1.3f, 0.34f, 0.5f, Pal.H(0x5B6068), Pal.H(0x7F858D));
                    mb.Emit = Glow;
                    for (int i = 0; i < 5; i++) mb.Quad(new Vector3(0.5f + i * 0.65f, 0.04f, 0.244f), new Vector3(0.5f + i * 0.65f, 0.22f, 0.244f), new Vector3(0.7f + i * 0.65f, 0.22f, 0.244f), new Vector3(0.7f + i * 0.65f, 0.04f, 0.244f), Pal.H(0xF08A3A));
                    mb.Emit = Vector2.zero;
                    mb.Cone(new Vector3(3.0f, 0, 1.7f), 0.28f, 0.2f, 8, Pal.Coal);
                    mb.Cone(new Vector3(2.4f, 0, 1.7f), 0.25f, 0.18f, 8, Pal.Ore);
                    Lamp(mb, new Vector3(1.9f, 0, 1.8f)); Lamp(mb, new Vector3(0.2f, 0, 1.6f));
                    break;
                }
                case IndustryType.Factory:
                {
                    // sawtooth roof halls
                    mb.Box(new Vector3(0.2f, 0, 0.9f), new Vector3(2.5f, 0.26f, 2.6f), Pal.Brick);
                    for (int i = 0; i < 5; i++)
                    {
                        float z0 = 0.9f + i * 0.34f;
                        mb.Quad(new Vector3(0.2f, 0.26f, z0), new Vector3(0.2f, 0.4f, z0 + 0.3f), new Vector3(2.5f, 0.4f, z0 + 0.3f), new Vector3(2.5f, 0.26f, z0), Pal.H(0x5D6068));
                        mb.Emit = new Vector2(1, 0.9f);
                        mb.Quad(new Vector3(2.5f, 0.26f, z0 + 0.34f), new Vector3(2.5f, 0.4f, z0 + 0.3f), new Vector3(0.2f, 0.4f, z0 + 0.3f), new Vector3(0.2f, 0.26f, z0 + 0.34f), Pal.Glass);
                        mb.Emit = Vector2.zero;
                        mb.Tri(new Vector3(0.2f, 0.26f, z0), new Vector3(0.2f, 0.26f, z0 + 0.34f), new Vector3(0.2f, 0.4f, z0 + 0.3f), Pal.Brick);
                        mb.Tri(new Vector3(2.5f, 0.26f, z0 + 0.34f), new Vector3(2.5f, 0.26f, z0), new Vector3(2.5f, 0.4f, z0 + 0.3f), Pal.Brick);
                    }
                    BoxWindows(mb, new Vector3(0.2f, 0, 0.9f), new Vector3(2.5f, 0.26f, 2.6f), 8, 5, 1, 0.08f, seed, 0.1f, 0.09f, 0.85f);
                    // office
                    mb.Box(new Vector3(0.3f, 0, 0.2f), new Vector3(1.3f, 0.34f, 0.7f), Pal.Cream, false, Pal.ConcreteDark);
                    BoxWindows(mb, new Vector3(0.3f, 0, 0.2f), new Vector3(1.3f, 0.34f, 0.7f), 5, 2, 2, 0.02f, seed + 5, 0.08f, 0.07f, 0.8f);
                    mb.Cylinder(new Vector3(2.7f, 0, 0.4f), 0.08f, 1.0f, 8, Pal.Brick, true, Pal.BrickDark);
                    chimneys.Add(new Vector3(2.7f, 1.02f, 0.4f));
                    for (int i = 0; i < 4; i++) mb.Box(new Vector3(1.6f + (i % 2) * 0.22f, 0, 0.25f + (i / 2) * 0.22f), new Vector3(1.78f + (i % 2) * 0.22f, 0.12f, 0.43f + (i / 2) * 0.22f), Pal.H(0xC4823A));
                    Lamp(mb, new Vector3(2.2f, 0, 0.7f));
                    break;
                }
                case IndustryType.PowerStation:
                {
                    // cooling towers (hyperboloid approximation)
                    foreach (var c in new[] { new Vector3(0.7f, 0, 2.2f), new Vector3(1.55f, 0, 2.3f) })
                    {
                        mb.Cylinder(c, 0.38f, 0.45f, 14, Pal.H(0xC8C3B8), false, null, 0.27f);
                        mb.Cylinder(c + new Vector3(0, 0.45f, 0), 0.27f, 0.4f, 14, Pal.H(0xD2CDC3), false, null, 0.31f);
                        chimneys.Add(c + new Vector3(0, 0.86f, 0));
                    }
                    // turbine hall
                    mb.Box(new Vector3(0.2f, 0, 0.3f), new Vector3(2.0f, 0.42f, 1.4f), Pal.H(0x9EA6AE), false, Pal.H(0x6E767E));
                    BoxWindows(mb, new Vector3(0.2f, 0, 0.3f), new Vector3(2.0f, 0.42f, 1.4f), 7, 4, 2, 0.04f, seed, 0.09f, 0.08f, 0.85f);
                    mb.Box(new Vector3(2.0f, 0, 0.5f), new Vector3(2.6f, 0.6f, 1.2f), Pal.H(0x8D949B));
                    mb.Cylinder(new Vector3(2.5f, 0, 2.3f), 0.1f, 1.6f, 10, Pal.H(0xB8B2A8), true, Pal.SteelDark, 0.075f);
                    mb.Box(new Vector3(2.42f, 1.45f, 2.22f), new Vector3(2.58f, 1.5f, 2.38f), Pal.Red);
                    chimneys.Add(new Vector3(2.5f, 1.62f, 2.3f));
                    mb.Cone(new Vector3(2.4f, 0, 1.65f), 0.3f, 0.22f, 8, Pal.Coal);
                    // pylons
                    for (int i = 0; i < 2; i++)
                    {
                        Vector3 p = new Vector3(0.15f + i * 2.7f, 0, 0.12f);
                        mb.Box(p + new Vector3(-0.02f, 0, -0.02f), p + new Vector3(0.02f, 0.55f, 0.02f), Pal.Steel);
                        mb.Box(p + new Vector3(-0.12f, 0.5f, -0.01f), p + new Vector3(0.12f, 0.52f, 0.01f), Pal.Steel);
                    }
                    Lamp(mb, new Vector3(2.2f, 0, 0.3f));
                    break;
                }
            }
        }

        public static void LogPile(MeshBuilder mb, Vector3 p, float len, float logs = 1f)
        {
            int n = Mathf.Clamp(Mathf.RoundToInt(6 * logs), 1, 6);
            int k = 0;
            for (int row = 0; row < 3 && k < n; row++)
                for (int i = 0; i < 3 - row && k < n; i++, k++)
                    mb.CylinderZ(p + new Vector3(-0.06f + i * 0.045f + row * 0.022f, 0.022f + row * 0.038f, 0), 0.022f, len, 6, Pal.Wood, Pal.Planks);
        }

        public static void Lamp(MeshBuilder mb, Vector3 p, float h = 0.32f)
        {
            mb.Box(p + new Vector3(-0.008f, 0, -0.008f), p + new Vector3(0.008f, h, 0.008f), Pal.SteelDark);
            mb.Emit = NightLamp;
            mb.Box(p + new Vector3(-0.025f, h, -0.025f), p + new Vector3(0.025f, h + 0.02f, 0.025f), Pal.H(0xFFF2C8));
            mb.Emit = Vector2.zero;
        }

        // ---------------- transport buildings ----------------
        public static void RailDepot(MeshBuilder mb)
        {
            // front (open side) faces -z (towards exit after rotation)
            Color32 wall = Pal.Brick;
            mb.Box(new Vector3(0.12f, 0, 0.12f), new Vector3(0.2f, 0.3f, 0.95f), wall);
            mb.Box(new Vector3(0.8f, 0, 0.12f), new Vector3(0.88f, 0.3f, 0.95f), wall);
            mb.Box(new Vector3(0.12f, 0, 0.88f), new Vector3(0.88f, 0.3f, 0.95f), wall);
            mb.Box(new Vector3(0.12f, 0.24f, 0.12f), new Vector3(0.88f, 0.3f, 0.2f), wall);
            mb.GableRoof(0.1f, 0.9f, 0.1f, 0.97f, 0.3f, 0.45f, Pal.H(0x4E535C), wall);
            // dark interior floor
            mb.Box(new Vector3(0.2f, 0, 0.2f), new Vector3(0.8f, 0.005f, 0.88f), Pal.H(0x2E2B28));
            Windows(mb, new Vector3(0.88f, 0, 0.12f), Vector3.forward, Vector3.up, Vector3.right, 0.83f, 0.26f, 3, 1, 0.08f, 0.08f, 7, 0.9f);
            Windows(mb, new Vector3(0.12f, 0, 0.95f), Vector3.back, Vector3.up, Vector3.left, 0.83f, 0.26f, 3, 1, 0.08f, 0.08f, 9, 0.9f);
            Lamp(mb, new Vector3(0.08f, 0, 0.05f), 0.28f);
        }
        public static void RoadDepot(MeshBuilder mb)
        {
            mb.Box(new Vector3(0.1f, 0, 0.3f), new Vector3(0.9f, 0.26f, 0.92f), Pal.H(0xD4C7A8), false, Pal.ConcreteDark);
            for (int i = 0; i < 2; i++)
                mb.Quad(new Vector3(0.18f + i * 0.37f, 0, 0.294f), new Vector3(0.18f + i * 0.37f, 0.19f, 0.294f), new Vector3(0.45f + i * 0.37f, 0.19f, 0.294f), new Vector3(0.45f + i * 0.37f, 0, 0.294f), Pal.H(0x5E6670));
            mb.Box(new Vector3(0.1f, 0.26f, 0.3f), new Vector3(0.9f, 0.3f, 0.92f), Pal.H(0x2F6FB0));
            mb.Box(new Vector3(0.1f, 0, 0), new Vector3(0.9f, 0.006f, 0.3f), Pal.Asphalt);
            Windows(mb, new Vector3(0.9f, 0, 0.3f), Vector3.forward, Vector3.up, Vector3.right, 0.62f, 0.26f, 2, 1, 0.08f, 0.07f, 3, 0.9f);
            Lamp(mb, new Vector3(0.05f, 0, 0.2f), 0.26f);
        }
        public static void BusStop(MeshBuilder mb)
        {
            // shelter on the -z side of an east-west road; y up
            mb.Box(new Vector3(0.1f, 0, 0.02f), new Vector3(0.9f, 0.012f, 0.2f), Pal.Kerb);
            mb.Box(new Vector3(0.3f, 0.012f, 0.05f), new Vector3(0.7f, 0.016f, 0.07f), Pal.Concrete);
            mb.Box(new Vector3(0.32f, 0, 0.05f), new Vector3(0.34f, 0.16f, 0.07f), Pal.SteelDark);
            mb.Box(new Vector3(0.66f, 0, 0.05f), new Vector3(0.68f, 0.16f, 0.07f), Pal.SteelDark);
            mb.Emit = new Vector2(1, 0.8f);
            mb.Box(new Vector3(0.34f, 0.03f, 0.05f), new Vector3(0.66f, 0.15f, 0.058f), Pal.Glass);
            mb.Emit = Vector2.zero;
            mb.Box(new Vector3(0.3f, 0.16f, 0.03f), new Vector3(0.7f, 0.175f, 0.16f), Pal.H(0x2F6FB0));
            mb.Box(new Vector3(0.8f, 0, 0.1f), new Vector3(0.815f, 0.2f, 0.115f), Pal.SteelDark);
            mb.Emit = LampEmit;
            mb.Box(new Vector3(0.78f, 0.2f, 0.1f), new Vector3(0.835f, 0.25f, 0.115f), Pal.Yellow);
            mb.Emit = Vector2.zero;
        }
        public static void TruckStop(MeshBuilder mb)
        {
            mb.Box(new Vector3(0.05f, 0, 0.0f), new Vector3(0.95f, 0.05f, 0.2f), Pal.ConcreteDark);
            for (int i = 0; i < 4; i++) mb.Box(new Vector3(0.08f + i * 0.28f, 0, 0.12f), new Vector3(0.1f + i * 0.28f, 0.26f, 0.14f), Pal.Yellow);
            mb.Box(new Vector3(0.05f, 0.26f, -0.02f), new Vector3(0.95f, 0.28f, 0.3f), Pal.H(0xD58A2A));
            mb.Box(new Vector3(0.2f, 0.05f, 0.04f), new Vector3(0.32f, 0.15f, 0.16f), Pal.H(0xB07A40));
            mb.Box(new Vector3(0.6f, 0.05f, 0.05f), new Vector3(0.7f, 0.13f, 0.15f), Pal.H(0x8A6A48));
            mb.Emit = NightLamp;
            mb.Box(new Vector3(0.45f, 0.24f, 0.1f), new Vector3(0.55f, 0.26f, 0.18f), Pal.H(0xFFF2C8));
            mb.Emit = Vector2.zero;
        }

        // ---------------- vehicles ----------------
        public sealed class VehicleModel
        {
            public Mesh Body;
            public Mesh Load;              // optional cargo geometry (scaled by fill)
            public Vector3[] Wheels;       // wheel centres (local)
            public float WheelRadius;
            public Vector3[] Lights;       // headlight positions (front)
            public Vector3 Exhaust;        // smoke / exhaust emitter
            public bool Steam;
        }
        static readonly Dictionary<long, VehicleModel> cache = new Dictionary<long, VehicleModel>();
        public static Mesh WheelMesh, BogieWheelMesh;

        public static void EnsureWheelMeshes()
        {
            if (WheelMesh != null) return;
            var mb = new MeshBuilder();
            mb.CylinderX(Vector3.zero, 1f, 0.6f, 10, Pal.H(0x1E1E21), Pal.H(0x8C8F95));
            mb.Box(new Vector3(0.31f, -0.15f, -0.8f), new Vector3(0.32f, 0.15f, 0.8f), Pal.H(0xB0B3B8));
            WheelMesh = mb.ToMesh(null, "wheel");
            mb.Clear();
            mb.CylinderX(Vector3.zero, 1f, 0.25f, 12, Pal.H(0x3A3634), Pal.H(0x6E6A66));
            mb.Box(new Vector3(0.12f, -0.12f, -0.9f), new Vector3(0.14f, 0.12f, 0.9f), Pal.H(0xA0A0A0));
            BogieWheelMesh = mb.ToMesh(null, "railwheel");
        }

        public static VehicleModel Vehicle(int defId, CargoType cargo, int livery)
        {
            var def0 = VehicleDef.Get(defId);
            // liveries only matter for buses, trucks and diesel locomotives; wagons and steam share one model
            livery = (def0.Kind == VehicleKind.Wagon || (def0.Kind == VehicleKind.Locomotive && def0.Style == 0)) ? 0 : ((livery % Pal.Liveries.Length) + Pal.Liveries.Length) % Pal.Liveries.Length;
            if (def0.Kind == VehicleKind.Bus || def0.Kind == VehicleKind.Locomotive) cargo = def0.Cargo;
            long key = defId * 10000L + (int)cargo * 100 + livery;
            if (cache.TryGetValue(key, out var vm)) return vm;
            EnsureWheelMeshes();
            var def = VehicleDef.Get(defId);
            var mb = new MeshBuilder();
            var load = new MeshBuilder();
            vm = new VehicleModel();
            Color32 liv = Pal.Liveries[livery % Pal.Liveries.Length];
            Color32 liv2 = MeshBuilder.Darken(liv, 0.7f);
            float L = def.Length;
            var wheels = new List<Vector3>();
            switch (def.Kind)
            {
                case VehicleKind.Bus:
                {
                    float w = 0.13f, h = 0.13f, z0 = -L / 2, z1 = L / 2;
                    mb.Box(new Vector3(-w / 2, 0.025f, z0), new Vector3(w / 2, 0.06f, z1), Pal.H(0x3A3A3E));
                    mb.Box(new Vector3(-w / 2, 0.06f, z0), new Vector3(w / 2, h, z1), liv, false, Pal.White);
                    mb.Emit = new Vector2(1, 0.9f);
                    mb.Box(new Vector3(-w / 2 - 0.002f, 0.085f, z0 + 0.04f), new Vector3(w / 2 + 0.002f, 0.118f, z1 - 0.04f), Pal.H(0x334455));
                    mb.Emit = Vector2.zero;
                    mb.Box(new Vector3(-w / 2 + 0.01f, 0.07f, z1 - 0.003f), new Vector3(w / 2 - 0.01f, 0.12f, z1 + 0.002f), Pal.H(0x334455));
                    mb.Emit = NightLamp;
                    mb.Box(new Vector3(-w / 2 + 0.01f, 0.045f, z1), new Vector3(-w / 2 + 0.03f, 0.055f, z1 + 0.004f), Pal.H(0xFFF6D8));
                    mb.Box(new Vector3(w / 2 - 0.03f, 0.045f, z1), new Vector3(w / 2 - 0.01f, 0.055f, z1 + 0.004f), Pal.H(0xFFF6D8));
                    mb.Box(new Vector3(-w / 2 + 0.01f, 0.045f, z0 - 0.004f), new Vector3(-w / 2 + 0.03f, 0.055f, z0), Pal.Red);
                    mb.Box(new Vector3(w / 2 - 0.03f, 0.045f, z0 - 0.004f), new Vector3(w / 2 - 0.01f, 0.055f, z0), Pal.Red);
                    mb.Emit = Vector2.zero;
                    wheels.Add(new Vector3(-w / 2, 0.025f, z1 - 0.07f)); wheels.Add(new Vector3(w / 2, 0.025f, z1 - 0.07f));
                    wheels.Add(new Vector3(-w / 2, 0.025f, z0 + 0.07f)); wheels.Add(new Vector3(w / 2, 0.025f, z0 + 0.07f));
                    vm.WheelRadius = 0.025f;
                    vm.Lights = new[] { new Vector3(-w / 2 + 0.02f, 0.05f, z1), new Vector3(w / 2 - 0.02f, 0.05f, z1) };
                    vm.Exhaust = new Vector3(w / 2 - 0.02f, 0.03f, z0);
                    break;
                }
                case VehicleKind.Truck:
                {
                    bool heavy = defId == 2;
                    float w = heavy ? 0.13f : 0.11f;
                    float cabL = 0.09f, z1 = L / 2, z0 = -L / 2;
                    // chassis
                    mb.Box(new Vector3(-w / 2 + 0.01f, 0.02f, z0), new Vector3(w / 2 - 0.01f, 0.04f, z1), Pal.H(0x2A2A2E));
                    // cab
                    mb.Box(new Vector3(-w / 2, 0.04f, z1 - cabL), new Vector3(w / 2, 0.11f, z1), liv, false, liv2);
                    mb.Emit = new Vector2(1, 0.5f);
                    mb.Box(new Vector3(-w / 2 + 0.008f, 0.075f, z1 - 0.004f), new Vector3(w / 2 - 0.008f, 0.105f, z1 + 0.002f), Pal.H(0x334455));
                    mb.Emit = NightLamp;
                    mb.Box(new Vector3(-w / 2 + 0.008f, 0.045f, z1), new Vector3(-w / 2 + 0.025f, 0.055f, z1 + 0.004f), Pal.H(0xFFF6D8));
                    mb.Box(new Vector3(w / 2 - 0.025f, 0.045f, z1), new Vector3(w / 2 - 0.008f, 0.055f, z1 + 0.004f), Pal.H(0xFFF6D8));
                    mb.Box(new Vector3(-w / 2 + 0.008f, 0.045f, z0 - 0.004f), new Vector3(-w / 2 + 0.02f, 0.055f, z0), Pal.Red);
                    mb.Box(new Vector3(w / 2 - 0.02f, 0.045f, z0 - 0.004f), new Vector3(w / 2 - 0.008f, 0.055f, z0), Pal.Red);
                    mb.Emit = Vector2.zero;
                    float bz0 = z0 + 0.005f, bz1 = z1 - cabL - 0.01f;
                    BuildTruckBody(mb, load, cargo, -w / 2, w / 2, 0.04f, bz0, bz1);
                    float wr = 0.024f;
                    wheels.Add(new Vector3(-w / 2, wr, z1 - 0.05f)); wheels.Add(new Vector3(w / 2, wr, z1 - 0.05f));
                    wheels.Add(new Vector3(-w / 2, wr, z0 + 0.06f)); wheels.Add(new Vector3(w / 2, wr, z0 + 0.06f));
                    if (heavy) { wheels.Add(new Vector3(-w / 2, wr, z0 + 0.12f)); wheels.Add(new Vector3(w / 2, wr, z0 + 0.12f)); }
                    vm.WheelRadius = wr;
                    vm.Lights = new[] { new Vector3(-w / 2 + 0.017f, 0.05f, z1), new Vector3(w / 2 - 0.017f, 0.05f, z1) };
                    mb.Box(new Vector3(w / 2 - 0.012f, 0.1f, z1 - cabL - 0.008f), new Vector3(w / 2 - 0.004f, 0.17f, z1 - cabL), Pal.SteelDark);
                    vm.Exhaust = new Vector3(w / 2 - 0.008f, 0.17f, z1 - cabL - 0.004f);
                    break;
                }
                case VehicleKind.Locomotive:
                {
                    float w = 0.16f, z0 = -L / 2, z1 = L / 2;
                    if (def.Style == 0)
                    {
                        // steam: boiler, smokebox, chimney, cab, tender
                        Color32 body = Pal.H(0x2F4A3A);
                        mb.Box(new Vector3(-w / 2, 0.045f, z0), new Vector3(w / 2, 0.06f, z1), Pal.H(0x222222));
                        mb.CylinderZ(new Vector3(0, 0.12f, z1 - 0.16f), 0.055f, 0.3f, 12, body, Pal.H(0x1E2A22));
                        mb.CylinderZ(new Vector3(0, 0.12f, z1 - 0.012f), 0.058f, 0.025f, 12, Pal.H(0x1A1A1A), Pal.H(0x111111));
                        mb.Cylinder(new Vector3(0, 0.165f, z1 - 0.06f), 0.018f, 0.06f, 8, Pal.H(0x1A1A1A));
                        mb.Cylinder(new Vector3(0, 0.17f, z1 - 0.17f), 0.022f, 0.03f, 8, Pal.H(0xB08A3A));
                        mb.Box(new Vector3(-w / 2, 0.06f, z1 - 0.38f), new Vector3(w / 2, 0.22f, z1 - 0.3f), body, false, Pal.H(0x1E1E1E));
                        mb.Box(new Vector3(-w / 2 + 0.01f, 0.22f, z1 - 0.39f), new Vector3(w / 2 - 0.01f, 0.235f, z1 - 0.29f), Pal.H(0x1E1E1E));
                        mb.Emit = new Vector2(1, 0.6f);
                        mb.Box(new Vector3(-w / 2 - 0.002f, 0.16f, z1 - 0.37f), new Vector3(w / 2 + 0.002f, 0.2f, z1 - 0.32f), Pal.H(0x334455));
                        mb.Emit = Vector2.zero;
                        // tender
                        mb.Box(new Vector3(-w / 2 + 0.005f, 0.06f, z0), new Vector3(w / 2 - 0.005f, 0.17f, z1 - 0.4f), body);
                        mb.Box(new Vector3(-w / 2 + 0.02f, 0.17f, z0 + 0.02f), new Vector3(w / 2 - 0.02f, 0.19f, z1 - 0.43f), Pal.Coal);
                        mb.Box(new Vector3(-w / 2 - 0.004f, 0.03f, z1 - 0.32f), new Vector3(-w / 2, 0.05f, z1 - 0.04f), Pal.H(0x8A1F1A));
                        mb.Box(new Vector3(w / 2, 0.03f, z1 - 0.32f), new Vector3(w / 2 + 0.004f, 0.05f, z1 - 0.04f), Pal.H(0x8A1F1A));
                        for (int i = 0; i < 3; i++) { wheels.Add(new Vector3(-w / 2 + 0.01f, 0.04f, z1 - 0.08f - i * 0.085f)); wheels.Add(new Vector3(w / 2 - 0.01f, 0.04f, z1 - 0.08f - i * 0.085f)); }
                        for (int i = 0; i < 2; i++) { wheels.Add(new Vector3(-w / 2 + 0.01f, 0.028f, z0 + 0.05f + i * 0.09f)); wheels.Add(new Vector3(w / 2 - 0.01f, 0.028f, z0 + 0.05f + i * 0.09f)); }
                        vm.WheelRadius = 0.04f;
                        vm.Exhaust = new Vector3(0, 0.23f, z1 - 0.06f);
                        vm.Steam = true;
                        mb.Emit = NightLamp;
                        mb.Box(new Vector3(-0.015f, 0.18f, z1 - 0.004f), new Vector3(0.015f, 0.2f, z1 + 0.006f), Pal.H(0xFFF6D8));
                        mb.Emit = Vector2.zero;
                        vm.Lights = new[] { new Vector3(0, 0.19f, z1) };
                    }
                    else
                    {
                        // diesel hood unit
                        mb.Box(new Vector3(-w / 2, 0.045f, z0), new Vector3(w / 2, 0.065f, z1), Pal.H(0x2A2A2A));
                        mb.Box(new Vector3(-w / 2 + 0.01f, 0.065f, z0 + 0.03f), new Vector3(w / 2 - 0.01f, 0.2f, z1 - 0.03f), liv, false, Pal.H(0x5A5E66));
                        mb.Box(new Vector3(-w / 2 + 0.01f, 0.065f, z1 - 0.03f), new Vector3(w / 2 - 0.01f, 0.13f, z1), Pal.Yellow);
                        mb.Box(new Vector3(-w / 2 + 0.01f, 0.065f, z0), new Vector3(w / 2 - 0.01f, 0.13f, z0 + 0.03f), Pal.Yellow);
                        mb.Box(new Vector3(-w / 2 - 0.001f, 0.1f, z0 + 0.1f), new Vector3(w / 2 + 0.001f, 0.12f, z1 - 0.1f), Pal.White);
                        mb.Emit = new Vector2(1, 0.6f);
                        mb.Box(new Vector3(-w / 2 + 0.005f, 0.15f, z1 - 0.12f), new Vector3(w / 2 - 0.005f, 0.185f, z1 - 0.04f), Pal.H(0x334455));
                        mb.Box(new Vector3(-w / 2 + 0.005f, 0.15f, z0 + 0.04f), new Vector3(w / 2 - 0.005f, 0.185f, z0 + 0.12f), Pal.H(0x334455));
                        mb.Emit = NightLamp;
                        mb.Box(new Vector3(-0.02f, 0.12f, z1 - 0.002f), new Vector3(0.02f, 0.13f, z1 + 0.004f), Pal.H(0xFFF6D8));
                        mb.Box(new Vector3(-0.02f, 0.12f, z0 - 0.004f), new Vector3(0.02f, 0.13f, z0 + 0.002f), Pal.Red);
                        mb.Emit = Vector2.zero;
                        mb.Box(new Vector3(-0.03f, 0.2f, -0.05f), new Vector3(0.03f, 0.215f, 0.05f), Pal.H(0x3A3A3A));
                        for (int b = 0; b < 2; b++)
                        {
                            float bz = b == 0 ? z1 - 0.12f : z0 + 0.12f;
                            mb.Box(new Vector3(-w / 2 + 0.015f, 0.02f, bz - 0.07f), new Vector3(w / 2 - 0.015f, 0.045f, bz + 0.07f), Pal.H(0x333333));
                            for (int k = -1; k <= 1; k += 2) { wheels.Add(new Vector3(-w / 2 + 0.01f, 0.03f, bz + k * 0.045f)); wheels.Add(new Vector3(w / 2 - 0.01f, 0.03f, bz + k * 0.045f)); }
                        }
                        vm.WheelRadius = 0.03f;
                        vm.Exhaust = new Vector3(0, 0.22f, 0);
                        vm.Lights = new[] { new Vector3(0, 0.125f, z1) };
                    }
                    break;
                }
                default: // wagons
                {
                    float w = 0.15f, z0 = -L / 2 + 0.01f, z1 = L / 2 - 0.01f;
                    mb.Box(new Vector3(-w / 2, 0.05f, z0), new Vector3(w / 2, 0.065f, z1), Pal.H(0x2B2B2B));
                    BuildWagonBody(mb, load, def, cargo, -w / 2, w / 2, 0.065f, z0, z1);
                    float bo = L / 2 - 0.09f;
                    foreach (float bz in new[] { bo, -bo })
                    {
                        mb.Box(new Vector3(-w / 2 + 0.02f, 0.02f, bz - 0.06f), new Vector3(w / 2 - 0.02f, 0.05f, bz + 0.06f), Pal.H(0x333333));
                        for (int k = -1; k <= 1; k += 2) { wheels.Add(new Vector3(-w / 2 + 0.012f, 0.028f, bz + k * 0.035f)); wheels.Add(new Vector3(w / 2 - 0.012f, 0.028f, bz + k * 0.035f)); }
                    }
                    vm.WheelRadius = 0.028f;
                    break;
                }
            }
            vm.Body = mb.ToMesh(null, def.Name);
            if (load.Count > 0) vm.Load = load.ToMesh(null, def.Name + " load");
            vm.Wheels = wheels.ToArray();
            cache[key] = vm;
            return vm;
        }

        static void BuildTruckBody(MeshBuilder mb, MeshBuilder load, CargoType c, float x0, float x1, float y0, float z0, float z1)
        {
            switch (c)
            {
                case CargoType.Coal: case CargoType.IronOre:
                    // tipper
                    Color32 tip = c == CargoType.Coal ? Pal.H(0x6B6E74) : Pal.H(0x8A6A50);
                    mb.Box(new Vector3(x0, y0, z0), new Vector3(x1, y0 + 0.01f, z1), tip);
                    mb.Box(new Vector3(x0, y0, z0), new Vector3(x0 + 0.008f, y0 + 0.06f, z1), tip);
                    mb.Box(new Vector3(x1 - 0.008f, y0, z0), new Vector3(x1, y0 + 0.06f, z1), tip);
                    mb.Box(new Vector3(x0, y0, z0), new Vector3(x1, y0 + 0.06f, z0 + 0.008f), tip);
                    mb.Box(new Vector3(x0, y0, z1 - 0.008f), new Vector3(x1, y0 + 0.065f, z1), tip);
                    load.Box(new Vector3(x0 + 0.01f, y0, z0 + 0.01f), new Vector3(x1 - 0.01f, y0 + 0.055f, z1 - 0.01f), c == CargoType.Coal ? Pal.Coal : Pal.Ore, false, c == CargoType.Coal ? Pal.H(0x1C1C1E) : Pal.H(0x7A3E28));
                    break;
                case CargoType.Timber:
                    mb.Box(new Vector3(x0, y0, z0), new Vector3(x1, y0 + 0.012f, z1), Pal.H(0x5A4632));
                    for (int i = 0; i < 3; i++) { float z = z0 + (z1 - z0) * (0.15f + 0.35f * i); mb.Box(new Vector3(x0, y0, z), new Vector3(x0 + 0.006f, y0 + 0.07f, z + 0.006f), Pal.SteelDark); mb.Box(new Vector3(x1 - 0.006f, y0, z), new Vector3(x1, y0 + 0.07f, z + 0.006f), Pal.SteelDark); }
                    for (int r = 0; r < 2; r++) for (int i = 0; i < 3 - r; i++)
                            load.CylinderZ(new Vector3(x0 + 0.03f + i * 0.03f + r * 0.015f, y0 + 0.025f + r * 0.026f, (z0 + z1) / 2), 0.015f, z1 - z0 - 0.01f, 6, Pal.Wood, Pal.Planks);
                    break;
                case CargoType.Steel:
                    mb.Box(new Vector3(x0, y0, z0), new Vector3(x1, y0 + 0.012f, z1), Pal.H(0x4A4E55));
                    for (int i = 0; i < 3; i++) load.Box(new Vector3(x0 + 0.012f + i * 0.03f, y0 + 0.012f, z0 + 0.01f), new Vector3(x0 + 0.034f + i * 0.03f, y0 + 0.03f, z1 - 0.01f), Pal.Steel);
                    load.Box(new Vector3(x0 + 0.02f, y0 + 0.03f, z0 + 0.02f), new Vector3(x1 - 0.02f, y0 + 0.045f, z1 - 0.02f), Pal.H(0x9AA2AC));
                    break;
                default: // goods van
                    mb.Box(new Vector3(x0, y0, z0), new Vector3(x1, y0 + 0.085f, z1), Pal.H(0xE5DED0), false, Pal.H(0xCFC8BA));
                    mb.Box(new Vector3(x0 - 0.001f, y0 + 0.03f, z0 + 0.02f), new Vector3(x1 + 0.001f, y0 + 0.055f, z1 - 0.02f), Pal.H(0xD86A2C));
                    break;
            }
        }

        static void BuildWagonBody(MeshBuilder mb, MeshBuilder load, VehicleDef def, CargoType c, float x0, float x1, float y0, float z0, float z1)
        {
            switch (def.Cargo)
            {
                case CargoType.Passengers:
                {
                    Color32 body = Pal.H(0x7A2E2A);
                    mb.Box(new Vector3(x0, y0, z0), new Vector3(x1, y0 + 0.13f, z1), body, false, Pal.H(0x5A5E66));
                    mb.Box(new Vector3(x0 + 0.01f, y0 + 0.13f, z0 + 0.01f), new Vector3(x1 - 0.01f, y0 + 0.145f, z1 - 0.01f), Pal.H(0x4A4E56));
                    mb.Box(new Vector3(x0 - 0.001f, y0 + 0.005f, z0), new Vector3(x1 + 0.001f, y0 + 0.02f, z1), Pal.H(0xD9C9A0));
                    Windows(mb, new Vector3(x1, y0 + 0.05f, z0 + 0.03f), Vector3.forward, Vector3.up, Vector3.right, z1 - z0 - 0.06f, 0.06f, 6, 1, 0.045f, 0.04f, 11, 0.95f);
                    Windows(mb, new Vector3(x0, y0 + 0.05f, z1 - 0.03f), Vector3.back, Vector3.up, Vector3.left, z1 - z0 - 0.06f, 0.06f, 6, 1, 0.045f, 0.04f, 13, 0.95f);
                    break;
                }
                case CargoType.Coal: case CargoType.IronOre:
                {
                    Color32 body = c == CargoType.Coal ? Pal.H(0x55585E) : Pal.H(0x7A4A34);
                    mb.Box(new Vector3(x0, y0, z0), new Vector3(x1, y0 + 0.09f, z1), body, false, MeshBuilder.Darken(body, 0.6f));
                    for (int i = 1; i < 4; i++) mb.Box(new Vector3(x0 - 0.002f, y0, z0 + (z1 - z0) * i / 4f), new Vector3(x1 + 0.002f, y0 + 0.09f, z0 + (z1 - z0) * i / 4f + 0.01f), MeshBuilder.Darken(body, 0.8f));
                    load.Box(new Vector3(x0 + 0.01f, y0 + 0.02f, z0 + 0.01f), new Vector3(x1 - 0.01f, y0 + 0.095f, z1 - 0.01f), c == CargoType.Coal ? Pal.Coal : Pal.Ore, false, c == CargoType.Coal ? Pal.H(0x1C1C1E) : Pal.H(0x7A3E28));
                    break;
                }
                case CargoType.Timber:
                {
                    mb.Box(new Vector3(x0, y0, z0), new Vector3(x1, y0 + 0.012f, z1), Pal.H(0x5A4632));
                    for (int i = 0; i < 4; i++) { float z = z0 + (z1 - z0) * (0.1f + 0.27f * i); mb.Box(new Vector3(x0, y0, z), new Vector3(x0 + 0.008f, y0 + 0.09f, z + 0.008f), Pal.SteelDark); mb.Box(new Vector3(x1 - 0.008f, y0, z), new Vector3(x1, y0 + 0.09f, z + 0.008f), Pal.SteelDark); }
                    for (int r = 0; r < 3; r++) for (int i = 0; i < 4 - r; i++)
                            load.CylinderZ(new Vector3(x0 + 0.03f + i * 0.03f + r * 0.015f, y0 + 0.028f + r * 0.026f, (z0 + z1) / 2), 0.016f, z1 - z0 - 0.02f, 6, Pal.Wood, Pal.Planks);
                    break;
                }
                case CargoType.Steel:
                {
                    mb.Box(new Vector3(x0, y0, z0), new Vector3(x1, y0 + 0.015f, z1), Pal.H(0x3F444B));
                    for (int i = 0; i < 4; i++) load.Box(new Vector3(x0 + 0.015f + i * 0.03f, y0 + 0.015f, z0 + 0.03f), new Vector3(x0 + 0.04f + i * 0.03f, y0 + 0.035f, z1 - 0.03f), Pal.Steel);
                    load.CylinderZ(new Vector3(0, y0 + 0.06f, (z0 + z1) / 2 - 0.08f), 0.028f, 0.06f, 10, Pal.H(0x9AA2AC), Pal.H(0x6A7078));
                    load.CylinderZ(new Vector3(0, y0 + 0.06f, (z0 + z1) / 2 + 0.08f), 0.028f, 0.06f, 10, Pal.H(0x9AA2AC), Pal.H(0x6A7078));
                    break;
                }
                default:
                {
                    Color32 body = Pal.H(0x8A5A34);
                    mb.Box(new Vector3(x0, y0, z0), new Vector3(x1, y0 + 0.12f, z1), body, false, Pal.H(0x5A5E66));
                    mb.Box(new Vector3(x0 - 0.002f, y0 + 0.01f, (z0 + z1) / 2 - 0.05f), new Vector3(x1 + 0.002f, y0 + 0.11f, (z0 + z1) / 2 + 0.05f), MeshBuilder.Darken(body, 0.8f));
                    break;
                }
            }
        }
    }
}
