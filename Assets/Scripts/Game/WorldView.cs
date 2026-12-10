using System.Collections.Generic;
using TT.Sim;
using UnityEngine;
using UnityEngine.Rendering;

namespace TT.Game
{
    /// <summary>Builds and maintains chunked meshes for terrain, water and static structures.</summary>
    public sealed class WorldView : MonoBehaviour
    {
        public World W;
        TileMap M => W.Map;
        public static Material WorldMat, TerrainMat, WaterMat, OverlayMat, BeamMat, SmokeMat, OverlayTopMat;

        sealed class Chunk
        {
            public int Version = -1;
            public GameObject Terrain, Objects, Water;
            public MeshFilter TF, OF, WF;
            public Mesh TM, OM, WM;
        }
        Chunk[] chunks;
        readonly MeshBuilder tb = new MeshBuilder(), ob = new MeshBuilder(), wb = new MeshBuilder();
        public readonly List<(Vector3 pos, int industry)> Chimneys = new List<(Vector3, int)>();
        public readonly List<Vector3> StreetLamps = new List<Vector3>();
        readonly List<Vector3> tmpChim = new List<Vector3>();
        public float TreeDensity = 1f;
        public int ChunksRebuiltLastFrame;

        public static void LoadMaterials()
        {
            if (WorldMat != null) return;
            WorldMat = Resources.Load<Material>("Materials/World");
            TerrainMat = Resources.Load<Material>("Materials/Terrain");
            WaterMat = Resources.Load<Material>("Materials/Water");
            OverlayMat = Resources.Load<Material>("Materials/Overlay");
            OverlayTopMat = Resources.Load<Material>("Materials/OverlayTop");
            BeamMat = Resources.Load<Material>("Materials/Beam");
            SmokeMat = Resources.Load<Material>("Materials/Smoke");
        }

        public void Init(World w)
        {
            W = w;
            LoadMaterials();
            if (chunks != null) foreach (var c in chunks) { if (c == null) continue; Destroy(c.Terrain); Destroy(c.Objects); Destroy(c.Water); }
            chunks = new Chunk[M.ChunksX * M.ChunksY];
            for (int i = 0; i < chunks.Length; i++)
            {
                var c = new Chunk();
                c.Terrain = MakeGo("Terrain" + i, TerrainMat, out c.TF, true);
                c.Objects = MakeGo("Objects" + i, WorldMat, out c.OF, true);
                c.Water = MakeGo("Water" + i, WaterMat, out c.WF, false);
                c.TM = new Mesh { name = "t" + i }; c.OM = new Mesh { name = "o" + i }; c.WM = new Mesh { name = "w" + i };
                c.TF.sharedMesh = c.TM; c.OF.sharedMesh = c.OM; c.WF.sharedMesh = c.WM;
                chunks[i] = c;
            }
            Chimneys.Clear();
            RebuildAll();
        }

        GameObject MakeGo(string name, Material mat, out MeshFilter mf, bool shadows)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            mf = go.AddComponent<MeshFilter>();
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            mr.receiveShadows = true;
            return go;
        }

        public void RebuildAll()
        {
            Chimneys.Clear(); StreetLamps.Clear();
            for (int i = 0; i < chunks.Length; i++) BuildChunk(i);
        }

        void LateUpdate()
        {
            if (W == null || chunks == null) return;
            int budget = 6; ChunksRebuiltLastFrame = 0;
            for (int i = 0; i < chunks.Length && budget > 0; i++)
            {
                if (chunks[i].Version != M.ChunkVersion[i]) { BuildChunk(i); budget--; ChunksRebuiltLastFrame++; }
            }
        }

        // ------------------------------------------------------------------
        float Hs(float x, float z) => M.SurfaceHeight(x, z);
        static uint TileSeed(int x, int y) => (uint)(x * 73856093 ^ y * 19349663) + 17;

