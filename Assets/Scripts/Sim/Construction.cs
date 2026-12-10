using System;
using System.Collections.Generic;
using UnityEngine;

namespace TT.Sim
{
    public enum BuildTool : byte { None, Road, Rail, RailPiece, RailStation, BusStop, TruckStop, RailDepot, RoadDepot, Signal, Demolish }

    public sealed class PreviewTile
    {
        public int X, Y; public bool Ok = true;
        public byte Rail; public byte Road; public bool Bridge; public bool Demolish;
        public StructType Struct; public Dir Dir;
    }

    public sealed class BuildPlan
    {
        public BuildTool Tool;
        public bool Valid = true;
        public long Cost;
        public string Error;
        public string Summary;
        public readonly List<PreviewTile> Tiles = new List<PreviewTile>();
        public readonly Dictionary<int, int> Corners = new Dictionary<int, int>();
        public readonly HashSet<int> Locked = new HashSet<int>();
        public Action Apply;
        public void Fail(string why) { if (Valid) { Valid = false; Error = why; } }
        public PreviewTile Add(int x, int y) { var t = new PreviewTile { X = x, Y = y }; Tiles.Add(t); return t; }
    }

    public sealed class Construction
    {
        readonly World w;
        TileMap M => w.Map;
        public Construction(World world) { w = world; }

        // ---------------- height overlay ----------------
        int H(BuildPlan p, int cx, int cy) => p.Corners.TryGetValue(M.CornerIdx(cx, cy), out int h) ? h : M.C(cx, cy);
        bool Fixed(BuildPlan p, int cx, int cy) => p.Locked.Contains(M.CornerIdx(cx, cy)) || M.CornerLocked(cx, cy);
        void SetH(BuildPlan p, int cx, int cy, int h) { p.Corners[M.CornerIdx(cx, cy)] = h; }

        /// <summary>Make tile (x,y) flat, or (axis != null) an even ramp along the axis. Locks its corners.</summary>
        bool Shape(BuildPlan p, int x, int y, Dir? axis, out string err)
        {
            err = null;
            int[] cxs = { x, x + 1, x + 1, x }, cys = { y, y, y + 1, y + 1 };
            if (axis == null)
            {
                int target = int.MinValue; float sum = 0;
                for (int i = 0; i < 4; i++)
                {
                    int h = H(p, cxs[i], cys[i]); sum += h;
                    if (Fixed(p, cxs[i], cys[i]))
                    {
                        if (target != int.MinValue && target != h) { err = "Uneven ground next to existing structures — cannot level this tile"; return false; }
                        target = h;
                    }
                }
                if (target == int.MinValue) target = Mathf.RoundToInt(sum / 4f + 0.01f);
                for (int i = 0; i < 4; i++)
                {
                    int h = H(p, cxs[i], cys[i]);
                    if (h == target) continue;
                    if (Fixed(p, cxs[i], cys[i])) { err = "Uneven ground next to existing structures — cannot level this tile"; return false; }
                    if (Math.Abs(h - target) > 2) { err = "Ground is too steep here"; return false; }
                    SetH(p, cxs[i], cys[i], target);
                }
            }
            else
            {
                Dir a = axis.Value.IsNS() ? Dir.S : Dir.W, b = a.Opp();
                if (!LevelEdge(p, x, y, a, out int ha, out err) || !LevelEdge(p, x, y, b, out int hb, out err)) return false;
                if (Math.Abs(ha - hb) > 1)
                {
                    // pull a free edge towards the other
                    bool aFree = EdgeFree(p, x, y, a), bFree = EdgeFree(p, x, y, b);
                    if (bFree) { int nb = ha + Math.Sign(hb - ha); if (!ForceEdge(p, x, y, b, nb, out err)) return false; }
                    else if (aFree) { int na = hb + Math.Sign(ha - hb); if (!ForceEdge(p, x, y, a, na, out err)) return false; }
                    else { err = "Slope is too steep"; return false; }
                }
            }
            for (int i = 0; i < 4; i++) p.Locked.Add(M.CornerIdx(cxs[i], cys[i]));
            return true;
        }
        bool EdgeFree(BuildPlan p, int x, int y, Dir d)
        {
            M.EdgeCorners(x, y, d, out var ax, out var ay, out var bx, out var by);
            return !Fixed(p, ax, ay) && !Fixed(p, bx, by);
        }
        bool LevelEdge(BuildPlan p, int x, int y, Dir d, out int h, out string err)
        {
            err = null;
            M.EdgeCorners(x, y, d, out var ax, out var ay, out var bx, out var by);
            int ha = H(p, ax, ay), hb = H(p, bx, by);
            bool fa = Fixed(p, ax, ay), fb = Fixed(p, bx, by);
            if (ha == hb) { h = ha; return true; }
            if (fa && fb) { h = ha; err = "Uneven ground next to existing structures"; return false; }
            h = fa ? ha : fb ? hb : Mathf.RoundToInt((ha + hb) / 2f + 0.01f);
            if (!fa) { if (Math.Abs(ha - h) > 2) { err = "Ground is too steep here"; return false; } SetH(p, ax, ay, h); }
            if (!fb) { if (Math.Abs(hb - h) > 2) { err = "Ground is too steep here"; return false; } SetH(p, bx, by, h); }
            return true;
        }
        bool ForceEdge(BuildPlan p, int x, int y, Dir d, int h, out string err)
        {
            err = null;
            M.EdgeCorners(x, y, d, out var ax, out var ay, out var bx, out var by);
            foreach (var (cx, cy) in new[] { (ax, ay), (bx, by) })
            {
                int cur = H(p, cx, cy);
                if (cur == h) continue;
                if (Fixed(p, cx, cy)) { err = "Cannot adapt the ground here"; return false; }
                if (Math.Abs(cur - h) > 2) { err = "Ground is too steep here"; return false; }
                SetH(p, cx, cy, h);
            }
            return true;
        }
        long LandscapeCost(BuildPlan p)
        {
            long c = 0;
            foreach (var kv in p.Corners) c += Math.Abs(kv.Value - M.Corners[kv.Key]) * Prices.LandscapePerUnit;
            return c;
        }
        void CommitCorners(BuildPlan p)
        {
            foreach (var kv in p.Corners)
            {
                M.Corners[kv.Key] = (sbyte)kv.Value;
                int cx = kv.Key % (M.W + 1), cy = kv.Key / (M.W + 1);
                M.MarkDirty(Math.Min(cx, M.W - 1), Math.Min(cy, M.H - 1));
                if (cx > 0) M.MarkDirty(cx - 1, Math.Min(cy, M.H - 1));
            }
            if (p.Corners.Count > 0) M.TerrainVersion++;
        }

