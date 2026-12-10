using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using TT.Sim;
using UnityEngine;
using UnityEngine.UIElements;

namespace TT.Game.UI
{
    public sealed partial class UiRoot
    {
        World W => S.W;
        static readonly string[] ModeNames = { "Load and unload", "Full load", "Unload all (deliver)", "Transfer (unload for pickup)", "Unload, don't load" };
        static readonly string[] ModeTips =
        {
            "Normal: deliver cargo this station accepts, then load whatever is waiting.",
            "Wait at the station until fully loaded before departing.",
            "Unload everything here and do not load.",
            "Leave cargo at this station for another vehicle to carry on (feeder). You receive credit; payment happens at the final destination.",
            "Unload as normal but do not pick up new cargo here (visit without loading)."
        };

        static string VehicleKindName(Vehicle v) => v is Train ? "Train" : ((RoadVehicle)v).Def.Kind == VehicleKind.Bus ? "Bus" : "Truck";

        // ================================================================== vehicle
        public void OpenVehicle(Vehicle v)
        {
            T.SelectedVehicle = v.Id;
            OpenWindow("veh" + v.Id, v.Name, 380, win =>
            {
                var c = win.Content;
                var status = U.L("", 14, U.Text, true);
                var info = U.L("", 13, U.Dim);
                var loads = U.Col();
                var money = U.L("", 13);
                c.Add(status); c.Add(info); c.Add(U.H("Cargo")); c.Add(loads); c.Add(U.H("Finances")); c.Add(money);
                var row1 = U.Row(); var row2 = U.Row();
                var startStop = U.B("Start", () => { W.StartStop(v); }, -1, "Start or stop the vehicle");
                var depot = U.B("Go to depot", () => { W.SendToDepot(v); }, -1, "Send to the nearest depot and stop there for servicing, selling or changes");
                var follow = U.B("Follow", () => { S.Rig.Follow(v.Id, v is Train ? 6f : 4f); }, -1, "Camera follows this vehicle (move the camera to stop)");
                row1.Add(startStop); row1.Add(depot); row1.Add(follow);
                row2.Add(U.B("Orders", () => OpenOrders(v), -1, "Edit the route: stations, loading modes, order of stops"));
                if (v is Train tr) row2.Add(U.B("Consist", () => OpenConsist(tr), -1, "Add, remove and reorder wagons (in depot)"));
                if (v is RoadVehicle rv && rv.Def.Kind == VehicleKind.Truck) row2.Add(U.B("Refit", () => OpenRefit(rv), -1, "Change which cargo this truck carries (in depot)"));
                row2.Add(U.B("Clone", () => { var nv = W.CloneVehicle(v, out var err); if (nv == null) Toast(err, U.Bad, 5); else { Toast($"{nv.Name} built in the depot with the same orders. Press Start to send it out.", U.Good, 5); OpenVehicle(nv); } }, -1, "Buy an identical vehicle with the same orders in the depot it belongs to"));
                var sell = U.B("Sell", () => { if (W.SellVehicle(v, out var err)) { Toast($"{v.Name} sold.", U.Good, 4); win.Close(); } else Toast(err, U.Bad, 5); }, -1, "Sell (must be stopped in a depot)");
                row2.Add(sell);
                c.Add(U.Space(4, 6)); c.Add(row1); c.Add(row2);
                win.OnClosed = () => { if (T.SelectedVehicle == v.Id) T.SelectedVehicle = -1; };
                win.Refresh = () =>
                {
                    if (!W.Vehicles.Contains(v)) { win.Close(); return; }
                    win.Title.text = v.Name;
                    string act = v.Activity(W);
                    status.text = act;
                    status.style.color = v.Wait != WaitKind.None && v.Wait != WaitKind.Stopped && v.Wait != WaitKind.InDepot ? U.Warn : v.Stopped ? U.Dim : U.Good;
                    int kmh = Mathf.RoundToInt(v.CurrentSpeed * VehicleDef.KmhPerTilePerDay), max = Mathf.RoundToInt(v.MaxSpeed * VehicleDef.KmhPerTilePerDay);
                    string extra = v is Train t2 ? $"{t2.Cars.Count} vehicles, {t2.Length:0.0} tiles long, {t2.Power:0} kW, {t2.Mass:0} t" : ((RoadVehicle)v).Def.Name;
                    info.text = $"{VehicleKindName(v)} · {extra}\nSpeed {kmh} km/h (max {max}) · Built {v.BuildYear} · Trips {v.TripsCompleted}";
                    loads.Clear();
                    foreach (var (cargo, load, cap) in v.Holds())
                    {
                        if (cap <= 0) continue;
                        var ci = CargoInfo.Get(cargo);
                        var r = U.Row(U.Swatch(ci.Color), U.L($"{ci.Name}: {load.Total}/{cap} {ci.Unit}", 13));
                        r.Add(U.Grow()); r.Add(U.Bar(load.Total / (float)cap, ci.Color, 90));
                        loads.Add(r);
                    }
                    if (loads.childCount == 0) loads.Add(U.L("No cargo space (add wagons in the consist editor).", 13, U.Warn));
                    money.text = $"Profit this year {U.Money(v.ProfitThisYear)}   last year {U.Money(v.ProfitLastYear)}\nIncome this year {U.Money(v.IncomeThisYear)} · Running cost {U.Money(v.RunningCostPerYear)}/yr · Value {U.Money(v.Value(W.Year))}";
                    money.style.color = v.ProfitThisYear < 0 ? U.Bad : U.Text;
                    startStop.text = v.Stopped ? "Start" : "Stop";
                    bool inDepot = v.State == VState.InDepot;
                    sell.SetEnabled(inDepot);
                };
                return true;
            }, new Vector2(Screen.width > 0 ? 170 : 170, 60));
        }