        void BuildChunk(int ci)
        {
            var c = chunks[ci];
            c.Version = M.ChunkVersion[ci];
            int cx = ci % M.ChunksX, cy = ci / M.ChunksX;
            int x0 = cx * TileMap.ChunkSize, y0 = cy * TileMap.ChunkSize;
            int x1 = Mathf.Min(M.W, x0 + TileMap.ChunkSize), y1 = Mathf.Min(M.H, y0 + TileMap.ChunkSize);
            tb.Clear(); ob.Clear(); wb.Clear();
            Chimneys.RemoveAll(ch => ChunkOf(ch.pos) == ci);
            for (int y = y0; y < y1; y++)
                for (int x = x0; x < x1; x++)
                {
                    TerrainTile(x, y);
                    StructureTile(x, y);
                }
            Skirts(x0, y0, x1, y1);
            tb.ToMesh(c.TM); ob.ToMesh(c.OM); wb.ToMesh(c.WM);
            c.TM.RecalculateBounds(); c.OM.RecalculateBounds(); c.WM.RecalculateBounds();
        }
        int ChunkOf(Vector3 p) => Mathf.Clamp((int)p.z, 0, M.H - 1) / TileMap.ChunkSize * M.ChunksX + Mathf.Clamp((int)p.x, 0, M.W - 1) / TileMap.ChunkSize;

        // ------------------------------ terrain ------------------------------
        Color32 TerrainColor(int x, int y, ref Tile t)
        {
            uint s = TileSeed(x, y);
            float n = Models.Rand(s, 1) * 0.03f - 0.015f + (Mathf.PerlinNoise(x * 0.09f + 3.1f, y * 0.09f + 7.7f) - 0.5f) * 0.16f;
            Color32 baseC;
            switch (t.Terrain)
            {
                case TT.Sim.Terrain.Sand: baseC = Pal.Sand; break;
                case TT.Sim.Terrain.Rock: baseC = Pal.Rock; break;
                case TT.Sim.Terrain.Rough: baseC = Pal.Rough; break;
                case TT.Sim.Terrain.Field: baseC = Pal.FieldB; break;
                case TT.Sim.Terrain.Water: baseC = Pal.RiverBed; break;
                case TT.Sim.Terrain.Paved: baseC = Pal.Paved; break;
                default:
                    baseC = MeshBuilder.Lerp(Pal.Grass, Pal.Grass2, Mathf.PerlinNoise(x * 0.05f + 11f, y * 0.05f + 5f));
                    if (t.Trees > 0) baseC = MeshBuilder.Lerp(baseC, Pal.H(0x5E7F3C), 0.35f);
                    break;
            }
            if (t.Struct == StructType.House || t.Struct == StructType.Industry) baseC = MeshBuilder.Lerp(baseC, Pal.H(0x8E9A6A), 0.25f);
            float hf = M.MaxH(x, y) / 13f;
            baseC = MeshBuilder.Lerp(baseC, Pal.GrassDry, hf * 0.25f);
            return MeshBuilder.Darken(baseC, 1f + n);
        }

