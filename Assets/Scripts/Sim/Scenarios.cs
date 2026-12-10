using System;
using System.Collections.Generic;
using UnityEngine;

namespace TT.Sim
{
    /// <summary>
    /// Deterministic hand-built worlds used by automated acceptance tests and for visual verification.
    /// Every network is built through the same Construction/World APIs the player uses (costs included).
    /// </summary>
    public sealed class Scenario
    {
        public World W;
        public Construction C;
        public readonly Dictionary<string, Station> St = new Dictionary<string, Station>();
        public readonly Dictionary<string, Industry> Ind = new Dictionary<string, Industry>();
        public readonly Dictionary<string, Town> Towns = new Dictionary<string, Town>();
        public readonly Dictionary<string, Depot> Dep = new Dictionary<string, Depot>();
        public readonly List<Vehicle> V = new List<Vehicle>();

        public static Scenario Flat(int w = 80, int h = 64, int height = 2)
        {
            var s = new Scenario { W = new World(w, h, 4242) };
            for (int i = 0; i < s.W.Map.Corners.Length; i++) s.W.Map.Corners[i] = (sbyte)height;
            s.W.Company.Money = 2_000_000;
            s.C = new Construction(s.W);
            s.W.Map.MarkAllDirty();
            return s;
        }

        public void Build(BuildPlan p)
        {
            if (!C.Execute(p, out string err)) throw new InvalidOperationException($"{p.Tool} failed: {err}");
        }
        public void Road(int x0, int y0, int x1, int y1) => Build(C.PlanRoad(x0, y0, x1, y1));
        public void Rail(int x0, int y0, int x1, int y1) => Build(C.PlanRail(x0, y0, x1, y1));
        public void Piece(int x, int y, RailPiece p) => Build(C.PlanRailPiece(x, y, (int)p));
        public Station RailStation(string key, int x0, int y0, int x1, int y1)
        {
            Build(C.PlanRailStation(x0, y0, x1, y1, x0 == x1 ? Dir.N : Dir.E));
            var st = W.Stations[W.Map.At(x0, y0).StructId]; St[key] = st; return st;
        }
        public Station Stop(string key, int x, int y, StopKind kind)
        {
            Build(C.PlanRoadStop(x, y, kind, Dir.E));
            var st = W.Stations[W.Map.At(x, y).StructId]; St[key] = st; return st;
        }
        public Depot Depot(string key, int x, int y, DepotKind kind, Dir exit)
        {
            Build(C.PlanDepot(x, y, kind, exit));
            var d = W.Depots[W.Map.At(x, y).StructId]; Dep[key] = d; return d;
        }
        /// <summary>Signal on the edge leaving (x,y) towards 'edge', governing travel in direction 'travel'.</summary>
        public void Signal(int x, int y, Dir edge, Dir travel)
        {
            int key = W.Rail.EdgeKey(W.Map.Idx(x, y), edge);
            byte bit = (byte)RailNet.DirBit(travel);
            W.Rail.Signals[key] = (byte)((W.Rail.Signals.TryGetValue(key, out var m) ? m : 0) | bit);
            W.Rail.Invalidate();
            W.Company.Book(Ledger.Construction, -Prices.Signal);
        }

        public Industry Industry(string key, IndustryType type, int x, int y)
        {
            var def = IndustryDef.Get(type);
            var ind = new Industry { Id = W.Industries.Count, Type = type, X = x, Y = y, W = def.W, H = def.H, Name = key };
            W.Industries.Add(ind);
            int part = 0;
            for (int dy = 0; dy < def.H; dy++)
                for (int dx = 0; dx < def.W; dx++)
                {
                    ref var t = ref W.Map.At(x + dx, y + dy);
                    t.Struct = StructType.Industry; t.StructId = ind.Id; t.Variant = (byte)part++;
                }
            Ind[key] = ind; W.CoverageDirty = true;
            return ind;
        }

        /// <summary>A simple linear town: an east-west main street with houses on both sides.</summary>
        public Town Town(string name, int cx, int cy, int r, int houseType = 1, int skipX = int.MinValue)
        {
            var t = new Town { Id = W.Towns.Count, Name = name, CX = cx, CY = cy, Radius = r };
            W.Towns.Add(t);
            C.ForceRoad(cx - r, cy, cx + r, cy, Owner.Town);
            for (int x = cx - r; x <= cx + r; x++)
            {
                if (x == skipX) continue;
                foreach (int y in new[] { cy - 1, cy + 1 })
                    if (W.Map.IsBuildableLand(x, y)) W.PlaceHouse(t, x, y, houseType);
            }
            W.RecountTown(t); Towns[name] = t; W.CoverageDirty = true;
            return t;
        }

