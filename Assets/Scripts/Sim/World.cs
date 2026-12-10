using System;
using System.Collections.Generic;
using UnityEngine;

namespace TT.Sim
{
    public sealed partial class World
    {
        public static World Current;

        public int Seed;
        public bool IsBenchmark;
        public GameRules Rules = new GameRules();
        public TileMap Map;
        public RailNet Rail;
        public RoadNet Roads;
        public Rng Rng;
        public readonly List<Town> Towns = new List<Town>();
        public readonly List<Industry> Industries = new List<Industry>();
        public readonly List<Station> Stations = new List<Station>();
        public readonly List<Depot> Depots = new List<Depot>();
        public readonly List<Vehicle> Vehicles = new List<Vehicle>();
        public readonly Company Company = new Company();
        public readonly List<Notice> Notices = new List<Notice>();
        public event Action<Notice> NoticePosted;
        /// <summary>Raised after construction or demolition changes tiles: (x0,y0,x1,y1).</summary>
        public event Action<string, int, int> SoundEvent;

        public int Day;           // days since 1 Jan StartYear
        public int TickInDay;
        public long TotalTicks;
        public int NextVehicleId = 1;
        public readonly int[] NextUnitNumber = new int[3];
        public bool AutosaveRequested;
        public int StationCounter;

        List<RoadVehicle>[] roadTiles;
        readonly Dictionary<int, long> crossingClosedUntil = new Dictionary<int, long>();
        readonly Dictionary<int, List<int>> houseStations = new Dictionary<int, List<int>>();
        static readonly List<RoadVehicle> emptyRV = new List<RoadVehicle>();
        public bool CoverageDirty = true;
        public float LastTickMs;

        public World(int w, int h, int seed)
        {
            Seed = seed;
            Map = new TileMap(w, h);
            Rail = new RailNet(this);
            Roads = new RoadNet(this);
            Rng = new Rng((ulong)(uint)seed * 7919UL + 17);
            roadTiles = new List<RoadVehicle>[w * h];
            Current = this;
        }

        // ================= calendar =================
        static readonly int[] MonthDays = { 31, 28, 31, 30, 31, 30, 31, 31, 30, 31, 30, 31 };
        public static readonly string[] MonthNames = { "Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec" };
        public static void DateOf(int day, out int y, out int m, out int d)
        {
            y = SimConst.StartYear + day / 365;
            int r = day % 365; m = 0;
            while (r >= MonthDays[m]) { r -= MonthDays[m]; m++; }
            d = r + 1;
        }
        public int Year { get { DateOf(Day, out int y, out _, out _); return y; } }
        public int Month { get { DateOf(Day, out _, out int m, out _); return m; } }
        public static string DateString(int day) { DateOf(day, out int y, out int m, out int d); return $"{d} {MonthNames[m]} {y}"; }
        public string DateText => DateString(Day);
        public float DayFraction => TickInDay / (float)SimConst.TicksPerDay;

        // ================= lookups =================
        public Station GetStation(int id) => id >= 0 && id < Stations.Count ? Stations[id] : null;
        public string StationName(int id) => GetStation(id)?.Name ?? "(removed station)";
        public Vehicle GetVehicle(int id) { foreach (var v in Vehicles) if (v.Id == id) return v; return null; }
        public string VehicleName(int id) => GetVehicle(id)?.Name ?? "another vehicle";
        public Depot DepotAt(int tile)
        {
            ref var t = ref Map.At(tile);
            if (t.Struct != StructType.RailDepot && t.Struct != StructType.RoadDepot) return null;
            return t.StructId >= 0 && t.StructId < Depots.Count ? Depots[t.StructId] : null;
        }
        public Industry IndustryAt(int x, int y)
        {
            ref var t = ref Map.At(x, y);
            return t.Struct == StructType.Industry ? Industries[t.StructId] : null;
        }
        public Town NearestTown(int x, int y, out int dist)
        {
            Town best = null; dist = int.MaxValue;
            foreach (var t in Towns) { int d = Math.Abs(t.CX - x) + Math.Abs(t.CY - y); if (d < dist) { dist = d; best = t; } }
            return best;
        }

