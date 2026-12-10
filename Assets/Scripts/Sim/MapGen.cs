using System;
using System.Collections.Generic;
using UnityEngine;

namespace TT.Sim
{
    public static class MapGen
    {
        public const int DefaultSize = 128;

        public static World Generate(int seed, GameRules rules = null, int size = DefaultSize)
        {
            var w = new World(size, size, seed);
            if (rules != null) w.Rules = rules;
            var rng = new Rng((ulong)(uint)seed * 31337UL + 99);
            var m = w.Map;
            var fixedC = new bool[(size + 1) * (size + 1)];

            GenerateHeights(m, seed);
            var river = CarveRiver(m, rng, fixedC, seed);
            Relax(m, fixedC, 40);
            var cons = new Construction(w);

            PlaceTowns(w, rng, fixedC);
            Relax(m, fixedC, 40);
            foreach (var t in w.Towns) BuildTown(w, cons, rng, t);
            ConnectTowns(w, cons, rng);
            PinStructures(m, fixedC);
            PlaceIndustries(w, rng, fixedC, river);
            Decorate(w, rng, seed);

            foreach (var t in w.Towns) w.RecountTown(t);
            w.Company.Money = w.Rules.StartingMoney;
            w.Rail.Invalidate(); w.Roads.Invalidate();
            w.RebuildCoverage();
            m.MarkAllDirty();
            w.Notices.Clear();
            w.Notify($"Welcome to {w.Company.Name}! You have {Money.Format(w.Company.Money)} to build your first transport routes. Open the guide (? button) for tips.", NoticeKind.Info);
            return w;
        }

        // ---------------- terrain ----------------
        static void GenerateHeights(TileMap m, int seed)
        {
            var n1 = new Noise2D(seed);
            var n2 = new Noise2D(seed + 1013);
            for (int cy = 0; cy <= m.H; cy++)
                for (int cx = 0; cx <= m.W; cx++)
                {
                    float e = n1.Fbm(cx * 0.028f, cy * 0.028f, 5);
                    float hill = Mathf.Clamp01(n2.Fbm(cx * 0.011f + 50, cy * 0.011f + 50, 2) * 1.8f + 0.45f);
                    // plains where hill ~ 0, rolling hills and higher ridges where hill ~ 1
                    float h = 4.5f + e * (6f + 26f * hill) + hill * 2.5f;
                    m.SetC(cx, cy, Mathf.Clamp(Mathf.RoundToInt(h), 1, 15));
                }
        }

        /// <summary>Enforce |dh| &lt;= 1 between neighbouring corners (keeping fixed corners).</summary>
        public static void Relax(TileMap m, bool[] fixedC, int passes)
        {
            int W = m.W + 1, H = m.H + 1;
            for (int pass = 0; pass < passes; pass++)
            {
                bool changed = false;
                bool rev = (pass & 1) == 1;
                for (int yy = 0; yy < H; yy++)
                    for (int xx = 0; xx < W; xx++)
                    {
                        int x = rev ? W - 1 - xx : xx, y = rev ? H - 1 - yy : yy;
                        int i = y * W + x;
                        if (fixedC[i]) continue;
                        int lo = int.MinValue, hi = int.MaxValue;
                        if (x > 0) { lo = Math.Max(lo, m.Corners[i - 1] - 1); hi = Math.Min(hi, m.Corners[i - 1] + 1); }
                        if (x < W - 1) { lo = Math.Max(lo, m.Corners[i + 1] - 1); hi = Math.Min(hi, m.Corners[i + 1] + 1); }
                        if (y > 0) { lo = Math.Max(lo, m.Corners[i - W] - 1); hi = Math.Min(hi, m.Corners[i - W] + 1); }
                        if (y < H - 1) { lo = Math.Max(lo, m.Corners[i + W] - 1); hi = Math.Min(hi, m.Corners[i + W] + 1); }
                        int h = m.Corners[i];
                        int nh = lo <= hi ? Mathf.Clamp(h, lo, hi) : (lo + hi) / 2;
                        if (nh != h) { m.Corners[i] = (sbyte)nh; changed = true; }
                    }
                if (!changed) break;
            }
        }

