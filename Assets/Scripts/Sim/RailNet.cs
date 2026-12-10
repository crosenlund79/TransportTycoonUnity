using System;
using System.Collections.Generic;
using UnityEngine;

namespace TT.Sim
{
    /// <summary>A directed traversal of one track piece on one tile.</summary>
    public struct RailSeg : IEquatable<RailSeg>
    {
        public int Tile; public byte Piece; public Dir From;
        public RailSeg(int tile, int piece, Dir from) { Tile = tile; Piece = (byte)piece; From = from; }
        public Dir To => Track.Other(Piece, From);
        public float Length => Track.Length(Piece);
        public RailSeg Reversed => new RailSeg(Tile, Piece, To);
        public bool Equals(RailSeg o) => Tile == o.Tile && Piece == o.Piece && From == o.From;
        public override int GetHashCode() => Tile * 16 + Piece * 2 + (int)From;
        public int Node => Tile * 12 + Piece * 2 + (Track.A[Piece] == From ? 0 : 1);
        public static RailSeg FromNode(int node)
        {
            int tile = node / 12, r = node % 12, piece = r / 2;
            return new RailSeg(tile, piece, (r & 1) == 0 ? Track.A[piece] : Track.B[piece]);
        }
    }

    public sealed class RailNet
    {
        readonly World world;
        TileMap Map => world.Map;
        /// <summary>Signals keyed by edge; mask bit0 governs travel toward N/E, bit1 toward S/W.</summary>
        public readonly Dictionary<int, byte> Signals = new Dictionary<int, byte>();
        public int[] PieceBlock;
        public int BlockCount;
        public int[] BlockOcc = new int[16];
        public short[] PieceOcc;
        int builtVersion = -1;
        public int Version; // bumps on any topology / signal change

        public RailNet(World w)
        {
            world = w;
            PieceBlock = new int[w.Map.W * w.Map.H * Track.PieceCount];
            PieceOcc = new short[PieceBlock.Length];
        }

        public void Invalidate() { Version++; Map.RailVersion++; }

        // ---------------- edges & signals ----------------
        public int EdgeKey(int tile, Dir d)
        {
            int x = tile % Map.W, y = tile / Map.W;
            switch (d)
            {
                case Dir.N: return (y * Map.W + x) * 2;
                case Dir.E: return (y * Map.W + x) * 2 + 1;
                case Dir.S: return y > 0 ? ((y - 1) * Map.W + x) * 2 : -1 - tile * 4;
                default: return x > 0 ? (y * Map.W + x - 1) * 2 + 1 : -2 - tile * 4;
            }
        }
        public static int DirBit(Dir travel) => (travel == Dir.N || travel == Dir.E) ? 1 : 2;
        public byte SignalMaskAt(int tile, Dir exit) => Signals.TryGetValue(EdgeKey(tile, exit), out var m) ? m : (byte)0;
        public bool HasSignal(int tile, Dir exit) => Signals.ContainsKey(EdgeKey(tile, exit));
        /// <summary>Signal facing a train leaving 'tile' through edge 'exit'.</summary>
        public bool Governs(int tile, Dir exit) => (SignalMaskAt(tile, exit) & DirBit(exit)) != 0;
        /// <summary>A one-way signal pointing against this direction of travel: impassable.</summary>
        public bool Against(int tile, Dir exit)
        {
            byte m = SignalMaskAt(tile, exit);
            return m != 0 && (m & DirBit(exit)) == 0;
        }

        // ---------------- connectivity ----------------
        public bool CanExit(int tile, Dir d)
        {
            ref var t = ref Map.At(tile);
            if (t.Struct == StructType.RailDepot) return (Dir)t.Variant == d;
            return true;
        }
        public bool CanEnter(int tile, Dir fromEdge)
        {
            ref var t = ref Map.At(tile);
            if (t.Struct == StructType.RailDepot) return (Dir)t.Variant == fromEdge;
            return true;
        }

        /// <summary>Fill 'result' with all segments that may follow 'cur'.</summary>
        public void Successors(RailSeg cur, List<RailSeg> result)
        {
            result.Clear();
            Dir d = cur.To;
            if (!CanExit(cur.Tile, d)) return;
            int n = Map.Neighbor(cur.Tile, d);
            if (n < 0) return;
            Dir e = d.Opp();
            if (!CanEnter(n, e)) return;
            byte mask = Map.At(n).Rail;
            if (mask == 0) return;
            for (int p = 0; p < Track.PieceCount; p++)
                if ((mask & (1 << p)) != 0 && Track.Has(p, e)) result.Add(new RailSeg(n, p, e));
        }

        // ---------------- blocks ----------------
        int[] uf;
        int Find(int a) { while (uf[a] != a) { uf[a] = uf[uf[a]]; a = uf[a]; } return a; }
        void Union(int a, int b) { a = Find(a); b = Find(b); if (a != b) uf[a] = b; }

