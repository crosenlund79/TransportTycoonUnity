using System;
using System.Collections.Generic;
using UnityEngine;

namespace TT.Sim
{
    public sealed partial class World
    {
        public const int MaxTrainCars = 10;

        string NextName(VehicleKind kind)
        {
            int k = kind == VehicleKind.Bus ? 0 : kind == VehicleKind.Truck ? 1 : 2;
            int n = ++NextUnitNumber[k];
            return (k == 0 ? "Bus " : k == 1 ? "Truck " : "Train ") + n;
        }

        public RoadVehicle BuyRoadVehicle(int defId, int depotId, CargoType cargo, out string error)
        {
            error = null;
            var def = VehicleDef.Get(defId);
            var dep = depotId >= 0 && depotId < Depots.Count ? Depots[depotId] : null;
            if (dep == null || dep.Kind != DepotKind.Road) { error = "Road vehicles must be bought in a road depot."; return null; }
            if (!def.IsRoad) { error = "Not a road vehicle."; return null; }
            if (def.Kind == VehicleKind.Bus) cargo = CargoType.Passengers;
            else if (cargo == CargoType.Passengers) cargo = CargoType.Coal;
            if (!Spend(Ledger.VehiclePurchase, def.Cost)) { error = $"Not enough money: {def.Name} costs {Money.Format(def.Cost)}."; return null; }
            var v = new RoadVehicle { Id = NextVehicleId++, DefId = defId, Cargo = cargo, Capacity = def.Capacity, PurchaseValue = def.Cost, BuildYear = Year };
            v.Name = NextName(def.Kind);
            Vehicles.Add(v);
            v.PlaceInDepot(this, dep);
            v.Stopped = true;
            PlaySound("buy", dep.X, dep.Y);
            return v;
        }

        public Train BuyTrain(int locoDefId, int depotId, out string error)
        {
            error = null;
            var def = VehicleDef.Get(locoDefId);
            var dep = depotId >= 0 && depotId < Depots.Count ? Depots[depotId] : null;
            if (dep == null || dep.Kind != DepotKind.Rail) { error = "Trains must be bought in a railway depot."; return null; }
            if (def.Kind != VehicleKind.Locomotive) { error = "Choose a locomotive first."; return null; }
            if (!Spend(Ledger.VehiclePurchase, def.Cost)) { error = $"Not enough money: {def.Name} costs {Money.Format(def.Cost)}."; return null; }
            var t = new Train { Id = NextVehicleId++, PurchaseValue = def.Cost, BuildYear = Year };
            t.Cars.Add(new TrainCar { DefId = locoDefId });
            t.Name = NextName(VehicleKind.Locomotive);
            Vehicles.Add(t);
            t.PlaceInDepot(this, dep);
            t.Stopped = true;
            PlaySound("buy", dep.X, dep.Y);
            return t;
        }

        public bool AddCar(Train t, int defId, out string error)
        {
            error = null;
            var def = VehicleDef.Get(defId);
            if (t.State != VState.InDepot) { error = "The train must be stopped inside a depot to change its consist."; return false; }
            if (t.Cars.Count >= MaxTrainCars) { error = $"Trains are limited to {MaxTrainCars} vehicles."; return false; }
            if (def.IsRoad) { error = "Road vehicles cannot be coupled to trains."; return false; }
            if (!Spend(Ledger.VehiclePurchase, def.Cost)) { error = $"Not enough money: {def.Name} costs {Money.Format(def.Cost)}."; return false; }
            t.Cars.Add(new TrainCar { DefId = defId, Cargo = def.Cargo, Capacity = def.Capacity });
            t.PurchaseValue += def.Cost;
            return true;
        }

        public bool RemoveCar(Train t, int index, out string error)
        {
            error = null;
            if (t.State != VState.InDepot) { error = "The train must be inside a depot to change its consist."; return false; }
            if (index < 0 || index >= t.Cars.Count) return false;
            if (t.Cars.Count == 1) { error = "Sell the whole train instead."; return false; }
            var def = t.Cars[index].Def;
            long refund = (long)(def.Cost * Mathf.Max(0.3f, 1f - 0.06f * (Year - t.BuildYear)));
            t.Cars.RemoveAt(index);
            t.PurchaseValue = Math.Max(0, t.PurchaseValue - def.Cost);
            Company.Book(Ledger.VehicleSales, refund);
            return true;
        }