        void TerrainTile(int x, int y)
        {
            ref var t = ref M.At(x, y);
            M.TileCorners(x, y, out int sw, out int se, out int ne, out int nw);
            float k = SimConst.HeightStep;
            Vector3 a = new Vector3(x, sw * k, y), b = new Vector3(x + 1, se * k, y), c = new Vector3(x + 1, ne * k, y + 1), d = new Vector3(x, nw * k, y + 1);
            Color32 col = TerrainColor(x, y, ref t);
            // two triangles split along SW-NE (matches TileMap.SurfaceHeight); smooth corner normals
            Vector3 na = CornerNormal(x, y), nb = CornerNormal(x + 1, y), nc = CornerNormal(x + 1, y + 1), nd = CornerNormal(x, y + 1);
            if (t.Road != 0 || t.Rail != 0 || t.Struct != StructType.None)
            {
                // flat-shade built tiles so ramps read clearly
                tb.Tri(a, c, b, col); tb.Tri(a, d, c, col);
            }
            else
            {
                tb.TriN(a, c, b, na, nc, nb, col, col, col);
                tb.TriN(a, d, c, na, nd, nc, col, col, col);
            }
            if (t.Terrain == TT.Sim.Terrain.Field && t.Struct == StructType.None && t.Road == 0 && t.Rail == 0)
            {
                uint s = TileSeed(x, y);
                bool alongX = Models.Rand(s, 7) < 0.5f;
                Color32 crop = Models.Rand(s, 8) < 0.5f ? Pal.FieldA : Pal.FieldC;
                for (int i = 0; i < 4; i++)
                {
                    float f0 = 0.08f + i * 0.23f, f1 = f0 + 0.12f;
                    if (alongX) QuadOn(tb, x, y, 0.04f, f0, 0.96f, f1, crop, 0.006f);
                    else QuadOn(tb, x, y, f0, 0.04f, f1, 0.96f, crop, 0.006f);
                }
            }
            if (t.Terrain == TT.Sim.Terrain.Water)
            {
                float wy = 0.6f * k;
                wb.QuadC(new Vector3(x, wy, y), new Vector3(x, wy, y + 1), new Vector3(x + 1, wy, y + 1), new Vector3(x + 1, wy, y),
                    WaterCorner(x, y), WaterCorner(x, y + 1), WaterCorner(x + 1, y + 1), WaterCorner(x + 1, y));
            }
        }

        Color32 WaterCorner(int cx, int cy)
        {
            // depth from how many water tiles lie within two tiles of the corner
            int n = 0, tot = 0;
            for (int dy = -2; dy < 2; dy++) for (int dx = -2; dx < 2; dx++)
                {
                    int x = cx + dx, y = cy + dy; tot++;
                    if (!M.In(x, y) || M.At(x, y).Terrain == TT.Sim.Terrain.Water) n++;
                }
            float d = Mathf.Clamp01((n / (float)tot - 0.3f) / 0.6f);
            return new Color32(255, 255, 255, (byte)(d * 255));
        }

        Vector3 CornerNormal(int cx, int cy)
        {
            float k = SimConst.HeightStep;
            int x0 = Mathf.Max(0, cx - 1), x1 = Mathf.Min(M.W, cx + 1), y0 = Mathf.Max(0, cy - 1), y1 = Mathf.Min(M.H, cy + 1);
            float dx = (M.C(x1, cy) - M.C(x0, cy)) * k / (x1 - x0);
            float dz = (M.C(cx, y1) - M.C(cx, y0)) * k / (y1 - y0);
            return new Vector3(-dx, 1f, -dz).normalized;
        }

        void Skirts(int x0, int y0, int x1, int y1)
        {
            float k = SimConst.HeightStep, bottom = -1.2f;
            Color32 cliff = Pal.Cliff, cliff2 = Pal.H(0x6B5D4A);
            if (y0 == 0) for (int x = x0; x < x1; x++) { float h0 = M.C(x, 0) * k, h1 = M.C(x + 1, 0) * k; tb.Quad(new Vector3(x, bottom, 0), new Vector3(x, h0, 0), new Vector3(x + 1, h1, 0), new Vector3(x + 1, bottom, 0), x % 2 == 0 ? cliff : cliff2); }
            if (y1 == M.H) for (int x = x0; x < x1; x++) { float h0 = M.C(x, M.H) * k, h1 = M.C(x + 1, M.H) * k; tb.Quad(new Vector3(x + 1, bottom, M.H), new Vector3(x + 1, h1, M.H), new Vector3(x, h0, M.H), new Vector3(x, bottom, M.H), x % 2 == 0 ? cliff : cliff2); }
            if (x0 == 0) for (int y = y0; y < y1; y++) { float h0 = M.C(0, y) * k, h1 = M.C(0, y + 1) * k; tb.Quad(new Vector3(0, bottom, y + 1), new Vector3(0, h1, y + 1), new Vector3(0, h0, y), new Vector3(0, bottom, y), y % 2 == 0 ? cliff : cliff2); }
            if (x1 == M.W) for (int y = y0; y < y1; y++) { float h0 = M.C(M.W, y) * k, h1 = M.C(M.W, y + 1) * k; tb.Quad(new Vector3(M.W, bottom, y), new Vector3(M.W, h0, y), new Vector3(M.W, h1, y + 1), new Vector3(M.W, bottom, y + 1), y % 2 == 0 ? cliff : cliff2); }
        }