        // ---------------- drag lines ----------------
        public struct LineTile { public int X, Y; public int Prev, Next; } // -1 none, else Dir

        public static List<LineTile> Line(int x0, int y0, int x1, int y1)
        {
            var pts = new List<(int, int)>();
            int dx = x1 - x0, dy = y1 - y0;
            int x = x0, y = y0;
            pts.Add((x, y));
            if (Math.Abs(dx) >= Math.Abs(dy))
            {
                while (x != x1) { x += Math.Sign(dx); pts.Add((x, y)); }
                while (y != y1) { y += Math.Sign(dy); pts.Add((x, y)); }
            }
            else
            {
                while (y != y1) { y += Math.Sign(dy); pts.Add((x, y)); }
                while (x != x1) { x += Math.Sign(dx); pts.Add((x, y)); }
            }
            var res = new List<LineTile>();
            for (int i = 0; i < pts.Count; i++)
            {
                var lt = new LineTile { X = pts[i].Item1, Y = pts[i].Item2, Prev = -1, Next = -1 };
                if (i > 0) lt.Prev = (int)DirUtil.FromDelta(pts[i - 1].Item1 - lt.X, pts[i - 1].Item2 - lt.Y);
                if (i < pts.Count - 1) lt.Next = (int)DirUtil.FromDelta(pts[i + 1].Item1 - lt.X, pts[i + 1].Item2 - lt.Y);
                res.Add(lt);
            }
            return res;
        }

        bool NeighborRailFaces(int x, int y, Dir d)
        {
            int nx = x + DirUtil.DX[(int)d], ny = y + DirUtil.DY[(int)d];
            if (!M.In(nx, ny)) return false;
            byte m = M.At(nx, ny).Rail;
            for (int p = 0; p < 6; p++) if ((m & (1 << p)) != 0 && Track.Has(p, d.Opp())) return true;
            return false;
        }
        bool NeighborRoadFaces(int x, int y, Dir d)
        {
            int nx = x + DirUtil.DX[(int)d], ny = y + DirUtil.DY[(int)d];
            return M.In(nx, ny) && (M.At(nx, ny).Road & (1 << (int)d.Opp())) != 0;
        }

        string StructBlocker(ref Tile t)
        {
            switch (t.Struct)
            {
                case StructType.House: return "Town building in the way";
                case StructType.Industry: return "Industry in the way";
                case StructType.RailStation: return "Railway station in the way";
                case StructType.RoadStop: return "Road stop in the way";
                case StructType.RailDepot: case StructType.RoadDepot: return "Depot in the way";
            }
            return null;
        }

        // ---------------- ROAD ----------------
        public BuildPlan PlanRoad(int x0, int y0, int x1, int y1)
        {
            var p = new BuildPlan { Tool = BuildTool.Road };
            var line = Line(x0, y0, x1, y1);
            var bits = new byte[line.Count];
            if (line.Count == 1)
            {
                for (int d = 0; d < 4; d++) if (NeighborRoadFaces(x0, y0, (Dir)d)) bits[0] |= (byte)(1 << d);
                if (bits[0] == 0) { p.Add(x0, y0).Ok = false; p.Fail("Click and drag to lay a stretch of road"); return p; }
            }
            for (int i = 0; i < line.Count; i++)
            {
                var lt = line[i];
                if (lt.Prev >= 0) bits[i] |= (byte)(1 << lt.Prev);
                if (lt.Next >= 0) bits[i] |= (byte)(1 << lt.Next);
            }
            // auto-connect line ends to existing roads straight ahead
            if (line.Count > 1)
            {
                var a = line[0]; Dir back = ((Dir)a.Next).Opp();
                if (NeighborRoadFaces(a.X, a.Y, back)) bits[0] |= (byte)(1 << (int)back);
                var b = line[line.Count - 1]; Dir fwd = ((Dir)b.Prev).Opp();
                if (NeighborRoadFaces(b.X, b.Y, fwd)) bits[line.Count - 1] |= (byte)(1 << (int)fwd);
            }
            PlanLinear(p, line, bits, false);
            if (p.Valid && p.Cost == 0) p.Fail("Road already exists here");
            p.Summary = p.Valid ? $"Build road: {Money.Format(p.Cost)}" : p.Error;
            return p;
        }

        // ---------------- RAIL ----------------
        public BuildPlan PlanRail(int x0, int y0, int x1, int y1)
        {
            var p = new BuildPlan { Tool = BuildTool.Rail };
            var line = Line(x0, y0, x1, y1);
            var pieces = new byte[line.Count];
            for (int i = 0; i < line.Count; i++)
            {
                var lt = line[i];
                int prev = lt.Prev, next = lt.Next;
                if (prev < 0 && next < 0)
                {
                    // single tile: connect two neighbours if possible
                    var faces = new List<Dir>();
                    for (int d = 0; d < 4; d++) if (NeighborRailFaces(lt.X, lt.Y, (Dir)d)) faces.Add((Dir)d);
                    if (faces.Count >= 2) { prev = (int)faces[0]; next = (int)faces[1]; }
                    else if (faces.Count == 1) { prev = (int)faces[0]; next = (int)faces[0].Opp(); }
                    else { p.Add(lt.X, lt.Y).Ok = false; p.Fail("Click and drag to lay track (or use the track piece tool)"); return p; }
                }
                if (prev < 0) prev = (int)ChooseEndConnection(lt.X, lt.Y, (Dir)next);
                if (next < 0) next = (int)ChooseEndConnection(lt.X, lt.Y, (Dir)prev);
                int piece = Track.PieceFor((Dir)prev, (Dir)next);
                if (piece < 0) piece = Track.StraightFor((Dir)next);
                pieces[i] = (byte)(1 << piece);
            }
            PlanLinear(p, line, pieces, true);
            if (p.Valid && p.Cost == 0) p.Fail("Track already exists here");
            p.Summary = p.Valid ? $"Build railway: {Money.Format(p.Cost)}" : p.Error;
            return p;
        }

