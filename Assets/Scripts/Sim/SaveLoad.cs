using System;
using System.Collections.Generic;
using System.IO;

namespace TT.Sim
{
    /// <summary>Versioned binary serialisation of the complete simulation state.</summary>
    public static class SaveLoad
    {
        const uint Magic = 0x31555454; // "TTU1"
        const int Version = 1;

        public static void Save(World w, string path)
        {
            string tmp = path + ".tmp";
            using (var fs = File.Create(tmp))
            using (var bw = new BinaryWriter(fs))
                Write(w, bw);
            if (File.Exists(path)) File.Delete(path);
            File.Move(tmp, path);
        }

        public static byte[] ToBytes(World w)
        {
            using (var ms = new MemoryStream())
            {
                using (var bw = new BinaryWriter(ms)) Write(w, bw);
                return ms.ToArray();
            }
        }

        public static World Load(string path)
        {
            using (var fs = File.OpenRead(path))
            using (var br = new BinaryReader(fs))
                return Read(br);
        }
        public static World FromBytes(byte[] data)
        {
            using (var ms = new MemoryStream(data))
            using (var br = new BinaryReader(ms))
                return Read(br);
        }

        /// <summary>Header info for menus without loading the whole world.</summary>
        public static bool Peek(string path, out string info)
        {
            info = null;
            try
            {
                using (var fs = File.OpenRead(path))
                using (var br = new BinaryReader(fs))
                {
                    if (br.ReadUInt32() != Magic) return false;
                    br.ReadInt32();
                    int seed = br.ReadInt32(); br.ReadBoolean();
                    int day = br.ReadInt32();
                    long money = br.ReadInt64();
                    string company = br.ReadString();
                    info = $"{company} — {World.DateString(day)} — {Money.Format(money)} (seed {seed})";
                    return true;
                }
            }
            catch { return false; }
        }