        void OpenRefit(RoadVehicle rv)
        {
            OpenWindow("refit" + rv.Id, "Refit " + rv.Name, 300, win =>
            {
                win.Content.Add(U.L("Choose the cargo this truck should carry. The truck must be stopped in a depot.", 13, U.Dim));
                for (int i = 1; i < CargoInfo.Count; i++)
                {
                    var c = (CargoType)i; var ci = CargoInfo.Get(c);
                    var b = U.B(ci.Name, () => { if (W.Refit(rv, c, out var err)) { Toast($"{rv.Name} now carries {ci.Name}.", U.Good, 4); win.Close(); } else Toast(err, U.Bad, 5); });
                    win.Content.Add(U.Row(U.Swatch(ci.Color, 12), b));
                }
                return true;
            });
        }

        // ================================================================== orders
        public void OpenOrders(Vehicle v)
        {
            OpenWindow("ord" + v.Id, "Orders — " + v.Name, 600, win =>
            {
                var c = win.Content;
                var list = U.Col();
                var note = U.L("", 13, U.Dim);
                c.Add(U.L("The vehicle visits these stops in order and repeats from the top.", 13, U.Dim));
                c.Add(list); c.Add(note);
                var add = U.Row();
                add.Add(U.B("+ Add station", () => T.PickStation("Click a station to add it to " + v.Name + "'s orders (Esc cancels).", (id, isDepot) =>
                {
                    v.Orders.Add(isDepot ? new Order { Kind = OrderKind.Depot, Target = id } : new Order { Kind = OrderKind.Station, Target = id });
                    v.NeedPlan = true; win.Refresh?.Invoke();
                }), -1, "Then click a station (or depot) on the map"));
                add.Add(U.B("+ Visit depot", () => { v.Orders.Add(new Order { Kind = OrderKind.Depot, Target = -1 }); v.NeedPlan = true; win.Refresh?.Invoke(); }, -1, "Service at the nearest depot as part of the route"));
                var copyChoices = new List<Vehicle>();
                var copy = U.Field(new DropdownField("Copy orders from", new List<string> { "—" }, 0));
                copy.style.flexGrow = 1; copy.style.color = U.Text;
                copy.RegisterValueChangedCallback(e =>
                {
                    int idx = copy.index - 1;
                    if (idx >= 0 && idx < copyChoices.Count) { W.CopyOrders(copyChoices[idx], v); v.NeedPlan = true; Toast($"Copied {v.Orders.Count} orders from {copyChoices[idx].Name}.", U.Good, 4); win.Refresh?.Invoke(); }
                });
                c.Add(add); c.Add(copy);
                int lastSig = -1;
                win.Refresh = () =>
                {
                    if (!W.Vehicles.Contains(v)) { win.Close(); return; }
                    int sig = v.OrderIndex * 7919 + v.Orders.Count * 31;
                    foreach (var o in v.Orders) sig = sig * 17 + o.Target * 5 + (int)o.Mode + (int)o.Kind * 3;
                    var problems = new StringBuilder();
                    for (int i = 0; i < v.Orders.Count; i++) { var p = W.OrderProblem(v, v.Orders[i]); if (p != null) { problems.Append(i + 1).Append(": ").Append(p).Append('\n'); sig += p.Length * (i + 1); } }
                    if (sig != lastSig)
                    {
                        lastSig = sig;
                        list.Clear();
                        if (v.Orders.Count == 0) list.Add(U.L("No orders yet. Add at least two stations.", 13, U.Warn));
                        for (int i = 0; i < v.Orders.Count; i++) list.Add(OrderRow(v, i, win));
                        copyChoices.Clear();
                        var names = new List<string> { "—" };
                        foreach (var o2 in W.Vehicles) if (o2 != v && o2.IsTrain == v.IsTrain && o2.Orders.Count > 0) { copyChoices.Add(o2); names.Add(o2.Name); }
                        copy.choices = names; copy.SetValueWithoutNotify("—");
                    }
                    note.text = problems.Length > 0 ? "Warnings:\n" + problems.ToString().TrimEnd() : (v.Orders.Count == 1 ? "A single order: the vehicle will shuttle to it and wait. Add a second stop." : "");
                    note.style.color = problems.Length > 0 ? U.Warn : U.Dim;
                };
                return true;
            }, new Vector2(560, 330));
        }

