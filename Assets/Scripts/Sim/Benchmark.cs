using System;
using System.Collections.Generic;

namespace TT.Sim
{
    /// <summary>
    /// Deterministic benchmark world: four concentric, signalled, one-way rail loops (each with four
    /// stations and four depots) surround a road grid with bus stops and truck bays. Every vehicle is a
    /// real simulated vehicle with orders on a shared network; about 40% are trains.
    /// </summary>
    public static class Benchmark
    {
        public const int Size = 128;
        static readonly int[] LoopOffsets = { 3, 13, 23, 33 };

        public static Scenario Build(int vehicles, out int trains, out int road)
        {
            var s = Scenario.Flat(Size, Size, 2);
            s.W.Company.Money = 1_000_000_000;
            trains = (int)Math.Round(vehicles * 0.4);
            road = vehicles - trains;

            var loopStations = new List<List<Station>>();
            var loopDepots = new List<List<string>>();
            for (int li = 0; li < LoopOffsets.Length; li++)
            {
                int o = LoopOffsets[li];
                int a = o, b = o, c = Size - 1 - o, d = Size - 1 - o;
                BuildLoop(s, li, a, b, c, d, out var sts, out var deps);
                loopStations.Add(sts); loopDepots.Add(deps);
            }

            // road grid inside the innermost loop
            var rows = new[] { 42, 50, 58, 66, 74, 82 };
            int g0 = 42, g1 = 82;
            foreach (int y in rows) s.Road(g0, y, g1, y);
            foreach (int x in rows) s.Road(x, g0, x, g1);
            var bus = new List<Station>(); var truck = new List<Station>();
            int n = 0;
            foreach (int y in rows)
                foreach (int x in new[] { 46, 54, 62, 70, 78 })
                {
                    bool isBus = (x == 46 || x == 62 || x == 78);
                    var st = s.Stop($"S{n++}", x, y, isBus ? StopKind.Bus : StopKind.Truck);
                    (isBus ? bus : truck).Add(st);
                }
            var roadDepots = new List<string>();
            int dn = 0;
            foreach (int y in new[] { 42, 58, 74 })
                foreach (int x in new[] { 44, 52, 60, 68, 76 })
                {
                    string key = $"RD{dn++}";
                    s.Depot(key, x, y + 1, DepotKind.Road, Dir.S);
                    roadDepots.Add(key);
                }

            // trains: spread over loops in proportion to loop length
            var rng = new Rng(777);
            int[] perLoop = new int[LoopOffsets.Length];
            float totalLen = 0; foreach (int o in LoopOffsets) totalLen += Size - 2 * o;
            int assigned = 0;
            for (int li = 0; li < perLoop.Length; li++) { perLoop[li] = (int)Math.Floor(trains * (Size - 2 * LoopOffsets[li]) / totalLen); assigned += perLoop[li]; }
            for (int li = 0; assigned < trains; li = (li + 1) % perLoop.Length) { perLoop[li]++; assigned++; }
            int[] wagons = { 6, 8, 10, 5, 7, 9 };
            for (int li = 0; li < perLoop.Length; li++)
            {
                var sts = loopStations[li]; var deps = loopDepots[li];
                for (int k = 0; k < perLoop[li]; k++)
                {
                    int loco = (k % 3 == 0) ? 4 : 3;
                    int w1 = wagons[(k + li) % wagons.Length], w2 = wagons[(k * 7 + 3) % wagons.Length];
                    var from = sts[k % 4]; var to = sts[(k + 2) % 4];
                    s.Train(loco, deps[k % deps.Count], new[] { w1, w2 }, (from, LoadMode.Normal), (to, LoadMode.Normal));
                }
            }

            int buses = road * 2 / 3, trucks = road - buses;
            for (int k = 0; k < buses; k++)
            {
                var a = bus[k % bus.Count]; var b2 = bus[(k * 7 + 5) % bus.Count];
                if (a == b2) b2 = bus[(k + 1) % bus.Count];
                s.Bus(roadDepots[k % roadDepots.Count], (a, LoadMode.Normal), (b2, LoadMode.Normal));
            }
            CargoType[] tc = { CargoType.Coal, CargoType.Goods, CargoType.Timber, CargoType.Steel, CargoType.IronOre };
            for (int k = 0; k < trucks; k++)
            {
                var a = truck[k % truck.Count]; var b2 = truck[(k * 5 + 3) % truck.Count];
                if (a == b2) b2 = truck[(k + 1) % truck.Count];
                s.Truck(k % 2 == 0 ? 1 : 2, tc[k % tc.Length], roadDepots[(k + 7) % roadDepots.Count], (a, LoadMode.Normal), (b2, LoadMode.Normal));
            }

            // scenery: trees on untouched land so rendering load is representative
            var m = s.W.Map;
            for (int y = 0; y < m.H; y++)
                for (int x = 0; x < m.W; x++)
                {
                    ref var t = ref m.At(x, y);
                    if (t.Rail == 0 && t.Road == 0 && t.Struct == StructType.None && rng.Chance(0.3f)) t.Trees = (byte)rng.Range(1, 4);
                }
            s.W.Company.Name = $"Benchmark ({vehicles} vehicles)";
            s.W.Notices.Clear();
            s.W.Map.MarkAllDirty();
            return s;
        }

