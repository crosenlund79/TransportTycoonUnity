using System;
using System.Collections.Generic;
using UnityEngine;

namespace TT.Sim
{
    public sealed partial class World
    {
        public void RecountTown(Town t)
        {
            int pop = 0;
            foreach (int h in t.Houses) pop += HouseDef.All[Map.At(h).Variant].Population;
            t.Population = pop;
        }

        void TownMonthlyGrowth(Town town)
        {
            int served = town.PaxPickedUpLast + town.PaxDeliveredLast;
            float service = served / 15f + town.GoodsReceivedLast / 8f;
            town.ServiceLevel = Mathf.Clamp01(service / 20f);
            town.GrowthPoints += 0.2f + service;
            float threshold = 2.5f + town.Houses.Count / 16f;
            int built = 0;
            int before = town.Population;
            while (town.GrowthPoints >= threshold && built < 4)
            {
                town.GrowthPoints -= threshold;
                if (GrowOnce(town)) built++;
            }
            if (built > 0)
            {
                RecountTown(town);
                town.LastGrowthDay = Day;
                CoverageDirty = true;
                int milestone = (before / 250 + 1) * 250;
                if (town.Population >= milestone && before < milestone)
                    Notify($"{town.Name} is growing thanks to your services — population now {town.Population:N0}.", NoticeKind.Town, null, town.CX, town.CY);
            }
        }

        static readonly Dir[] AllDirs = { Dir.N, Dir.E, Dir.S, Dir.W };

        /// <summary>Build one new house, upgrade one, or extend a street. Returns true if anything changed.</summary>
        public bool GrowOnce(Town town)
        {
            float roll = Rng.Value();
            if (roll < 0.18f && ExtendTownRoad(town)) return true;
            if (roll < 0.40f && UpgradeHouse(town)) return true;
            if (BuildNewHouse(town)) return true;
            if (UpgradeHouse(town)) return true;
            return ExtendTownRoad(town);
        }

        int HouseTypeFor(Town town, int x, int y)
        {
            int d = Math.Abs(x - town.CX) + Math.Abs(y - town.CY);
            float r = Rng.Value();
            if (d <= 2 && town.Population > 500 && r < 0.4f) return 4;
            if (d <= 3 && r < 0.5f) return 3;
            if (d <= 5 && r < 0.5f) return 2;
            if (r < 0.55f) return 1;
            return 0;
        }

        bool BuildNewHouse(Town town)
        {
            var cands = new List<int>();
            int r = town.Radius + 2;
            for (int y = town.CY - r; y <= town.CY + r; y++)
                for (int x = town.CX - r; x <= town.CX + r; x++)
                {
                    if (!Map.In(x, y)) continue;
                    ref var t = ref Map.At(x, y);
                    if (!Map.IsBuildableLand(x, y) || !Map.IsFlat(x, y)) continue;
                    bool nearRoad = false;
                    foreach (var d in AllDirs)
                    {
                        int nx = x + DirUtil.DX[(int)d], ny = y + DirUtil.DY[(int)d];
                        if (Map.In(nx, ny) && Map.At(nx, ny).Road != 0 && Map.At(nx, ny).Struct == StructType.None && Map.At(nx, ny).RoadOwner == Owner.Town) nearRoad = true;
                    }
                    if (nearRoad) cands.Add(Map.Idx(x, y));
                }
            if (cands.Count == 0) return false;
            // prefer central spots
            cands.Sort((a, b) => (Math.Abs(Map.X(a) - town.CX) + Math.Abs(Map.Y(a) - town.CY)).CompareTo(Math.Abs(Map.X(b) - town.CX) + Math.Abs(Map.Y(b) - town.CY)));
            int pick = cands[Math.Min(cands.Count - 1, (int)(Rng.Value() * Rng.Value() * cands.Count))];
            PlaceHouse(town, Map.X(pick), Map.Y(pick), HouseTypeFor(town, Map.X(pick), Map.Y(pick)));
            town.HousesBuiltTotal++;
            return true;
        }

        bool UpgradeHouse(Town town)
        {
            if (town.Houses.Count == 0) return false;
            for (int attempt = 0; attempt < 8; attempt++)
            {
                int h = town.Houses[Rng.Range(0, town.Houses.Count)];
                ref var t = ref Map.At(h);
                int type = t.Variant;
                if (type >= 5 || type == HouseDef.Church || type == HouseDef.TownHall) continue;
                int d = Math.Abs(Map.X(h) - town.CX) + Math.Abs(Map.Y(h) - town.CY);
                int maxType = d <= 2 ? 5 : d <= 4 ? 4 : d <= 6 ? 3 : 2;
                if (type >= maxType) continue;
                t.Variant = (byte)(type + 1);
                t.Extra = (byte)Rng.Range(0, 256);
                Map.MarkDirty(Map.X(h), Map.Y(h));
                town.HousesBuiltTotal++;
                return true;
            }
            return false;
        }

        bool ExtendTownRoad(Town town)
        {
            // find a town road tile near the edge of town and extend it straight outwards
            for (int attempt = 0; attempt < 20; attempt++)
            {
                int r = town.Radius + 1;
                int x = town.CX + Rng.Range(-r, r + 1), y = town.CY + Rng.Range(-r, r + 1);
                if (!Map.In(x, y)) continue;
                ref var t = ref Map.At(x, y);
                if (t.Road == 0 || t.RoadOwner != Owner.Town || t.Struct != StructType.None || t.Rail != 0 || t.Bridge) continue;
                foreach (var d in AllDirs)
                {
                    if ((t.Road & (1 << (int)d)) != 0) continue;
                    if ((t.Road & (1 << (int)d.Opp())) == 0) continue; // continue straight lines only
                    int nx = x + DirUtil.DX[(int)d], ny = y + DirUtil.DY[(int)d];
                    if (!Map.In(nx, ny) || !Map.IsBuildableLand(nx, ny)) continue;
                    if (Math.Abs(nx - town.CX) + Math.Abs(ny - town.CY) > town.Radius + 4) continue;
                    if (!Map.IsFlat(nx, ny) && !Map.IsRampAlong(nx, ny, d)) continue;
                    Map.At(nx, ny).Road = (byte)(1 << (int)d.Opp());
                    Map.At(nx, ny).RoadOwner = Owner.Town; Map.At(nx, ny).Trees = 0;
                    t.Road |= (byte)(1 << (int)d);
                    Map.MarkDirty(x, y); Map.MarkDirty(nx, ny);
                    Roads.Invalidate();
                    int dist = Math.Max(Math.Abs(nx - town.CX), Math.Abs(ny - town.CY));
                    if (dist > town.Radius) town.Radius = dist;
                    return true;
                }
            }
            return false;
        }

        public void PlaceHouse(Town town, int x, int y, int type)
        {
            ref var t = ref Map.At(x, y);
            t.Struct = StructType.House; t.StructId = town.Id; t.Variant = (byte)type; t.Trees = 0;
            t.Extra = (byte)Rng.Range(0, 256);
            if (t.Terrain == Terrain.Field || t.Terrain == Terrain.Rough) t.Terrain = Terrain.Grass;
            town.Houses.Add(Map.Idx(x, y));
            Map.MarkDirty(x, y);
        }
    }
}
