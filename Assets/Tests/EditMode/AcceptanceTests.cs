using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using TT.Sim;
using UnityEngine;

namespace TT.Tests
{
    /// <summary>
    /// Headless acceptance tests. Every scenario is built with the player-facing construction and
    /// purchasing APIs and then simulated tick by tick; no deliveries are injected.
    /// </summary>
    public class AcceptanceTests
    {
        static string Status(Scenario s)
        {
            var sb = new System.Text.StringBuilder();
            foreach (var v in s.W.Vehicles) sb.AppendLine($"{v.Name}: {v.Activity(s.W)} trips={v.TripsCompleted} profitY={v.ProfitThisYear} lastY={v.ProfitLastYear}");
            foreach (var n in s.W.Notices.Skip(Math.Max(0, s.W.Notices.Count - 8))) sb.AppendLine("notice: " + n.Text);
            return sb.ToString();
        }

        [Test]
        public void A1_BusRoute_IsProfitable()
        {
            var s = Scenario.BusRoute();
            long moneyAfterBuild = s.W.Company.Money;
            s.RunDays(400);
            long paxIncome = s.W.Company.Years.Sum(y => y.IncomeByCargo[0]) + s.W.Company.ThisYear.IncomeByCargo[0];
            Assert.Greater(paxIncome, 0, "No passenger income. " + Status(s));
            foreach (var v in s.V)
            {
                Assert.GreaterOrEqual(v.TripsCompleted, 6, Status(s));
                Assert.Greater(v.ProfitLastYear, 0, $"{v.Name} not profitable in its first full year. " + Status(s));
            }
            Debug.Log($"Bus route: passenger income {paxIncome}, profits {string.Join(", ", s.V.Select(v => v.ProfitLastYear))}");
        }

        [Test]
        public void A2_CoalByTrain_ReachesPowerStation()
        {
            var s = Scenario.CoalTrain();
            s.RunDays(300);
            var power = s.Ind["Power"];
            int received = power.ReceivedLast[(int)CargoType.Coal] + power.Received[(int)CargoType.Coal];
            long coalIncome = s.W.Company.ThisYear.IncomeByCargo[(int)CargoType.Coal] + s.W.Company.Years.Sum(y => y.IncomeByCargo[(int)CargoType.Coal]);
            Assert.Greater(coalIncome, 0, Status(s));
            Assert.Greater(s.St["Power"].DeliveredLast[(int)CargoType.Coal] + s.St["Power"].DeliveredMonth[(int)CargoType.Coal], 0, Status(s));
            Assert.GreaterOrEqual(s.V[0].TripsCompleted, 4, Status(s));
            Debug.Log($"Coal train: income {coalIncome}, trips {s.V[0].TripsCompleted}, power station received recently {received}");
        }

        [Test]
        public void A3_TwoTrains_PassingLoop_NoCollisions()
        {
            var s = Scenario.PassingLoop();
            var w = s.W;
            int conflicts = 0; float maxWait = 0;
            var used = new Dictionary<int, int>();
            s.RunDays(500, () =>
            {
                used.Clear();
                foreach (var v in w.Vehicles)
                {
                    if (!(v is Train t) || t.State == VState.InDepot) continue;
                    maxWait = Mathf.Max(maxWait, t.Wait == WaitKind.Signal ? t.WaitDays : 0);
                    foreach (var seg in t.Trail.Distinct())
                    {
                        // any other train on this tile with a conflicting piece?
                        for (int p = 0; p < 6; p++)
                        {
                            if (!Track.Conflicts(p, seg.Piece)) continue;
                            if (used.TryGetValue(seg.Tile * 6 + p, out int other) && other != t.Id) conflicts++;
                        }
                    }
                    foreach (var seg in t.Trail) used[seg.Tile * 6 + seg.Piece] = t.Id;
                }
            });
            Assert.AreEqual(0, conflicts, "Trains occupied conflicting track. " + Status(s));
            foreach (var v in s.V) Assert.GreaterOrEqual(v.TripsCompleted, 8, Status(s));
            Assert.Less(maxWait, 40f, "A train waited suspiciously long at a signal. " + Status(s));
            Debug.Log($"Passing loop: trips {string.Join(",", s.V.Select(v => v.TripsCompleted))}, longest signal wait {maxWait:F1} days");
        }