        public bool MoveCar(Train t, int index, int delta)
        {
            if (t.State != VState.InDepot) return false;
            int j = index + delta;
            if (index < 0 || j < 0 || index >= t.Cars.Count || j >= t.Cars.Count) return false;
            (t.Cars[index], t.Cars[j]) = (t.Cars[j], t.Cars[index]);
            return true;
        }

        public bool SellVehicle(Vehicle v, out string error)
        {
            error = null;
            if (v.State != VState.InDepot || !v.Stopped) { error = "Vehicles can only be sold when stopped inside a depot. Use 'Send to depot' first."; return false; }
            long value = v.Value(Year);
            Company.Book(Ledger.VehicleSales, value);
            Vehicles.Remove(v);
            foreach (var o in Vehicles) if (o.WaitOther == v.Id) o.WaitOther = -1;
            return true;
        }

        public Vehicle CloneVehicle(Vehicle src, out string error)
        {
            error = null;
            if (src is Train t)
            {
                long total = 0; foreach (var c in t.Cars) total += c.Def.Cost;
                if (!CanAfford(total)) { error = $"Not enough money: a copy costs {Money.Format(total)}."; return null; }
                int depot = t.State == VState.InDepot ? t.DepotId : FindAnyDepot(DepotKind.Rail);
                if (depot < 0) { error = "No railway depot available."; return null; }
                var nt = BuyTrain(t.Cars[0].DefId, depot, out error);
                if (nt == null) return null;
                for (int i = 1; i < t.Cars.Count; i++) AddCar(nt, t.Cars[i].DefId, out _);
                for (int i = 0; i < nt.Cars.Count; i++) nt.Cars[i].Flipped = false;
                CopyOrders(t, nt);
                return nt;
            }
            if (src is RoadVehicle rv)
            {
                int depot = rv.State == VState.InDepot ? rv.DepotId : FindAnyDepot(DepotKind.Road);
                if (depot < 0) { error = "No road depot available."; return null; }
                var nv = BuyRoadVehicle(rv.DefId, depot, rv.Cargo, out error);
                if (nv == null) return null;
                CopyOrders(rv, nv);
                return nv;
            }
            return null;
        }

        int FindAnyDepot(DepotKind k)
        {
            foreach (var d in Depots) if (d != null && d.Kind == k) return d.Id;
            return -1;
        }

        public void CopyOrders(Vehicle from, Vehicle to)
        {
            to.Orders.Clear();
            foreach (var o in from.Orders) to.Orders.Add(o.Clone());
            to.OrderIndex = 0; to.NeedPlan = true; to.NoPathNotifiedOrder = -1;
        }

        public void StartStop(Vehicle v)
        {
            v.Stopped = !v.Stopped;
            if (!v.Stopped) { v.NeedPlan = true; v.WaitDays = 0; }
        }

        public void SendToDepot(Vehicle v)
        {
            if (v.State == VState.InDepot) { v.Stopped = true; return; }
            v.ManualDepot = !v.ManualDepot;
            v.NeedPlan = true;
            if (v.State == VState.AtStation) v.DepartStation();
            v.Stopped = false;
        }

        public bool Refit(RoadVehicle v, CargoType c, out string error)
        {
            error = null;
            if (!v.Def.Refittable) { error = "This vehicle cannot be refitted."; return false; }
            if (c == CargoType.Passengers) { error = "Trucks cannot carry passengers."; return false; }
            if (v.State != VState.InDepot) { error = "Refitting is only possible inside a depot."; return false; }
            v.Load.Clear(); v.Cargo = c; return true;
        }

        public List<Vehicle> VehiclesServing(Station st)
        {
            var list = new List<Vehicle>();
            foreach (var v in Vehicles) foreach (var o in v.Orders) if (o.Kind == OrderKind.Station && o.Target == st.Id) { list.Add(v); break; }
            return list;
        }