        VisualElement OrderRow(Vehicle v, int i, Window win)
        {
            var o = v.Orders[i];
            var row = U.Row();
            row.style.backgroundColor = i == v.OrderIndex ? new Color(0.2f, 0.3f, 0.38f, 0.8f) : new Color(1, 1, 1, 0.03f);
            row.style.marginBottom = 2; U.Radius(row, 3); row.style.paddingLeft = 4;
            string name = o.Kind == OrderKind.Depot ? (o.Target >= 0 && o.Target < W.Depots.Count ? "Service at " + W.Depots[o.Target].Name : "Service at nearest depot") : W.StationName(o.Target);
            var lbl = U.L($"{i + 1}. {name}", 13, U.Text, i == v.OrderIndex); lbl.style.width = 180; lbl.style.whiteSpace = WhiteSpace.NoWrap; lbl.style.overflow = Overflow.Hidden;
            row.Add(lbl);
            if (o.Kind == OrderKind.Station)
            {
                var dd = U.Field(new DropdownField(ModeNames.ToList(), (int)o.Mode));
                dd.style.width = 230; dd.style.color = U.Text;
                dd.RegisterValueChangedCallback(_ => { o.Mode = (LoadMode)dd.index; });
                Tooltips.Set(dd, () => ModeTips[(int)o.Mode]);
                row.Add(dd);
            }
            else row.Add(U.Grow());
            row.Add(U.Grow());
            row.Add(U.B("▲", () => { if (i > 0) { (v.Orders[i - 1], v.Orders[i]) = (v.Orders[i], v.Orders[i - 1]); v.NeedPlan = true; } }, 26, "Move up"));
            row.Add(U.B("▼", () => { if (i < v.Orders.Count - 1) { (v.Orders[i + 1], v.Orders[i]) = (v.Orders[i], v.Orders[i + 1]); v.NeedPlan = true; } }, 26, "Move down"));
            row.Add(U.B("Go", () => { v.OrderIndex = i; v.NeedPlan = true; }, 34, "Skip to this order now"));
            row.Add(U.B("✕", () => { v.Orders.RemoveAt(i); if (v.OrderIndex >= v.Orders.Count) v.OrderIndex = 0; v.NeedPlan = true; }, 26, "Delete order"));
            return row;
        }

        // ================================================================== train consist
        public void OpenConsist(Train t)
        {
            OpenWindow("con" + t.Id, "Consist — " + t.Name, 560, win =>
            {
                var c = win.Content;
                var state = U.L("", 13, U.Warn);
                var cars = U.Row(); cars.style.flexWrap = Wrap.Wrap;
                var sum = U.L("", 13, U.Dim);
                c.Add(state); c.Add(U.H("Vehicles (front first)")); c.Add(cars); c.Add(sum);
                c.Add(U.H("Add wagon or locomotive"));
                var adds = U.Row(); adds.style.flexWrap = Wrap.Wrap;
                foreach (var d in VehicleDef.All)
                {
                    if (d.IsRoad) continue;
                    var def = d;
                    string tip = def.Kind == VehicleKind.Locomotive
                        ? $"{def.Name}: {def.SpeedKmh} km/h, {def.Power:0} kW. {Money.Format(def.Cost)}, running {Money.Format(def.RunningCostPerYear)}/yr"
                        : $"{def.Name}: {def.Capacity} {CargoInfo.Get(def.Cargo).Unit} of {CargoInfo.Get(def.Cargo).Name}. {Money.Format(def.Cost)}, running {Money.Format(def.RunningCostPerYear)}/yr";
                    var b = U.B(def.Name, () => { if (!W.AddCar(t, def.Id, out var err)) Toast(err, U.Bad, 5); }, -1, tip);
                    if (def.Kind == VehicleKind.Wagon) b.style.borderLeftWidth = 4;
                    if (def.Kind == VehicleKind.Wagon) b.style.borderLeftColor = CargoInfo.Get(def.Cargo).Color;
                    adds.Add(b);
                }
                c.Add(adds);
                int sig = -1;
                win.Refresh = () =>
                {
                    if (!W.Vehicles.Contains(t)) { win.Close(); return; }
                    bool inDepot = t.State == VState.InDepot;
                    state.text = inDepot ? (t.Stopped ? "In depot — you can change the consist." : "In depot") : "The train must be in a depot to change its consist. Use 'Go to depot' in the vehicle window.";
                    state.style.color = inDepot ? U.Good : U.Warn;
                    int s = t.Cars.Count; foreach (var car in t.Cars) s = s * 31 + car.DefId;
                    if (s != sig)
                    {
                        sig = s; cars.Clear();
                        for (int i = 0; i < t.Cars.Count; i++)
                        {
                            int k = i; var car = t.Cars[i]; var def = car.Def;
                            var chip = U.Col(); chip.style.backgroundColor = U.PanelLight; U.Pad(chip, 4); U.Radius(chip, 4); chip.style.marginRight = 4; chip.style.marginBottom = 4;
                            if (def.Kind == VehicleKind.Wagon) { chip.style.borderTopWidth = 3; chip.style.borderTopColor = CargoInfo.Get(car.Cargo).Color; }
                            chip.Add(U.L(def.Name, 12, U.Text, def.Kind == VehicleKind.Locomotive));
                            var r = U.Row(U.B("◀", () => W.MoveCar(t, k, -1), 24, "Move towards the front"), U.B("▶", () => W.MoveCar(t, k, 1), 24, "Move towards the back"), U.B("✕", () => { if (!W.RemoveCar(t, k, out var err)) Toast(err, U.Bad, 5); }, 24, "Remove and sell this vehicle"));
                            chip.Add(r); cars.Add(chip);
                        }
                    }
                    var caps = new int[CargoInfo.Count]; foreach (var car in t.Cars) caps[(int)car.Cargo] += car.Capacity;
                    var capText = string.Join(", ", Enumerable.Range(0, CargoInfo.Count).Where(i => caps[i] > 0).Select(i => $"{caps[i]} {CargoInfo.All[i].Name}"));
                    sum.text = $"Max speed {Mathf.RoundToInt(t.MaxSpeed * VehicleDef.KmhPerTilePerDay)} km/h · Power {t.Power:0} kW · Weight {t.Mass:0} t · Length {t.Length:0.0} tiles\nCapacity: {(capText.Length > 0 ? capText : "none")} · Running cost {U.Money(t.RunningCostPerYear)}/yr";
                };
                return true;
            }, new Vector2(560, 300));
        }

