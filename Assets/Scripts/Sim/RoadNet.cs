using System;
using System.Collections.Generic;
using UnityEngine;

namespace TT.Sim
{
    /// <summary>A movement across one road tile: from an edge (or tile centre = 4) to an edge (or centre).</summary>
    public struct RoadSeg : IEquatable<RoadSeg>
    {
        public const byte Center = 4;
        public int Tile; public byte In; public byte Out;
        public RoadSeg(int tile, int inE, int outE) { Tile = tile; In = (byte)inE; Out = (byte)outE; }
        public float Length => RoadGeom.Len[In, Out];
        public bool Equals(RoadSeg o) => Tile == o.Tile && In == o.In && Out == o.Out;
        public override int GetHashCode() => Tile * 25 + In * 5 + Out;
    }

    public static class RoadGeom
    {
        public const float LaneOffset = 0.12f;
        const int Samples = 16;
        public static readonly float[,] Len = new float[5, 5];
        static readonly Vector2[,][] pts = new Vector2[5, 5][];
        static readonly float[,][] cum = new float[5, 5][];
        /// <summary>conflict[in1,out1,in2,out2]: movements physically cross.</summary>
        public static readonly bool[,,,] Conflict = new bool[5, 5, 5, 5];

        static Vector2 Right(Vector2 v) => new Vector2(v.y, -v.x);

        static RoadGeom()
        {
            for (int i = 0; i < 5; i++)
                for (int o = 0; o < 5; o++)
                {
                    var p = new Vector2[Samples + 1];
                    for (int k = 0; k <= Samples; k++) p[k] = Raw(i, o, k / (float)Samples);
                    pts[i, o] = p;
                    var c = new float[Samples + 1];
                    for (int k = 1; k <= Samples; k++) c[k] = c[k - 1] + Vector2.Distance(p[k - 1], p[k]);
                    cum[i, o] = c;
                    Len[i, o] = Mathf.Max(0.01f, c[Samples]);
                }
            for (int a = 0; a < 5; a++) for (int b = 0; b < 5; b++)
                    for (int c = 0; c < 5; c++) for (int d = 0; d < 5; d++)
                        {
                            if (a == c) { Conflict[a, b, c, d] = false; continue; }
                            float min = 99;
                            for (int k = 0; k <= Samples; k++)
                                for (int m = 0; m <= Samples; m++)
                                    min = Mathf.Min(min, Vector2.Distance(pts[a, b][k], pts[c, d][m]));
                            Conflict[a, b, c, d] = min < 0.16f;
                        }
        }

        static Vector2 Raw(int i, int o, float t)
        {
            Vector2 center = new Vector2(0.5f, 0.5f);
            if (i == 4 && o == 4) return center;
            if (i == 4)
            {
                Vector2 v = DirUtil.Vec((Dir)o);
                Vector2 p0 = center + Right(v) * LaneOffset, p1 = DirUtil.EdgeMid((Dir)o) + Right(v) * LaneOffset;
                return Vector2.Lerp(p0, p1, t);
            }
            Vector2 vin = -DirUtil.Vec((Dir)i);
            Vector2 a = DirUtil.EdgeMid((Dir)i) + Right(vin) * LaneOffset;
            if (o == 4)
            {
                Vector2 b = center + Right(vin) * LaneOffset;
                return Vector2.Lerp(a, b, t);
            }
            Vector2 vout = DirUtil.Vec((Dir)o);
            Vector2 e = DirUtil.EdgeMid((Dir)o) + Right(vout) * LaneOffset;
            if (o == i)
            {
                // U-turn: cubic Bezier looping through the tile centre
                Vector2 c1 = a + vin * 0.55f, c2 = e + vin * 0.55f;
                float u = 1 - t;
                return u * u * u * a + 3 * u * u * t * c1 + 3 * u * t * t * c2 + t * t * t * e;
            }
            if ((Dir)o == ((Dir)i).Opp()) return Vector2.Lerp(a, e, t);
            // 90 degree turn: quadratic Bezier with control at the lane intersection
            Vector2 ctrl;
            if (Mathf.Abs(vin.x) > 0.5f) ctrl = new Vector2(e.x, a.y); else ctrl = new Vector2(a.x, e.y);
            float w = 1 - t;
            return w * w * a + 2 * w * t * ctrl + t * t * e;
        }

        /// <summary>Local point at arc distance s along movement (in,out); dir is the unit heading.</summary>
        public static Vector2 Point(int i, int o, float s, out Vector2 dir)
        {
            var c = cum[i, o]; var p = pts[i, o];
            if (i == 4 && o == 4) { dir = Vector2.up; return p[0]; }
            s = Mathf.Clamp(s, 0, c[Samples]);
            int lo = 0, hi = Samples;
            while (hi - lo > 1) { int mid = (lo + hi) >> 1; if (c[mid] <= s) lo = mid; else hi = mid; }
            float seg = c[hi] - c[lo];
            float t = seg > 1e-5f ? (s - c[lo]) / seg : 0;
            dir = (p[hi] - p[lo]);
            if (dir.sqrMagnitude < 1e-8f) dir = Vector2.up; else dir.Normalize();
            return Vector2.Lerp(p[lo], p[hi], t);
        }
    }