        /// <summary>Returns per-tile side of river: 0 = water, 1 = west/south side, 2 = east/north side.</summary>
        static byte[] CarveRiver(TileMap m, Rng rng, bool[] fixedC, int seed)
        {
            var noise = new Noise2D(seed + 77);
            bool vertical = rng.Chance(0.5f);
            int len = vertical ? m.H : m.W;
            int across = vertical ? m.W : m.H;
            float c0 = rng.Range(across * 0.32f, across * 0.68f);
            int prev = -1;
            var side = new byte[m.W * m.H];
            for (int a = 0; a < len; a++)
            {
                float off = noise.Fbm(a * 0.025f, 3.3f, 3) * across * 0.42f;
                int c = Mathf.Clamp(Mathf.RoundToInt(c0 + off), 4, across - 6);
                int from = prev < 0 ? c : Math.Min(prev, c), to = prev < 0 ? c : Math.Max(prev, c);
                for (int k = from; k <= to + 1; k++)
                {
                    int x = vertical ? k : a, y = vertical ? a : k;
                    if (!m.In(x, y)) continue;
                    m.At(x, y).Terrain = Terrain.Water;
                }
                prev = c;
            }
            for (int y = 0; y < m.H; y++)
                for (int x = 0; x < m.W; x++)
                    if (m.At(x, y).Terrain == Terrain.Water)
                        for (int dy = 0; dy <= 1; dy++) for (int dx = 0; dx <= 1; dx++)
                            { m.SetC(x + dx, y + dy, 0); fixedC[m.CornerIdx(x + dx, y + dy)] = true; }
            // classify sides by scanning across
            for (int a = 0; a < len; a++)
            {
                byte s = 1;
                for (int k = 0; k < across; k++)
                {
                    int x = vertical ? k : a, y = vertical ? a : k;
                    if (m.At(x, y).Terrain == Terrain.Water) { side[m.Idx(x, y)] = 0; s = 2; }
                    else side[m.Idx(x, y)] = s;
                }
            }
            return side;
        }

        static void PinStructures(TileMap m, bool[] fixedC)
        {
            for (int y = 0; y < m.H; y++)
                for (int x = 0; x < m.W; x++)
                {
                    ref var t = ref m.At(x, y);
                    if (t.Road == 0 && t.Rail == 0 && t.Struct == StructType.None && !t.Bridge) continue;
                    for (int dy = 0; dy <= 1; dy++) for (int dx = 0; dx <= 1; dx++) fixedC[m.CornerIdx(x + dx, y + dy)] = true;
                }
        }

        // ---------------- towns ----------------
        static readonly int[] TownRadius = { 7, 6, 5, 4 };

        static void PlaceTowns(World w, Rng rng, bool[] fixedC)
        {
            var m = w.Map;
            var names = new HashSet<string>();
            for (int ti = 0; ti < 4; ti++)
            {
                int r = TownRadius[ti];
                float bestScore = float.MinValue; int bx = -1, by = -1;
                for (int attempt = 0; attempt < 500; attempt++)
                {
                    int x = rng.Range(14, m.W - 14), y = rng.Range(14, m.H - 14);
                    bool ok = true;
                    foreach (var t in w.Towns) if (Math.Abs(t.CX - x) + Math.Abs(t.CY - y) < 44) { ok = false; break; }
                    if (!ok) continue;
                    int water = 0; float var = 0; int hc = m.C(x, y);
                    for (int dy = -r - 3; dy <= r + 3; dy++)
                        for (int dx = -r - 3; dx <= r + 3; dx++)
                        {
                            int xx = x + dx, yy = y + dy;
                            if (!m.In(xx, yy)) { ok = false; continue; }
                            if (m.At(xx, yy).Terrain == Terrain.Water) water++;
                            var += Math.Abs(m.C(xx, yy) - hc);
                        }
                    if (!ok || water > 0) continue;
                    float score = -var + rng.Range(0, 40f);
                    if (score > bestScore) { bestScore = score; bx = x; by = y; }
                }
                if (bx < 0) { bx = 20 + ti * 25; by = 20 + ti * 25; }
                var town = new Town { Id = w.Towns.Count, Name = NameGen.Town(rng, names), CX = bx, CY = by, Radius = r };
                w.Towns.Add(town);
                // flatten
                int h0 = Mathf.Max(1, m.C(bx, by));
                for (int dy = -r - 1; dy <= r + 2; dy++)
                    for (int dx = -r - 1; dx <= r + 2; dx++)
                    {
                        int cx = bx + dx, cy = by + dy;
                        if (cx < 0 || cy < 0 || cx > m.W || cy > m.H) continue;
                        if (fixedC[m.CornerIdx(cx, cy)]) continue;
                        m.SetC(cx, cy, h0); fixedC[m.CornerIdx(cx, cy)] = true;
                    }
            }
        }

