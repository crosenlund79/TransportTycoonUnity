using System;
using System.Collections.Generic;
using UnityEngine;

namespace TT.Sim
{
    /// <summary>A batch of cargo travelling together. Source is where it first entered the network.</summary>
    public struct CargoPacket
    {
        public int Amount;
        public int SourceStation;
        public short SrcX, SrcY;
        public int Days;       // days spent in vehicles
        public long Feeder;    // virtual transfer credit already granted to feeder legs
    }

    public sealed class CargoList
    {
        public readonly List<CargoPacket> Packets = new List<CargoPacket>();
        public int Total { get; private set; }

        public void Add(CargoPacket p)
        {
            if (p.Amount <= 0) return;
            Total += p.Amount;
            for (int i = Packets.Count - 1; i >= Math.Max(0, Packets.Count - 4); i--)
            {
                var q = Packets[i];
                if (q.SourceStation == p.SourceStation && Math.Abs(q.Days - p.Days) <= 3)
                {
                    q.Days = (q.Days * q.Amount + p.Days * p.Amount) / (q.Amount + p.Amount);
                    q.Amount += p.Amount; q.Feeder += p.Feeder;
                    Packets[i] = q; return;
                }
            }
            Packets.Add(p);
        }
        /// <summary>Remove up to amount units FIFO into dest.</summary>
        public int MoveTo(CargoList dest, int amount)
        {
            int moved = 0;
            while (amount > 0 && Packets.Count > 0)
            {
                var p = Packets[0];
                if (p.Amount <= amount)
                {
                    Packets.RemoveAt(0); dest.Add(p); amount -= p.Amount; moved += p.Amount; Total -= p.Amount;
                }
                else
                {
                    long feederPart = p.Feeder * amount / p.Amount;
                    var part = p; part.Amount = amount; part.Feeder = feederPart;
                    p.Amount -= amount; p.Feeder -= feederPart; Packets[0] = p;
                    dest.Add(part); Total -= amount; moved += amount; amount = 0;
                }
            }
            return moved;
        }
        /// <summary>Remove up to amount units without a destination (spoilage / overflow).</summary>
        public int Discard(int amount)
        {
            int removed = 0;
            while (amount > 0 && Packets.Count > 0)
            {
                int i = Packets.Count - 1; var p = Packets[i];
                int take = Math.Min(p.Amount, amount);
                p.Amount -= take; amount -= take; removed += take; Total -= take;
                if (p.Amount == 0) Packets.RemoveAt(i); else Packets[i] = p;
            }
            return removed;
        }
        public void Clear() { Packets.Clear(); Total = 0; }
        public void AgeOneDay()
        {
            for (int i = 0; i < Packets.Count; i++) { var p = Packets[i]; if (p.Days < 10000) p.Days++; Packets[i] = p; }
        }
        public void RecomputeTotal() { int t = 0; foreach (var p in Packets) t += p.Amount; Total = t; }
    }

    public sealed class HouseDef
    {
        public string Name; public int Population; public int Floors; public int Style;
        public static readonly HouseDef[] All =
        {
            new HouseDef { Name = "Cottage", Population = 9, Floors = 1, Style = 0 },
            new HouseDef { Name = "Family house", Population = 16, Floors = 2, Style = 1 },
            new HouseDef { Name = "Terraced houses", Population = 30, Floors = 2, Style = 2 },
            new HouseDef { Name = "Shops and offices", Population = 38, Floors = 3, Style = 3 },
            new HouseDef { Name = "Apartment block", Population = 66, Floors = 5, Style = 4 },
            new HouseDef { Name = "Office tower", Population = 104, Floors = 8, Style = 5 },
            new HouseDef { Name = "Church", Population = 6, Floors = 2, Style = 6 },
            new HouseDef { Name = "Town hall", Population = 20, Floors = 3, Style = 7 },
        };
        public const int Church = 6, TownHall = 7;
    }

    public sealed class Town
    {
        public int Id;
        public string Name;
        public int CX, CY;
        public int Radius;
        public readonly List<int> Houses = new List<int>(); // tile indices
        public int Population;
        public int PaxGenerated, PaxGeneratedLast;
        public int PaxPickedUp, PaxPickedUpLast;
        public int PaxDelivered, PaxDeliveredLast;
        public int GoodsReceived, GoodsReceivedLast;
        public float GrowthPoints;
        public int HousesBuiltTotal;
        public int LastGrowthDay = -1;
        /// <summary>Recent service quality 0..1 used for growth.</summary>
        public float ServiceLevel;
    }