    public sealed class RoadNet
    {
        readonly World world;
        TileMap Map => world.Map;
        public int Version;
        public RoadNet(World w) { world = w; }
        public void Invalidate() { Version++; Map.RoadVersion++; }

        public bool Has(int tile, Dir d) => (Map.At(tile).Road & (1 << (int)d)) != 0;

        public bool CanEnter(int tile, Dir fromEdge)
        {
            ref var t = ref Map.At(tile);
            if ((t.Road & (1 << (int)fromEdge)) == 0) return false;
            if (t.Struct == StructType.RoadDepot) return (Dir)t.Variant == fromEdge;
            return true;
        }

        float[] g; int[] parent; int[] stamp; int curStamp;
        readonly MinHeap heap = new MinHeap();

        /// <summary>
        /// A* for road vehicles. Node = tile*4 + entry edge. Start is the current segment's exit.
        /// Goal test receives the tile and entry edge. Returns segments after 'start' (last = goal tile).
        /// </summary>
        public List<RoadSeg> FindPath(RoadSeg start, Func<int, Dir, bool> isGoal, Func<int, Dir, byte> goalExit, int hx, int hy, int maxExpand = 80000)
        {
            int n = Map.W * Map.H * 4;
            if (g == null || g.Length != n) { g = new float[n]; parent = new int[n]; stamp = new int[n]; }
            curStamp++;
            heap.Clear();
            if (start.Out == RoadSeg.Center) return null;
            Dir firstExit = (Dir)start.Out;
            int firstTile = Map.Neighbor(start.Tile, firstExit);
            if (firstTile < 0 || !CanEnter(firstTile, firstExit.Opp())) return null;
            int sNode = firstTile * 4 + (int)firstExit.Opp();
            stamp[sNode] = curStamp; g[sNode] = start.Length; parent[sNode] = -1;
            heap.Push(sNode, 0);
            int found = -1, exp = 0;
            while (heap.Count > 0)
            {
                int node = heap.Pop(out _);
                int tile = node >> 2; Dir inE = (Dir)(node & 3);
                if (isGoal(tile, inE)) { found = node; break; }
                if (++exp > maxExpand) break;
                ref var t = ref Map.At(tile);
                if (t.Struct == StructType.RoadDepot) continue; // depots are dead ends
                int bits = t.Road;
                int connections = 0;
                for (int k = 0; k < 4; k++) if ((bits & (1 << k)) != 0) connections++;
                for (int k = 0; k < 4; k++)
                {
                    if ((bits & (1 << k)) == 0) continue;
                    Dir o = (Dir)k;
                    float c = g[node] + RoadGeom.Len[(int)inE, k];
                    if (o == inE)
                    {
                        // U-turns: cheap at dead ends, discouraged elsewhere
                        if (connections > 1) c += 6f;
                    }
                    else if (t.Struct == StructType.RoadStop) c += 0.4f;
                    int nt = Map.Neighbor(tile, o);
                    if (nt < 0 || !CanEnter(nt, o.Opp())) continue;
                    int nn = nt * 4 + (int)o.Opp();
                    if (stamp[nn] == curStamp && g[nn] <= c) continue;
                    stamp[nn] = curStamp; g[nn] = c; parent[nn] = node;
                    float h = hx >= 0 ? 0.8f * (Math.Abs(nt % Map.W - hx) + Math.Abs(nt / Map.W - hy)) : 0;
                    heap.Push(nn, c + h);
                }
            }
            if (found < 0) return null;
            var nodes = new List<int>();
            for (int nd = found; nd >= 0; nd = parent[nd]) nodes.Add(nd);
            nodes.Reverse();
            var path = new List<RoadSeg>(nodes.Count);
            for (int i = 0; i < nodes.Count; i++)
            {
                int tile = nodes[i] >> 2; int inE = nodes[i] & 3;
                int outE;
                if (i + 1 < nodes.Count)
                {
                    int nt = nodes[i + 1] >> 2;
                    outE = (int)DirFromTo(tile, nt);
                }
                else outE = goalExit(tile, (Dir)inE);
                path.Add(new RoadSeg(tile, inE, outE));
            }
            return path;
        }

        Dir DirFromTo(int a, int b)
        {
            int dx = b % Map.W - a % Map.W, dy = b / Map.W - a / Map.W;
            return DirUtil.FromDelta(dx, dy);
        }
    }
}