        public RoadVehicle Bus(string depot, params (Station st, LoadMode mode)[] orders) => RoadV(0, CargoType.Passengers, depot, orders);
        public RoadVehicle Truck(int defId, CargoType c, string depot, params (Station st, LoadMode mode)[] orders) => RoadV(defId, c, depot, orders);
        RoadVehicle RoadV(int defId, CargoType c, string depot, (Station st, LoadMode mode)[] orders)
        {
            var v = W.BuyRoadVehicle(defId, Dep[depot].Id, c, out string err);
            if (v == null) throw new InvalidOperationException(err);
            foreach (var o in orders) v.Orders.Add(new Order { Kind = OrderKind.Station, Target = o.st.Id, Mode = o.mode });
            v.Stopped = false; V.Add(v);
            return v;
        }
        public Train Train(int locoId, string depot, int[] wagons, params (Station st, LoadMode mode)[] orders)
        {
            var t = W.BuyTrain(locoId, Dep[depot].Id, out string err);
            if (t == null) throw new InvalidOperationException(err);
            foreach (int wd in wagons) if (!W.AddCar(t, wd, out err)) throw new InvalidOperationException(err);
            foreach (var o in orders) t.Orders.Add(new Order { Kind = OrderKind.Station, Target = o.st.Id, Mode = o.mode });
            t.Stopped = false; V.Add(t);
            return t;
        }

        public void RunDays(float days, Action perTick = null)
        {
            int ticks = Mathf.RoundToInt(days * SimConst.TicksPerDay);
            for (int i = 0; i < ticks; i++) { W.Tick(); perTick?.Invoke(); }
        }

        // ====================== the acceptance scenarios ======================

        /// <summary>1. Two towns, a company road between them, bus stops, a depot and two buses.</summary>
        public static Scenario BusRoute()
        {
            var s = Flat(80, 40);
            s.Town("Westwick", 12, 20, 7, 2, skipX: 14);
            s.Town("Eastmoor", 66, 20, 7, 2);
            s.Road(19, 20, 59, 20);
            s.Stop("A", 11, 20, StopKind.Bus);
            s.Stop("B", 67, 20, StopKind.Bus);
            s.Depot("D", 14, 19, DepotKind.Road, Dir.N);
            s.Bus("D", (s.St["A"], LoadMode.Normal), (s.St["B"], LoadMode.Normal));
            s.Bus("D", (s.St["B"], LoadMode.Normal), (s.St["A"], LoadMode.Normal));
            return s;
        }

        /// <summary>2. Coal mine to power station by train on a single line with terminal reversal.</summary>
        public static Scenario CoalTrain()
        {
            var s = Flat(64, 24);
            s.Industry("Mine", IndustryType.CoalMine, 8, 9);
            s.Industry("Power", IndustryType.PowerStation, 50, 9);
            s.Depot("RD", 3, 14, DepotKind.Rail, Dir.E);
            s.Rail(4, 14, 58, 14);
            s.RailStation("Mine", 7, 14, 10, 14);
            s.RailStation("Power", 49, 14, 52, 14);
            s.Train(3, "RD", new[] { 6, 6, 6, 6 }, (s.St["Mine"], LoadMode.FullLoad), (s.St["Power"], LoadMode.Normal));
            return s;
        }

        /// <summary>3. Two trains on a single line sharing a signalled passing loop.</summary>
        public static Scenario PassingLoop()
        {
            var s = Flat(72, 30);
            int y = 14;
            s.Industry("MineW", IndustryType.CoalMine, 4, y - 5);
            s.Industry("MineE", IndustryType.CoalMine, 63, y - 5);
            s.Depot("DW", 1, y, DepotKind.Rail, Dir.E);
            s.Depot("DE", 70, y, DepotKind.Rail, Dir.W);
            s.Rail(2, y, 69, y);
            s.RailStation("W", 3, y, 6, y);
            s.RailStation("E", 64, y, 67, y);
            // loop on the north side between x=30..40
            s.Piece(30, y, RailPiece.NW); s.Piece(30, y + 1, RailPiece.SE);
            s.Rail(31, y + 1, 39, y + 1);
            s.Piece(40, y + 1, RailPiece.SW); s.Piece(40, y, RailPiece.NE);
            // eastbound uses the main track, westbound uses the loop (one-way signals)
            s.Signal(30, y, Dir.E, Dir.E);      // entry to main loop track, eastbound
            s.Signal(39, y, Dir.E, Dir.E);      // exit of main loop track, eastbound
            s.Signal(40, y + 1, Dir.W, Dir.W);  // entry to north loop track, westbound
            s.Signal(31, y + 1, Dir.W, Dir.W);  // exit of north loop track, westbound
            s.Train(4, "DW", new[] { 6, 6, 6 }, (s.St["W"], LoadMode.Normal), (s.St["E"], LoadMode.Normal));
            s.Train(3, "DE", new[] { 6, 6, 6 }, (s.St["E"], LoadMode.Normal), (s.St["W"], LoadMode.Normal));
            return s;
        }