        // ================================================================== depot
        public void OpenDepot(Depot d)
        {
            OpenWindow("dep" + d.Id, d.Name, 460, win =>
            {
                var c = win.Content;
                bool rail = d.Kind == DepotKind.Rail;
                c.Add(U.H(rail ? "Buy a locomotive" : "Buy a road vehicle"));
                var cargoPick = U.Field(new DropdownField("Truck cargo", Enumerable.Range(1, CargoInfo.Count - 1).Select(i => CargoInfo.All[i].Name).ToList(), 0));
                cargoPick.style.color = U.Text;
                foreach (var def in VehicleDef.All)
                {
                    if (rail ? def.Kind != VehicleKind.Locomotive : !def.IsRoad) continue;
                    var dd = def;
                    string spec = def.Kind == VehicleKind.Locomotive ? $"{def.SpeedKmh} km/h · {def.Power:0} kW" : $"{def.SpeedKmh} km/h · {def.Capacity} {(def.Kind == VehicleKind.Bus ? "passengers" : "t")}";
                    var row = U.Row(U.L($"{def.Name}", 13, U.Text, true), U.Grow(), U.L($"{spec} · {Money.Format(def.Cost)} · {Money.Format(def.RunningCostPerYear)}/yr", 12, U.Dim));
                    var buy = U.B("Buy", () =>
                    {
                        Vehicle nv;
                        string err;
                        if (rail) nv = W.BuyTrain(dd.Id, d.Id, out err);
                        else nv = W.BuyRoadVehicle(dd.Id, d.Id, (CargoType)(cargoPick.index + 1), out err);
                        if (nv == null) { Toast(err, U.Bad, 5); return; }
                        Toast($"Bought {nv.Name}. {(rail ? "Add wagons, then set orders and press Start." : "Set its orders, then press Start.")}", U.Good, 6);
                        OpenVehicle(nv);
                        if (nv is Train nt) OpenConsist(nt); else OpenOrders(nv);
                    }, 56, def.Description);
                    row.Add(buy);
                    c.Add(row);
                }
                if (!rail) c.Add(cargoPick);
                c.Add(U.H("Vehicles in this depot"));
                var list = U.Col(); c.Add(list);
                int sig = -1;
                win.Refresh = () =>
                {
                    if (!W.Depots.Contains(d)) { win.Close(); return; }
                    var inside = W.Vehicles.Where(v => v.State == VState.InDepot && v.DepotId == d.Id).ToList();
                    int s = inside.Count; foreach (var v in inside) s = s * 31 + v.Id + (v.Stopped ? 1 : 0);
                    if (s == sig) return; sig = s;
                    list.Clear();
                    if (inside.Count == 0) list.Add(U.L("Empty.", 13, U.Dim));
                    foreach (var v in inside)
                    {
                        var vv = v;
                        list.Add(U.Row(U.L(v.Name + (v.Stopped ? " (stopped)" : ""), 13), U.Grow(), U.B("Open", () => OpenVehicle(vv), 56), U.B(vv.Stopped ? "Start" : "Stop", () => W.StartStop(vv), 56)));
                    }
                };
                return true;
            });
        }