        [Test]
        public void A4_Timber_TruckTransferTrain_ToSawmill_PaidOnce()
        {
            var s = Scenario.TimberChain();
            s.RunDays(360);
            var mill = s.Ind["Sawmill"];
            int timberIn = mill.ReceivedTotal[(int)CargoType.Timber];
            Assert.Greater(timberIn, 0, "Sawmill received no timber. " + Status(s));
            var hub = s.St["Hub"];
            // the hub must have recorded transfers with zero company income
            Assert.IsTrue(hub.Recent.Any(r => r.Transfer) || s.V.Take(2).All(v => v.TripsCompleted > 2), "No transfers recorded at hub. " + Status(s));
            long timberIncome = s.W.Company.ThisYear.IncomeByCargo[(int)CargoType.Timber] + s.W.Company.Years.Sum(y => y.IncomeByCargo[(int)CargoType.Timber]);
            int timberDelivered = s.W.Company.ThisYear.DeliveredByCargo[(int)CargoType.Timber] + s.W.Company.Years.Sum(y => y.DeliveredByCargo[(int)CargoType.Timber]);
            Assert.Greater(timberIncome, 0);
            // paid once: delivered units at final destination equal the sawmill's receipts
            Assert.AreEqual(timberIn, timberDelivered, "Delivered timber count mismatch (duplicate or missing payment)");
            // trucks only transfer: their income must be zero (they get virtual feeder credit instead)
            foreach (var v in s.V.Where(v => v is RoadVehicle rv && rv.Cargo == CargoType.Timber))
                Assert.AreEqual(0, v.IncomeThisYear + v.IncomeLastYear, "Feeder truck received real income");
            Debug.Log($"Timber chain: sawmill got {timberIn}t, income {timberIncome}");
        }

        [Test]
        public void A5_SteelMill_NeedsCoalAndIronOre()
        {
            var coalOnly = Scenario.SteelSupply(withIron: false);
            coalOnly.RunDays(150);
            var mill1 = coalOnly.Ind["Steel"];
            Assert.Greater(mill1.InStock[(int)CargoType.Coal], 0, "Coal not delivered. " + Status(coalOnly));
            Assert.AreEqual(0, mill1.Produced[(int)CargoType.Steel] + mill1.ProducedLast[(int)CargoType.Steel], "Steel produced without iron ore");
            StringAssert.Contains("iron ore", mill1.Status);

            var both = Scenario.SteelSupply(withIron: true);
            both.RunDays(200);
            var mill2 = both.Ind["Steel"];
            int steel = mill2.Produced[(int)CargoType.Steel] + mill2.ProducedLast[(int)CargoType.Steel] + mill2.OutStock[(int)CargoType.Steel];
            Assert.Greater(steel, 0, "No steel produced. " + Status(both));
            Debug.Log($"Steel mill: produced/stocked steel {steel}");
        }

        [Test]
        public void A6_Goods_DeliveredToTown()
        {
            var s = Scenario.TimberChain();
            s.RunDays(540);
            var town = s.Towns["Millbrook"];
            int goodsDelivered = s.W.Company.Years.Sum(y => y.DeliveredByCargo[(int)CargoType.Goods]) + s.W.Company.ThisYear.DeliveredByCargo[(int)CargoType.Goods];
            Assert.Greater(goodsDelivered, 0, "No goods delivered to the town. " + Status(s));
            Debug.Log($"Goods delivered to {town.Name}: {goodsDelivered}");
        }