        /// <summary>4 + 6. Timber by truck to a rail hub (transfer), by train to the sawmill, goods by truck to a town.</summary>
        public static Scenario TimberChain()
        {
            var s = Flat(80, 48);
            s.Industry("Forest", IndustryType.Forest, 6, 30);
            s.Industry("Sawmill", IndustryType.Sawmill, 60, 29);
            s.Town("Millbrook", 62, 42, 6, 3);
            // road: forest -> hub
            s.Road(8, 36, 31, 36);
            s.Stop("ForestStop", 9, 36, StopKind.Truck);
            s.Depot("RoadD", 12, 35, DepotKind.Road, Dir.S);
            s.Stop("HubStop", 30, 36, StopKind.Truck);
            // rail: hub -> sawmill
            s.Depot("RailD", 29, 34, DepotKind.Rail, Dir.E);
            s.Rail(30, 34, 64, 34);
            s.RailStation("Hub", 30, 34, 32, 34);
            s.RailStation("Mill", 60, 34, 62, 34);
            s.St["Hub"] = s.St["HubStop"] = s.W.Stations[s.W.Map.At(30, 34).StructId];
            // road: sawmill truck bay -> town
            s.Road(60, 36, 72, 36);
            s.Road(72, 36, 72, 42);
            s.Road(72, 42, 68, 42);
            s.Stop("MillStop", 61, 36, StopKind.Truck);
            s.Depot("RoadD2", 66, 37, DepotKind.Road, Dir.S);
            s.Stop("TownStop", 66, 42, StopKind.Truck);
            s.St["MillStop"] = s.W.Stations[s.W.Map.At(61, 36).StructId];
            s.Truck(1, CargoType.Timber, "RoadD", (s.St["ForestStop"], LoadMode.FullLoad), (s.St["HubStop"], LoadMode.Transfer));
            s.Truck(1, CargoType.Timber, "RoadD", (s.St["ForestStop"], LoadMode.FullLoad), (s.St["HubStop"], LoadMode.Transfer));
            s.Train(3, "RailD", new[] { 8, 8 }, (s.St["Hub"], LoadMode.FullLoad), (s.St["Mill"], LoadMode.Normal));
            s.Truck(2, CargoType.Goods, "RoadD2", (s.St["MillStop"], LoadMode.FullLoad), (s.St["TownStop"], LoadMode.Normal));
            return s;
        }

        /// <summary>5. Coal and iron ore delivered to a steel mill by trucks.</summary>
        public static Scenario SteelSupply(bool withIron = true)
        {
            var s = Flat(56, 28);
            s.Industry("Coal", IndustryType.CoalMine, 5, 3);
            s.Industry("Iron", IndustryType.IronMine, 5, 19);
            s.Industry("Steel", IndustryType.SteelMill, 40, 9);
            s.Road(10, 3, 10, 24);
            s.Road(10, 14, 46, 14);
            s.Stop("CoalStop", 10, 5, StopKind.Truck);
            s.Stop("IronStop", 10, 21, StopKind.Truck);
            s.Stop("SteelStop", 42, 14, StopKind.Truck);
            s.Depot("D", 12, 13, DepotKind.Road, Dir.N);
            for (int i = 0; i < 2; i++) s.Truck(2, CargoType.Coal, "D", (s.St["CoalStop"], LoadMode.FullLoad), (s.St["SteelStop"], LoadMode.Normal));
            if (withIron) for (int i = 0; i < 2; i++) s.Truck(2, CargoType.IronOre, "D", (s.St["IronStop"], LoadMode.FullLoad), (s.St["SteelStop"], LoadMode.Normal));
            return s;
        }
    }
}