        // ================================================================== station
        public void OpenStation(Station st)
        {
            T.HighlightStation = st.Id;
            OpenWindow("st" + st.Id, st.Name, 420, win =>
            {
                var c = win.Content;
                var kind = U.L("", 13, U.Dim);
                var waiting = U.Col(); var acc = U.L("", 13); var stats = U.L("", 13, U.Dim);
                var recent = U.Col(); var serving = U.Col();
                c.Add(kind); c.Add(U.H("Waiting cargo and rating")); c.Add(waiting); c.Add(acc); c.Add(stats);
                c.Add(U.H("Recent deliveries")); c.Add(recent); c.Add(U.H("Vehicles serving this station")); c.Add(serving);
                win.OnClosed = () => { if (T.HighlightStation == st.Id) T.HighlightStation = -1; };
                int servSig = -1;
                win.Refresh = () =>
                {
                    if (W.GetStation(st.Id) != st) { win.Close(); return; }
                    var parts = new List<string>(); if (st.HasRail) parts.Add("railway station"); if (st.HasBus) parts.Add("bus stop"); if (st.HasTruck) parts.Add("truck bay");
                    var town = st.TownId >= 0 ? W.Towns[st.TownId].Name : "";
                    kind.text = $"{string.Join(" + ", parts)}{(town != "" ? " · near " + town : "")} · serves {st.CoveredPopulation} residents · catchment shown in blue";
                    waiting.Clear();
                    bool any = false;
                    for (int i = 0; i < CargoInfo.Count; i++)
                    {
                        var ci = CargoInfo.All[i];
                        if (st.Waiting[i].Total == 0 && !st.Supplies[i] && st.PickedUpLast[i] == 0) continue;
                        any = true;
                        var r = U.Row(U.Swatch(ci.Color), U.L($"{ci.Name}: {st.Waiting[i].Total} {ci.Unit} waiting", 13));
                        r.Add(U.Grow()); r.Add(U.L($"rating {Mathf.RoundToInt(st.Rating[i] * 100)}%", 12, U.Dim)); r.Add(U.Space(4, 1)); r.Add(U.Bar(st.Rating[i], st.Rating[i] > 0.5f ? U.Good : U.Warn, 70));
                        waiting.Add(r);
                    }
                    if (!any) waiting.Add(U.L("Nothing waiting. Cargo appears once a vehicle with orders to load here serves the station.", 13, U.Dim));
                    var a = Enumerable.Range(0, CargoInfo.Count).Where(i => st.Accepts[i]).Select(i => CargoInfo.All[i].Name).ToList();
                    var inds = st.NearbyIndustries.Select(id => W.Industries[id]).ToList();
                    var supplies = new HashSet<string>();
                    foreach (var ind in inds) foreach (var p in ind.Def.Produces) supplies.Add(CargoInfo.Get(p).Name);
                    if (st.CoveredPopulation > 0 && (st.HasBus || st.HasRail)) supplies.Add("Passengers");
                    acc.text = $"Accepts: {(a.Count > 0 ? string.Join(", ", a) : "nothing")}\nCan supply: {(supplies.Count > 0 ? string.Join(", ", supplies) : "nothing")}" + (inds.Count > 0 ? "\nNearby industries: " + string.Join(", ", inds.Select(x => x.Name)) : "");
                    int pick = st.PickedUpLast.Sum(), del = st.DeliveredLast.Sum();
                    stats.text = $"Last month: picked up {pick}, delivered {del}. This month: picked up {st.PickedUpMonth.Sum()}, delivered {st.DeliveredMonth.Sum()}.";
                    recent.Clear();
                    if (st.Recent.Count == 0) recent.Add(U.L("None yet.", 13, U.Dim));
                    foreach (var r in st.Recent.Take(6))
                        recent.Add(U.L($"{World.DateString(r.Day)}: {r.Amount} {CargoInfo.Get(r.Cargo).Name}{(r.Transfer ? " transferred" : "")} by {W.VehicleName(r.VehicleId)} — {(r.Transfer ? "credit " : "")}{U.Money(r.Income)}", 12, r.Transfer ? U.Dim : U.Good));
                    var vs = W.VehiclesServing(st);
                    int sg = vs.Count; foreach (var v in vs) sg = sg * 31 + v.Id;
                    if (sg != servSig)
                    {
                        servSig = sg; serving.Clear();
                        if (vs.Count == 0) serving.Add(U.L("None. Buy a vehicle in a depot and give it orders to this station.", 13, U.Dim));
                        var dests = new SortedSet<string>();
                        foreach (var v in vs) foreach (var o in v.Orders) if (o.Kind == OrderKind.Station && o.Target != st.Id) dests.Add(W.StationName(o.Target));
                        if (dests.Count > 0) serving.Add(U.L("Connections: " + string.Join(", ", dests), 12, U.Dim));
                        foreach (var v in vs) { var vv = v; serving.Add(U.Row(U.L(v.Name, 13), U.Grow(), U.B("Open", () => OpenVehicle(vv), 56))); }
                    }
                };
                return true;
            }, new Vector2(1180, 60));
        }