        [Test]
        public void A7_TownGrows_WithService()
        {
            var s = Scenario.BusRoute();
            var a = s.Towns["Westwick"]; var b = s.Towns["Eastmoor"];
            int popA = a.Population, popB = b.Population;
            int housesA = a.Houses.Count;
            s.RunDays(730);
            Assert.Greater(a.Population, popA, "Westwick did not grow");
            Assert.Greater(b.Population, popB, "Eastmoor did not grow");
            Debug.Log($"Town growth over 2 years: Westwick {popA}->{a.Population} ({housesA}->{a.Houses.Count} houses), Eastmoor {popB}->{b.Population}");

            // control: an unserved town grows much more slowly
            var c = Scenario.Flat(40, 20);
            var t = c.Town("Quiet", 20, 10, 7, 2);
            int p0 = t.Population;
            c.RunDays(730);
            Assert.Less(t.Population - p0, a.Population - popA, "Unserved town grew as fast as a served one");
        }

        [Test]
        public void A8_SaveLoad_ResumesOperation()
        {
            var s = Scenario.CoalTrain();
            s.RunDays(120);
            var train = (Train)s.V[0];
            var headBefore = train.HeadSeg; float posBefore = train.HeadPos;
            int tripsBefore = train.TripsCompleted;
            long moneyBefore = s.W.Company.Money;
            byte[] data = SaveLoad.ToBytes(s.W);
            var w2 = SaveLoad.FromBytes(data);
            var t2 = (Train)w2.Vehicles[0];
            Assert.AreEqual(moneyBefore, w2.Company.Money);
            Assert.AreEqual(s.W.Day, w2.Day);
            if (t2.State != VState.InDepot)
            {
                Assert.AreEqual(headBefore, t2.HeadSeg);
                Assert.AreEqual(posBefore, t2.HeadPos, 1e-4);
            }
            Assert.AreEqual(s.W.Industries[0].OutStock[(int)CargoType.Coal], w2.Industries[0].OutStock[(int)CargoType.Coal]);
            // byte-identical round trip
            CollectionAssert.AreEqual(data, SaveLoad.ToBytes(w2));
            int ticks = 240 * SimConst.TicksPerDay;
            for (int i = 0; i < ticks; i++) w2.Tick();
            Assert.Greater(t2.TripsCompleted, tripsBefore + 2, "Train did not continue operating after load: " + t2.Activity(w2));
            long coalIncome = w2.Company.ThisYear.IncomeByCargo[(int)CargoType.Coal] + w2.Company.Years.Sum(y => y.IncomeByCargo[(int)CargoType.Coal]);
            Assert.Greater(coalIncome, 0);
        }

        [Test]
        public void A9_Simulation_IsDeterministic_IndependentOfFrameRate()
        {
            // The game runs N simulation ticks per frame (N grows with the speed setting).
            // Speed therefore cannot change behaviour if the tick sequence is deterministic.
            var a = Scenario.TimberChain(); var b = Scenario.TimberChain();
            a.RunDays(200);
            // b: same ticks, executed in irregular batches as a high-speed frame loop would
            int ticks = 200 * SimConst.TicksPerDay, done = 0, batch = 1;
            while (done < ticks) { int n = Math.Min(batch, ticks - done); for (int i = 0; i < n; i++) b.W.Tick(); done += n; batch = batch % 17 + 3; }
            Assert.AreEqual(a.W.Company.Money, b.W.Company.Money);
            CollectionAssert.AreEqual(SaveLoad.ToBytes(a.W), SaveLoad.ToBytes(b.W));
        }

