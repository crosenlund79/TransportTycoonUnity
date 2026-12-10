using System;
using UnityEngine;

namespace TT.Sim
{
    public enum CargoType : byte { Passengers = 0, Coal = 1, IronOre = 2, Timber = 3, Steel = 4, Goods = 5 }

    public sealed class CargoInfo
    {
        public CargoType Type;
        public string Name, Unit;
        public Color Color;
        /// <summary>Payment per unit per tile of (Manhattan) distance, before time penalty.</summary>
        public float Rate;
        /// <summary>Transit days paid at full rate; then linear decay over Days2; then faster decay.</summary>
        public int Days1, Days2;
        public float WeightPerUnit; // tonnes

        public static readonly CargoInfo[] All =
        {
            new CargoInfo { Type = CargoType.Passengers, Name = "Passengers", Unit = "passengers", Color = new Color(0.35f,0.62f,0.95f), Rate = 1.35f, Days1 = 14, Days2 = 30, WeightPerUnit = 0.08f },
            new CargoInfo { Type = CargoType.Coal, Name = "Coal", Unit = "t", Color = new Color(0.22f,0.22f,0.24f), Rate = 1.05f, Days1 = 40, Days2 = 255, WeightPerUnit = 1f },
            new CargoInfo { Type = CargoType.IronOre, Name = "Iron Ore", Unit = "t", Color = new Color(0.62f,0.32f,0.22f), Rate = 1.10f, Days1 = 36, Days2 = 255, WeightPerUnit = 1f },
            new CargoInfo { Type = CargoType.Timber, Name = "Timber", Unit = "t", Color = new Color(0.55f,0.40f,0.22f), Rate = 1.20f, Days1 = 30, Days2 = 200, WeightPerUnit = 1f },
            new CargoInfo { Type = CargoType.Steel, Name = "Steel", Unit = "t", Color = new Color(0.62f,0.66f,0.72f), Rate = 1.55f, Days1 = 24, Days2 = 150, WeightPerUnit = 1f },
            new CargoInfo { Type = CargoType.Goods, Name = "Goods", Unit = "crates", Color = new Color(0.90f,0.55f,0.20f), Rate = 1.85f, Days1 = 12, Days2 = 60, WeightPerUnit = 0.5f },
        };
        public const int Count = 6;
        public static CargoInfo Get(CargoType t) => All[(int)t];

        /// <summary>Delivery payment for <paramref name="amount"/> units carried <paramref name="distance"/> tiles in <paramref name="days"/> transit days.</summary>
        public static long Payment(CargoType t, int amount, int distance, int days)
        {
            var c = Get(t);
            float f;
            if (days <= c.Days1) f = 1f;
            else if (days <= c.Days1 + c.Days2) f = 1f - 0.5f * (days - c.Days1) / Math.Max(1, c.Days2);
            else f = 0.5f - 0.01f * (days - c.Days1 - c.Days2);
            f = Mathf.Clamp(f, 0.15f, 1f);
            return (long)Math.Round(amount * c.Rate * distance * f);
        }
    }

    public enum VehicleKind : byte { Bus, Truck, Locomotive, Wagon }

    public sealed class VehicleDef
    {
        public int Id;
        public string Name, Description;
        public VehicleKind Kind;
        public long Cost, RunningCostPerYear;
        public float MaxSpeed;      // tiles per day
        public int Capacity;        // units
        public CargoType Cargo;     // default cargo
        public bool Refittable;     // trucks: may carry any freight
        public float Length;        // tiles
        public float Power;         // kW (locomotives / road vehicles)
        public float Mass;          // tonnes, empty
        public int Style;           // presentation hint

        public const float KmhPerTilePerDay = 28f;