        static void BuildTown(World w, Construction cons, Rng rng, Town t)
        {
            var m = w.Map;
            int r = t.Radius;
            int cx = t.CX, cy = t.CY;
            cons.ForceRoad(cx - r, cy, cx + r, cy, Owner.Town);
            cons.ForceRoad(cx, cy - r, cx, cy + r, Owner.Town);
            int step = 3;
            for (int k = step; k <= r - 1; k += step)
            {
                int len = r - k / 2 - rng.Range(0, 2);
                foreach (int s in new[] { -1, 1 })
                {
                    if (rng.Chance(0.85f)) cons.ForceRoad(cx - len, cy + s * k, cx + len, cy + s * k, Owner.Town);
                    if (rng.Chance(0.6f)) cons.ForceRoad(cx + s * k, cy - len + 1, cx + s * k, cy + len - 1, Owner.Town);
                }
            }
            // junction pieces: make sure crossing roads are connected
            for (int y = cy - r - 1; y <= cy + r + 1; y++)
                for (int x = cx - r - 1; x <= cx + r + 1; x++)
                {
                    if (!m.In(x, y) || m.At(x, y).Road == 0) continue;
                    for (int d = 0; d < 4; d++)
                    {
                        int nx = x + DirUtil.DX[d], ny = y + DirUtil.DY[d];
                        if (m.In(nx, ny) && (m.At(nx, ny).Road & (1 << (int)((Dir)d).Opp())) != 0) m.At(x, y).Road |= (byte)(1 << d);
                    }
                }
            int target = r switch { 7 => 62, 6 => 44, 5 => 30, _ => 19 };
            var cands = new List<int>();
            for (int y = cy - r - 1; y <= cy + r + 1; y++)
                for (int x = cx - r - 1; x <= cx + r + 1; x++)
                {
                    if (!m.In(x, y) || !m.IsBuildableLand(x, y) || !m.IsFlat(x, y)) continue;
                    bool nearRoad = false;
                    for (int d = 0; d < 4; d++) { int nx = x + DirUtil.DX[d], ny = y + DirUtil.DY[d]; if (m.In(nx, ny) && m.At(nx, ny).Road != 0) nearRoad = true; }
                    if (nearRoad) cands.Add(m.Idx(x, y));
                }
            cands.Sort((a, b) => Dist(m, a, cx, cy).CompareTo(Dist(m, b, cx, cy)));
            int placed = 0;
            bool hall = false, church = false;
            foreach (int c in cands)
            {
                if (placed >= target) break;
                int x = m.X(c), y = m.Y(c);
                float d = Dist(m, c, cx, cy);
                if (!rng.Chance(Mathf.Clamp01(1.15f - d / (r + 2f)))) continue;
                int type;
                if (!hall) { type = HouseDef.TownHall; hall = true; }
                else if (!church && d > 2) { type = HouseDef.Church; church = true; }
                else
                {
                    float roll = rng.Value();
                    if (d <= 2 && r >= 6) type = roll < 0.35f ? 5 : roll < 0.75f ? 4 : 3;
                    else if (d <= 3) type = roll < 0.3f ? 4 : roll < 0.75f ? 3 : 2;
                    else if (d <= 5) type = roll < 0.45f ? 2 : roll < 0.8f ? 1 : 3;
                    else type = roll < 0.55f ? 1 : 0;
                    if (r <= 4 && type > 3) type = 2;
                }
                w.PlaceHouse(t, x, y, type);
                placed++;
            }
        }
        static float Dist(TileMap m, int idx, int cx, int cy) { float dx = m.X(idx) - cx, dy = m.Y(idx) - cy; return Mathf.Sqrt(dx * dx + dy * dy); }

        // ---------------- inter-town roads ----------------
        static void ConnectTowns(World w, Construction cons, Rng rng)
        {
            var pairs = new List<(int, int, int)>();
            for (int i = 0; i < w.Towns.Count; i++)
                for (int j = i + 1; j < w.Towns.Count; j++)
                    pairs.Add((i, j, Math.Abs(w.Towns[i].CX - w.Towns[j].CX) + Math.Abs(w.Towns[i].CY - w.Towns[j].CY)));
            pairs.Sort((a, b) => a.Item3.CompareTo(b.Item3));
            int built = 0;
            var linked = new HashSet<int>();
            foreach (var (a, b, _) in pairs)
            {
                if (built >= 2) break;
                if (linked.Contains(a) && linked.Contains(b)) continue;
                if (RouteRoad(w, cons, w.Towns[a], w.Towns[b])) { built++; linked.Add(a); linked.Add(b); }
            }
        }

