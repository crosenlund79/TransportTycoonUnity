using System;
using System.Collections.Generic;
using UnityEngine;

namespace TT.Sim
{
    public enum Terrain : byte { Grass = 0, Rough = 1, Sand = 2, Rock = 3, Field = 4, Water = 5, Paved = 6 }
    public enum StructType : byte { None = 0, House = 1, Industry = 2, RailStation = 3, RoadStop = 4, RailDepot = 5, RoadDepot = 6 }
    public enum Owner : byte { None = 0, Town = 1, Company = 2 }

    public struct Tile
    {
        public Terrain Terrain;
        public byte Trees;        // 0..4 tree density
        public byte Road;         // edge bits (1<<Dir)
        public Owner RoadOwner;
        public byte Rail;         // rail piece bits (1<<RailPiece)
        public StructType Struct;
        public int StructId;      // station / depot / town (house) / industry id
        public byte Variant;      // house type, road stop kind (0 bus,1 truck), depot exit dir, industry part
        public byte Extra;        // rotation / decoration seed
        public bool Bridge;
        public sbyte BridgeH;     // deck height (levels)
    }

    public enum RailPiece : byte { NS = 0, EW = 1, NE = 2, SE = 3, SW = 4, NW = 5 }

    public static class Track
    {
        public static readonly Dir[] A = { Dir.N, Dir.E, Dir.N, Dir.S, Dir.S, Dir.N };
        public static readonly Dir[] B = { Dir.S, Dir.W, Dir.E, Dir.E, Dir.W, Dir.W };
        public const int PieceCount = 6;
        public const float CurveLen = Mathf.PI * 0.25f;

        public static bool IsStraight(int p) => p < 2;
        public static float Length(int p) => p < 2 ? 1f : CurveLen;
        public static bool Has(int p, Dir d) => A[p] == d || B[p] == d;
        public static Dir Other(int p, Dir d) => A[p] == d ? B[p] : A[p];
        public static int PieceFor(Dir a, Dir b)
        {
            for (int p = 0; p < PieceCount; p++) if ((A[p] == a && B[p] == b) || (A[p] == b && B[p] == a)) return p;
            return -1;
        }
        public static int StraightFor(Dir d) => d.IsNS() ? (int)RailPiece.NS : (int)RailPiece.EW;
        public static bool Conflicts(int p, int q)
        {
            if (p == q) return true;
            if (A[p] == A[q] || A[p] == B[q] || B[p] == A[q] || B[p] == B[q]) return true;
            return (p == 0 && q == 1) || (p == 1 && q == 0);
        }

        /// <summary>Local (0..1) position and heading along piece p travelling from edge 'from', at distance s.</summary>
        public static Vector2 Point(int p, Dir from, float s, out Vector2 dir)
        {
            Dir to = Other(p, from);
            Vector2 p0 = DirUtil.EdgeMid(from), p1 = DirUtil.EdgeMid(to);
            if (p < 2)
            {
                float t = Mathf.Clamp01(s);
                dir = (p1 - p0).normalized;
                return Vector2.Lerp(p0, p1, t);
            }
            Vector2 c = p0 + p1 - new Vector2(0.5f, 0.5f);
            float a0 = Mathf.Atan2(p0.y - c.y, p0.x - c.x);
            float a1 = Mathf.Atan2(p1.y - c.y, p1.x - c.x);
            float da = Mathf.DeltaAngle(a0 * Mathf.Rad2Deg, a1 * Mathf.Rad2Deg) * Mathf.Deg2Rad;
            float tt = Mathf.Clamp01(s / CurveLen);
            float a = a0 + da * tt;
            float sign = Mathf.Sign(da);
            dir = new Vector2(-Mathf.Sin(a), Mathf.Cos(a)) * sign;
            return c + 0.5f * new Vector2(Mathf.Cos(a), Mathf.Sin(a));
        }
    }

    public sealed class TileMap
    {
        public readonly int W, H;
        public readonly Tile[] Tiles;
        public readonly sbyte[] Corners; // (W+1)*(H+1)
        public const int ChunkSize = 16;
        public readonly int ChunksX, ChunksY;
        /// <summary>Per-chunk change counter for renderers.</summary>
        public readonly int[] ChunkVersion;
        public int RailVersion, RoadVersion, TerrainVersion;

        public TileMap(int w, int h)
        {
            W = w; H = h;
            Tiles = new Tile[w * h];
            Corners = new sbyte[(w + 1) * (h + 1)];
            ChunksX = (w + ChunkSize - 1) / ChunkSize; ChunksY = (h + ChunkSize - 1) / ChunkSize;
            ChunkVersion = new int[ChunksX * ChunksY];
        }

        public bool In(int x, int y) => x >= 0 && y >= 0 && x < W && y < H;
        public int Idx(int x, int y) => y * W + x;
        public int X(int idx) => idx % W;
        public int Y(int idx) => idx / W;
        public ref Tile At(int x, int y) => ref Tiles[y * W + x];
        public ref Tile At(int idx) => ref Tiles[idx];
        public int CornerIdx(int cx, int cy) => cy * (W + 1) + cx;
        public int C(int cx, int cy) => Corners[cy * (W + 1) + cx];
        public void SetC(int cx, int cy, int h) { Corners[cy * (W + 1) + cx] = (sbyte)h; }
        public int Neighbor(int idx, Dir d)
        {
            int x = idx % W + DirUtil.DX[(int)d], y = idx / W + DirUtil.DY[(int)d];
            return In(x, y) ? y * W + x : -1;
        }