        // ================= road vehicle spatial index =================
        public List<RoadVehicle> RoadVehiclesOnTile(int tile) => tile >= 0 && roadTiles[tile] != null ? roadTiles[tile] : emptyRV;
        public int RoadVehiclesOn(int tile) => RoadVehiclesOnTile(tile).Count;
        public void SetRoadTile(RoadVehicle v, int tile)
        {
            if (v.LastTile == tile) return;
            if (v.LastTile >= 0) roadTiles[v.LastTile]?.Remove(v);
            v.LastTile = tile;
            if (tile >= 0) (roadTiles[tile] ??= new List<RoadVehicle>(2)).Add(v);
        }
        public void CloseCrossing(int tile) { crossingClosedUntil[tile] = TotalTicks + 24; }
        public bool CrossingClosed(int tile) => crossingClosedUntil.TryGetValue(tile, out long t) && t > TotalTicks;
        public bool TrainOnTile(int tile)
        {
            for (int p = 0; p < 6; p++) if (Rail.PieceOcc[tile * 6 + p] > 0) return true;
            return false;
        }
        public int TrainInBlock(int block, Train self)
        {
            foreach (var v in Vehicles) if (v is Train t && t != self && t.State != VState.InDepot)
                    foreach (var s in t.Trail) if (Rail.BlockOf(s) == block) return t.Id;
            return -1;
        }
        public int TrainOnPiece(int tile, int piece, Train self)
        {
            foreach (var v in Vehicles) if (v is Train t && t != self && t.State != VState.InDepot)
                    foreach (var s in t.Trail) if (s.Tile == tile && s.Piece == piece) return t.Id;
            return -1;
        }
        public bool InWaitCycle(Vehicle start)
        {
            Vehicle cur = start;
            for (int i = 0; i < 16; i++)
            {
                if (cur.WaitOther < 0 || (cur.Wait != WaitKind.Traffic && cur.Wait != WaitKind.Intersection)) return false;
                var next = GetVehicle(cur.WaitOther);
                if (next == null) return false;
                if (next == start) return true;
                cur = next;
            }
            return true; // very long chain: treat as jam
        }

        // ================= notices =================
        public void Notify(string text, NoticeKind kind, Vehicle v = null, int x = -1, int y = -1)
        {
            var n = new Notice { Day = Day, Text = text, Kind = kind, VehicleId = v?.Id ?? -1, FocusX = x, FocusY = y };
            Notices.Add(n);
            if (Notices.Count > 200) Notices.RemoveAt(0);
            NoticePosted?.Invoke(n);
        }
        public void PlaySound(string name, int x, int y) => SoundEvent?.Invoke(name, x, y);

        // ================= main tick =================
        public void Tick()
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            TotalTicks++;
            Rail.EnsureBlocks();
            if (CoverageDirty) RebuildCoverage();
            for (int i = 0; i < Vehicles.Count; i++) Vehicles[i].Tick(this);
            TickInDay++;
            if (TickInDay >= SimConst.TicksPerDay) { TickInDay = 0; NewDay(); }
            LastTickMs = (float)sw.Elapsed.TotalMilliseconds;
        }

        void NewDay()
        {
            DateOf(Day, out int y0, out int m0, out _);
            Day++;
            DateOf(Day, out int y1, out int m1, out _);
            UpdateServedFlags();
            foreach (var ind in Industries) IndustryDaily(ind);
            TownsDaily();
            StationsDaily();
            foreach (var v in Vehicles) foreach (var h in v.Holds()) if (h.load.Total > 0) h.load.AgeOneDay();
            if (m1 != m0) MonthEnd(y0, m0);
            if (y1 != y0) YearEnd(y0);
        }

        // ================= service flags =================
        readonly bool[,] servedScratch = new bool[512, CargoInfo.Count];
        public void UpdateServedFlags()
        {
            foreach (var st in Stations) if (st != null) for (int c = 0; c < CargoInfo.Count; c++) st.Supplies[c] = false;
            foreach (var v in Vehicles)
            {
                foreach (var o in v.Orders)
                {
                    if (o.Kind != OrderKind.Station || o.Mode == LoadMode.Unload || o.Mode == LoadMode.Transfer || o.Mode == LoadMode.NoLoad) continue;
                    var st = GetStation(o.Target); if (st == null) continue;
                    foreach (var h in v.Holds()) if (h.capacity > 0) st.Supplies[(int)h.cargo] = true;
                }
            }
        }