        /// <summary>For a line end that continues towards 'other', choose the edge to connect: straight behind, or a curve to a side track end.</summary>
        Dir ChooseEndConnection(int x, int y, Dir other)
        {
            Dir straight = other.Opp();
            if (NeighborRailFaces(x, y, straight)) return straight;
            if (M.At(x, y).Rail == 0)
            {
                if (NeighborRailFaces(x, y, other.Left())) return other.Left();
                if (NeighborRailFaces(x, y, other.Right())) return other.Right();
            }
            return straight;
        }

        public BuildPlan PlanRailPiece(int x, int y, int piece)
        {
            var p = new BuildPlan { Tool = BuildTool.RailPiece };
            var lt = new LineTile { X = x, Y = y, Prev = (int)Track.A[piece], Next = (int)Track.B[piece] };
            PlanLinear(p, new List<LineTile> { lt }, new[] { (byte)(1 << piece) }, true);
            if (p.Valid && p.Cost == 0) p.Fail("This track piece already exists");
            p.Summary = p.Valid ? $"Build track piece: {Money.Format(p.Cost)}" : p.Error;
            return p;
        }

        /// <summary>Shared road/rail line planning including bridges and level crossings.</summary>
        void PlanLinear(BuildPlan p, List<LineTile> line, byte[] want, bool rail)
        {
            long cost = 0;
            var applies = new List<Action>();
            int i = 0;
            while (i < line.Count)
            {
                var lt = line[i];
                var pt = p.Add(lt.X, lt.Y);
                if (rail) pt.Rail = want[i]; else pt.Road = want[i];
                if (!M.In(lt.X, lt.Y)) { pt.Ok = false; p.Fail("Outside the map"); i++; continue; }
                // ---- bridge: next tile(s) water ----
                int runEnd = -1;
                if (lt.Next >= 0 && i + 1 < line.Count && M.At(line[i + 1].X, line[i + 1].Y).Terrain == Terrain.Water && !M.At(line[i + 1].X, line[i + 1].Y).Bridge)
                {
                    runEnd = i + 1;
                    while (runEnd < line.Count && M.At(line[runEnd].X, line[runEnd].Y).Terrain == Terrain.Water) runEnd++;
                }
                if (runEnd > 0)
                {
                    cost += PlanBridge(p, line, i, runEnd, rail, applies);
                    i = runEnd + 1;
                    continue;
                }
                ref var t = ref M.At(lt.X, lt.Y);
                if (t.Terrain == Terrain.Water && !t.Bridge) { pt.Ok = false; p.Fail("Drag across the river from bank to bank to build a bridge"); i++; continue; }
                if (t.Bridge) { if (((rail ? t.Rail : t.Road) & want[i]) == want[i]) { i++; continue; } pt.Ok = false; p.Fail("Bridge in the way"); i++; continue; }
                string blocker = StructBlocker(ref t);
                byte have = rail ? t.Rail : t.Road;
                byte add = (byte)(want[i] & ~have);
                if (blocker != null)
                {
                    bool okStation = rail ? (t.Struct == StructType.RailStation && add == 0) : (t.Struct == StructType.RoadStop && add == 0);
                    bool okDepot = !rail && t.Struct == StructType.RoadDepot && add == 0;
                    bool okRDepot = rail && t.Struct == StructType.RailDepot && add == 0;
                    if (!okStation && !okDepot && !okRDepot) { pt.Ok = false; p.Fail(blocker); i++; continue; }
                    i++; continue;
                }
                if (add == 0) { i++; continue; }
                byte final = (byte)(have | want[i]);
                // level crossing rules
                if (rail && t.Road != 0)
                {
                    bool roadStraight = t.Road == 0b0101 || t.Road == 0b1010;
                    int piece = SinglePiece(final);
                    bool perpendicular = piece == 0 ? t.Road == 0b1010 : piece == 1 ? t.Road == 0b0101 : false;
                    if (!roadStraight || piece < 0 || !perpendicular) { pt.Ok = false; p.Fail("Railways may only cross straight roads at right angles"); i++; continue; }
                    cost += Prices.LevelCrossing;
                }
                if (!rail && t.Rail != 0)
                {
                    int piece = SinglePiece(t.Rail);
                    bool perpendicular = piece == 0 ? final == 0b1010 : piece == 1 ? final == 0b0101 : false;
                    if (piece < 0 || !perpendicular) { pt.Ok = false; p.Fail("Roads may only cross straight railway track at right angles"); i++; continue; }
                    cost += Prices.LevelCrossing;
                }
                // slope requirements
                Dir? axis = null;
                if (rail)
                {
                    int piece = SinglePiece(final);
                    if (piece == 0) axis = Dir.N; else if (piece == 1) axis = Dir.E;
                }
                else
                {
                    if (final == 0b0101 || final == 0b0001 || final == 0b0100) axis = Dir.N;
                    else if (final == 0b1010 || final == 0b0010 || final == 0b1000) axis = Dir.E;
                }
                if (t.Road != 0 && t.Rail != 0) axis = null;
                if (rail && t.Road != 0) axis = null;
                if (!rail && t.Rail != 0) axis = null;
                if (!Shape(p, lt.X, lt.Y, axis, out string err)) { pt.Ok = false; p.Fail(err); i++; continue; }
                if (t.Trees > 0) cost += Prices.ClearTree;
                int newParts = 0;
                for (int k = 0; k < (rail ? 6 : 4); k++) if ((add & (1 << k)) != 0) newParts++;
                cost += rail ? newParts * Prices.RailPiece : Prices.Road;
                int idx = M.Idx(lt.X, lt.Y);
                byte wantBits = want[i];
                applies.Add(() =>
                {
                    ref var tt = ref M.At(idx);
                    tt.Trees = 0;
                    if (rail) tt.Rail |= wantBits;
                    else { if (tt.Road == 0) tt.RoadOwner = Owner.Company; tt.Road |= wantBits; }
                    if (tt.Terrain == Terrain.Field) tt.Terrain = Terrain.Grass;
                    M.MarkDirty(M.X(idx), M.Y(idx));
                });
                i++;
            }
            cost += LandscapeCost(p);
            p.Cost = cost;
            p.Apply = () =>
            {
                CommitCorners(p);
                foreach (var a in applies) a();
                if (rail) w.Rail.Invalidate(); else w.Roads.Invalidate();
                w.CoverageDirty = true;
            };
        }