        /// <summary>Human readable problem with an order, or null if fine.</summary>
        public string OrderProblem(Vehicle v, Order o)
        {
            if (o.Kind == OrderKind.Depot) return null;
            var st = GetStation(o.Target);
            if (st == null) return "Station no longer exists";
            if (v is Train)
            {
                if (!st.HasRail) return "Station has no railway platform";
                if (!RailConnected(v, st)) return "Not connected to this train's railway network";
            }
            else if (v is RoadVehicle rv)
            {
                bool bus = rv.Def.Kind == VehicleKind.Bus;
                if (bus && !st.HasBus) return "Station has no bus stop";
                if (!bus && !st.HasTruck) return "Station has no truck loading bay";
                if (!RoadConnected(rv, st)) return "Not connected to this vehicle's road network";
            }
            bool anyUseful = false;
            foreach (var h in v.Holds())
            {
                if (st.Accepts[(int)h.cargo] || st.Supplies[(int)h.cargo] || st.Waiting[(int)h.cargo].Total > 0) anyUseful = true;
                foreach (int id in st.NearbyIndustries) if (Industries[id].ProducesCargo(h.cargo)) anyUseful = true;
                if (h.cargo == CargoType.Passengers && st.CoveredPopulation > 0) anyUseful = true;
            }
            if (!anyUseful && o.Mode != LoadMode.Transfer && o.Mode != LoadMode.Unload) return "Station neither supplies nor accepts this vehicle's cargo";
            return null;
        }

        // -------- connectivity components (for order validation) --------
        int[] railComp, roadComp; int railCompVer = -1, roadCompVer = -1;
        int CFind(int[] p, int a) { while (p[a] != a) { p[a] = p[p[a]]; a = p[a]; } return a; }

        void EnsureRailComponents()
        {
            if (railCompVer == Rail.Version && railComp != null) return;
            railCompVer = Rail.Version;
            int n = Map.W * Map.H;
            railComp ??= new int[n];
            for (int i = 0; i < n; i++) railComp[i] = i;
            for (int t = 0; t < n; t++)
            {
                byte m = Map.Tiles[t].Rail; if (m == 0) continue;
                for (int k = 0; k < 2; k++)
                {
                    Dir d = k == 0 ? Dir.N : Dir.E;
                    bool has = false; for (int p = 0; p < 6; p++) if ((m & (1 << p)) != 0 && Track.Has(p, d)) has = true;
                    if (!has) continue;
                    int nb = Map.Neighbor(t, d); if (nb < 0) continue;
                    byte nm = Map.Tiles[nb].Rail; bool nhas = false;
                    for (int p = 0; p < 6; p++) if ((nm & (1 << p)) != 0 && Track.Has(p, d.Opp())) nhas = true;
                    if (!nhas || !Rail.CanExit(t, d) || !Rail.CanEnter(nb, d.Opp())) continue;
                    int a = CFind(railComp, t), b = CFind(railComp, nb); if (a != b) railComp[a] = b;
                }
            }
        }
        void EnsureRoadComponents()
        {
            if (roadCompVer == Roads.Version && roadComp != null) return;
            roadCompVer = Roads.Version;
            int n = Map.W * Map.H;
            roadComp ??= new int[n];
            for (int i = 0; i < n; i++) roadComp[i] = i;
            for (int t = 0; t < n; t++)
            {
                byte m = Map.Tiles[t].Road; if (m == 0) continue;
                for (int k = 0; k < 2; k++)
                {
                    Dir d = k == 0 ? Dir.N : Dir.E;
                    if ((m & (1 << (int)d)) == 0) continue;
                    int nb = Map.Neighbor(t, d); if (nb < 0) continue;
                    if ((Map.Tiles[nb].Road & (1 << (int)d.Opp())) == 0) continue;
                    int a = CFind(roadComp, t), b = CFind(roadComp, nb); if (a != b) roadComp[a] = b;
                }
            }
        }
        int VehicleTile(Vehicle v)
        {
            if (v.State == VState.InDepot) { var d = Depots[v.DepotId]; return d != null ? Map.Idx(d.X, d.Y) : -1; }
            if (v is Train t && t.Trail.Count > 0) return t.HeadSeg.Tile;
            if (v is RoadVehicle r) return r.Seg.Tile;
            return -1;
        }
        bool RailConnected(Vehicle v, Station st)
        {
            EnsureRailComponents();
            int vt = VehicleTile(v); if (vt < 0) return true;
            int c = CFind(railComp, vt);
            foreach (int tile in st.Tiles) if (Map.At(tile).Struct == StructType.RailStation && CFind(railComp, tile) == c) return true;
            return false;
        }
        bool RoadConnected(RoadVehicle v, Station st)
        {
            EnsureRoadComponents();
            int vt = VehicleTile(v); if (vt < 0) return true;
            int c = CFind(roadComp, vt);
            foreach (int tile in st.Tiles) if (Map.At(tile).Struct == StructType.RoadStop && CFind(roadComp, tile) == c) return true;
            return false;
        }
    }
}