        // ================= industries =================
        void IndustryDaily(Industry ind)
        {
            var def = ind.Def;
            int outCap = Rules.IndustryOutputLimit;
            ind.Active = false;
            if (def.IsPrimary)
            {
                ind.ProductionCarry += def.MonthlyRate / 30f * Rng.Range(0.8f, 1.2f);
                int amt = (int)ind.ProductionCarry; ind.ProductionCarry -= amt;
                foreach (var c in def.Produces)
                {
                    int space = outCap - ind.OutStock[(int)c];
                    int add = Math.Min(space, amt);
                    ind.OutStock[(int)c] += Math.Max(0, add);
                    ind.Produced[(int)c] += amt; ind.ProducedTotal[(int)c] += amt;
                    if (add < amt) ind.Wasted[(int)c] += amt - Math.Max(0, add);
                    ind.Status = add < amt ? "Output store full — production is being lost. Collect more often." : "Operating";
                }
                ind.Active = amt > 0;
            }
            else
            {
                int rate = (int)Math.Ceiling(def.MonthlyRate / 30f);
                int possible;
                if (def.Produces.Length == 0)
                {
                    int c = (int)def.Accepts[0];
                    possible = Math.Min(rate, ind.InStock[c]);
                    ind.InStock[c] -= possible;
                    ind.Status = possible > 0 ? "Generating electricity" : "Idle — waiting for coal deliveries";
                }
                else
                {
                    int outC = (int)def.Produces[0];
                    int space = Math.Max(0, outCap - ind.OutStock[outC]);
                    possible = Math.Min(rate, space);
                    if (def.NeedsAllInputs) foreach (var c in def.Accepts) possible = Math.Min(possible, ind.InStock[(int)c]);
                    else { int sum = 0; foreach (var c in def.Accepts) sum += ind.InStock[(int)c]; possible = Math.Min(possible, sum); }
                    if (possible > 0)
                    {
                        if (def.NeedsAllInputs) foreach (var c in def.Accepts) ind.InStock[(int)c] -= possible;
                        else
                        {
                            int left = possible;
                            foreach (var c in def.Accepts) { int t = Math.Min(left, ind.InStock[(int)c]); ind.InStock[(int)c] -= t; left -= t; }
                        }
                        ind.OutStock[outC] += possible;
                        ind.Produced[outC] += possible; ind.ProducedTotal[outC] += possible;
                    }
                    if (possible > 0) ind.Status = "Operating";
                    else if (space <= 0) ind.Status = "Halted — output store full. Transport the " + CargoInfo.Get((CargoType)outC).Name.ToLower() + " away.";
                    else
                    {
                        var missing = new List<string>();
                        foreach (var c in def.Accepts) if (ind.InStock[(int)c] <= 0) missing.Add(CargoInfo.Get(c).Name.ToLower());
                        ind.Status = "Idle — waiting for " + string.Join(" and ", missing) + (def.NeedsAllInputs && def.Accepts.Length > 1 ? " (needs both inputs)" : "");
                    }
                }
                ind.Active = possible > 0;
            }
            // hand output to nearby stations that are being served for that cargo
            foreach (var c in def.Produces)
            {
                int stock = ind.OutStock[(int)c];
                if (stock <= 0) continue;
                float ratingSum = 0; int count = 0;
                foreach (var st in Stations)
                {
                    if (st == null || !st.Supplies[(int)c] || !st.NearbyIndustries.Contains(ind.Id)) continue;
                    if (!st.HasRail && !st.HasTruck) continue;
                    ratingSum += st.Rating[(int)c]; count++;
                }
                if (count == 0) continue;
                float moveFrac = Mathf.Clamp01(ratingSum / count);
                int toMove = Mathf.Max(1, Mathf.RoundToInt(stock * moveFrac));
                int moved = 0;
                foreach (var st in Stations)
                {
                    if (st == null || !st.Supplies[(int)c] || !st.NearbyIndustries.Contains(ind.Id)) continue;
                    if (!st.HasRail && !st.HasTruck) continue;
                    int share = Mathf.RoundToInt(toMove * st.Rating[(int)c] / Mathf.Max(0.01f, ratingSum));
                    share = Math.Min(share, stock - moved);
                    if (share <= 0) continue;
                    st.Waiting[(int)c].Add(new CargoPacket { Amount = share, SourceStation = st.Id, SrcX = (short)st.SignX, SrcY = (short)st.SignY });
                    moved += share;
                }
                ind.OutStock[(int)c] -= moved;
                ind.Transported[(int)c] += moved;
            }
        }