        /// <summary>Quad lying on the tile surface between local (u0,v0)-(u1,v1), lifted by off.</summary>
        void QuadOn(MeshBuilder mb, int x, int y, float u0, float v0, float u1, float v1, Color32 col, float off)
        {
            Vector3 P(float u, float v) => new Vector3(x + u, Hs(x + u, y + v) + off, y + v);
            mb.Quad(P(u0, v0), P(u0, v1), P(u1, v1), P(u1, v0), col);
        }

        // ------------------------------ structures ------------------------------
        void StructureTile(int x, int y)
        {
            ref var t = ref M.At(x, y);
            if (t.Bridge) BridgeTile(x, y, ref t);
            if (t.Road != 0) RoadTile(x, y, ref t);
            if (t.Rail != 0) RailTile(x, y, ref t);
            float baseY = M.TileCenterHeight(x, y);
            Vector3 origin = new Vector3(x, baseY, y);
            uint seed = TileSeed(x, y) ^ t.Extra;
            switch (t.Struct)
            {
                case StructType.House:
                {
                    Dir face = Dir.S;
                    for (int k = 0; k < 4; k++)
                    {
                        Dir d = (Dir)((k + (t.Extra & 3)) & 3);
                        int nx = x + DirUtil.DX[(int)d], ny = y + DirUtil.DY[(int)d];
                        if (M.In(nx, ny) && M.At(nx, ny).Road != 0) { face = d; break; }
                    }
                    Models.PushTile(ob, origin, Models.FaceYaw(face));
                    Models.House(ob, t.Variant, seed);
                    ob.Pop();
                    break;
                }
                case StructType.Industry:
                {
                    var ind = W.Industries[t.StructId];
                    if (ind.X == x && ind.Y == y)
                    {
                        tmpChim.Clear();
                        ob.Push(Matrix4x4.Translate(new Vector3(x, M.C(x, y) * SimConst.HeightStep, y)));
                        Models.Industry(ob, ind.Type, ind.W, ind.H, (uint)(ind.Id * 7919 + 3), tmpChim);
                        ob.Pop();
                        foreach (var ch in tmpChim) Chimneys.Add((ch + new Vector3(x, M.C(x, y) * SimConst.HeightStep, y), ind.Id));
                    }
                    break;
                }
                case StructType.RailStation:
                    PlatformTile(x, y, ref t, origin);
                    break;
                case StructType.RoadStop:
                {
                    Dir axis = (Dir)t.Extra;
                    float yaw = axis.IsNS() ? 90f : 0f;
                    Models.PushTile(ob, origin, yaw);
                    if (t.Variant == (byte)StopKind.Bus) Models.BusStop(ob); else Models.TruckStop(ob);
                    ob.Pop();
                    if (t.Variant == (byte)StopKind.Bus)
                    {
                        Models.PushTile(ob, origin, yaw + 180f);
                        Models.BusStop(ob);
                        ob.Pop();
                    }
                    break;
                }
                case StructType.RailDepot:
                    Models.PushTile(ob, origin, Models.FaceYaw((Dir)t.Variant));
                    Models.RailDepot(ob);
                    ob.Pop();
                    break;
                case StructType.RoadDepot:
                    Models.PushTile(ob, origin, Models.FaceYaw((Dir)t.Variant));
                    Models.RoadDepot(ob);
                    ob.Pop();
                    break;
            }
            // trees
            if (t.Trees > 0 && t.Struct == StructType.None && t.Road == 0 && t.Rail == 0 && !t.Bridge && t.Terrain != TT.Sim.Terrain.Water)
            {
                uint s = TileSeed(x, y);
                int n = Mathf.Max(1, Mathf.RoundToInt(t.Trees * TreeDensity * (t.Trees >= 3 ? 1.3f : 1f)));
                bool conifers = M.MaxH(x, y) >= 7 || Models.Rand(s, 40) < 0.3f;
                for (int i = 0; i < n; i++)
                {
                    float u = 0.15f + Models.Rand(s, i * 2 + 10) * 0.7f, v = 0.15f + Models.Rand(s, i * 2 + 11) * 0.7f;
                    Models.Tree(ob, new Vector3(x + u, Hs(x + u, y + v), y + v), s + (uint)i * 101, conifers && Models.Rand(s, i + 60) < 0.8f);
                }
            }
        }