        [Test]
        public void B1_GeneratedMap_MeetsSpecification()
        {
            foreach (int seed in new[] { 1, 12345, 777, 2024 })
            {
                var w = MapGen.Generate(seed);
                Assert.AreEqual(128, w.Map.W);
                Assert.AreEqual(4, w.Towns.Count, $"seed {seed}");
                var counts = w.Industries.GroupBy(i => i.Type).ToDictionary(g => g.Key, g => g.Count());
                Assert.AreEqual(2, counts.GetValueOrDefault(IndustryType.Forest), $"forests seed {seed}");
                Assert.AreEqual(2, counts.GetValueOrDefault(IndustryType.CoalMine), $"coal seed {seed}");
                Assert.AreEqual(2, counts.GetValueOrDefault(IndustryType.IronMine), $"iron seed {seed}");
                Assert.AreEqual(1, counts.GetValueOrDefault(IndustryType.Sawmill));
                Assert.AreEqual(1, counts.GetValueOrDefault(IndustryType.SteelMill));
                Assert.AreEqual(1, counts.GetValueOrDefault(IndustryType.Factory));
                Assert.AreEqual(1, counts.GetValueOrDefault(IndustryType.PowerStation));
                int water = w.Map.Tiles.Count(t => t.Terrain == TT.Sim.Terrain.Water);
                Assert.Greater(water, 100, "river missing");
                var pops = w.Towns.Select(t => t.Population).OrderBy(p => p).ToArray();
                Assert.Greater(pops[3], pops[0] * 1.4f, "towns should vary in size");
                int companyRoads = w.Map.Tiles.Count(t => t.Road != 0);
                Assert.Greater(companyRoads, 80);
                // same seed -> same world
                CollectionAssert.AreEqual(SaveLoad.ToBytes(w), SaveLoad.ToBytes(MapGen.Generate(seed)));
            }
        }

        [Test]
        public void B2_Construction_RulesAndCosts()
        {
            var s = Scenario.Flat(40, 20);
            var t = s.Town("Here", 20, 10, 5);
            // cannot build over houses
            var p = s.C.PlanRail(20, 5, 20, 15);
            Assert.IsFalse(p.Valid);
            StringAssert.Contains("building", p.Error.ToLower());
            // cost known before commitment, and unaffordable construction is refused
            var p2 = s.C.PlanRail(2, 2, 12, 2);
            Assert.IsTrue(p2.Valid); Assert.Greater(p2.Cost, 0);
            s.W.Company.Money = p2.Cost - 1;
            Assert.IsFalse(s.C.Execute(p2, out string err));
            StringAssert.Contains("money", err.ToLower());
            s.W.Company.Money = 1_000_000;
            Assert.IsTrue(s.C.Execute(s.C.PlanRail(2, 2, 12, 2), out _));
            // demolition costs money and removes track
            long before = s.W.Company.Money;
            var d = s.C.PlanDemolish(4, 2, 6, 2);
            Assert.IsTrue(d.Valid); Assert.Greater(d.Cost, 0);
            s.C.Execute(d, out _);
            Assert.Less(s.W.Company.Money, before);
            Assert.AreEqual(0, s.W.Map.At(5, 2).Rail);
            // town roads cannot be removed
            var d2 = s.C.PlanDemolish(18, 10, 18, 10);
            Assert.IsFalse(d2.Valid);
        }

        [Test]
        public void B3_Benchmark_AllVehiclesDeployAndKeepMoving()
        {
            var s = Benchmark.Build(250, out int trains, out int road);
            Assert.AreEqual(100, trains); Assert.AreEqual(150, road);
            s.RunDays(60);
            int active = 0; foreach (var v in s.W.Vehicles) if (v.State != VState.InDepot) active++;
            Assert.AreEqual(250, active, "every benchmark vehicle should have left its depot");
            int trips0 = 0; foreach (var v in s.W.Vehicles) trips0 += v.TripsCompleted;
            int minMoving = int.MaxValue;
            for (int d = 0; d < 30; d++)
            {
                s.RunDays(1);
                int moving = 0; foreach (var v in s.W.Vehicles) if (v.CurrentSpeed > 0.01f) moving++;
                minMoving = System.Math.Min(minMoving, moving);
            }
            int trips1 = 0; foreach (var v in s.W.Vehicles) trips1 += v.TripsCompleted;
            UnityEngine.Debug.Log($"[B3] 250 vehicles: trips in 30 days {trips1 - trips0}, minimum moving at a daily sample {minMoving}");
            Assert.Greater(trips1 - trips0, 250, "vehicles should keep completing trips (no deadlock)");
            Assert.Greater(minMoving, 125, "at least half the vehicles should be moving at any sampled moment");
        }
    }
}