        // ================= towns =================
        void TownsDaily()
        {
            foreach (var town in Towns)
            {
                foreach (int h in town.Houses)
                {
                    ref var t = ref Map.At(h);
                    int pop = HouseDef.All[t.Variant].Population;
                    float gen = pop / 32f * Rng.Range(0.6f, 1.4f);
                    int n = (int)gen; if (Rng.Value() < gen - n) n++;
                    if (n <= 0) continue;
                    town.PaxGenerated += n;
                    if (!houseStations.TryGetValue(h, out var list) || list.Count == 0) continue;
                    // pick the best-rated served station
                    Station best = null; float bestR = -1;
                    foreach (int sid in list)
                    {
                        var st = Stations[sid];
                        if (st == null || !st.Supplies[0] || (!st.HasBus && !st.HasRail)) continue;
                        float r = st.Rating[0] + Rng.Value() * 0.2f;
                        if (r > bestR) { bestR = r; best = st; }
                    }
                    if (best == null) continue;
                    int amount = Mathf.RoundToInt(n * Mathf.Clamp01(best.Rating[0] + 0.1f));
                    if (amount > 0) best.Waiting[0].Add(new CargoPacket { Amount = amount, SourceStation = best.Id, SrcX = (short)best.SignX, SrcY = (short)best.SignY });
                }
            }
        }

        // ================= stations =================
        void StationsDaily()
        {
            foreach (var st in Stations)
            {
                if (st == null) continue;
                for (int c = 0; c < CargoInfo.Count; c++)
                {
                    float target = 0.45f;
                    int since = st.LastPickupDay[c] < 0 ? 999 : Day - st.LastPickupDay[c];
                    if (since <= 7) target += 0.33f; else if (since <= 15) target += 0.22f; else if (since <= 30) target += 0.1f; else if (since > 90) target -= 0.15f;
                    int waiting = st.Waiting[c].Total;
                    if (waiting > 600) target -= 0.2f; else if (waiting > 300) target -= 0.1f; else if (waiting < 100) target += 0.05f;
                    target = Mathf.Clamp(target, 0.15f, 0.92f);
                    st.Rating[c] = Mathf.MoveTowards(st.Rating[c], target, 0.02f);
                    if (waiting > 250) { int leave = (waiting - 250) / 25; if (leave > 0) { st.Lost[c] += st.Waiting[c].Discard(leave); waiting -= leave; } } // long queues slowly give up
                    int over = waiting - Rules.StationCargoLimit;
                    if (over > 0) st.Lost[c] += st.Waiting[c].Discard(over);
                }
            }
        }