        // ------------------------------ roads ------------------------------
        void RoadTile(int x, int y, ref Tile t)
        {
            byte bits = t.Road;
            bool town = t.RoadOwner == Owner.Town;
            float off = t.Bridge ? 0.012f : 0.012f;
            Color32 asph = town ? Pal.AsphaltTown : Pal.Asphalt;
            float h0 = 0.27f, h1 = 0.73f;
            if (town && !t.Bridge && t.Struct == StructType.None)
            {
                QuadOn(ob, x, y, 0, 0, 1, 1, Pal.Pavement, 0.006f);
                // kerbs
                if ((bits & 1) == 0) QuadOn(ob, x, y, 0.2f, 0.73f, 0.8f, 0.78f, Pal.Kerb, 0.008f);
                if ((bits & 4) == 0) QuadOn(ob, x, y, 0.2f, 0.22f, 0.8f, 0.27f, Pal.Kerb, 0.008f);
                if ((bits & 2) == 0) QuadOn(ob, x, y, 0.73f, 0.2f, 0.78f, 0.8f, Pal.Kerb, 0.008f);
                if ((bits & 8) == 0) QuadOn(ob, x, y, 0.22f, 0.2f, 0.27f, 0.8f, Pal.Kerb, 0.008f);
                if (((x * 7 + y * 3) % 3) == 0) { var p = new Vector3(x + 0.14f, Hs(x + 0.14f, y + 0.14f), y + 0.14f); Models.Lamp(ob, p - new Vector3(x, 0, y) + new Vector3(x, 0, y), 0.3f); StreetLamps.Add(p + Vector3.up * 0.3f); }
            }
            QuadOn(ob, x, y, h0, h0, h1, h1, asph, off);
            if ((bits & 1) != 0) QuadOn(ob, x, y, h0, h1, h1, 1, asph, off);
            if ((bits & 4) != 0) QuadOn(ob, x, y, h0, 0, h1, h0, asph, off);
            if ((bits & 2) != 0) QuadOn(ob, x, y, h1, h0, 1, h1, asph, off);
            if ((bits & 8) != 0) QuadOn(ob, x, y, 0, h0, h0, h1, asph, off);
            // centre markings on straight sections
            if (bits == 0b0101) { QuadOn(ob, x, y, 0.49f, 0.1f, 0.51f, 0.35f, Pal.Marking, off + 0.002f); QuadOn(ob, x, y, 0.49f, 0.6f, 0.51f, 0.85f, Pal.Marking, off + 0.002f); }
            else if (bits == 0b1010) { QuadOn(ob, x, y, 0.1f, 0.49f, 0.35f, 0.51f, Pal.Marking, off + 0.002f); QuadOn(ob, x, y, 0.6f, 0.49f, 0.85f, 0.51f, Pal.Marking, off + 0.002f); }
            // level crossing furniture
            if (t.Rail != 0)
            {
                bool roadNS = bits == 0b0101;
                foreach (var (u, v) in roadNS ? new[] { (0.22f, 0.12f), (0.78f, 0.88f) } : new[] { (0.12f, 0.78f), (0.88f, 0.22f) })
                {
                    var p = new Vector3(x + u, Hs(x + u, y + v), y + v);
                    ob.Box(p + new Vector3(-0.012f, 0, -0.012f), p + new Vector3(0.012f, 0.14f, 0.012f), Pal.White);
                    ob.Emit = Models.NightLamp;
                    ob.Box(p + new Vector3(-0.02f, 0.12f, -0.02f), p + new Vector3(0.02f, 0.15f, 0.02f), Pal.Red);
                    ob.Emit = Vector2.zero;
                    ob.Box(p + new Vector3(-0.01f, 0.025f, -0.01f) + (roadNS ? new Vector3(0, 0, 0) : Vector3.zero), p + (roadNS ? new Vector3(u < 0.5f ? 0.25f : -0.25f, 0.035f, 0.01f) : new Vector3(0.01f, 0.035f, v < 0.5f ? 0.25f : -0.25f)), Pal.Red);
                }
            }
        }