        public static readonly VehicleDef[] All =
        {
            new VehicleDef { Id = 0, Name = "Hartwell Townliner", Description = "Single-deck bus", Kind = VehicleKind.Bus, Cost = 16000, RunningCostPerYear = 2600, MaxSpeed = 2.3f, Capacity = 31, Cargo = CargoType.Passengers, Length = 0.36f, Power = 90, Mass = 7, Style = 0 },
            new VehicleDef { Id = 1, Name = "Corwen L4 Light Truck", Description = "Nimble, refittable light truck", Kind = VehicleKind.Truck, Cost = 14000, RunningCostPerYear = 2100, MaxSpeed = 2.5f, Capacity = 16, Cargo = CargoType.Coal, Refittable = true, Length = 0.30f, Power = 80, Mass = 4, Style = 1 },
            new VehicleDef { Id = 2, Name = "Corwen H9 Heavy Truck", Description = "Slow but carries twice the load", Kind = VehicleKind.Truck, Cost = 26000, RunningCostPerYear = 3500, MaxSpeed = 2.0f, Capacity = 32, Cargo = CargoType.Coal, Refittable = true, Length = 0.40f, Power = 140, Mass = 9, Style = 2 },
            new VehicleDef { Id = 3, Name = "Kestrel 2-6-0 Steam", Description = "Dependable steam locomotive", Kind = VehicleKind.Locomotive, Cost = 42000, RunningCostPerYear = 8200, MaxSpeed = 3.1f, Length = 0.62f, Power = 900, Mass = 70, Style = 0 },
            new VehicleDef { Id = 4, Name = "Meridian D1 Diesel", Description = "Fast, powerful diesel locomotive", Kind = VehicleKind.Locomotive, Cost = 88000, RunningCostPerYear = 15500, MaxSpeed = 4.4f, Length = 0.66f, Power = 1800, Mass = 80, Style = 1 },
            new VehicleDef { Id = 5, Name = "Passenger Carriage", Kind = VehicleKind.Wagon, Cost = 7000, RunningCostPerYear = 650, Capacity = 40, Cargo = CargoType.Passengers, Length = 0.56f, Mass = 22, Style = 0 },
            new VehicleDef { Id = 6, Name = "Coal Hopper", Kind = VehicleKind.Wagon, Cost = 5500, RunningCostPerYear = 500, Capacity = 30, Cargo = CargoType.Coal, Length = 0.46f, Mass = 14, Style = 1 },
            new VehicleDef { Id = 7, Name = "Iron Ore Hopper", Kind = VehicleKind.Wagon, Cost = 5500, RunningCostPerYear = 500, Capacity = 30, Cargo = CargoType.IronOre, Length = 0.46f, Mass = 14, Style = 2 },
            new VehicleDef { Id = 8, Name = "Timber Flat", Kind = VehicleKind.Wagon, Cost = 5000, RunningCostPerYear = 450, Capacity = 26, Cargo = CargoType.Timber, Length = 0.50f, Mass = 12, Style = 3 },
            new VehicleDef { Id = 9, Name = "Steel Flat", Kind = VehicleKind.Wagon, Cost = 6000, RunningCostPerYear = 500, Capacity = 26, Cargo = CargoType.Steel, Length = 0.50f, Mass = 15, Style = 4 },
            new VehicleDef { Id = 10, Name = "Goods Van", Kind = VehicleKind.Wagon, Cost = 6500, RunningCostPerYear = 550, Capacity = 28, Cargo = CargoType.Goods, Length = 0.52f, Mass = 16, Style = 5 },
        };
        public static VehicleDef Get(int id) => All[id];
        public static VehicleDef WagonFor(CargoType c)
        {
            foreach (var d in All) if (d.Kind == VehicleKind.Wagon && d.Cargo == c) return d;
            return null;
        }
        public bool IsRoad => Kind == VehicleKind.Bus || Kind == VehicleKind.Truck;
        public int SpeedKmh => Mathf.RoundToInt(MaxSpeed * KmhPerTilePerDay);
    }

    public enum IndustryType : byte { Forest, CoalMine, IronMine, Sawmill, SteelMill, Factory, PowerStation }

    public sealed class IndustryDef
    {
        public IndustryType Type;
        public string Name;
        public int W, H;
        public CargoType[] Produces = Array.Empty<CargoType>();
        public CargoType[] Accepts = Array.Empty<CargoType>();
        /// <summary>Primary: units produced per month. Secondary: max units processed per month.</summary>
        public int MonthlyRate;
        /// <summary>Secondary industries that need all inputs together (steel mill).</summary>
        public bool NeedsAllInputs;
        public Color Color;