        public void RebuildCoverage()
        {
            CoverageDirty = false;
            houseStations.Clear();
            foreach (var st in Stations)
            {
                if (st == null) continue;
                st.Catchment.Clear(); st.NearbyIndustries.Clear(); st.NearbyHouses.Clear();
                st.HasRail = st.HasBus = st.HasTruck = false;
                foreach (int tile in st.Tiles)
                {
                    ref var t = ref Map.At(tile);
                    int r = SimConst.RoadCatchment;
                    if (t.Struct == StructType.RailStation) { st.HasRail = true; r = SimConst.RailCatchment; }
                    else if (t.Struct == StructType.RoadStop) { if (t.Variant == (byte)StopKind.Bus) st.HasBus = true; else st.HasTruck = true; }
                    int x = Map.X(tile), y = Map.Y(tile);
                    for (int dy = -r; dy <= r; dy++)
                        for (int dx = -r; dx <= r; dx++)
                            if (Map.In(x + dx, y + dy)) st.Catchment.Add(Map.Idx(x + dx, y + dy));
                }
                int pop = 0;
                foreach (int tile in st.Catchment)
                {
                    ref var t = ref Map.At(tile);
                    if (t.Struct == StructType.House)
                    {
                        st.NearbyHouses.Add(tile); pop += HouseDef.All[t.Variant].Population;
                        if (st.HasBus || st.HasRail)
                        {
                            if (!houseStations.TryGetValue(tile, out var l)) houseStations[tile] = l = new List<int>();
                            l.Add(st.Id);
                        }
                    }
                    else if (t.Struct == StructType.Industry && !st.NearbyIndustries.Contains(t.StructId)) st.NearbyIndustries.Add(t.StructId);
                }
                st.CoveredPopulation = pop;
                for (int c = 0; c < CargoInfo.Count; c++) st.Accepts[c] = false;
                bool freight = st.HasRail || st.HasTruck;
                bool pax = st.HasRail || st.HasBus;
                if (pax && pop >= 20) st.Accepts[(int)CargoType.Passengers] = true;
                if (freight && pop >= 60) st.Accepts[(int)CargoType.Goods] = true;
                if (freight) foreach (int id in st.NearbyIndustries) foreach (var c in Industries[id].Def.Accepts) st.Accepts[(int)c] = true;
                var town = NearestTown(st.SignX, st.SignY, out _);
                st.TownId = town?.Id ?? -1;
            }
        }

        /// <summary>Unload (deliver / transfer) cargo from a vehicle hold. Returns true if anything moved.</summary>
        public bool UnloadFrom(Vehicle v, Station st, CargoType cargo, CargoList load, LoadMode mode, ref int budget)
        {
            int c = (int)cargo;
            bool accepted = st.Accepts[c];
            bool moved = false;
            for (int i = 0; i < load.Packets.Count && budget > 0;)
            {
                var p = load.Packets[i];
                bool own = p.SourceStation == st.Id;
                bool deliver = false, transfer = false;
                switch (mode)
                {
                    case LoadMode.Transfer: transfer = true; break;
                    case LoadMode.Unload: if (accepted && !own) deliver = true; else transfer = true; break;
                    default: deliver = accepted && !own; break;
                }
                if (!deliver && !transfer) { i++; continue; }
                int take = Math.Min(budget, p.Amount);
                var part = p; part.Amount = take; part.Feeder = p.Amount > 0 ? p.Feeder * take / p.Amount : 0;
                p.Amount -= take; p.Feeder -= part.Feeder;
                if (p.Amount <= 0) load.Packets.RemoveAt(i); else { load.Packets[i] = p; i++; }
                budget -= take; moved = true;
                if (deliver) Deliver(v, st, cargo, part);
                else
                {
                    int dist = Math.Abs(part.SrcX - st.SignX) + Math.Abs(part.SrcY - st.SignY);
                    long credit = own ? 0 : (long)(CargoInfo.Payment(cargo, part.Amount, dist, part.Days) * 0.7f) - part.Feeder;
                    if (credit < 0) credit = 0;
                    part.Feeder += credit;
                    v.ProfitThisYear += credit;
                    st.Waiting[c].Add(part);
                    st.AddRecent(new DeliveryRecord { Day = Day, Cargo = cargo, Amount = part.Amount, Income = credit, Transfer = true, VehicleId = v.Id });
                }
            }
            load.RecomputeTotal();
            if (moved) v.CargoActivity = 1f;
            return moved;
        }