        static void Write(World w, BinaryWriter b)
        {
            b.Write(Magic); b.Write(Version);
            b.Write(w.Seed); b.Write(w.IsBenchmark);
            b.Write(w.Day); b.Write(w.Company.Money); b.Write(w.Company.Name);
            var r = w.Rules;
            b.Write(r.StartingMoney); b.Write(r.MaxLoan); b.Write(r.LoanStep); b.Write(r.AnnualInterest);
            b.Write(r.IndustryOutputLimit); b.Write(r.IndustryInputLimit); b.Write(r.StationCargoLimit);
            b.Write(w.TickInDay); b.Write(w.TotalTicks); b.Write(w.NextVehicleId);
            for (int i = 0; i < 3; i++) b.Write(w.NextUnitNumber[i]);
            b.Write(w.StationCounter); b.Write(w.Rng.State);
            // map
            var m = w.Map;
            b.Write(m.W); b.Write(m.H);
            foreach (var c in m.Corners) b.Write(c);
            for (int i = 0; i < m.Tiles.Length; i++)
            {
                ref var t = ref m.Tiles[i];
                b.Write((byte)t.Terrain); b.Write(t.Trees); b.Write(t.Road); b.Write((byte)t.RoadOwner); b.Write(t.Rail);
                b.Write((byte)t.Struct); b.Write(t.StructId); b.Write(t.Variant); b.Write(t.Extra); b.Write(t.Bridge); b.Write(t.BridgeH);
            }
            b.Write(w.Rail.Signals.Count);
            foreach (var kv in w.Rail.Signals) { b.Write(kv.Key); b.Write(kv.Value); }
            // towns
            b.Write(w.Towns.Count);
            foreach (var t in w.Towns)
            {
                b.Write(t.Name); b.Write(t.CX); b.Write(t.CY); b.Write(t.Radius);
                WriteInts(b, t.Houses);
                b.Write(t.PaxGenerated); b.Write(t.PaxGeneratedLast); b.Write(t.PaxPickedUp); b.Write(t.PaxPickedUpLast);
                b.Write(t.PaxDelivered); b.Write(t.PaxDeliveredLast); b.Write(t.GoodsReceived); b.Write(t.GoodsReceivedLast);
                b.Write(t.GrowthPoints); b.Write(t.HousesBuiltTotal); b.Write(t.LastGrowthDay); b.Write(t.ServiceLevel);
            }
            // industries
            b.Write(w.Industries.Count);
            foreach (var ind in w.Industries)
            {
                b.Write((byte)ind.Type); b.Write(ind.X); b.Write(ind.Y); b.Write(ind.W); b.Write(ind.H); b.Write(ind.Name);
                WriteArr(b, ind.InStock); WriteArr(b, ind.OutStock); WriteArr(b, ind.Produced); WriteArr(b, ind.ProducedLast);
                WriteArr(b, ind.Transported); WriteArr(b, ind.TransportedLast); WriteArr(b, ind.Received); WriteArr(b, ind.ReceivedLast); WriteArr(b, ind.Wasted); WriteArr(b, ind.ReceivedTotal); WriteArr(b, ind.ProducedTotal);
                b.Write(ind.ProductionCarry); b.Write(ind.Status ?? "");
            }
            // stations
            b.Write(w.Stations.Count);
            foreach (var st in w.Stations)
            {
                b.Write(st != null);
                if (st == null) continue;
                b.Write(st.Name); WriteInts(b, st.Tiles); b.Write(st.SignX); b.Write(st.SignY);
                for (int c = 0; c < CargoInfo.Count; c++)
                {
                    WriteCargo(b, st.Waiting[c]); b.Write(st.Rating[c]); b.Write(st.LastPickupDay[c]);
                    b.Write(st.PickedUpMonth[c]); b.Write(st.PickedUpLast[c]); b.Write(st.DeliveredMonth[c]); b.Write(st.DeliveredLast[c]); b.Write(st.Lost[c]);
                }
                b.Write(st.Recent.Count);
                foreach (var rr in st.Recent) { b.Write(rr.Day); b.Write((byte)rr.Cargo); b.Write(rr.Amount); b.Write(rr.Income); b.Write(rr.Transfer); b.Write(rr.VehicleId); }
            }
            // depots
            b.Write(w.Depots.Count);
            foreach (var d in w.Depots)
            {
                b.Write(d != null);
                if (d == null) continue;
                b.Write((byte)d.Kind); b.Write(d.X); b.Write(d.Y); b.Write((byte)d.Exit); b.Write(d.Name);
            }
            // company
            var co = w.Company;
            b.Write(co.Loan); b.Write(co.NetWorthCache); b.Write(co.InfrastructureValue);
            WritePeriod(b, co.ThisMonth); WritePeriod(b, co.ThisYear);
            b.Write(co.Months.Count); foreach (var p in co.Months) WritePeriod(b, p);
            b.Write(co.Years.Count); foreach (var p in co.Years) WritePeriod(b, p);
            // vehicles
            b.Write(w.Vehicles.Count);
            foreach (var v in w.Vehicles)
            {
                b.Write(v.IsTrain);
                b.Write(v.Id); b.Write(v.Number); b.Write(v.Name);
                b.Write(v.Orders.Count);
                foreach (var o in v.Orders) { b.Write((byte)o.Kind); b.Write(o.Target); b.Write((byte)o.Mode); }
                b.Write(v.OrderIndex); b.Write(v.Stopped); b.Write((byte)v.State); b.Write(v.DepotId); b.Write((byte)v.Wait); b.Write(v.WaitOther); b.Write(v.WaitDays);
                b.Write(v.ManualDepot); b.Write(v.CurrentStation); b.Write(v.LoadTimer); b.Write(v.StopTimer); b.Write(v.UnloadDone);
                b.Write(v.ProfitThisYear); b.Write(v.ProfitLastYear); b.Write(v.IncomeThisYear); b.Write(v.IncomeLastYear);
                b.Write(v.PurchaseValue); b.Write(v.BuildYear); b.Write(v.LastVisitedStation); b.Write(v.Odometer); b.Write(v.TripsCompleted);
                if (v is Train t)
                {
                    b.Write(t.Cars.Count);
                    foreach (var c in t.Cars) { b.Write(c.DefId); b.Write((byte)c.Cargo); b.Write(c.Capacity); b.Write(c.Flipped); WriteCargo(b, c.Load); }
                    WriteRail(b, t.Trail); b.Write(t.HeadPos); b.Write(t.Speed);
                    WriteRail(b, t.Path); b.Write(t.PathIndex); b.Write(t.StopIndex); b.Write(t.StopPos); b.Write(t.StopIsDepot); b.Write(t.StopStation);
                }
                else
                {
                    var rv = (RoadVehicle)v;
                    b.Write(rv.DefId); b.Write((byte)rv.Cargo); b.Write(rv.Capacity); WriteCargo(b, rv.Load);
                    WriteRoad(b, rv.Seg); WriteRoad(b, rv.PrevSeg); b.Write(rv.Pos); b.Write(rv.Speed);
                    b.Write(rv.Path.Count); foreach (var s in rv.Path) WriteRoad(b, s);
                    b.Write(rv.PathIndex); b.Write(rv.PathEndsAtStop); b.Write(rv.PathEndsAtDepot); b.Write(rv.TargetStation);
                }
            }
            // notices
            int start = Math.Max(0, w.Notices.Count - 60);
            b.Write(w.Notices.Count - start);
            for (int i = start; i < w.Notices.Count; i++)
            {
                var n = w.Notices[i];
                b.Write(n.Day); b.Write(n.Text ?? ""); b.Write((byte)n.Kind); b.Write(n.FocusX); b.Write(n.FocusY); b.Write(n.VehicleId);
            }
        }