        // ------------------------------ rails ------------------------------
        readonly List<Vector3> pts = new List<Vector3>(16);
        readonly List<Vector3> tans = new List<Vector3>(16);

        void RailTile(int x, int y, ref Tile t)
        {
            for (int p = 0; p < Track.PieceCount; p++)
            {
                if ((t.Rail & (1 << p)) == 0) continue;
                SamplePiece(x, y, p);
                // ballast
                Strip(ob, 0.19f, 0.008f, Pal.Ballast, MeshBuilder.Darken(Pal.Ballast, 0.8f), 0.02f);
            }
            for (int p = 0; p < Track.PieceCount; p++)
            {
                if ((t.Rail & (1 << p)) == 0) continue;
                SamplePiece(x, y, p);
                float len = Track.Length(p);
                int nSleep = Mathf.Max(3, Mathf.RoundToInt(len / 0.12f));
                for (int i = 0; i < nSleep; i++)
                {
                    float s = (i + 0.5f) / nSleep * len;
                    Vector2 lp = Track.Point(p, Track.A[p], s, out Vector2 d2);
                    float wx = x + lp.x, wz = y + lp.y;
                    var pos = new Vector3(wx, Hs(wx, wz) + 0.02f, wz);
                    ob.Push(Matrix4x4.TRS(pos, Quaternion.LookRotation(new Vector3(d2.x, 0, d2.y)), Vector3.one));
                    ob.Box(new Vector3(-0.12f, 0, -0.022f), new Vector3(0.12f, 0.014f, 0.022f), Pal.Sleeper);
                    ob.Pop();
                }
                RailLine(ob, -0.062f); RailLine(ob, 0.062f);
            }
        }

        void SamplePiece(int x, int y, int p)
        {
            pts.Clear(); tans.Clear();
            int n = p < 2 ? 2 : 8;
            float len = Track.Length(p);
            for (int i = 0; i <= n; i++)
            {
                float s = len * i / n;
                Vector2 lp = Track.Point(p, Track.A[p], s, out Vector2 d2);
                float wx = x + lp.x, wz = y + lp.y;
                pts.Add(new Vector3(wx, Hs(wx, wz), wz));
                tans.Add(new Vector3(d2.x, 0, d2.y));
            }
        }