        // ================================================================== industry
        public void OpenIndustry(Industry ind)
        {
            OpenWindow("ind" + ind.Id, ind.Name, 400, win =>
            {
                var c = win.Content;
                var body = U.Col(); c.Add(body);
                c.Add(U.Row(U.B("Centre view", () => S.Rig.JumpTo(new Vector3(ind.CenterX + 0.5f, 0, ind.CenterY + 0.5f), 12f), -1)));
                win.Refresh = () =>
                {
                    body.Clear();
                    var def = ind.Def;
                    body.Add(U.L($"Status: {ind.Status}", 14, ind.Active ? U.Good : U.Warn, true));
                    if (def.Accepts.Length > 0)
                    {
                        body.Add(U.H(def.NeedsAllInputs ? "Needs (all of)" : "Accepts"));
                        foreach (var a in def.Accepts)
                        {
                            var ci = CargoInfo.Get(a); int i = (int)a;
                            var r = U.Row(U.Swatch(ci.Color), U.L($"{ci.Name}: {ind.InStock[i]} {ci.Unit} in stock, received {ind.ReceivedLast[i]} last month", 13));
                            r.Add(U.Grow()); r.Add(U.Bar(ind.InStock[i] / (float)Mathf.Max(1, W.Rules.IndustryInputLimit), ci.Color, 60));
                            body.Add(r);
                        }
                    }
                    if (def.Produces.Length > 0)
                    {
                        body.Add(U.H("Produces"));
                        foreach (var p in def.Produces)
                        {
                            var ci = CargoInfo.Get(p); int i = (int)p;
                            int pct = ind.ProducedLast[i] > 0 ? Mathf.RoundToInt(100f * ind.TransportedLast[i] / ind.ProducedLast[i]) : 0;
                            body.Add(U.Row(U.Swatch(ci.Color), U.L($"{ci.Name}: produced {ind.ProducedLast[i]} last month ({pct}% transported)", 13)));
                            var r = U.Row(U.L($"Awaiting collection: {ind.OutStock[i]} {ci.Unit}", 12, U.Dim)); r.Add(U.Grow()); r.Add(U.Bar(ind.OutStock[i] / (float)Mathf.Max(1, W.Rules.IndustryOutputLimit), ci.Color, 60));
                            body.Add(r);
                            if (ind.Wasted[i] > 0) body.Add(U.L($"Storage full: {ind.Wasted[i]} {ci.Unit} lost so far", 12, U.Warn));
                        }
                    }
                    var stations = W.Stations.Where(s => s != null && s.NearbyIndustries.Contains(ind.Id)).Select(s => s.Name).ToList();
                    body.Add(U.L(stations.Count > 0 ? "Stations in range: " + string.Join(", ", stations) : "No station in range yet. Build a truck bay or railway station next to it.", 12, U.Dim));
                    body.Add(U.L(ChainText(ind.Type), 12, U.Dim));
                };
                return true;
            });
        }

        static string ChainText(IndustryType t) => t switch
        {
            IndustryType.Forest => "Timber goes to the sawmill.",
            IndustryType.CoalMine => "Coal goes to the power station or (with iron ore) to the steel mill.",
            IndustryType.IronMine => "Iron ore goes to the steel mill, which also needs coal.",
            IndustryType.Sawmill => "Turns timber into goods for towns.",
            IndustryType.SteelMill => "Needs both coal and iron ore; produces steel for the factory.",
            IndustryType.Factory => "Turns steel into goods for towns.",
            IndustryType.PowerStation => "Burns coal; produces nothing to transport.",
            _ => ""
        };

        // ================================================================== town
        public void OpenTown(Town t)
        {
            OpenWindow("town" + t.Id, t.Name, 360, win =>
            {
                var body = U.L("", 13);
                win.Content.Add(body);
                win.Content.Add(U.Row(U.B("Centre view", () => S.Rig.JumpTo(new Vector3(t.CX + 0.5f, 0, t.CY + 0.5f), 18f))));
                win.Refresh = () =>
                {
                    int served = W.Stations.Count(s => s != null && s.TownId == t.Id && (s.HasBus || s.HasRail));
                    body.text =
                        $"Population {t.Population} in {t.Houses.Count} buildings\n" +
                        $"Passengers last month: {t.PaxGeneratedLast} wanted to travel, {t.PaxPickedUpLast} carried, {t.PaxDeliveredLast} arrived\n" +
                        $"Goods received last month: {t.GoodsReceivedLast} (this month {t.GoodsReceived})\n" +
                        $"Stations serving the town: {served}\n" +
                        $"Growth: {Mathf.RoundToInt(t.ServiceLevel * 100)}% service level, {t.HousesBuiltTotal} buildings added since 1950\n" +
                        "Towns grow faster with good passenger service and goods deliveries.";
                };
                return true;
            });
        }