        static void BuildLoop(Scenario s, int li, int a, int b, int c, int d, out List<Station> stations, out List<string> depots)
        {
            // corners first, then the four sides; travel is anticlockwise (E along the bottom, N on the right...)
            s.Piece(a, b, RailPiece.NE); s.Piece(c, b, RailPiece.NW); s.Piece(c, d, RailPiece.SW); s.Piece(a, d, RailPiece.SE);
            s.Rail(a + 1, b, c - 1, b); s.Rail(c, b + 1, c, d - 1); s.Rail(c - 1, d, a + 1, d); s.Rail(a, d - 1, a, b + 1);
            int mx = (a + c) / 2, my = (b + d) / 2;
            stations = new List<Station>
            {
                s.RailStation($"L{li}S", mx - 1, b, mx + 1, b),
                s.RailStation($"L{li}E", c, my - 1, c, my + 1),
                s.RailStation($"L{li}N", mx - 1, d, mx + 1, d),
                s.RailStation($"L{li}W", a, my - 1, a, my + 1),
            };
            // depots outside each side, a quarter of the way along, joined with a curve piece
            depots = new List<string>();
            int qx = a + (c - a) / 4, qy = b + (d - b) / 4, qx2 = c - (c - a) / 4, qy2 = d - (d - b) / 4;
            s.Piece(qx, b, RailPiece.SE); s.Depot($"L{li}DS", qx, b - 1, DepotKind.Rail, Dir.N); depots.Add($"L{li}DS");
            s.Piece(c, qy, RailPiece.NE); s.Depot($"L{li}DE", c + 1, qy, DepotKind.Rail, Dir.W); depots.Add($"L{li}DE");
            s.Piece(qx2, d, RailPiece.NW); s.Depot($"L{li}DN", qx2, d + 1, DepotKind.Rail, Dir.S); depots.Add($"L{li}DN");
            s.Piece(a, qy2, RailPiece.SW); s.Depot($"L{li}DW", a - 1, qy2, DepotKind.Rail, Dir.E); depots.Add($"L{li}DW");

            // one-way block signals every 3 tiles, avoiding stations, junctions and corners
            bool Busy(int x, int y)
            {
                if ((x == a || x == c) && (y == b || y == d)) return true;
                for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++)
                    {
                        if (!s.W.Map.In(x + dx, y + dy)) continue;
                        ref var t = ref s.W.Map.At(x + dx, y + dy);
                        if (t.Struct == StructType.RailStation && (dx == 0 && dy == 0)) return true;
                        if (t.Struct == StructType.RailDepot) return true;
                    }
                return false;
            }
            for (int x = a + 2; x <= c - 2; x += 3) if (!Busy(x, b) && !Busy(x + 1, b)) s.Signal(x, b, Dir.E, Dir.E);
            for (int y = b + 2; y <= d - 2; y += 3) if (!Busy(c, y) && !Busy(c, y + 1)) s.Signal(c, y, Dir.N, Dir.N);
            for (int x = c - 2; x >= a + 2; x -= 3) if (!Busy(x, d) && !Busy(x - 1, d)) s.Signal(x, d, Dir.W, Dir.W);
            for (int y = d - 2; y >= b + 2; y -= 3) if (!Busy(a, y) && !Busy(a, y - 1)) s.Signal(a, y, Dir.S, Dir.S);
        }
    }
}