        void Deliver(Vehicle v, Station st, CargoType cargo, CargoPacket p)
        {
            int c = (int)cargo;
            int dist = Math.Abs(p.SrcX - st.SignX) + Math.Abs(p.SrcY - st.SignY);
            long pay = CargoInfo.Payment(cargo, p.Amount, dist, p.Days);
            Company.Book(Ledger.Income, pay);
            Company.ThisMonth.IncomeByCargo[c] += pay; Company.ThisYear.IncomeByCargo[c] += pay;
            Company.ThisMonth.DeliveredByCargo[c] += p.Amount; Company.ThisYear.DeliveredByCargo[c] += p.Amount;
            v.IncomeThisYear += pay;
            v.ProfitThisYear += pay - p.Feeder;
            v.LastDeliveryIncome += (int)pay; v.LastDeliveryDay = Day;
            st.DeliveredMonth[c] += p.Amount;
            st.AddRecent(new DeliveryRecord { Day = Day, Cargo = cargo, Amount = p.Amount, Income = pay, VehicleId = v.Id });
            // effect on the destination
            if (cargo == CargoType.Passengers || cargo == CargoType.Goods)
            {
                var town = st.TownId >= 0 ? Towns[st.TownId] : null;
                if (town != null) { if (cargo == CargoType.Passengers) town.PaxDelivered += p.Amount; else town.GoodsReceived += p.Amount; }
                if (cargo == CargoType.Goods && st.CoveredPopulation < 60) GiveToIndustry(st, cargo, p.Amount);
            }
            else GiveToIndustry(st, cargo, p.Amount);
            PlaySound("cash", st.SignX, st.SignY);
        }

        void GiveToIndustry(Station st, CargoType cargo, int amount)
        {
            Industry best = null; int bestD = int.MaxValue;
            foreach (int id in st.NearbyIndustries)
            {
                var ind = Industries[id];
                if (!ind.AcceptsCargo(cargo)) continue;
                int d = Math.Abs(ind.CenterX - st.SignX) + Math.Abs(ind.CenterY - st.SignY);
                if (d < bestD) { bestD = d; best = ind; }
            }
            if (best == null) return;
            int c = (int)cargo;
            best.Received[c] += amount; best.ReceivedTotal[c] += amount;
            int space = Rules.IndustryInputLimit - best.InStock[c];
            int add = Math.Max(0, Math.Min(space, amount));
            best.InStock[c] += add;
            if (add < amount) best.Wasted[c] += amount - add;
        }

        // ================= month / year =================
        void MonthEnd(int year, int month)
        {
            // vehicle running costs
            long running = 0;
            foreach (var v in Vehicles)
            {
                if (v.State == VState.InDepot && v.Stopped) continue;
                long cost = v.RunningCostPerYear / 12;
                running += cost; v.ProfitThisYear -= cost;
            }
            Company.Book(Ledger.RunningCosts, -running);
            Company.Book(Ledger.Maintenance, -ComputeMaintenance(out long infraValue));
            Company.InfrastructureValue = infraValue;
            long interest = (long)(Company.Loan * Rules.AnnualInterest / 12f);
            if (interest > 0) Company.Book(Ledger.LoanInterest, -interest);

            Company.ThisMonth.Year = year; Company.ThisMonth.Month = month;
            Company.Months.Add(Company.ThisMonth);
            if (Company.Months.Count > 24) Company.Months.RemoveAt(0);
            var closed = Company.ThisMonth;
            Company.ThisMonth = new FinancePeriod();
            UpdateNetWorth();

            foreach (var ind in Industries)
                for (int c = 0; c < CargoInfo.Count; c++)
                {
                    ind.ProducedLast[c] = ind.Produced[c]; ind.Produced[c] = 0;
                    ind.TransportedLast[c] = ind.Transported[c]; ind.Transported[c] = 0;
                    ind.ReceivedLast[c] = ind.Received[c]; ind.Received[c] = 0;
                }
            foreach (var st in Stations)
            {
                if (st == null) continue;
                for (int c = 0; c < CargoInfo.Count; c++)
                {
                    st.PickedUpLast[c] = st.PickedUpMonth[c]; st.PickedUpMonth[c] = 0;
                    st.DeliveredLast[c] = st.DeliveredMonth[c]; st.DeliveredMonth[c] = 0;
                }
            }
            foreach (var town in Towns)
            {
                town.PaxGeneratedLast = town.PaxGenerated; town.PaxGenerated = 0;
                town.PaxPickedUpLast = town.PaxPickedUp; town.PaxPickedUp = 0;
                town.PaxDeliveredLast = town.PaxDelivered; town.PaxDelivered = 0;
                town.GoodsReceivedLast = town.GoodsReceived; town.GoodsReceived = 0;
                TownMonthlyGrowth(town);
            }
            CoverageDirty = true;
            if (Company.Money < 0) Notify($"Your bank balance is negative ({Money.Format(Company.Money)}). Take out a loan or reduce costs — construction and purchases are blocked.", NoticeKind.Finance);
            if ((month + 1) % 3 == 0) AutosaveRequested = true;
            if (closed.Total != 0) Notify($"{MonthNames[month]} {year}: {(closed.Total >= 0 ? "profit" : "loss")} of {Money.Format(Math.Abs(closed.Total))}. Income {Money.Format(closed.Values[(int)Ledger.Income])}.", NoticeKind.Finance);
        }