        // ================================================================== lists
        int vehicleFilter;
        public void OpenVehicleList()
        {
            OpenWindow("vlist", "Vehicles", 640, win =>
            {
                var tabs = U.Row(); var list = U.Scroll(460); var sum = U.L("", 13, U.Dim);
                string[] f = { "All", "Trains", "Road vehicles" };
                var tb = new List<Button>();
                for (int i = 0; i < 3; i++) { int k = i; var b = U.B(f[i], () => { vehicleFilter = k; win.nextRefresh = 0; }); tb.Add(b); tabs.Add(b); }
                win.Content.Add(tabs); win.Content.Add(sum); win.Content.Add(list);
                win.RefreshInterval = 1f;
                win.Refresh = () =>
                {
                    for (int i = 0; i < 3; i++) U.SetOn(tb[i], vehicleFilter == i);
                    list.Clear();
                    var vs = W.Vehicles.Where(v => vehicleFilter == 0 || (vehicleFilter == 1) == v.IsTrain).OrderByDescending(v => v.ProfitThisYear).ToList();
                    long tot = vs.Sum(v => v.ProfitThisYear), last = vs.Sum(v => v.ProfitLastYear);
                    sum.text = $"{vs.Count} vehicles · profit this year {U.Money(tot)} · last year {U.Money(last)}";
                    if (vs.Count == 0) list.Add(U.L("No vehicles yet. Build a depot and buy one there.", 13, U.Dim));
                    foreach (var v in vs.Take(300))
                    {
                        var vv = v;
                        var r = U.Row();
                        var name = U.L(v.Name, 13, U.Text, true); name.style.width = 120;
                        var st = U.L(v.Activity(W), 12, v.Wait != WaitKind.None && v.Wait != WaitKind.Stopped && v.Wait != WaitKind.InDepot ? U.Warn : U.Dim); st.style.width = 270; st.style.whiteSpace = WhiteSpace.NoWrap; st.style.overflow = Overflow.Hidden;
                        var p = U.L(U.Money(v.ProfitThisYear), 13, U.MoneyColor(v.ProfitThisYear)); p.style.width = 90;
                        var pl = U.L(U.Money(v.ProfitLastYear), 12, U.Dim); pl.style.width = 80;
                        r.Add(name); r.Add(st); r.Add(p); r.Add(pl); r.Add(U.B("Open", () => { OpenVehicle(vv); if (S.Vehicles.Infos.TryGetValue(vv.Id, out var i)) S.Rig.JumpTo(i.Pos); }, 52));
                        list.Add(r);
                    }
                };
                return true;
            });
        }

        public void OpenStationList()
        {
            OpenWindow("slist", "Stations", 520, win =>
            {
                var list = U.Scroll(460); win.Content.Add(list);
                win.RefreshInterval = 1f;
                win.Refresh = () =>
                {
                    list.Clear();
                    var sts = W.Stations.Where(s => s != null).ToList();
                    if (sts.Count == 0) list.Add(U.L("No stations yet.", 13, U.Dim));
                    foreach (var s in sts)
                    {
                        var ss = s;
                        var waiting = string.Join(", ", Enumerable.Range(0, CargoInfo.Count).Where(i => s.Waiting[i].Total > 0).Select(i => $"{s.Waiting[i].Total} {CargoInfo.All[i].Name}"));
                        var r = U.Row(U.L(s.Name, 13, U.Text, true), U.Grow(), U.L(waiting.Length > 0 ? waiting : "nothing waiting", 12, U.Dim), U.B("Open", () => { OpenStation(ss); S.Rig.JumpTo(new Vector3(ss.SignX + 0.5f, 0, ss.SignY + 0.5f)); }, 52));
                        list.Add(r);
                    }
                };
                return true;
            });
        }

        public void OpenMessages()
        {
            OpenWindow("msgs", "Messages", 560, win =>
            {
                var list = U.Scroll(440); win.Content.Add(list);
                int count = -1;
                win.Refresh = () =>
                {
                    if (W.Notices.Count == count) return; count = W.Notices.Count;
                    list.Clear();
                    for (int i = W.Notices.Count - 1; i >= 0 && i >= W.Notices.Count - 80; i--)
                    {
                        var n = W.Notices[i];
                        var l = U.L($"{World.DateString(n.Day)} — {n.Text}", 13, n.Kind == NoticeKind.Warning ? U.Warn : n.Kind == NoticeKind.Good ? U.Good : U.Text);
                        l.RegisterCallback<ClickEvent>(_ => FocusNotice(n));
                        list.Add(l);
                    }
                };
                return true;
            });
        }