        static bool RouteRoad(World w, Construction cons, Town ta, Town tb)
        {
            var m = w.Map;
            int sx = ta.CX + Math.Sign(tb.CX - ta.CX) * ta.Radius, sy = ta.CY;
            int gx = tb.CX - Math.Sign(tb.CX - ta.CX) * tb.Radius, gy = tb.CY;
            if (!m.In(sx, sy) || !m.In(gx, gy)) return false;
            int n = m.W * m.H * 4;
            var g = new float[n]; var par = new int[n];
            for (int i = 0; i < n; i++) { g[i] = float.MaxValue; par[i] = -1; }
            var heap = new MinHeap();
            int start = m.Idx(sx, sy) * 4 + (int)(tb.CX > ta.CX ? Dir.E : Dir.W);
            g[start] = 0; heap.Push(start, 0);
            int goal = -1, exp = 0;
            while (heap.Count > 0 && exp++ < 200000)
            {
                int node = heap.Pop(out _);
                int tile = node >> 2; Dir dir = (Dir)(node & 3);
                if (tile == m.Idx(gx, gy)) { goal = node; break; }
                ref var t = ref m.At(tile);
                bool onWater = t.Terrain == Terrain.Water;
                int prevTile = m.Neighbor(tile, dir.Opp());
                bool afterWater = prevTile >= 0 && m.At(prevTile).Terrain == Terrain.Water;
                for (int k = 0; k < 4; k++)
                {
                    Dir d = (Dir)k;
                    if (d == dir.Opp()) continue;
                    int nt = m.Neighbor(tile, d);
                    if (nt < 0) continue;
                    ref var t2 = ref m.At(nt);
                    bool nWater = t2.Terrain == Terrain.Water;
                    if ((onWater || afterWater || nWater) && d != dir) continue;
                    if (t2.Struct != StructType.None) continue;
                    int x2 = m.X(nt), y2 = m.Y(nt);
                    if (x2 < 1 || y2 < 1 || x2 >= m.W - 1 || y2 >= m.H - 1) continue;
                    float c = 1f;
                    if (d != dir) c += 1.5f;
                    if (nWater) c += 9f;
                    else
                    {
                        int dh = m.MaxH(x2, y2) - m.MinH(x2, y2);
                        c += dh * 2.5f;
                        if (t2.Road != 0) c -= 0.5f;
                    }
                    int nn = nt * 4 + k;
                    float gc = g[node] + c;
                    if (gc >= g[nn]) continue;
                    g[nn] = gc; par[nn] = node;
                    heap.Push(nn, gc + Math.Abs(x2 - gx) + Math.Abs(y2 - gy));
                }
            }
            if (goal < 0) return false;
            var tiles = new List<int>();
            for (int nd = goal; nd >= 0; nd = par[nd]) tiles.Add(nd >> 2);
            tiles.Reverse();
            // split into straight runs
            int runStart = 0;
            for (int i = 1; i <= tiles.Count; i++)
            {
                bool end = i == tiles.Count;
                bool turn = !end && i + 1 < tiles.Count && DirOf(m, tiles[i - 1], tiles[i]) != DirOf(m, tiles[i], tiles[i + 1]);
                if (end || turn)
                {
                    int last = end ? tiles.Count - 1 : i;
                    int a = tiles[runStart], b = tiles[last];
                    cons.ForceRoad(m.X(a), m.Y(a), m.X(b), m.Y(b), Owner.Town);
                    runStart = last;
                }
            }
            return true;
        }
        static Dir DirOf(TileMap m, int a, int b) => DirUtil.FromDelta(m.X(b) - m.X(a), m.Y(b) - m.Y(a));