        void Strip(MeshBuilder mb, float half, float off, Color32 col, Color32 side, float sideH)
        {
            for (int i = 0; i < pts.Count - 1; i++)
            {
                Vector3 r0 = new Vector3(tans[i].z, 0, -tans[i].x) * half, r1 = new Vector3(tans[i + 1].z, 0, -tans[i + 1].x) * half;
                Vector3 a = pts[i] - r0 + Vector3.up * (off + sideH), b = pts[i + 1] - r1 + Vector3.up * (off + sideH);
                Vector3 c = pts[i + 1] + r1 + Vector3.up * (off + sideH), d = pts[i] + r0 + Vector3.up * (off + sideH);
                mb.Quad(a, b, c, d, col);
                // sloped shoulders
                Vector3 r0w = r0 * 1.25f, r1w = r1 * 1.25f;
                mb.Quad(pts[i] - r0w + Vector3.up * off, pts[i + 1] - r1w + Vector3.up * off, b, a, side);
                mb.Quad(d, c, pts[i + 1] + r1w + Vector3.up * off, pts[i] + r0w + Vector3.up * off, side);
            }
        }

        void RailLine(MeshBuilder mb, float offset)
        {
            float w = 0.009f, h = 0.05f, base0 = 0.034f;
            for (int i = 0; i < pts.Count - 1; i++)
            {
                Vector3 r0 = new Vector3(tans[i].z, 0, -tans[i].x), r1 = new Vector3(tans[i + 1].z, 0, -tans[i + 1].x);
                Vector3 p0 = pts[i] + r0 * offset, p1 = pts[i + 1] + r1 * offset;
                Vector3 up0 = Vector3.up * h, b0 = Vector3.up * base0;
                mb.Quad(p0 - r0 * w + up0, p1 - r1 * w + up0, p1 + r1 * w + up0, p0 + r0 * w + up0, Pal.RailSteel);
                mb.Quad(p0 + r0 * w + b0, p0 + r0 * w + up0, p1 + r1 * w + up0, p1 + r1 * w + b0, Pal.RailSide);
                mb.Quad(p1 - r1 * w + b0, p1 - r1 * w + up0, p0 - r0 * w + up0, p0 - r0 * w + b0, Pal.RailSide);
            }
        }

        // ------------------------------ stations & bridges ------------------------------
        void PlatformTile(int x, int y, ref Tile t, Vector3 origin)
        {
            Dir axis = (Dir)t.Variant;
            float yaw = axis.IsNS() ? 0f : 90f;
            Models.PushTile(ob, origin, yaw);
            // platforms along local z on both sides of the track
            foreach (float side in new[] { -1f, 1f })
            {
                float xc = 0.5f + side * 0.35f;
                ob.Box(new Vector3(xc - 0.12f, 0, 0), new Vector3(xc + 0.12f, 0.055f, 1), Pal.Concrete, false, Pal.H(0xC9C4B8));
                ob.Box(new Vector3(xc - side * 0.12f - 0.006f, 0.055f, 0), new Vector3(xc - side * 0.12f + 0.006f, 0.058f, 1), Pal.Yellow);
                // canopy
                for (int k = 0; k < 2; k++) ob.Box(new Vector3(xc + side * 0.05f - 0.01f, 0.055f, 0.25f + k * 0.5f - 0.01f), new Vector3(xc + side * 0.05f + 0.01f, 0.3f, 0.25f + k * 0.5f + 0.01f), Pal.H(0x3E5A4A));
                ob.Box(new Vector3(xc - 0.13f, 0.3f, 0.02f), new Vector3(xc + 0.13f, 0.32f, 0.98f), Pal.H(0x5A7A5E), false, Pal.H(0x6E8E70));
                ob.Emit = Models.NightLamp;
                ob.Box(new Vector3(xc - 0.03f, 0.285f, 0.45f), new Vector3(xc + 0.03f, 0.3f, 0.55f), Pal.H(0xFFF2C8));
                ob.Emit = Vector2.zero;
                // benches
                ob.Box(new Vector3(xc + side * 0.06f - 0.02f, 0.055f, 0.6f), new Vector3(xc + side * 0.06f + 0.02f, 0.08f, 0.72f), Pal.Wood);
            }
            ob.Pop();
        }