    public sealed class Industry
    {
        public int Id;
        public IndustryType Type;
        public IndustryDef Def => IndustryDef.Get(Type);
        public int X, Y, W, H;
        public string Name;
        public readonly int[] InStock = new int[CargoInfo.Count];
        public readonly int[] OutStock = new int[CargoInfo.Count];
        public readonly int[] Produced = new int[CargoInfo.Count], ProducedLast = new int[CargoInfo.Count];
        public readonly int[] Transported = new int[CargoInfo.Count], TransportedLast = new int[CargoInfo.Count];
        public readonly int[] Received = new int[CargoInfo.Count], ReceivedLast = new int[CargoInfo.Count];
        public readonly int[] Wasted = new int[CargoInfo.Count];
        public readonly int[] ReceivedTotal = new int[CargoInfo.Count];
        public readonly int[] ProducedTotal = new int[CargoInfo.Count];
        public float ProductionCarry;
        public string Status = "Operating";
        public bool Active;
        public int CenterX => X + W / 2;
        public int CenterY => Y + H / 2;
        public bool Contains(int x, int y) => x >= X && y >= Y && x < X + W && y < Y + H;
        public bool AcceptsCargo(CargoType c) => Array.IndexOf(Def.Accepts, c) >= 0;
        public bool ProducesCargo(CargoType c) => Array.IndexOf(Def.Produces, c) >= 0;
    }

    public enum DepotKind : byte { Rail, Road }

    public sealed class Depot
    {
        public int Id; public DepotKind Kind; public int X, Y; public Dir Exit; public string Name;
    }

    public struct DeliveryRecord
    {
        public int Day; public CargoType Cargo; public int Amount; public long Income; public bool Transfer; public int VehicleId;
    }

    public enum StopKind : byte { Bus = 0, Truck = 1 }

    public sealed class Station
    {
        public int Id;
        public string Name;
        public readonly List<int> Tiles = new List<int>();
        public int SignX, SignY;
        public int TownId = -1;
        public readonly CargoList[] Waiting = new CargoList[CargoInfo.Count];
        /// <summary>0..1: how well this station is serviced for each cargo (affects how much cargo it receives).</summary>
        public readonly float[] Rating = new float[CargoInfo.Count];
        public readonly int[] LastPickupDay = new int[CargoInfo.Count];
        public readonly bool[] Accepts = new bool[CargoInfo.Count];
        public readonly bool[] Supplies = new bool[CargoInfo.Count];
        public readonly int[] PickedUpMonth = new int[CargoInfo.Count], PickedUpLast = new int[CargoInfo.Count];
        public readonly int[] DeliveredMonth = new int[CargoInfo.Count], DeliveredLast = new int[CargoInfo.Count];
        public readonly int[] Lost = new int[CargoInfo.Count];
        public readonly List<DeliveryRecord> Recent = new List<DeliveryRecord>();
        public bool HasRail, HasBus, HasTruck;
        public readonly HashSet<int> Catchment = new HashSet<int>();
        public readonly List<int> NearbyIndustries = new List<int>();
        public readonly List<int> NearbyHouses = new List<int>();
        public int CoveredPopulation;

        public Station()
        {
            for (int i = 0; i < CargoInfo.Count; i++) { Waiting[i] = new CargoList(); Rating[i] = 0.6f; LastPickupDay[i] = -1; }
        }
        public int TotalWaiting { get { int t = 0; foreach (var w in Waiting) t += w.Total; return t; } }
        public void AddRecent(DeliveryRecord r) { Recent.Insert(0, r); if (Recent.Count > 12) Recent.RemoveAt(Recent.Count - 1); }
    }

    public enum Ledger { Construction = 0, VehiclePurchase = 1, RunningCosts = 2, Maintenance = 3, Income = 4, LoanInterest = 5, VehicleSales = 6 }

    public sealed class FinancePeriod
    {
        public const int Categories = 7;
        public static readonly string[] Names = { "Construction", "New vehicles", "Vehicle running costs", "Property maintenance", "Cargo income", "Loan interest", "Vehicle sales" };
        public int Year, Month; // Month = -1 for yearly
        public readonly long[] Values = new long[Categories];
        public readonly long[] IncomeByCargo = new long[CargoInfo.Count];
        public readonly int[] DeliveredByCargo = new int[CargoInfo.Count];
        public long Total { get { long t = 0; foreach (var v in Values) t += v; return t; } }
        public void Add(FinancePeriod o)
        {
            for (int i = 0; i < Categories; i++) Values[i] += o.Values[i];
            for (int i = 0; i < CargoInfo.Count; i++) { IncomeByCargo[i] += o.IncomeByCargo[i]; DeliveredByCargo[i] += o.DeliveredByCargo[i]; }
        }
    }

    public sealed class Company
    {
        public string Name = "Ironvale Transport Co.";
        public long Money;
        public long Loan;
        public FinancePeriod ThisMonth = new FinancePeriod();
        public FinancePeriod ThisYear = new FinancePeriod();
        public readonly List<FinancePeriod> Months = new List<FinancePeriod>();
        public readonly List<FinancePeriod> Years = new List<FinancePeriod>();
        public long NetWorthCache;
        public long InfrastructureValue;

        public void Book(Ledger l, long amount)
        {
            Money += amount;
            ThisMonth.Values[(int)l] += amount;
            ThisYear.Values[(int)l] += amount;
        }
    }

    public enum NoticeKind : byte { Info, Good, Warning, Finance, Town }

    public sealed class Notice
    {
        public int Day; public string Text; public NoticeKind Kind;
        public int FocusX = -1, FocusY = -1; public int VehicleId = -1;
    }
}