        // ---------------- industries ----------------
        static void PlaceIndustries(World w, Rng rng, bool[] fixedC, byte[] side)
        {
            var m = w.Map;
            Industry Place(IndustryType type, Func<int, int, float> score)
            {
                var def = IndustryDef.Get(type);
                float best = float.MinValue; int bx = -1, by = -1;
                for (int attempt = 0; attempt < 900; attempt++)
                {
                    int x = rng.Range(3, m.W - def.W - 3), y = rng.Range(3, m.H - def.H - 3);
                    if (!AreaFree(w, x, y, def.W, def.H, 2)) continue;
                    bool ok = true;
                    foreach (var t in w.Towns) if (Math.Abs(t.CX - (x + def.W / 2)) + Math.Abs(t.CY - (y + def.H / 2)) < t.Radius + 7) ok = false;
                    foreach (var o in w.Industries) if (Math.Abs(o.CenterX - (x + def.W / 2)) + Math.Abs(o.CenterY - (y + def.H / 2)) < 12) ok = false;
                    if (!ok) continue;
                    int hmin = 99, hmax = -99;
                    for (int dy = 0; dy <= def.H; dy++) for (int dx = 0; dx <= def.W; dx++) { int h = m.C(x + dx, y + dy); hmin = Math.Min(hmin, h); hmax = Math.Max(hmax, h); }
                    if (hmax - hmin > 3) continue;
                    int cxx = x + def.W / 2, cyy = y + def.H / 2;
                    float spread = 0; int nearestInd = 999;
                    foreach (var o in w.Industries) nearestInd = Math.Min(nearestInd, Math.Abs(o.CenterX - cxx) + Math.Abs(o.CenterY - cyy));
                    if (w.Industries.Count > 0) spread = Mathf.Min(nearestInd, 34) * 0.35f;
                    var nt = w.NearestTown(cxx, cyy, out _);
                    int sameTown = 0;
                    foreach (var o in w.Industries) if (w.NearestTown(o.CenterX, o.CenterY, out _) == nt) sameTown++;
                    float s = score(cxx, cyy) + spread - sameTown * 2.5f - (hmax - hmin) * 2f + rng.Range(0, 3f);
                    if (s > best) { best = s; bx = x; by = y; }
                }
                if (bx < 0) return null;
                var ind = new Industry { Id = w.Industries.Count, Type = type, X = bx, Y = by, W = def.W, H = def.H };
                var town = w.NearestTown(ind.CenterX, ind.CenterY, out _);
                ind.Name = (town?.Name ?? "") + " " + def.Name;
                w.Industries.Add(ind);
                // flatten footprint to its mean height
                float sum = 0; int cnt = 0;
                for (int dy = 0; dy <= def.H; dy++) for (int dx = 0; dx <= def.W; dx++) { sum += m.C(bx + dx, by + dy); cnt++; }
                int hh = Mathf.Max(1, Mathf.RoundToInt(sum / cnt));
                for (int dy = 0; dy <= def.H; dy++) for (int dx = 0; dx <= def.W; dx++)
                    { m.SetC(bx + dx, by + dy, hh); fixedC[m.CornerIdx(bx + dx, by + dy)] = true; }
                int part = 0;
                for (int dy = 0; dy < def.H; dy++)
                    for (int dx = 0; dx < def.W; dx++)
                    {
                        ref var t = ref m.At(bx + dx, by + dy);
                        t.Struct = StructType.Industry; t.StructId = ind.Id; t.Variant = (byte)part++; t.Trees = 0; t.Terrain = Terrain.Grass;
                    }
                Relax(m, fixedC, 30);
                return ind;
            }
            int Side(int x, int y) => side[m.Idx(Mathf.Clamp(x, 0, m.W - 1), Mathf.Clamp(y, 0, m.H - 1))];
            float Range(int d, int lo, int hi) => d < lo ? -(lo - d) * 3f : d > hi ? -(d - hi) * 2f : 10f;
            int D(Industry a, int x, int y) => Math.Abs(a.CenterX - x) + Math.Abs(a.CenterY - y);
            float NearTown(int x, int y) { w.NearestTown(x, y, out int d); return Range(d, 12, 28); }

            var power = Place(IndustryType.PowerStation, (x, y) => NearTown(x, y));
            var steel = Place(IndustryType.SteelMill, (x, y) => (power != null ? Range(D(power, x, y), 26, 55) : 0) + NearTown(x, y) * 0.5f);
            var factory = Place(IndustryType.Factory, (x, y) => (steel != null ? Range(D(steel, x, y), 26, 50) : 0) + NearTown(x, y));
            var sawmill = Place(IndustryType.Sawmill, (x, y) => NearTown(x, y) + (factory != null ? Range(D(factory, x, y), 20, 70) : 0));
            Industry coal1 = Place(IndustryType.CoalMine, (x, y) => (power != null ? Range(D(power, x, y), 30, 55) : 0) + (steel != null ? Range(D(steel, x, y), 22, 70) * 0.5f : 0));
            Industry coal2 = Place(IndustryType.CoalMine, (x, y) =>
                (steel != null ? Range(D(steel, x, y), 24, 55) : 0) + (steel != null && Side(x, y) != Side(steel.CenterX, steel.CenterY) ? 12f : 0f) + (power != null ? Range(D(power, x, y), 20, 80) * 0.3f : 0));
            Place(IndustryType.IronMine, (x, y) => (steel != null ? Range(D(steel, x, y), 28, 60) : 0));
            Place(IndustryType.IronMine, (x, y) => (steel != null ? Range(D(steel, x, y), 22, 70) : 0) + (steel != null && Side(x, y) == Side(steel.CenterX, steel.CenterY) ? 4f : 0f));
            Place(IndustryType.Forest, (x, y) => (sawmill != null ? Range(D(sawmill, x, y), 32, 70) : 0));
            Place(IndustryType.Forest, (x, y) => (sawmill != null ? Range(D(sawmill, x, y), 24, 60) : 0) + (sawmill != null && Side(x, y) != Side(sawmill.CenterX, sawmill.CenterY) ? 6f : 0));
        }