        void BridgeTile(int x, int y, ref Tile t)
        {
            bool rail = t.Rail != 0;
            bool alongZ = rail ? (t.Rail & 1) != 0 : (t.Road & 0b0101) != 0;
            float deck = t.BridgeH * SimConst.HeightStep;
            Color32 girder = rail ? Pal.H(0x7B5A44) : Pal.H(0x9A9690);
            // deck slab following surface (ramps on heads)
            Vector3 P(float u, float v, float dy) => new Vector3(x + u, Hs(x + u, y + v) + dy, y + v);
            float a = 0.2f, b = 0.8f;
            if (alongZ)
            {
                ob.Quad(P(a, 0, -0.005f), P(a, 1, -0.005f), P(b, 1, -0.005f), P(b, 0, -0.005f), Pal.ConcreteDark);
                ob.Quad(P(a, 0, -0.07f), P(a, 1, -0.07f), P(a, 1, -0.005f), P(a, 0, -0.005f), girder);
                ob.Quad(P(b, 1, -0.07f), P(b, 0, -0.07f), P(b, 0, -0.005f), P(b, 1, -0.005f), girder);
                // railings
                foreach (float u in new[] { a, b }) ob.Quad(P(u, 0, 0.0f), P(u, 1, 0.0f), P(u, 1, 0.07f), P(u, 0, 0.07f), girder);
                foreach (float u in new[] { b, a }) ob.Quad(P(u, 1, 0.0f), P(u, 0, 0.0f), P(u, 0, 0.07f), P(u, 1, 0.07f), girder);
            }
            else
            {
                ob.Quad(P(0, a, -0.005f), P(0, b, -0.005f), P(1, b, -0.005f), P(1, a, -0.005f), Pal.ConcreteDark);
                ob.Quad(P(1, a, -0.07f), P(0, a, -0.07f), P(0, a, -0.005f), P(1, a, -0.005f), girder);
                ob.Quad(P(0, b, -0.07f), P(1, b, -0.07f), P(1, b, -0.005f), P(0, b, -0.005f), girder);
                foreach (float v in new[] { a, b }) ob.Quad(P(1, v, 0.0f), P(0, v, 0.0f), P(0, v, 0.07f), P(1, v, 0.07f), girder);
                foreach (float v in new[] { b, a }) ob.Quad(P(0, v, 0.0f), P(1, v, 0.0f), P(1, v, 0.07f), P(0, v, 0.07f), girder);
            }
            if (t.Variant == 0)
            {
                // pier down to the river bed
                float bed = M.MinH(x, y) * SimConst.HeightStep - 0.05f;
                ob.Box(new Vector3(x + 0.38f, bed, y + 0.38f), new Vector3(x + 0.62f, deck - 0.07f, y + 0.62f), Pal.ConcreteDark);
                if (rail)
                {
                    // truss
                    Color32 tr = Pal.H(0x6A4E3C);
                    if (alongZ) foreach (float u in new[] { a - 0.01f, b + 0.01f }) { ob.Box(new Vector3(x + u - 0.01f, deck, y), new Vector3(x + u + 0.01f, deck + 0.2f, y + 0.02f), tr); ob.Box(new Vector3(x + u - 0.01f, deck + 0.18f, y), new Vector3(x + u + 0.01f, deck + 0.2f, y + 1), tr); }
                    else foreach (float v in new[] { a - 0.01f, b + 0.01f }) { ob.Box(new Vector3(x, deck, y + v - 0.01f), new Vector3(x + 0.02f, deck + 0.2f, y + v + 0.01f), tr); ob.Box(new Vector3(x, deck + 0.18f, y + v - 0.01f), new Vector3(x + 1, deck + 0.2f, y + v + 0.01f), tr); }
                }
            }
        }
    }
}