        static int SinglePiece(byte mask)
        {
            int found = -1;
            for (int k = 0; k < 6; k++) if ((mask & (1 << k)) != 0) { if (found >= 0) return -1; found = k; }
            return found;
        }

        long PlanBridge(BuildPlan p, List<LineTile> line, int head, int runEnd, bool rail, List<Action> applies)
        {
            var h0 = line[head];
            Dir d = (Dir)h0.Next;
            var pt0 = p.Tiles[p.Tiles.Count - 1];
            pt0.Bridge = true;
            if (runEnd >= line.Count) { pt0.Ok = false; p.Fail("Drag across to the far bank to build a bridge"); for (int k = head + 1; k < line.Count; k++) { var q = p.Add(line[k].X, line[k].Y); q.Ok = false; q.Bridge = true; } return 0; }
            for (int k = head + 1; k < runEnd; k++)
            {
                if ((Dir)line[k].Next != d && k < runEnd - 1) { p.Fail("Bridges must be straight"); }
                if (line[k].Prev >= 0 && (Dir)line[k].Prev != d.Opp()) p.Fail("Bridges must be straight");
            }
            var h1 = line[runEnd];
            if (h1.Prev >= 0 && (Dir)h1.Prev != d.Opp()) p.Fail("Bridges must be straight");
            int span = runEnd - head - 1;
            if (span > 10) p.Fail("Bridge too long (max 10 tiles over water)");
            // both heads must be clear land
            foreach (var hl in new[] { h0, h1 })
            {
                ref var t = ref M.At(hl.X, hl.Y);
                if (StructBlocker(ref t) != null || t.Rail != 0 || t.Road != 0 || t.Bridge) p.Fail("Bridge heads need open land on both banks");
            }
            // land-side edges determine the deck height
            if (!LevelEdge(p, h0.X, h0.Y, d.Opp(), out int hL0, out string err)) p.Fail(err);
            if (!LevelEdge(p, h1.X, h1.Y, d, out int hL1, out err)) p.Fail(err);
            if (p.Valid && hL0 != hL1)
            {
                if (EdgeFree(p, h1.X, h1.Y, d)) { if (!ForceEdge(p, h1.X, h1.Y, d, hL0, out err)) p.Fail(err); else hL1 = hL0; }
                else if (EdgeFree(p, h0.X, h0.Y, d.Opp())) { if (!ForceEdge(p, h0.X, h0.Y, d.Opp(), hL1, out err)) p.Fail(err); else hL0 = hL1; }
                else p.Fail("The river banks are at different heights here");
            }
            int deck = Math.Max(hL0, hL1) + 1;
            foreach (var hl in new[] { h0, h1 })
                for (int dy = 0; dy <= 1; dy++) for (int dx = 0; dx <= 1; dx++) p.Locked.Add(M.CornerIdx(hl.X + dx, hl.Y + dy));
            var pt1 = p.Add(h1.X, h1.Y); pt1.Bridge = true;
            var spanTiles = new List<int>();
            for (int k = head + 1; k < runEnd; k++)
            {
                var q = p.Add(line[k].X, line[k].Y); q.Bridge = true;
                if (rail) q.Rail = (byte)(1 << Track.StraightFor(d)); else q.Road = (byte)((1 << (int)d) | (1 << (int)d.Opp()));
                spanTiles.Add(M.Idx(line[k].X, line[k].Y));
            }
            byte railBits = (byte)(1 << Track.StraightFor(d));
            byte roadBits = (byte)((1 << (int)d) | (1 << (int)d.Opp()));
            pt0.Rail = pt1.Rail = rail ? railBits : (byte)0; pt0.Road = pt1.Road = rail ? (byte)0 : roadBits;
            if (!p.Valid) { pt0.Ok = pt1.Ok = false; foreach (var q in p.Tiles) if (q.Bridge) q.Ok = false; }
            int i0 = M.Idx(h0.X, h0.Y), i1 = M.Idx(h1.X, h1.Y);
            applies.Add(() =>
            {
                void Set(int idx, byte variant)
                {
                    ref var t = ref M.At(idx);
                    t.Bridge = true; t.BridgeH = (sbyte)deck; t.Variant = variant; t.Trees = 0;
                    if (rail) t.Rail = railBits; else { t.Road = roadBits; t.RoadOwner = Owner.Company; }
                    M.MarkDirty(M.X(idx), M.Y(idx));
                }
                Set(i0, (byte)(1 + (int)d));
                Set(i1, (byte)(1 + (int)d.Opp()));
                foreach (int s in spanTiles) Set(s, 0);
            });
            return (span + 2) * (rail ? Prices.BridgeRail : Prices.BridgeRoad);
        }