        static World Read(BinaryReader b)
        {
            if (b.ReadUInt32() != Magic) throw new InvalidDataException("Not a Transport Tycoon Unity save file");
            int ver = b.ReadInt32();
            if (ver > Version) throw new InvalidDataException("Save file is from a newer version");
            int seed = b.ReadInt32(); bool bench = b.ReadBoolean();
            int day = b.ReadInt32(); long money = b.ReadInt64(); string companyName = b.ReadString();
            var rules = new GameRules
            {
                StartingMoney = b.ReadInt64(), MaxLoan = b.ReadInt64(), LoanStep = b.ReadInt64(), AnnualInterest = b.ReadSingle(),
                IndustryOutputLimit = b.ReadInt32(), IndustryInputLimit = b.ReadInt32(), StationCargoLimit = b.ReadInt32()
            };
            int tickInDay = b.ReadInt32(); long totalTicks = b.ReadInt64(); int nextVid = b.ReadInt32();
            var unitNums = new int[3]; for (int i = 0; i < 3; i++) unitNums[i] = b.ReadInt32();
            int stationCounter = b.ReadInt32(); ulong rngState = b.ReadUInt64();
            int mw = b.ReadInt32(), mh = b.ReadInt32();
            var w = new World(mw, mh, seed) { IsBenchmark = bench, Rules = rules, Day = day, TickInDay = tickInDay, TotalTicks = totalTicks, NextVehicleId = nextVid, StationCounter = stationCounter };
            for (int i = 0; i < 3; i++) w.NextUnitNumber[i] = unitNums[i];
            w.Rng.State = rngState;
            w.Company.Money = money; w.Company.Name = companyName;
            var m = w.Map;
            for (int i = 0; i < m.Corners.Length; i++) m.Corners[i] = b.ReadSByte();
            for (int i = 0; i < m.Tiles.Length; i++)
            {
                ref var t = ref m.Tiles[i];
                t.Terrain = (Terrain)b.ReadByte(); t.Trees = b.ReadByte(); t.Road = b.ReadByte(); t.RoadOwner = (Owner)b.ReadByte(); t.Rail = b.ReadByte();
                t.Struct = (StructType)b.ReadByte(); t.StructId = b.ReadInt32(); t.Variant = b.ReadByte(); t.Extra = b.ReadByte(); t.Bridge = b.ReadBoolean(); t.BridgeH = b.ReadSByte();
            }
            int sc = b.ReadInt32();
            for (int i = 0; i < sc; i++) { int k = b.ReadInt32(); w.Rail.Signals[k] = b.ReadByte(); }
            int tc = b.ReadInt32();
            for (int i = 0; i < tc; i++)
            {
                var t = new Town { Id = i, Name = b.ReadString(), CX = b.ReadInt32(), CY = b.ReadInt32(), Radius = b.ReadInt32() };
                ReadInts(b, t.Houses);
                t.PaxGenerated = b.ReadInt32(); t.PaxGeneratedLast = b.ReadInt32(); t.PaxPickedUp = b.ReadInt32(); t.PaxPickedUpLast = b.ReadInt32();
                t.PaxDelivered = b.ReadInt32(); t.PaxDeliveredLast = b.ReadInt32(); t.GoodsReceived = b.ReadInt32(); t.GoodsReceivedLast = b.ReadInt32();
                t.GrowthPoints = b.ReadSingle(); t.HousesBuiltTotal = b.ReadInt32(); t.LastGrowthDay = b.ReadInt32(); t.ServiceLevel = b.ReadSingle();
                w.Towns.Add(t);
            }
            int ic = b.ReadInt32();
            for (int i = 0; i < ic; i++)
            {
                var ind = new Industry { Id = i, Type = (IndustryType)b.ReadByte(), X = b.ReadInt32(), Y = b.ReadInt32(), W = b.ReadInt32(), H = b.ReadInt32(), Name = b.ReadString() };
                ReadArr(b, ind.InStock); ReadArr(b, ind.OutStock); ReadArr(b, ind.Produced); ReadArr(b, ind.ProducedLast);
                ReadArr(b, ind.Transported); ReadArr(b, ind.TransportedLast); ReadArr(b, ind.Received); ReadArr(b, ind.ReceivedLast); ReadArr(b, ind.Wasted); ReadArr(b, ind.ReceivedTotal); ReadArr(b, ind.ProducedTotal);
                ind.ProductionCarry = b.ReadSingle(); ind.Status = b.ReadString();
                w.Industries.Add(ind);
            }
            int stc = b.ReadInt32();
            for (int i = 0; i < stc; i++)
            {
                if (!b.ReadBoolean()) { w.Stations.Add(null); continue; }
                var st = new Station { Id = i, Name = b.ReadString() };
                ReadInts(b, st.Tiles); st.SignX = b.ReadInt32(); st.SignY = b.ReadInt32();
                for (int c = 0; c < CargoInfo.Count; c++)
                {
                    ReadCargo(b, st.Waiting[c]); st.Rating[c] = b.ReadSingle(); st.LastPickupDay[c] = b.ReadInt32();
                    st.PickedUpMonth[c] = b.ReadInt32(); st.PickedUpLast[c] = b.ReadInt32(); st.DeliveredMonth[c] = b.ReadInt32(); st.DeliveredLast[c] = b.ReadInt32(); st.Lost[c] = b.ReadInt32();
                }
                int rc = b.ReadInt32();
                for (int k = 0; k < rc; k++)
                    st.Recent.Add(new DeliveryRecord { Day = b.ReadInt32(), Cargo = (CargoType)b.ReadByte(), Amount = b.ReadInt32(), Income = b.ReadInt64(), Transfer = b.ReadBoolean(), VehicleId = b.ReadInt32() });
                w.Stations.Add(st);
            }
            int dc = b.ReadInt32();
            for (int i = 0; i < dc; i++)
            {
                if (!b.ReadBoolean()) { w.Depots.Add(null); continue; }
                w.Depots.Add(new Depot { Id = i, Kind = (DepotKind)b.ReadByte(), X = b.ReadInt32(), Y = b.ReadInt32(), Exit = (Dir)b.ReadByte(), Name = b.ReadString() });
            }
            var co = w.Company;
            co.Loan = b.ReadInt64(); co.NetWorthCache = b.ReadInt64(); co.InfrastructureValue = b.ReadInt64();
            co.ThisMonth = ReadPeriod(b); co.ThisYear = ReadPeriod(b);
            int mc = b.ReadInt32(); for (int i = 0; i < mc; i++) co.Months.Add(ReadPeriod(b));
            int yc = b.ReadInt32(); for (int i = 0; i < yc; i++) co.Years.Add(ReadPeriod(b));
            int vc = b.ReadInt32();
            for (int i = 0; i < vc; i++)
            {
                bool train = b.ReadBoolean();
                Vehicle v = train ? new Train() : (Vehicle)new RoadVehicle();
                v.Id = b.ReadInt32(); v.Number = b.ReadInt32(); v.Name = b.ReadString();
                int oc = b.ReadInt32();
                for (int k = 0; k < oc; k++) v.Orders.Add(new Order { Kind = (OrderKind)b.ReadByte(), Target = b.ReadInt32(), Mode = (LoadMode)b.ReadByte() });
                v.OrderIndex = b.ReadInt32(); v.Stopped = b.ReadBoolean(); v.State = (VState)b.ReadByte(); v.DepotId = b.ReadInt32(); v.Wait = (WaitKind)b.ReadByte(); v.WaitOther = b.ReadInt32(); v.WaitDays = b.ReadSingle();
                v.ManualDepot = b.ReadBoolean(); v.CurrentStation = b.ReadInt32(); v.LoadTimer = b.ReadSingle(); v.StopTimer = b.ReadSingle(); v.UnloadDone = b.ReadBoolean();
                v.ProfitThisYear = b.ReadInt64(); v.ProfitLastYear = b.ReadInt64(); v.IncomeThisYear = b.ReadInt64(); v.IncomeLastYear = b.ReadInt64();
                v.PurchaseValue = b.ReadInt64(); v.BuildYear = b.ReadInt32(); v.LastVisitedStation = b.ReadInt32(); v.Odometer = b.ReadSingle(); v.TripsCompleted = b.ReadInt32();
                if (v is Train t)
                {
                    int cc = b.ReadInt32();
                    for (int k = 0; k < cc; k++)
                    {
                        var car = new TrainCar { DefId = b.ReadInt32(), Cargo = (CargoType)b.ReadByte(), Capacity = b.ReadInt32(), Flipped = b.ReadBoolean() };
                        ReadCargo(b, car.Load); t.Cars.Add(car);
                    }
                    ReadRail(b, t.Trail); t.HeadPos = b.ReadSingle(); t.Speed = b.ReadSingle();
                    ReadRail(b, t.Path); t.PathIndex = b.ReadInt32(); t.StopIndex = b.ReadInt32(); t.StopPos = b.ReadSingle(); t.StopIsDepot = b.ReadBoolean(); t.StopStation = b.ReadInt32();
                    t.PlannedVersion = -1; t.NeedPlan = false;
                }
                else
                {
                    var rv = (RoadVehicle)v;
                    rv.DefId = b.ReadInt32(); rv.Cargo = (CargoType)b.ReadByte(); rv.Capacity = b.ReadInt32(); ReadCargo(b, rv.Load);
                    rv.Seg = ReadRoad(b); rv.PrevSeg = ReadRoad(b); rv.Pos = b.ReadSingle(); rv.Speed = b.ReadSingle();
                    int pc = b.ReadInt32(); for (int k = 0; k < pc; k++) rv.Path.Add(ReadRoad(b));
                    rv.PathIndex = b.ReadInt32(); rv.PathEndsAtStop = b.ReadBoolean(); rv.PathEndsAtDepot = b.ReadBoolean(); rv.TargetStation = b.ReadInt32();
                    rv.PlannedVersion = -1; rv.NeedPlan = false;
                }
                w.Vehicles.Add(v);
            }
            int nc = b.ReadInt32();
            for (int i = 0; i < nc; i++)
                w.Notices.Add(new Notice { Day = b.ReadInt32(), Text = b.ReadString(), Kind = (NoticeKind)b.ReadByte(), FocusX = b.ReadInt32(), FocusY = b.ReadInt32(), VehicleId = b.ReadInt32() });

            // rebuild derived state
            w.Rail.Invalidate(); w.Roads.Invalidate();
            w.Rail.EnsureBlocks();
            foreach (var v in w.Vehicles)
                if (v is RoadVehicle rv && rv.State != VState.InDepot) w.SetRoadTile(rv, rv.Seg.Tile);
            // paths were saved; keep them but let vehicles validate against the rebuilt network
            foreach (var v in w.Vehicles) { v.PlannedVersion = v.IsTrain ? w.Rail.Version : w.Roads.Version; }
            w.RebuildCoverage();
            w.UpdateServedFlags();
            w.Map.MarkAllDirty();
            World.Current = w;
            return w;
        }