        static bool AreaFree(World w, int x, int y, int ww, int hh, int margin)
        {
            var m = w.Map;
            for (int dy = -margin; dy < hh + margin; dy++)
                for (int dx = -margin; dx < ww + margin; dx++)
                {
                    int xx = x + dx, yy = y + dy;
                    if (!m.In(xx, yy)) return false;
                    ref var t = ref m.At(xx, yy);
                    if (t.Terrain == Terrain.Water || t.Struct != StructType.None || t.Road != 0 || t.Rail != 0) return false;
                }
            return true;
        }

        // ---------------- decoration ----------------
        static void Decorate(World w, Rng rng, int seed)
        {
            var m = w.Map;
            var trees = new Noise2D(seed + 501);
            var fields = new Noise2D(seed + 733);
            for (int y = 0; y < m.H; y++)
                for (int x = 0; x < m.W; x++)
                {
                    ref var t = ref m.At(x, y);
                    if (t.Terrain == Terrain.Water) continue;
                    bool nearWater = false;
                    for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++)
                            if (m.In(x + dx, y + dy) && m.At(x + dx, y + dy).Terrain == Terrain.Water) nearWater = true;
                    int maxH = m.MaxH(x, y);
                    if (nearWater && maxH <= 2 && t.Struct == StructType.None && t.Road == 0) t.Terrain = Terrain.Sand;
                    else if (maxH >= 13) t.Terrain = Terrain.Rock;
                    else if (maxH >= 10 && rng.Chance(0.5f)) t.Terrain = Terrain.Rough;
                    if (!m.IsBuildableLand(x, y)) continue;
                    var town = w.NearestTown(x, y, out int td);
                    float f = trees.Fbm(x * 0.07f, y * 0.07f, 3);
                    bool inTown = town != null && td <= town.Radius + 1;
                    if (!inTown && f > 0.03f && t.Terrain != Terrain.Sand)
                        t.Trees = (byte)Mathf.Clamp(Mathf.RoundToInt((f - 0.03f) * 18f) + 1, 1, 4);
                    else if (!inTown && rng.Chance(0.025f)) t.Trees = 1;
                    if (t.Trees == 0 && town != null && td > town.Radius + 1 && td < town.Radius + 9 && fields.Fbm(x * 0.12f, y * 0.12f, 2) > 0.08f && m.IsFlat(x, y))
                        t.Terrain = Terrain.Field;
                    if (inTown && t.Trees == 0 && rng.Chance(0.12f)) t.Trees = 1;
                }
            // dense woodland around forest industries
            foreach (var ind in w.Industries)
            {
                if (ind.Type != IndustryType.Forest) continue;
                for (int dy = -6; dy < ind.H + 6; dy++)
                    for (int dx = -6; dx < ind.W + 6; dx++)
                    {
                        int x = ind.X + dx, y = ind.Y + dy;
                        if (!m.In(x, y) || !m.IsBuildableLand(x, y)) continue;
                        float d = Mathf.Max(Mathf.Abs(dx - ind.W / 2f), Mathf.Abs(dy - ind.H / 2f));
                        if (rng.Chance(1.2f - d / 8f)) m.At(x, y).Trees = (byte)Mathf.Clamp(4 - (int)(d / 2.5f), 1, 4);
                    }
            }
        }
    }
}