        // ---------------- STATIONS ----------------
        public BuildPlan PlanRailStation(int x0, int y0, int x1, int y1, Dir axisHint)
        {
            var p = new BuildPlan { Tool = BuildTool.RailStation };
            Dir axis = axisHint;
            if (x0 != x1 || y0 != y1) axis = Math.Abs(x1 - x0) >= Math.Abs(y1 - y0) ? Dir.E : Dir.N;
            if (axis.IsNS()) x1 = x0; else y1 = y0;
            var line = Line(x0, y0, x1, y1);
            if (line.Count > 10) { p.Fail("Platforms can be at most 10 tiles long"); }
            int piece = Track.StraightFor(axis);
            long cost = 0;
            var tiles = new List<int>();
            foreach (var lt in line)
            {
                var pt = p.Add(lt.X, lt.Y); pt.Struct = StructType.RailStation; pt.Dir = axis; pt.Rail = (byte)(1 << piece);
                if (!M.In(lt.X, lt.Y)) { pt.Ok = false; p.Fail("Outside the map"); continue; }
                ref var t = ref M.At(lt.X, lt.Y);
                if (t.Terrain == Terrain.Water || t.Bridge) { pt.Ok = false; p.Fail("Cannot build stations on water or bridges"); continue; }
                string b = StructBlocker(ref t);
                if (b != null) { pt.Ok = false; p.Fail(b); continue; }
                if (t.Road != 0) { pt.Ok = false; p.Fail("Road in the way"); continue; }
                if (t.Rail != 0 && t.Rail != (1 << piece)) { pt.Ok = false; p.Fail("Existing track must be straight and run along the platform"); continue; }
                if (!Shape(p, lt.X, lt.Y, null, out string err)) { pt.Ok = false; p.Fail(err); continue; }
                cost += Prices.RailStation + (t.Trees > 0 ? Prices.ClearTree : 0);
                tiles.Add(M.Idx(lt.X, lt.Y));
            }
            cost += LandscapeCost(p);
            p.Cost = cost;
            int join = FindJoinStation(line, 2);
            p.Summary = p.Valid ? $"Build railway station{(join >= 0 ? " (joins " + w.Stations[join].Name + ")" : "")}: {Money.Format(cost)}" : p.Error;
            p.Apply = () =>
            {
                CommitCorners(p);
                var st = join >= 0 ? w.Stations[join] : NewStation(line[0].X, line[0].Y);
                foreach (int idx in tiles)
                {
                    ref var t = ref M.At(idx);
                    t.Rail = (byte)(1 << piece); t.Struct = StructType.RailStation; t.StructId = st.Id; t.Variant = (byte)axis; t.Trees = 0;
                    st.Tiles.Add(idx);
                    M.MarkDirty(M.X(idx), M.Y(idx));
                }
                UpdateSign(st);
                w.Rail.Invalidate(); w.CoverageDirty = true;
            };
            return p;
        }

        public BuildPlan PlanRoadStop(int x, int y, StopKind kind, Dir axisHint)
        {
            var p = new BuildPlan { Tool = kind == StopKind.Bus ? BuildTool.BusStop : BuildTool.TruckStop };
            var pt = p.Add(x, y); pt.Struct = StructType.RoadStop;
            if (!M.In(x, y)) { p.Fail("Outside the map"); pt.Ok = false; return p; }
            ref var t = ref M.At(x, y);
            Dir axis = axisHint;
            if (t.Road == 0b0101) axis = Dir.N; else if (t.Road == 0b1010) axis = Dir.E;
            else if (t.Road != 0) { p.Fail("Road stops must be built on a straight piece of road"); pt.Ok = false; }
            else
            {
                // choose orientation from neighbouring roads
                bool ns = NeighborRoadFaces(x, y, Dir.N) || NeighborRoadFaces(x, y, Dir.S);
                bool ew = NeighborRoadFaces(x, y, Dir.E) || NeighborRoadFaces(x, y, Dir.W);
                if (ns && !ew) axis = Dir.N; else if (ew && !ns) axis = Dir.E;
            }
            pt.Dir = axis;
            pt.Road = axis.IsNS() ? (byte)0b0101 : (byte)0b1010;
            string b = StructBlocker(ref t);
            if (b != null) { p.Fail(b); pt.Ok = false; }
            if (t.Rail != 0 || t.Terrain == Terrain.Water || t.Bridge) { p.Fail("Cannot build a road stop here"); pt.Ok = false; }
            if (p.Valid && !Shape(p, x, y, null, out string err)) { p.Fail(err); pt.Ok = false; }
            long cost = (kind == StopKind.Bus ? Prices.BusStop : Prices.TruckStop) + (t.Road == 0 ? Prices.Road : 0) + (t.Trees > 0 ? Prices.ClearTree : 0) + LandscapeCost(p);
            p.Cost = cost;
            var line = new List<LineTile> { new LineTile { X = x, Y = y } };
            int join = FindJoinStation(line, 2);
            p.Summary = p.Valid ? $"Build {(kind == StopKind.Bus ? "bus stop" : "truck loading bay")}{(join >= 0 ? " (joins " + w.Stations[join].Name + ")" : "")}: {Money.Format(cost)}" : p.Error;
            int idx = M.Idx(x, y);
            byte bits = pt.Road;
            p.Apply = () =>
            {
                CommitCorners(p);
                var st = join >= 0 ? w.Stations[join] : NewStation(x, y);
                ref var tt = ref M.At(idx);
                if (tt.Road == 0) tt.RoadOwner = Owner.Company;
                tt.Road = bits; tt.Struct = StructType.RoadStop; tt.StructId = st.Id; tt.Variant = (byte)kind; tt.Extra = (byte)axis; tt.Trees = 0;
                st.Tiles.Add(idx);
                UpdateSign(st);
                M.MarkDirty(x, y);
                w.Roads.Invalidate(); w.CoverageDirty = true;
            };
            return p;
        }

        int FindJoinStation(List<LineTile> tiles, int dist)
        {
            foreach (var lt in tiles)
                for (int dy = -dist; dy <= dist; dy++)
                    for (int dx = -dist; dx <= dist; dx++)
                    {
                        int x = lt.X + dx, y = lt.Y + dy;
                        if (!M.In(x, y)) continue;
                        ref var t = ref M.At(x, y);
                        if ((t.Struct == StructType.RailStation || t.Struct == StructType.RoadStop) && w.GetStation(t.StructId) != null) return t.StructId;
                    }
            return -1;
        }