        static void WriteInts(BinaryWriter b, List<int> l) { b.Write(l.Count); foreach (var i in l) b.Write(i); }
        static void ReadInts(BinaryReader b, List<int> l) { int n = b.ReadInt32(); for (int i = 0; i < n; i++) l.Add(b.ReadInt32()); }
        static void WriteArr(BinaryWriter b, int[] a) { foreach (var i in a) b.Write(i); }
        static void ReadArr(BinaryReader b, int[] a) { for (int i = 0; i < a.Length; i++) a[i] = b.ReadInt32(); }
        static void WriteCargo(BinaryWriter b, CargoList c)
        {
            b.Write(c.Packets.Count);
            foreach (var p in c.Packets) { b.Write(p.Amount); b.Write(p.SourceStation); b.Write(p.SrcX); b.Write(p.SrcY); b.Write(p.Days); b.Write(p.Feeder); }
        }
        static void ReadCargo(BinaryReader b, CargoList c)
        {
            c.Clear();
            int n = b.ReadInt32();
            for (int i = 0; i < n; i++)
                c.Packets.Add(new CargoPacket { Amount = b.ReadInt32(), SourceStation = b.ReadInt32(), SrcX = b.ReadInt16(), SrcY = b.ReadInt16(), Days = b.ReadInt32(), Feeder = b.ReadInt64() });
            c.RecomputeTotal();
        }
        static void WritePeriod(BinaryWriter b, FinancePeriod p)
        {
            b.Write(p.Year); b.Write(p.Month);
            foreach (var v in p.Values) b.Write(v);
            foreach (var v in p.IncomeByCargo) b.Write(v);
            foreach (var v in p.DeliveredByCargo) b.Write(v);
        }
        static FinancePeriod ReadPeriod(BinaryReader b)
        {
            var p = new FinancePeriod { Year = b.ReadInt32(), Month = b.ReadInt32() };
            for (int i = 0; i < p.Values.Length; i++) p.Values[i] = b.ReadInt64();
            for (int i = 0; i < p.IncomeByCargo.Length; i++) p.IncomeByCargo[i] = b.ReadInt64();
            for (int i = 0; i < p.DeliveredByCargo.Length; i++) p.DeliveredByCargo[i] = b.ReadInt32();
            return p;
        }
        static void WriteRail(BinaryWriter b, List<RailSeg> l) { b.Write(l.Count); foreach (var s in l) { b.Write(s.Tile); b.Write(s.Piece); b.Write((byte)s.From); } }
        static void ReadRail(BinaryReader b, List<RailSeg> l) { l.Clear(); int n = b.ReadInt32(); for (int i = 0; i < n; i++) l.Add(new RailSeg(b.ReadInt32(), b.ReadByte(), (Dir)b.ReadByte())); }
        static void WriteRoad(BinaryWriter b, RoadSeg s) { b.Write(s.Tile); b.Write(s.In); b.Write(s.Out); }
        static RoadSeg ReadRoad(BinaryReader b) => new RoadSeg(b.ReadInt32(), b.ReadByte(), b.ReadByte());
    }
}