        // ================================================================== finance
        public void OpenFinance()
        {
            OpenWindow("fin", "Finances — " + W.Company.Name, 640, win =>
            {
                var head = U.L("", 14, U.Text, true);
                var loanRow = U.Row(U.B("Borrow " + Money.Format(W.Rules.LoanStep), () => { if (!W.Borrow()) Toast($"Maximum loan is {Money.Format(W.Rules.MaxLoan)}.", U.Bad, 4); }, -1, $"Interest {W.Rules.AnnualInterest * 100:0.#}% per year, charged monthly"),
                                    U.B("Repay " + Money.Format(W.Rules.LoanStep), () => { if (!W.Repay()) Toast("Nothing to repay or not enough money.", U.Bad, 4); }));
                var table = U.Col();
                win.Content.Add(head); win.Content.Add(loanRow); win.Content.Add(U.H("Monthly report")); win.Content.Add(table);
                win.RefreshInterval = 0.5f;
                win.Refresh = () =>
                {
                    var c = W.Company;
                    W.UpdateNetWorth();
                    head.text = $"Balance {U.Money(c.Money)} · Loan {U.Money(c.Loan)} of max {U.Money(W.Rules.MaxLoan)} · Net worth {U.Money(c.NetWorthCache)}";
                    table.Clear();
                    var periods = new List<(string name, FinancePeriod p)>();
                    for (int i = Mathf.Max(0, c.Months.Count - 4); i < c.Months.Count; i++) periods.Add(($"{World.MonthNames[c.Months[i].Month]} {c.Months[i].Year}", c.Months[i]));
                    periods.Add(("This month", c.ThisMonth));
                    periods.Add(("This year", c.ThisYear));
                    if (c.Years.Count > 0) periods.Add(($"{c.Years[c.Years.Count - 1].Year}", c.Years[c.Years.Count - 1]));
                    var hdr = U.Row(Cell("", 170, true));
                    foreach (var p in periods) hdr.Add(Cell(p.name, 70, true));
                    table.Add(hdr);
                    for (int k = 0; k < FinancePeriod.Categories; k++)
                    {
                        var r = U.Row(Cell(FinancePeriod.Names[k], 170, false));
                        foreach (var p in periods) r.Add(MoneyCell(p.p.Values[k]));
                        table.Add(r);
                    }
                    var tot = U.Row(Cell("Total", 170, true));
                    foreach (var p in periods) tot.Add(MoneyCell(p.p.Total, true));
                    table.Add(tot);
                    table.Add(U.H("Income by cargo this year"));
                    for (int i = 0; i < CargoInfo.Count; i++)
                        if (c.ThisYear.IncomeByCargo[i] != 0 || c.ThisYear.DeliveredByCargo[i] != 0)
                            table.Add(U.Row(U.Swatch(CargoInfo.All[i].Color), U.L($"{CargoInfo.All[i].Name}: {c.ThisYear.DeliveredByCargo[i]} {CargoInfo.All[i].Unit} delivered, {U.Money(c.ThisYear.IncomeByCargo[i])}", 13)));
                };
                return true;
            });
        }
        static Label Cell(string t, float w, bool bold) { var l = U.L(t, 12, bold ? U.Accent : U.Text, bold); l.style.width = w; l.style.whiteSpace = WhiteSpace.NoWrap; l.style.unityTextAlign = TextAnchor.MiddleRight; if (w > 100) l.style.unityTextAlign = TextAnchor.MiddleLeft; return l; }
        static Label MoneyCell(long v, bool bold = false) { var l = Cell(v == 0 ? "–" : Money.Format(v), 70, bold); l.style.color = v < 0 ? U.Bad : v > 0 ? U.Good : U.Dim; return l; }

        // ================================================================== guide
        public void OpenGuide()
        {
            OpenWindow("guide", "Guide — your first profitable routes", 520, win =>
            {
                var s = U.Scroll(520);
                void P(string h, string t) { s.Add(U.H(h)); s.Add(U.L(t, 13)); }
                P("1. A bus line between two towns (quick profit)",
                  "Pick the two closest towns linked by road. Use 'Bus stop' on a straight road near each town centre (watch the blue catchment — it should cover many houses). Build a 'Road depot' beside a road, open it and buy a Hartwell Townliner. In its Orders, '+ Add station' and click both stops. Press Start. Buy 2–3 buses for a busy pair.");
                P("2. Coal to the power station by rail",
                  "Coal pays well over distance. Build a 'Rail station' (3–4 tiles) next to a coal mine and another beside the power station; connect them with 'Railway' (drag). Add a 'Train depot' next to the line. Buy the Kestrel steam engine, add 4–6 Coal Hoppers in the Consist window, give orders: mine (Full load) → power station (Unload all). Start.");
                P("3. More trains on one line",
                  "Use 'Signal' to split the line into blocks. On a single track, build a passing loop (a second parallel track between two junctions) and put one-way signals at both ends so trains pass each other. Trains that wait show the reason in their status.");
                P("4. Industry chains",
                  "Timber → sawmill → goods; coal + iron ore → steel mill → steel → factory → goods. Goods are accepted by bigger towns (stations covering 60+ residents). Use 'Transfer' orders to hand cargo from trucks to trains at a shared station: you are paid once, at the final destination.");
                P("Money",
                  $"You start with {Money.Format(W.Rules.StartingMoney)} and can borrow up to {Money.Format(W.Rules.MaxLoan)} (Finances). Running costs and maintenance are charged monthly, so stop unprofitable vehicles. Construction works while paused (Space).");
                P("Controls",
                  "Camera: WASD/arrows or right-drag to pan, mouse wheel to zoom, Q/E or middle-drag to rotate, Home for overview, click the minimap to jump. Click anything to inspect it. R rotates construction, Esc cancels, F3 shows performance.");
                win.Content.Add(s);
                return true;
            }, new Vector2(700, 80));
        }
    }
}