        static readonly string[] Suffixes = { "Central", "North", "South", "East", "West", "Junction", "Halt", "Market", "Exchange", "Park", "Bridge", "Lane", "Cross", "Yard" };

        Station NewStation(int x, int y)
        {
            var st = new Station { Id = w.Stations.Count, SignX = x, SignY = y };
            var town = w.NearestTown(x, y, out int td);
            string baseName = town?.Name ?? "Station";
            string name = null;
            Industry nearInd = null; int bestD = 7;
            foreach (var ind in w.Industries)
            {
                int d = Math.Abs(ind.CenterX - x) + Math.Abs(ind.CenterY - y);
                if (d < bestD) { bestD = d; nearInd = ind; }
            }
            var used = new HashSet<string>();
            foreach (var s in w.Stations) if (s != null) used.Add(s.Name);
            if (nearInd != null && !used.Contains(baseName + " " + nearInd.Def.Name)) name = baseName + " " + nearInd.Def.Name;
            if (name == null)
                foreach (var suf in Suffixes)
                    if (!used.Contains(baseName + " " + suf)) { name = baseName + " " + suf; break; }
            st.Name = name ?? (baseName + " #" + (w.StationCounter + 1));
            w.StationCounter++;
            w.Stations.Add(st);
            return st;
        }

        void UpdateSign(Station st)
        {
            if (st.Tiles.Count == 0) return;
            long sx = 0, sy = 0;
            foreach (int t in st.Tiles) { sx += M.X(t); sy += M.Y(t); }
            int cx = (int)(sx / st.Tiles.Count), cy = (int)(sy / st.Tiles.Count);
            // pick the actual tile closest to the centroid
            int best = st.Tiles[0], bd = int.MaxValue;
            foreach (int t in st.Tiles) { int d = Math.Abs(M.X(t) - cx) + Math.Abs(M.Y(t) - cy); if (d < bd) { bd = d; best = t; } }
            st.SignX = M.X(best); st.SignY = M.Y(best);
        }

        // ---------------- DEPOTS ----------------
        public BuildPlan PlanDepot(int x, int y, DepotKind kind, Dir exit)
        {
            var p = new BuildPlan { Tool = kind == DepotKind.Rail ? BuildTool.RailDepot : BuildTool.RoadDepot };
            var pt = p.Add(x, y); pt.Struct = kind == DepotKind.Rail ? StructType.RailDepot : StructType.RoadDepot;
            if (!M.In(x, y)) { p.Fail("Outside the map"); pt.Ok = false; return p; }
            // auto-orient towards an adjacent connection if the hint has none
            bool Faces(Dir d) => kind == DepotKind.Rail ? NeighborRailFaces(x, y, d) : NeighborRoadFaces(x, y, d) || (M.In(x + DirUtil.DX[(int)d], y + DirUtil.DY[(int)d]) && M.At(x + DirUtil.DX[(int)d], y + DirUtil.DY[(int)d]).Road != 0);
            if (!Faces(exit)) for (int k = 0; k < 4; k++) if (Faces((Dir)k)) { exit = (Dir)k; break; }
            pt.Dir = exit;
            ref var t = ref M.At(x, y);
            string b = StructBlocker(ref t);
            if (b != null) { p.Fail(b); pt.Ok = false; }
            if (t.Rail != 0 || t.Road != 0 || t.Terrain == Terrain.Water || t.Bridge) { p.Fail("Depots need open land"); pt.Ok = false; }
            if (p.Valid && !Shape(p, x, y, null, out string err)) { p.Fail(err); pt.Ok = false; }
            int nx = x + DirUtil.DX[(int)exit], ny = y + DirUtil.DY[(int)exit];
            bool connectRoad = kind == DepotKind.Road && M.In(nx, ny) && M.At(nx, ny).Road != 0 && (M.At(nx, ny).Road & (1 << (int)exit.Opp())) == 0;
            if (connectRoad)
            {
                ref var n = ref M.At(nx, ny);
                bool okN = n.Struct == StructType.None && n.Rail == 0 && !n.Bridge && M.IsFlat(nx, ny);
                if (!okN) connectRoad = false;
            }
            long cost = (kind == DepotKind.Rail ? Prices.RailDepot : Prices.RoadDepot) + (t.Trees > 0 ? Prices.ClearTree : 0) + LandscapeCost(p);
            p.Cost = cost;
            p.Summary = p.Valid ? $"Build {(kind == DepotKind.Rail ? "railway" : "road vehicle")} depot facing {DirUtil.Name(exit)}: {Money.Format(cost)}  (R to rotate)" : p.Error;
            p.Apply = () =>
            {
                CommitCorners(p);
                var town = w.NearestTown(x, y, out _);
                var d = new Depot { Id = w.Depots.Count, Kind = kind, X = x, Y = y, Exit = exit, Name = (town?.Name ?? "") + (kind == DepotKind.Rail ? " Rail Depot" : " Garage") };
                w.Depots.Add(d);
                ref var tt = ref M.At(x, y);
                tt.Struct = kind == DepotKind.Rail ? StructType.RailDepot : StructType.RoadDepot;
                tt.StructId = d.Id; tt.Variant = (byte)exit; tt.Trees = 0;
                if (kind == DepotKind.Rail) { tt.Rail = (byte)(1 << Track.StraightFor(exit)); w.Rail.Invalidate(); }
                else
                {
                    tt.Road = (byte)(1 << (int)exit); tt.RoadOwner = Owner.Company;
                    if (connectRoad) { M.At(nx, ny).Road |= (byte)(1 << (int)exit.Opp()); M.MarkDirty(nx, ny); }
                    w.Roads.Invalidate();
                }
                M.MarkDirty(x, y);
            };
            return p;
        }