        public static readonly IndustryDef[] All =
        {
            new IndustryDef { Type = IndustryType.Forest, Name = "Forest", W = 4, H = 4, Produces = new[] { CargoType.Timber }, MonthlyRate = 96, Color = new Color(0.2f,0.5f,0.2f) },
            new IndustryDef { Type = IndustryType.CoalMine, Name = "Coal Mine", W = 3, H = 3, Produces = new[] { CargoType.Coal }, MonthlyRate = 130, Color = new Color(0.2f,0.2f,0.2f) },
            new IndustryDef { Type = IndustryType.IronMine, Name = "Iron Ore Mine", W = 3, H = 3, Produces = new[] { CargoType.IronOre }, MonthlyRate = 110, Color = new Color(0.6f,0.3f,0.2f) },
            new IndustryDef { Type = IndustryType.Sawmill, Name = "Sawmill", W = 3, H = 3, Accepts = new[] { CargoType.Timber }, Produces = new[] { CargoType.Goods }, MonthlyRate = 260, Color = new Color(0.7f,0.5f,0.3f) },
            new IndustryDef { Type = IndustryType.SteelMill, Name = "Steel Mill", W = 4, H = 3, Accepts = new[] { CargoType.Coal, CargoType.IronOre }, Produces = new[] { CargoType.Steel }, MonthlyRate = 260, NeedsAllInputs = true, Color = new Color(0.5f,0.5f,0.55f) },
            new IndustryDef { Type = IndustryType.Factory, Name = "Goods Factory", W = 3, H = 3, Accepts = new[] { CargoType.Steel }, Produces = new[] { CargoType.Goods }, MonthlyRate = 260, Color = new Color(0.75f,0.45f,0.35f) },
            new IndustryDef { Type = IndustryType.PowerStation, Name = "Power Station", W = 3, H = 3, Accepts = new[] { CargoType.Coal }, MonthlyRate = 100000, Color = new Color(0.6f,0.6f,0.5f) },
        };
        public static IndustryDef Get(IndustryType t) => All[(int)t];
        public bool IsPrimary => Accepts.Length == 0;
    }

    /// <summary>All construction prices in one place (currency units).</summary>
    public static class Prices
    {
        public const long Road = 450, RailPiece = 700, RoadOnTownLand = 450;
        public const long RailStation = 3800, BusStop = 2200, TruckStop = 2600;
        public const long RailDepot = 5500, RoadDepot = 3500, Signal = 1100;
        public const long BridgeRoad = 7000, BridgeRail = 11000; // per span tile
        public const long LevelCrossing = 1800;
        public const long ClearTree = 90, LandscapePerUnit = 280;
        public const long DemolishRoad = 120, DemolishRail = 160, DemolishStation = 900, DemolishDepot = 1200, DemolishSignal = 200, DemolishBridge = 2500;

        // Monthly infrastructure maintenance
        public const long MaintRoad = 3, MaintRail = 7, MaintStationTile = 35, MaintStop = 18, MaintDepot = 45, MaintSignal = 8, MaintBridge = 30;
    }

    /// <summary>Game rules chosen at new-game time (saved with the game).</summary>
    [Serializable]
    public sealed class GameRules
    {
        public long StartingMoney = 500_000;
        public long MaxLoan = 300_000;
        public long LoanStep = 10_000;
        public float AnnualInterest = 0.045f;
        /// <summary>Max cargo an industry keeps in each output store.</summary>
        public int IndustryOutputLimit = 450;
        /// <summary>Max cargo an industry keeps in each input store (excess deliveries are wasted).</summary>
        public int IndustryInputLimit = 900;
        /// <summary>Max units of a cargo waiting at a station.</summary>
        public int StationCargoLimit = 900;

        public void ApplyStoragePreset(int preset)
        {
            switch (preset)
            {
                case 0: IndustryOutputLimit = 250; IndustryInputLimit = 500; StationCargoLimit = 500; break;
                case 2: IndustryOutputLimit = 900; IndustryInputLimit = 1800; StationCargoLimit = 1800; break;
                default: IndustryOutputLimit = 450; IndustryInputLimit = 900; StationCargoLimit = 900; break;
            }
        }
    }

    public static class SimConst
    {
        public const int TicksPerDay = 30;
        public const float DayLength = 1f / TicksPerDay; // in days per tick
        /// <summary>Real seconds per game day at 1x speed.</summary>
        public const float RealSecondsPerDay = 2f;
        public const int StartYear = 1950;
        public const float HeightStep = 0.25f;   // world units per height level
        public const int RailCatchment = 4, RoadCatchment = 3;
    }
}