        void YearEnd(int year)
        {
            Company.ThisYear.Year = year; Company.ThisYear.Month = -1;
            Company.Years.Add(Company.ThisYear);
            var y = Company.ThisYear;
            Company.ThisYear = new FinancePeriod();
            foreach (var v in Vehicles)
            {
                v.ProfitLastYear = v.ProfitThisYear; v.ProfitThisYear = 0;
                v.IncomeLastYear = v.IncomeThisYear; v.IncomeThisYear = 0;
            }
            Notify($"Annual report {year}: income {Money.Format(y.Values[(int)Ledger.Income])}, expenses {Money.Format(y.Total - y.Values[(int)Ledger.Income])}, result {Money.Format(y.Total)}. Net worth {Money.Format(Company.NetWorthCache)}.", NoticeKind.Finance);
        }

        public long ComputeMaintenance(out long infraValue)
        {
            long m = 0; infraValue = 0;
            for (int i = 0; i < Map.Tiles.Length; i++)
            {
                ref var t = ref Map.Tiles[i];
                if (t.Rail != 0)
                {
                    int pieces = 0; for (int p = 0; p < 6; p++) if ((t.Rail & (1 << p)) != 0) pieces++;
                    m += pieces * Prices.MaintRail; infraValue += pieces * Prices.RailPiece / 2;
                }
                if (t.Road != 0 && t.RoadOwner == Owner.Company) { m += Prices.MaintRoad; infraValue += Prices.Road / 2; }
                if (t.Bridge && (t.Rail != 0 || t.RoadOwner == Owner.Company)) { m += Prices.MaintBridge; infraValue += Prices.BridgeRoad / 2; }
                switch (t.Struct)
                {
                    case StructType.RailStation: m += Prices.MaintStationTile; infraValue += Prices.RailStation / 2; break;
                    case StructType.RoadStop: m += Prices.MaintStop; infraValue += Prices.BusStop / 2; break;
                    case StructType.RailDepot: case StructType.RoadDepot: m += Prices.MaintDepot; infraValue += Prices.RoadDepot / 2; break;
                }
            }
            m += Rail.Signals.Count * Prices.MaintSignal;
            return m;
        }

        public void UpdateNetWorth()
        {
            long vehicles = 0; int year = Year;
            foreach (var v in Vehicles) vehicles += v.Value(year);
            Company.NetWorthCache = Company.Money - Company.Loan + vehicles + Company.InfrastructureValue;
        }

        // ================= finance actions =================
        public bool CanAfford(long cost) => cost <= 0 || Company.Money >= cost;
        public bool Spend(Ledger l, long cost)
        {
            if (!CanAfford(cost)) return false;
            Company.Book(l, -cost);
            return true;
        }
        public bool Borrow()
        {
            if (Company.Loan + Rules.LoanStep > Rules.MaxLoan) return false;
            Company.Loan += Rules.LoanStep; Company.Money += Rules.LoanStep; return true;
        }
        public bool Repay()
        {
            if (Company.Loan <= 0 || Company.Money < Rules.LoanStep) return false;
            Company.Loan -= Rules.LoanStep; Company.Money -= Rules.LoanStep; return true;
        }
    }
}