        public void MarkDirty(int x, int y)
        {
            for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int xx = x + dx, yy = y + dy;
                    if (xx < -1 || yy < -1 || xx > W || yy > H) continue;
                    int cx = Mathf.Clamp(xx, 0, W - 1) / ChunkSize, cy = Mathf.Clamp(yy, 0, H - 1) / ChunkSize;
                    ChunkVersion[cy * ChunksX + cx]++;
                }
        }
        public int ChunkVersionSum() { int s = 0; for (int i = 0; i < ChunkVersion.Length; i++) s += ChunkVersion[i]; return s; }
        public void MarkAllDirty() { for (int i = 0; i < ChunkVersion.Length; i++) ChunkVersion[i]++; TerrainVersion++; RailVersion++; RoadVersion++; }

        // Corner order: 0=SW(x,y) 1=SE(x+1,y) 2=NE(x+1,y+1) 3=NW(x,y+1)
        public void TileCorners(int x, int y, out int sw, out int se, out int ne, out int nw)
        {
            sw = C(x, y); se = C(x + 1, y); ne = C(x + 1, y + 1); nw = C(x, y + 1);
        }
        public int MinH(int x, int y) { TileCorners(x, y, out var a, out var b, out var c, out var d); return Math.Min(Math.Min(a, b), Math.Min(c, d)); }
        public int MaxH(int x, int y) { TileCorners(x, y, out var a, out var b, out var c, out var d); return Math.Max(Math.Max(a, b), Math.Max(c, d)); }
        public bool IsFlat(int x, int y) { TileCorners(x, y, out var a, out var b, out var c, out var d); return a == b && b == c && c == d; }

        /// <summary>Corners (cx,cy) of an edge of tile (x,y).</summary>
        public void EdgeCorners(int x, int y, Dir d, out int c0x, out int c0y, out int c1x, out int c1y)
        {
            switch (d)
            {
                case Dir.N: c0x = x; c0y = y + 1; c1x = x + 1; c1y = y + 1; break;
                case Dir.E: c0x = x + 1; c0y = y; c1x = x + 1; c1y = y + 1; break;
                case Dir.S: c0x = x; c0y = y; c1x = x + 1; c1y = y; break;
                default: c0x = x; c0y = y; c1x = x; c1y = y + 1; break;
            }
        }
        public bool EdgeLevel(int x, int y, Dir d, out int h)
        {
            EdgeCorners(x, y, d, out var ax, out var ay, out var bx, out var by);
            int ha = C(ax, ay), hb = C(bx, by);
            h = Math.Max(ha, hb);
            return ha == hb;
        }
        /// <summary>True if tile is an even ramp rising/falling along the given axis (edges perpendicular to axis level, differ by 1).</summary>
        public bool IsRampAlong(int x, int y, Dir axis)
        {
            if (!EdgeLevel(x, y, axis, out int h1) || !EdgeLevel(x, y, axis.Opp(), out int h2)) return false;
            return Math.Abs(h1 - h2) == 1;
        }

        /// <summary>Terrain/structure surface height in world units at world (x,z).</summary>
        public float SurfaceHeight(float wx, float wz)
        {
            int x = Mathf.Clamp((int)Mathf.Floor(wx), 0, W - 1), y = Mathf.Clamp((int)Mathf.Floor(wz), 0, H - 1);
            ref var t = ref At(x, y);
            float u = Mathf.Clamp01(wx - x), v = Mathf.Clamp01(wz - y);
            if (t.Bridge)
            {
                if (t.Variant == 0) return t.BridgeH * SimConst.HeightStep;
                Dir d = (Dir)(t.Variant - 1); // ramp rises towards the water
                float k = d == Dir.N ? v : d == Dir.S ? 1 - v : d == Dir.E ? u : 1 - u;
                return (t.BridgeH - 1 + k) * SimConst.HeightStep;
            }
            TileCorners(x, y, out var sw, out var se, out var ne, out var nw);
            float h;
            // match the renderer's triangulation (diagonal SW-NE)
            if (u >= v) h = sw + (se - sw) * u + (ne - se) * v;
            else h = sw + (nw - sw) * v + (ne - nw) * u;
            return h * SimConst.HeightStep;
        }
        public float TileCenterHeight(int x, int y) => SurfaceHeight(x + 0.5f, y + 0.5f);

        /// <summary>A corner is locked if any tile touching it carries a structure, track, road or water.</summary>
        public bool CornerLocked(int cx, int cy)
        {
            for (int dy = -1; dy <= 0; dy++)
                for (int dx = -1; dx <= 0; dx++)
                {
                    int x = cx + dx, y = cy + dy;
                    if (!In(x, y)) continue;
                    ref var t = ref At(x, y);
                    if (t.Struct != StructType.None || t.Rail != 0 || t.Road != 0 || t.Terrain == Terrain.Water || t.Bridge) return true;
                }
            return false;
        }
        public bool IsBuildableLand(int x, int y)
        {
            ref var t = ref At(x, y);
            return t.Terrain != Terrain.Water && t.Struct == StructType.None && t.Rail == 0 && t.Road == 0 && !t.Bridge;
        }
    }
}