        public void EnsureBlocks()
        {
            if (builtVersion == Version) return;
            builtVersion = Version;
            int n = PieceBlock.Length;
            if (uf == null || uf.Length != n) uf = new int[n];
            for (int i = 0; i < n; i++) uf[i] = i;
            int tiles = Map.W * Map.H;
            for (int t = 0; t < tiles; t++)
            {
                byte mask = Map.Tiles[t].Rail;
                if (mask == 0) continue;
                for (int p = 0; p < Track.PieceCount; p++)
                {
                    if ((mask & (1 << p)) == 0) continue;
                    // same-tile conflicts (shared edge or diamond crossing)
                    for (int q = p + 1; q < Track.PieceCount; q++)
                        if ((mask & (1 << q)) != 0 && Track.Conflicts(p, q)) Union(t * 6 + p, t * 6 + q);
                    // across N and E edges (each inter-tile edge handled once)
                    for (int k = 0; k < 2; k++)
                    {
                        Dir d = k == 0 ? Dir.N : Dir.E;
                        if (!Track.Has(p, d)) continue;
                        int nb = Map.Neighbor(t, d);
                        if (nb < 0) continue;
                        if (Signals.ContainsKey(EdgeKey(t, d))) continue;
                        if (!CanExit(t, d) || !CanEnter(nb, d.Opp())) continue;
                        byte nm = Map.Tiles[nb].Rail;
                        for (int q = 0; q < Track.PieceCount; q++)
                            if ((nm & (1 << q)) != 0 && Track.Has(q, d.Opp())) Union(t * 6 + p, nb * 6 + q);
                    }
                }
            }
            var ids = new Dictionary<int, int>();
            for (int i = 0; i < n; i++)
            {
                int t = i / 6, p = i % 6;
                if ((Map.Tiles[t].Rail & (1 << p)) == 0) { PieceBlock[i] = -1; continue; }
                int r = Find(i);
                if (!ids.TryGetValue(r, out int id)) { id = ids.Count; ids[r] = id; }
                PieceBlock[i] = id;
            }
            BlockCount = ids.Count;
            if (BlockOcc.Length < BlockCount) BlockOcc = new int[Math.Max(BlockCount, BlockOcc.Length * 2)];
            Array.Clear(BlockOcc, 0, BlockOcc.Length);
            Array.Clear(PieceOcc, 0, PieceOcc.Length);
            foreach (var v in world.Vehicles)
                if (v is Train tr) tr.ReapplyOccupancy(world);
        }

        public int BlockOf(RailSeg s) => PieceBlock[s.Tile * 6 + s.Piece];
        public void Occupy(RailSeg s, int delta)
        {
            int i = s.Tile * 6 + s.Piece;
            PieceOcc[i] = (short)(PieceOcc[i] + delta);
            int b = PieceBlock[i];
            if (b >= 0 && b < BlockOcc.Length) BlockOcc[b] += delta;
        }
        /// <summary>Block on the far side of the edge leaving 'tile' via 'exit' (any piece touching that edge).</summary>
        public int BlockBeyond(int tile, Dir exit)
        {
            int n = Map.Neighbor(tile, exit);
            if (n < 0) return -1;
            byte m = Map.At(n).Rail; Dir e = exit.Opp();
            for (int p = 0; p < Track.PieceCount; p++)
                if ((m & (1 << p)) != 0 && Track.Has(p, e)) return PieceBlock[n * 6 + p];
            return -1;
        }
        /// <summary>For rendering: is the signal for this travel direction showing green?</summary>
        public bool SignalGreen(int tile, Dir exit)
        {
            EnsureBlocks();
            int b = BlockBeyond(tile, exit);
            return b < 0 || BlockOcc[b] <= 0;
        }

        // ---------------- path finding ----------------
        float[] g; int[] parent; int[] stamp; int curStamp;
        readonly MinHeap heap = new MinHeap();
        readonly List<RailSeg> succ = new List<RailSeg>();
        public int LastExpansions;

        /// <summary>
        /// A* from (and excluding) 'start'. 'isGoal' tests a segment. Returns null if unreachable.
        /// </summary>
        public List<RailSeg> FindPath(RailSeg start, Func<RailSeg, bool> isGoal, int hx, int hy, out float cost, int maxExpand = 120000)
        {
            cost = 0;
            int n = Map.W * Map.H * 12;
            if (g == null || g.Length != n) { g = new float[n]; parent = new int[n]; stamp = new int[n]; }
            curStamp++;
            heap.Clear();
            int sNode = start.Node;
            stamp[sNode] = curStamp; g[sNode] = 0; parent[sNode] = -1;
            heap.Push(sNode, 0);
            int expansions = 0;
            int found = -1;
            while (heap.Count > 0)
            {
                int node = heap.Pop(out float f);
                var seg = RailSeg.FromNode(node);
                float gc = g[node];
                if (node != sNode && isGoal(seg)) { found = node; break; }
                if (++expansions > maxExpand) break;
                if (Against(seg.Tile, seg.To)) continue;
                Successors(seg, succ);
                for (int i = 0; i < succ.Count; i++)
                {
                    var s2 = succ[i];
                    int nn = s2.Node;
                    float c = gc + s2.Length + (s2.Piece >= 2 ? 0.15f : 0f);
                    ref var t2 = ref Map.At(s2.Tile);
                    if (t2.Struct == StructType.RailStation) c += 0.3f;
                    if (stamp[nn] == curStamp && g[nn] <= c) continue;
                    stamp[nn] = curStamp; g[nn] = c; parent[nn] = node;
                    int tx = s2.Tile % Map.W, ty = s2.Tile / Map.W;
                    float h = hx >= 0 ? 0.7f * (Math.Abs(tx - hx) + Math.Abs(ty - hy)) : 0f;
                    heap.Push(nn, c + h);
                }
            }
            LastExpansions = expansions;
            if (found < 0) return null;
            cost = g[found];
            var path = new List<RailSeg>();
            for (int nd = found; nd != sNode && nd >= 0; nd = parent[nd]) path.Add(RailSeg.FromNode(nd));
            path.Reverse();
            return path;
        }
    }
}