        // ---------------- SIGNALS ----------------
        /// <summary>Cycle the signal on the edge of tile (x,y) nearest to local point (u,v).</summary>
        public BuildPlan PlanSignal(int x, int y, float u, float v)
        {
            var p = new BuildPlan { Tool = BuildTool.Signal };
            var pt = p.Add(x, y);
            if (!M.In(x, y)) { p.Fail("Outside the map"); pt.Ok = false; return p; }
            ref var t = ref M.At(x, y);
            if (t.Rail == 0) { p.Fail("Signals must be placed on railway track"); pt.Ok = false; return p; }
            if (t.Struct == StructType.RailDepot) { p.Fail("Signals cannot be placed at depots"); pt.Ok = false; return p; }
            // candidate edges: those used by track on this tile and connected on the other side
            Dir best = Dir.N; float bd = float.MaxValue; bool found = false;
            for (int k = 0; k < 4; k++)
            {
                Dir d = (Dir)k;
                bool used = false; for (int q = 0; q < 6; q++) if ((t.Rail & (1 << q)) != 0 && Track.Has(q, d)) used = true;
                if (!used || !NeighborRailFaces(x, y, d)) continue;
                int nx = x + DirUtil.DX[k], ny = y + DirUtil.DY[k];
                if (M.At(nx, ny).Struct == StructType.RailDepot) continue;
                float dd = (DirUtil.EdgeMid(d) - new Vector2(u, v)).sqrMagnitude;
                if (dd < bd) { bd = dd; best = d; found = true; }
            }
            if (!found) { p.Fail("Signals need connected track on both sides of a tile edge"); pt.Ok = false; return p; }
            int key = w.Rail.EdgeKey(M.Idx(x, y), best);
            byte cur = w.Rail.Signals.TryGetValue(key, out var m) ? m : (byte)0;
            byte towards = (byte)RailNet.DirBit(best), away = (byte)RailNet.DirBit(best.Opp());
            byte next; string desc;
            if (cur == 0) { next = towards; desc = $"one-way signal for trains heading {DirUtil.Name(best)}"; }
            else if (cur == towards) { next = away; desc = $"one-way signal for trains heading {DirUtil.Name(best.Opp())}"; }
            else if (cur == away) { next = 3; desc = "two-way signal"; }
            else { next = 0; desc = "remove signal"; }
            pt.Dir = best;
            p.Cost = next == 0 ? Prices.DemolishSignal : (cur == 0 ? Prices.Signal : 0);
            p.Summary = $"Click to place {desc}: {Money.Format(p.Cost)}  (click again to cycle)";
            p.Apply = () =>
            {
                if (next == 0) w.Rail.Signals.Remove(key); else w.Rail.Signals[key] = next;
                w.Rail.Invalidate();
                M.MarkDirty(x, y);
            };
            return p;
        }

        // ---------------- DEMOLISH ----------------
        public BuildPlan PlanDemolish(int x0, int y0, int x1, int y1)
        {
            var p = new BuildPlan { Tool = BuildTool.Demolish };
            int ax = Math.Min(x0, x1), bx = Math.Max(x0, x1), ay = Math.Min(y0, y1), by = Math.Max(y0, y1);
            if ((bx - ax + 1) * (by - ay + 1) > 400) { p.Fail("Area too large (max 400 tiles)"); return p; }
            var applies = new List<Action>();
            long cost = 0;
            var bridgesDone = new HashSet<int>();
            string lastIssue = null;
            int ok = 0;
            for (int y = ay; y <= by; y++)
                for (int x = ax; x <= bx; x++)
                {
                    if (!M.In(x, y)) continue;
                    int idx = M.Idx(x, y);
                    ref var t = ref M.At(idx);
                    var pt = p.Add(x, y); pt.Demolish = true;
                    string issue = null; long c = 0; Action a = null;
                    if (t.Struct == StructType.House) issue = "Town buildings cannot be demolished";
                    else if (t.Struct == StructType.Industry) issue = "Industries cannot be demolished";
                    else if (t.Bridge)
                    {
                        if (bridgesDone.Contains(idx)) { continue; }
                        if (t.RoadOwner == Owner.Town && t.Road != 0) issue = "This bridge belongs to the town";
                        else
                        {
                            var spanTiles = BridgeTiles(idx);
                            foreach (int s in spanTiles) bridgesDone.Add(s);
                            foreach (int s in spanTiles) if (w.TrainOnTile(s) || w.RoadVehiclesOn(s) > 0) issue = "A vehicle is on the bridge";
                            if (issue == null)
                            {
                                c = Prices.DemolishBridge * spanTiles.Count;
                                a = () =>
                                {
                                    foreach (int s in spanTiles)
                                    {
                                        ref var bt = ref M.At(s);
                                        RemoveSignalsAround(s);
                                        bt.Bridge = false; bt.Rail = 0; bt.Road = 0; bt.RoadOwner = Owner.None; bt.Variant = 0;
                                        M.MarkDirty(M.X(s), M.Y(s));
                                    }
                                    w.Rail.Invalidate(); w.Roads.Invalidate();
                                };
                            }
                        }
                    }
                    else if (t.Struct == StructType.RailStation || t.Struct == StructType.RoadStop)
                    {
                        if (w.TrainOnTile(idx) || w.RoadVehiclesOn(idx) > 0) issue = "A vehicle is in the station";
                        else
                        {
                            c = Prices.DemolishStation;
                            bool railSt = t.Struct == StructType.RailStation;
                            a = () =>
                            {
                                ref var st2 = ref M.At(idx);
                                var st = w.GetStation(st2.StructId);
                                st2.Struct = StructType.None; st2.StructId = 0; st2.Variant = 0; st2.Extra = 0;
                                if (railSt) { RemoveSignalsAround(idx); st2.Rail = 0; w.Rail.Invalidate(); }
                                else w.Roads.Invalidate();
                                if (st != null)
                                {
                                    st.Tiles.Remove(idx);
                                    if (st.Tiles.Count == 0) { w.Stations[st.Id] = null; w.Notify($"{st.Name} has been closed. Vehicles with orders for it will report an invalid order.", NoticeKind.Info); }
                                    else UpdateSign(st);
                                }
                                w.CoverageDirty = true;
                                M.MarkDirty(M.X(idx), M.Y(idx));
                            };
                        }
                    }
                    else if (t.Struct == StructType.RailDepot || t.Struct == StructType.RoadDepot)
                    {
                        int did = t.StructId;
                        bool busy = false;
                        foreach (var v in w.Vehicles) if (v.State == VState.InDepot && v.DepotId == did) busy = true;
                        if (busy) issue = "Depot contains vehicles — sell or move them first";
                        else if (w.TrainOnTile(idx) || w.RoadVehiclesOn(idx) > 0) issue = "A vehicle is in the depot entrance";
                        else
                        {
                            c = Prices.DemolishDepot;
                            bool rd = t.Struct == StructType.RailDepot;
                            a = () =>
                            {
                                ref var dt = ref M.At(idx);
                                dt.Struct = StructType.None; dt.StructId = 0; dt.Variant = 0;
                                if (rd) { RemoveSignalsAround(idx); dt.Rail = 0; w.Rail.Invalidate(); } else { dt.Road = 0; dt.RoadOwner = Owner.None; w.Roads.Invalidate(); }
                                w.Depots[did] = null;
                                M.MarkDirty(M.X(idx), M.Y(idx));
                            };
                        }
                    }
                    else if (t.Rail != 0)
                    {
                        if (w.TrainOnTile(idx)) issue = "A train is on this track";
                        else
                        {
                            int pieces = 0; for (int k = 0; k < 6; k++) if ((t.Rail & (1 << k)) != 0) pieces++;
                            c = Prices.DemolishRail * pieces;
                            a = () => { RemoveSignalsAround(idx); M.At(idx).Rail = 0; w.Rail.Invalidate(); M.MarkDirty(M.X(idx), M.Y(idx)); };
                        }
                    }
                    else if (t.Road != 0)
                    {
                        if (t.RoadOwner == Owner.Town) issue = "Town roads belong to the town and cannot be removed";
                        else if (w.RoadVehiclesOn(idx) > 0) issue = "A vehicle is on this road";
                        else
                        {
                            c = Prices.DemolishRoad;
                            a = () =>
                            {
                                ref var rt = ref M.At(idx);
                                // also remove the matching half-connections on neighbours that only pointed here? keep them (dead ends are valid)
                                rt.Road = 0; rt.RoadOwner = Owner.None; w.Roads.Invalidate(); M.MarkDirty(M.X(idx), M.Y(idx));
                            };
                        }
                    }
                    else if (t.Trees > 0)
                    {
                        c = Prices.ClearTree;
                        a = () => { M.At(idx).Trees = 0; M.MarkDirty(M.X(idx), M.Y(idx)); };
                    }
                    else { pt.Ok = true; continue; }
                    if (issue != null) { pt.Ok = false; lastIssue = issue; continue; }
                    cost += c; applies.Add(a); ok++;
                }
            p.Cost = cost;
            if (ok == 0) p.Fail(lastIssue ?? "Nothing to demolish here");
            p.Summary = p.Valid ? $"Demolish: {Money.Format(cost)}" + (lastIssue != null ? $"  (some tiles skipped: {lastIssue})" : "") : p.Error;
            p.Apply = () => { foreach (var a in applies) a(); w.CoverageDirty = true; };
            return p;
        }

        List<int> BridgeTiles(int idx)
        {
            var res = new List<int> { idx };
            ref var t = ref M.At(idx);
            Dir axis = t.Rail != 0 ? ((t.Rail & 1) != 0 ? Dir.N : Dir.E) : ((t.Road & 0b0101) != 0 ? Dir.N : Dir.E);
            foreach (var d in new[] { axis, axis.Opp() })
            {
                int cur = idx;
                for (int guard = 0; guard < 16; guard++)
                {
                    ref var ct = ref M.At(cur);
                    if (ct.Variant != 0 && ct.Variant - 1 != (int)d) break; // a head only extends towards its water side
                    int n = M.Neighbor(cur, d);
                    if (n < 0 || !M.At(n).Bridge) break;
                    res.Add(n); cur = n;
                    if (M.At(n).Variant != 0) break; // reached the far head
                }
            }
            return res;
        }

        void RemoveSignalsAround(int tile)
        {
            for (int k = 0; k < 4; k++) w.Rail.Signals.Remove(w.Rail.EdgeKey(tile, (Dir)k));
        }

        // ---------------- execution ----------------
        public bool Execute(BuildPlan p, out string error)
        {
            error = null;
            if (p == null || !p.Valid) { error = p?.Error ?? "Nothing to build"; return false; }
            if (!w.CanAfford(p.Cost)) { error = $"Not enough money — this costs {Money.Format(p.Cost)} but you have {Money.Format(w.Company.Money)}. Take a loan in the finance window."; return false; }
            p.Apply?.Invoke();
            if (w.CoverageDirty) w.RebuildCoverage(); // station flags and catchment are correct immediately, even while paused
            w.Company.Book(Ledger.Construction, -p.Cost);
            if (p.Tiles.Count > 0)
                w.PlaySound(p.Tool == BuildTool.Demolish ? "demolish" : "build", p.Tiles[0].X, p.Tiles[0].Y);
            return true;
        }

        // ---------------- generation helpers (no cost) ----------------
        /// <summary>Force a town road along a straight/L line, adapting terrain where allowed. Used by the map generator.</summary>
        public bool ForceRoad(int x0, int y0, int x1, int y1, Owner owner)
        {
            var plan = PlanRoad(x0, y0, x1, y1);
            if (!plan.Valid) return false;
            plan.Apply();
            foreach (var t in plan.Tiles)
            {
                if (!M.In(t.X, t.Y)) continue;
                ref var tt = ref M.At(t.X, t.Y);
                if (tt.Road != 0) tt.RoadOwner = owner;
            }
            return true;
        }
    }
}
