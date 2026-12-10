using System;
using System.Collections.Generic;
using UnityEngine;

namespace TT.Sim
{
    public enum LoadMode : byte { Normal = 0, FullLoad = 1, Unload = 2, Transfer = 3, NoLoad = 4 }
    public enum OrderKind : byte { Station = 0, Depot = 1 }

    public sealed class Order
    {
        public OrderKind Kind;
        public int Target;      // station id or depot id (-1 = nearest depot)
        public LoadMode Mode;
        public Order Clone() => new Order { Kind = Kind, Target = Target, Mode = Mode };
        public static readonly string[] ModeNames = { "Normal loading", "Wait for full load", "Unload all", "Transfer and leave empty", "Unload only, no loading" };
        public static readonly string[] ModeShort = { "", "Full load", "Unload", "Transfer", "No loading" };
    }

    public enum WaitKind : byte
    {
        None, Signal, TrackOccupied, Crossing, NoPath, NoOrders, Loading, FullLoad, Stopped, InDepot,
        Traffic, Intersection, NoLocomotive, DepotExit, Unloading, InvalidOrder
    }

    public enum VState : byte { InDepot, Driving, AtStation }

    public abstract class Vehicle
    {
        public int Id;
        public int Number;       // per-kind unit number shown to player
        public string Name;
        public readonly List<Order> Orders = new List<Order>();
        public int OrderIndex;
        public bool Stopped = true;
        public VState State = VState.InDepot;
        public int DepotId;
        public WaitKind Wait;
        public int WaitOther = -1;     // vehicle id we are waiting for, or station id
        public float WaitDays;
        public bool ManualDepot;        // player sent to depot: stop when arriving
        public bool NeedPlan = true;
        public int PlannedVersion = -1;
        public int CurrentStation = -1;
        public float LoadTimer;
        public float StopTimer;
        public long ProfitThisYear, ProfitLastYear, IncomeThisYear, IncomeLastYear;
        public long PurchaseValue;
        public int BuildYear;
        public int LastVisitedStation = -1;
        public int NoPathNotifiedOrder = -1;
        public float Odometer;
        public float LastStep;
        public int TripsCompleted;
        public float CargoActivity; // >0 when loading/unloading recently (visual feedback)
        public int LastDeliveryIncome; public int LastDeliveryDay = -999;

        public abstract bool IsTrain { get; }
        public abstract float MaxSpeed { get; }
        public abstract long RunningCostPerYear { get; }
        public abstract int TotalCapacity { get; }
        public abstract int TotalLoad { get; }
        public abstract float CurrentSpeed { get; }
        public abstract void Tick(World w);
        public abstract IEnumerable<(CargoType cargo, CargoList load, int capacity)> Holds();

        public Order CurrentOrder => Orders.Count > 0 ? Orders[OrderIndex % Orders.Count] : null;
        public long Value(int year) => (long)(PurchaseValue * Mathf.Max(0.3f, 1f - 0.06f * (year - BuildYear)));

        public void AdvanceOrder()
        {
            if (Orders.Count > 0) OrderIndex = (OrderIndex + 1) % Orders.Count;
            NeedPlan = true;
            NoPathNotifiedOrder = -1;
        }

        public string Activity(World w)
        {
            switch (Wait)
            {
                case WaitKind.InDepot: return Stopped ? "Stopped in depot" : "Leaving depot";
                case WaitKind.Stopped: return "Stopped";
                case WaitKind.NoOrders: return "No orders — open the route editor to add stations";
                case WaitKind.NoLocomotive: return "Cannot move: train has no locomotive";
                case WaitKind.Loading: return "Loading at " + w.StationName(CurrentStation);
                case WaitKind.Unloading: return "Unloading at " + w.StationName(CurrentStation);
                case WaitKind.FullLoad: return "Waiting for full load at " + w.StationName(CurrentStation);
                case WaitKind.Signal: return "Waiting at red signal: block ahead occupied" + (WaitOther >= 0 ? " by " + w.VehicleName(WaitOther) : "");
                case WaitKind.TrackOccupied: return "Waiting: track ahead occupied" + (WaitOther >= 0 ? " by " + w.VehicleName(WaitOther) : "") + " (no signal protection)";
                case WaitKind.Crossing: return "Waiting for level crossing to clear";
                case WaitKind.Traffic: return "Queuing in traffic" + (WaitOther >= 0 ? " behind " + w.VehicleName(WaitOther) : "");
                case WaitKind.Intersection: return "Waiting at junction";
                case WaitKind.DepotExit: return "Waiting for depot exit to clear";
                case WaitKind.NoPath: return "Cannot find route to " + OrderTargetName(w) + " — check that the track/road is connected";
                case WaitKind.InvalidOrder: return "Invalid order: " + OrderTargetName(w) + " cannot be served by this vehicle";
            }
            if (ManualDepot) return "Heading for depot (manual)";
            var o = CurrentOrder;
            if (o == null) return "Idle";
            return (o.Kind == OrderKind.Depot ? "Heading for depot" : "Heading for " + w.StationName(o.Target)) + (CurrentSpeed > 0.05f ? $" ({Mathf.RoundToInt(CurrentSpeed * VehicleDef.KmhPerTilePerDay)} km/h)" : "");
        }
        public string OrderTargetName(World w)
        {
            if (ManualDepot) return "depot";
            var o = CurrentOrder; if (o == null) return "?";
            return o.Kind == OrderKind.Depot ? "depot" : w.StationName(o.Target);
        }
        public bool IsWaitingProblem => Wait == WaitKind.NoPath || Wait == WaitKind.InvalidOrder || Wait == WaitKind.NoLocomotive || Wait == WaitKind.NoOrders;

        // ---------------- station handling (shared) ----------------

        protected float loadRatePerDay = 24f;
        public bool UnloadDone;

        public void BeginStationStop(World w, int stationId)
        {
            State = VState.AtStation;
            CurrentStation = stationId;
            LoadTimer = 0; StopTimer = 0; UnloadDone = false;
            LastVisitedStation = stationId;
            var o = CurrentOrder;
            var st = w.Stations[stationId];
            // Mark station as served for our cargo types so industries start supplying it.
            if (o != null && o.Mode != LoadMode.Unload && o.Mode != LoadMode.Transfer && o.Mode != LoadMode.NoLoad)
                foreach (var h in Holds()) if (h.capacity > 0) st.LastPickupDay[(int)h.cargo] = w.Day;
        }

        /// <summary>Returns true when the stop is complete and the vehicle may depart.</summary>
        public bool StationTick(World w, float dtDays)
        {
            var st = w.Stations[CurrentStation];
            var o = CurrentOrder;
            LoadMode mode = o != null && o.Kind == OrderKind.Station && o.Target == CurrentStation ? o.Mode : LoadMode.NoLoad;
            StopTimer += dtDays;
            LoadTimer += dtDays * loadRatePerDay;
            int budget = (int)LoadTimer;
            if (budget <= 0) { Wait = UnloadDone ? WaitKind.Loading : WaitKind.Unloading; return false; }
            LoadTimer -= budget;
            bool didSomething = false;
            if (!UnloadDone)
            {
                foreach (var h in Holds())
                {
                    if (h.load.Total == 0) continue;
                    int perHold = budget;
                    didSomething |= w.UnloadFrom(this, st, h.cargo, h.load, mode, ref perHold);
                }
                if (!didSomething) UnloadDone = true;
                else { Wait = WaitKind.Unloading; CargoActivity = 1f; return false; }
            }
            bool canLoad = mode == LoadMode.Normal || mode == LoadMode.FullLoad;
            bool loadedAny = false;
            if (canLoad)
            {
                foreach (var h in Holds())
                {
                    if (h.capacity <= 0) continue;
                    int space = h.capacity - h.load.Total;
                    if (space <= 0) continue;
                    var wl = st.Waiting[(int)h.cargo];
                    st.LastPickupDay[(int)h.cargo] = w.Day;
                    if (wl.Total <= 0) continue;
                    int take = Math.Min(space, Math.Min(budget, wl.Total));
                    int moved = wl.MoveTo(h.load, take);
                    if (moved > 0)
                    {
                        loadedAny = true;
                        st.PickedUpMonth[(int)h.cargo] += moved;
                        if (h.cargo == CargoType.Passengers && st.TownId >= 0) w.Towns[st.TownId].PaxPickedUp += moved;
                    }
                }
            }
            if (loadedAny) { Wait = WaitKind.Loading; CargoActivity = 1f; return false; }
            if (StopTimer < 0.75f) { Wait = WaitKind.Loading; return false; }
            if (mode == LoadMode.FullLoad && TotalCapacity > 0)
            {
                bool anyCapacityLeft = false;
                foreach (var h in Holds()) if (h.capacity > h.load.Total) anyCapacityLeft = true;
                if (anyCapacityLeft) { Wait = WaitKind.FullLoad; return false; }
            }
            return true;
        }

        public void DepartStation()
        {
            State = VState.Driving;
            CurrentStation = -1;
            Wait = WaitKind.None;
            TripsCompleted++;
            AdvanceOrder();
        }
    }

    public sealed class TrainCar
    {
        public int DefId;
        public CargoType Cargo;
        public int Capacity;
        public readonly CargoList Load = new CargoList();
        public bool Flipped;
        public VehicleDef Def => VehicleDef.Get(DefId);
    }

    public sealed class Train : Vehicle
    {
        public readonly List<TrainCar> Cars = new List<TrainCar>();
        public readonly List<RailSeg> Trail = new List<RailSeg>();
        public float HeadPos;
        public float Speed;
        public List<RailSeg> Path = new List<RailSeg>();
        public int PathIndex;          // index of the head segment within Path
        public int StopIndex = -1;     // path index of stop segment
        public float StopPos;
        public bool StopIsDepot;
        public int StopStation = -1;
        public const float CarGap = 0.04f;

        public Train() { loadRatePerDay = 30f; }
        public override bool IsTrain => true;
        public float Length { get { float l = 0; foreach (var c in Cars) l += c.Def.Length + CarGap; return l; } }
        public override float MaxSpeed
        {
            get
            {
                float m = float.MaxValue; bool any = false;
                foreach (var c in Cars) if (c.Def.Kind == VehicleKind.Locomotive) { m = Mathf.Min(m, c.Def.MaxSpeed); any = true; }
                return any ? m : 0f;
            }
        }
        public bool HasLoco { get { foreach (var c in Cars) if (c.Def.Kind == VehicleKind.Locomotive) return true; return false; } }
        public float Mass { get { float m = 0; foreach (var c in Cars) m += c.Def.Mass + c.Load.Total * CargoInfo.Get(c.Cargo).WeightPerUnit; return m; } }
        public float Power { get { float p = 0; foreach (var c in Cars) p += c.Def.Power; return p; } }
        public override long RunningCostPerYear { get { long r = 0; foreach (var c in Cars) r += c.Def.RunningCostPerYear; return r; } }
        public override int TotalCapacity { get { int t = 0; foreach (var c in Cars) t += c.Capacity; return t; } }
        public override int TotalLoad { get { int t = 0; foreach (var c in Cars) t += c.Load.Total; return t; } }
        public override float CurrentSpeed => Speed;
        public override IEnumerable<(CargoType, CargoList, int)> Holds()
        {
            foreach (var c in Cars) if (c.Capacity > 0) yield return (c.Cargo, c.Load, c.Capacity);
        }
        public RailSeg HeadSeg => Trail[Trail.Count - 1];
        public float TailPos
        {
            get
            {
                float total = HeadPos;
                for (int i = 0; i < Trail.Count - 1; i++) total += Trail[i].Length;
                return total - Length;
            }
        }

        // ---------------- occupancy ----------------
        public void ReapplyOccupancy(World w)
        {
            if (State == VState.InDepot) return;
            var net = w.Rail;
            foreach (var s in Trail) net.Occupy(s, +1);
        }
        void ClearOccupancy(World w) { foreach (var s in Trail) w.Rail.Occupy(s, -1); }
        int OwnOnPiece(int tile, int piece)
        {
            int n = 0; foreach (var s in Trail) if (s.Tile == tile && s.Piece == piece) n++; return n;
        }
        int OwnInBlock(World w, int block)
        {
            int n = 0; foreach (var s in Trail) if (w.Rail.BlockOf(s) == block) n++; return n;
        }

        // ---------------- depot ----------------
        public void PlaceInDepot(World w, Depot d)
        {
            if (State != VState.InDepot) ClearOccupancy(w);
            Trail.Clear(); Path.Clear(); PathIndex = 0; StopIndex = -1;
            State = VState.InDepot; DepotId = d.Id; Speed = 0;
            Wait = WaitKind.InDepot;
        }
        RailSeg DepotSeg(World w)
        {
            var d = w.Depots[DepotId];
            int tile = w.Map.Idx(d.X, d.Y);
            return new RailSeg(tile, Track.StraightFor(d.Exit), d.Exit.Opp());
        }

        bool TryLeaveDepot(World w)
        {
            var seg = DepotSeg(w);
            w.Rail.EnsureBlocks();
            if (w.Rail.PieceOcc[seg.Tile * 6 + seg.Piece] > 0) { Wait = WaitKind.DepotExit; return false; }
            Trail.Clear(); Trail.Add(seg); HeadPos = 0.5f;
            w.Rail.Occupy(seg, +1);
            State = VState.Driving; Speed = 0; NeedPlan = true;
            Wait = WaitKind.None;
            return true;
        }

        // ---------------- planning ----------------
        Func<RailSeg, bool> GoalFor(World w, out int hx, out int hy, out bool depot, out int station)
        {
            hx = hy = -1; depot = false; station = -1;
            var o = CurrentOrder;
            if (ManualDepot || (o != null && o.Kind == OrderKind.Depot))
            {
                depot = true;
                int target = ManualDepot ? -1 : o.Target;
                if (target >= 0 && target < w.Depots.Count && w.Depots[target] != null && w.Depots[target].Kind == DepotKind.Rail)
                {
                    var d = w.Depots[target]; hx = d.X; hy = d.Y;
                    int dt = w.Map.Idx(d.X, d.Y);
                    return s => s.Tile == dt;
                }
                var map = w.Map;
                return s => map.At(s.Tile).Struct == StructType.RailDepot;
            }
            if (o == null) return null;
            var st = w.GetStation(o.Target);
            if (st == null || !st.HasRail) return null;
            station = st.Id; hx = st.SignX; hy = st.SignY;
            var m = w.Map; int sid = st.Id;
            return s => { ref var t = ref m.At(s.Tile); return t.Struct == StructType.RailStation && t.StructId == sid; };
        }

        public bool Plan(World w, bool allowReverse)
        {
            NeedPlan = false;
            PlannedVersion = w.Rail.Version;
            var goal = GoalFor(w, out int hx, out int hy, out bool depot, out int station);
            if (goal == null)
            {
                Path.Clear(); PathIndex = 0; Path.Add(HeadSeg); StopIndex = -1;
                Wait = Orders.Count == 0 && !ManualDepot ? WaitKind.NoOrders : WaitKind.InvalidOrder;
                return false;
            }
            var fwd = w.Rail.FindPath(HeadSeg, goal, hx, hy, out float cf);
            List<RailSeg> rev = null; float cr = float.MaxValue;
            if (allowReverse || fwd == null)
            {
                var tailRev = Trail[0].Reversed;
                rev = w.Rail.FindPath(tailRev, goal, hx, hy, out cr);
                if (rev != null) cr += 2f + Length;
            }
            bool useRev = rev != null && (fwd == null || cr < cf);
            var chosen = useRev ? rev : fwd;
            if (chosen == null)
            {
                Path.Clear(); Path.Add(HeadSeg); PathIndex = 0; StopIndex = -1;
                Wait = WaitKind.NoPath;
                if (NoPathNotifiedOrder != OrderIndex)
                {
                    NoPathNotifiedOrder = OrderIndex;
                    w.Notify($"{Name} cannot find a route to {OrderTargetName(w)}. Check track connections, signal directions and that the station has a platform on this network.", NoticeKind.Warning, this);
                }
                return false;
            }
            if (useRev) Reverse(w);
            Path.Clear(); Path.Add(HeadSeg); Path.AddRange(chosen); PathIndex = 0;
            StopIsDepot = depot; StopStation = station;
            if (depot) { StopIndex = Path.Count - 1; StopPos = 0.5f; }
            else
            {
                // run through to the far end of the platform
                var last = Path[Path.Count - 1];
                var succ = new List<RailSeg>();
                for (int guard = 0; guard < 32; guard++)
                {
                    w.Rail.Successors(last, succ);
                    RailSeg next = default; bool ok = false;
                    foreach (var s in succ)
                    {
                        ref var t = ref w.Map.At(s.Tile);
                        if (t.Struct == StructType.RailStation && t.StructId == station && s.Piece == last.Piece) { next = s; ok = true; break; }
                    }
                    if (!ok) break;
                    Path.Add(next); last = next;
                }
                StopIndex = Path.Count - 1; StopPos = last.Length - 0.06f;
            }
            Wait = WaitKind.None;
            return true;
        }

        public void Reverse(World w)
        {
            float tail = Mathf.Max(0, TailPos);
            var first = Trail[0];
            Trail.Reverse();
            for (int i = 0; i < Trail.Count; i++) Trail[i] = Trail[i].Reversed;
            HeadPos = Mathf.Clamp(first.Length - tail, 0, first.Length);
            Cars.Reverse();
            foreach (var c in Cars) c.Flipped = !c.Flipped;
            Speed = 0;
        }

        // ---------------- driving ----------------
        float Accel
        {
            get { float m = Mathf.Max(10, Mass); return Mathf.Clamp(Power / m * 0.2f, 0.25f, 2.2f); }
        }
        const float Decel = 2.6f;

        public override void Tick(World w)
        {
            float dt = SimConst.DayLength;
            LastStep = 0;
            if (CargoActivity > 0) CargoActivity = Mathf.Max(0, CargoActivity - dt * 2f);
            if (State == VState.InDepot)
            {
                if (Stopped) { Wait = WaitKind.InDepot; return; }
                if (!HasLoco) { Wait = WaitKind.NoLocomotive; return; }
                if (Orders.Count == 0 && !ManualDepot) { Wait = WaitKind.NoOrders; return; }
                if (!TryLeaveDepot(w)) return;
            }
            if (State == VState.AtStation)
            {
                if (StationTick(w, dt))
                {
                    if (Trail.Count > 0 && Cars.Count > 0)
                    {
                        int tt = Trail[Trail.Count - 1].Tile;
                        w.PlaySound(Cars[0].Def.Kind == VehicleKind.Locomotive && Cars[0].Def.Style == 0 ? "whistle" : "horn", tt % w.Map.W, tt / w.Map.W);
                    }
                    DepartStation();
                    Plan(w, true);
                }
                return;
            }
            if (!HasLoco) { Wait = WaitKind.NoLocomotive; Speed = 0; return; }
            bool halt = Stopped || (Orders.Count == 0 && !ManualDepot);
            if (!halt && (NeedPlan || PlannedVersion != w.Rail.Version)) Plan(w, false);
            if (!halt && (Wait == WaitKind.NoPath || Wait == WaitKind.InvalidOrder))
            {
                WaitDays += dt;
                halt = true;
                if (WaitDays > 2f && Speed < 0.01f) { WaitDays = 0; Plan(w, true); }
            }

            float lookahead = Speed * Speed / (2 * Decel) + Speed * dt + 0.6f;
            float limit = Authority(w, lookahead, out WaitKind why, out int other, out bool curveAhead);
            float vmax = halt ? 0f : MaxSpeed;
            if (curveAhead) vmax = Mathf.Min(vmax, Mathf.Max(2.0f, vmax * 0.75f));
            float vb = Mathf.Sqrt(2 * Decel * Mathf.Max(0, limit));
            float target = Mathf.Min(vmax, vb);
            if (Speed < target) Speed = Mathf.Min(target, Speed + Accel * dt);
            else Speed = Mathf.Max(target, Speed - Decel * 2f * dt);
            float step = Mathf.Min(Speed * dt, Mathf.Max(0, limit));
            if (limit <= 0.002f) { Speed = 0; step = 0; }
            MoveBy(w, step);

            if (halt)
            {
                if (Speed <= 0.01f && Stopped) Wait = WaitKind.Stopped;
                else if (Speed <= 0.01f && Orders.Count == 0 && !ManualDepot) Wait = WaitKind.NoOrders;
                return;
            }
            if (step <= 0.0001f && Speed <= 0.01f)
            {
                if (why != WaitKind.None) { Wait = why; WaitOther = other; WaitDays += dt; }
                if (StopIndex >= 0 && PathIndex == StopIndex && HeadPos >= StopPos - 0.03f)
                {
                    Arrive(w);
                    return;
                }
                if (why == WaitKind.None && PathIndex >= Path.Count - 1 && StopIndex < 0)
                {
                    // dead end without a goal -> replan with reversing
                    Plan(w, true);
                }
                if (why == WaitKind.Signal && WaitDays > 45 && WaitDays - dt <= 45)
                    w.Notify($"{Name} has waited 45 days at a red signal ({Activity(w)}). The network may be deadlocked — check signal directions and passing loops.", NoticeKind.Warning, this);
            }
            else { Wait = WaitKind.None; WaitOther = -1; WaitDays = 0; }
        }

        void Brake(float dt) { Speed = Mathf.Max(0, Speed - Decel * dt); }

        float Authority(World w, float lookahead, out WaitKind why, out int other, out bool curveAhead)
        {
            why = WaitKind.None; other = -1;
            var net = w.Rail; net.EnsureBlocks();
            var head = HeadSeg;
            curveAhead = head.Piece >= 2;
            if (StopIndex == PathIndex) return Mathf.Min(StopPos - HeadPos, lookahead + 1);
            float dist = head.Length - HeadPos;
            var cur = head;
            for (int i = PathIndex + 1; i < Path.Count; i++)
            {
                var next = Path[i];
                if (dist > lookahead) return dist;
                if (dist < 1.2f && next.Piece >= 2) curveAhead = true;
                // signal at the edge we are about to cross
                if (net.Governs(cur.Tile, cur.To))
                {
                    int b = net.BlockOf(next);
                    if (b >= 0 && net.BlockOcc[b] - OwnInBlock(w, b) > 0)
                    {
                        why = WaitKind.Signal; other = w.TrainInBlock(b, this);
                        return dist - 0.02f;
                    }
                }
                // hard safety: never run into another train's track
                byte mask = w.Map.At(next.Tile).Rail;
                for (int p = 0; p < Track.PieceCount; p++)
                {
                    if ((mask & (1 << p)) == 0 || !Track.Conflicts(p, next.Piece)) continue;
                    int occ = net.PieceOcc[next.Tile * 6 + p] - OwnOnPiece(next.Tile, p);
                    if (occ > 0)
                    {
                        why = WaitKind.TrackOccupied; other = w.TrainOnPiece(next.Tile, p, this);
                        return dist - 0.12f;
                    }
                }
                // level crossing: close it ahead of us, wait for road traffic to clear
                if (w.Map.At(next.Tile).Road != 0)
                {
                    w.CloseCrossing(next.Tile);
                    if (w.RoadVehiclesOn(next.Tile) > 0) { why = WaitKind.Crossing; return dist - 0.1f; }
                }
                if (i == StopIndex) return dist + StopPos;
                dist += next.Length;
                cur = next;
            }
            // end of planned path
            return dist;
        }

        void MoveBy(World w, float step)
        {
            if (step <= 0 || Trail.Count == 0) return;
            LastStep = step;
            Odometer += step;
            HeadPos += step;
            while (HeadPos > HeadSeg.Length)
            {
                if (PathIndex + 1 >= Path.Count) { HeadPos = HeadSeg.Length; break; }
                HeadPos -= HeadSeg.Length;
                PathIndex++;
                var next = Path[PathIndex];
                Trail.Add(next);
                w.Rail.Occupy(next, +1);
                if (w.Map.At(next.Tile).Road != 0) w.CloseCrossing(next.Tile);
            }
            TrimTail(w);
        }

        void TrimTail(World w)
        {
            float len = Length;
            float total = HeadPos;
            for (int i = 0; i < Trail.Count - 1; i++) total += Trail[i].Length;
            while (Trail.Count > 1 && total - Trail[0].Length >= len)
            {
                total -= Trail[0].Length;
                w.Rail.Occupy(Trail[0], -1);
                Trail.RemoveAt(0);
            }
        }

        void Arrive(World w)
        {
            Speed = 0;
            if (StopIsDepot)
            {
                var dep = w.DepotAt(HeadSeg.Tile);
                if (dep != null) EnterDepot(w, dep);
                return;
            }
            if (StopStation >= 0 && w.GetStation(StopStation) != null)
            {
                BeginStationStop(w, StopStation);
                StopIndex = -1;
            }
        }

        void EnterDepot(World w, Depot d)
        {
            ClearOccupancy(w);
            Trail.Clear(); Path.Clear(); PathIndex = 0; StopIndex = -1;
            State = VState.InDepot; DepotId = d.Id; Speed = 0;
            if (ManualDepot) { ManualDepot = false; Stopped = true; Wait = WaitKind.InDepot; w.Notify($"{Name} has arrived in {d.Name} and stopped.", NoticeKind.Info, this); }
            else { AdvanceOrder(); }
        }

        /// <summary>World pose of a point 'back' tiles behind the head along the trail.</summary>
        public bool PoseAt(World w, float back, out Vector3 pos, out Vector3 fwd)
        {
            pos = default; fwd = Vector3.forward;
            if (Trail.Count == 0) return false;
            int i = Trail.Count - 1;
            float s = HeadPos - back;
            while (s < 0)
            {
                i--;
                if (i < 0) return false; // inside the depot
                s += Trail[i].Length;
            }
            var seg = Trail[i];
            int tx = seg.Tile % w.Map.W, ty = seg.Tile / w.Map.W;
            Vector2 lp = Track.Point(seg.Piece, seg.From, s, out Vector2 d2);
            float wx = tx + lp.x, wz = ty + lp.y;
            pos = new Vector3(wx, w.Map.SurfaceHeight(wx, wz), wz);
            fwd = new Vector3(d2.x, 0, d2.y);
            return true;
        }
    }

    public sealed class RoadVehicle : Vehicle
    {
        public int DefId;
        public CargoType Cargo;
        public int Capacity;
        public readonly CargoList Load = new CargoList();
        public RoadSeg Seg;
        public RoadSeg PrevSeg;
        public float Pos;
        public float Speed;
        public List<RoadSeg> Path = new List<RoadSeg>();
        public int PathIndex;
        public bool PathEndsAtStop, PathEndsAtDepot;
        public int TargetStation = -1;
        public int GhostTicks;
        public int LastTile = -1;
        public float WheelAngle;

        public RoadVehicle() { loadRatePerDay = 22f; }
        public VehicleDef Def => VehicleDef.Get(DefId);
        public override bool IsTrain => false;
        public override float MaxSpeed => Def.MaxSpeed;
        public override long RunningCostPerYear => Def.RunningCostPerYear;
        public override int TotalCapacity => Capacity;
        public override int TotalLoad => Load.Total;
        public override float CurrentSpeed => Speed;
        public float Length => Def.Length;
        public override IEnumerable<(CargoType, CargoList, int)> Holds() { yield return (Cargo, Load, Capacity); }

        public void PlaceInDepot(World w, Depot d)
        {
            if (State != VState.InDepot) w.SetRoadTile(this, -1);
            State = VState.InDepot; DepotId = d.Id; Speed = 0; Path.Clear(); PathIndex = 0;
            Wait = WaitKind.InDepot;
        }

        bool TryLeaveDepot(World w)
        {
            var d = w.Depots[DepotId];
            int tile = w.Map.Idx(d.X, d.Y);
            foreach (var o in w.RoadVehiclesOnTile(tile)) if (o != this) { Wait = WaitKind.DepotExit; return false; }
            Seg = new RoadSeg(tile, RoadSeg.Center, (int)d.Exit);
            PrevSeg = Seg;
            Pos = 0; Speed = 0; State = VState.Driving; NeedPlan = true; Wait = WaitKind.None;
            w.SetRoadTile(this, tile);
            return true;
        }

        bool IsGoalStation(World w, int tile, Dir inE, int sid)
        {
            ref var t = ref w.Map.At(tile);
            if (t.Struct != StructType.RoadStop || t.StructId != sid) return false;
            bool bus = Def.Kind == VehicleKind.Bus;
            return t.Variant == (bus ? (byte)StopKind.Bus : (byte)StopKind.Truck);
        }

        public bool Plan(World w)
        {
            NeedPlan = false; PlannedVersion = w.Roads.Version;
            var o = CurrentOrder;
            Func<int, Dir, bool> goal; Func<int, Dir, byte> goalExit;
            int hx = -1, hy = -1;
            PathEndsAtDepot = false; PathEndsAtStop = false; TargetStation = -1;
            if (ManualDepot || (o != null && o.Kind == OrderKind.Depot))
            {
                int target = ManualDepot ? -1 : o.Target;
                PathEndsAtDepot = true;
                if (target >= 0 && w.Depots[target] != null && w.Depots[target].Kind == DepotKind.Road)
                {
                    var d = w.Depots[target]; int dt = w.Map.Idx(d.X, d.Y); hx = d.X; hy = d.Y;
                    goal = (t, e) => t == dt;
                }
                else goal = (t, e) => w.Map.At(t).Struct == StructType.RoadDepot;
                goalExit = (t, e) => RoadSeg.Center;
            }
            else if (o != null)
            {
                var st = w.GetStation(o.Target);
                bool bus = Def.Kind == VehicleKind.Bus;
                if (st == null || (bus ? !st.HasBus : !st.HasTruck))
                {
                    Wait = WaitKind.InvalidOrder; Path.Clear(); PathIndex = 0;
                    if (NoPathNotifiedOrder != OrderIndex)
                    {
                        NoPathNotifiedOrder = OrderIndex;
                        w.Notify($"{Name}: order to {w.StationName(o.Target)} is invalid — the station has no {(bus ? "bus stop" : "truck loading bay")}.", NoticeKind.Warning, this);
                    }
                    return false;
                }
                int sid = st.Id; hx = st.SignX; hy = st.SignY;
                TargetStation = sid; PathEndsAtStop = true;
                goal = (t, e) => IsGoalStation(w, t, e, sid);
                goalExit = (t, e) => (byte)e.Opp();
            }
            else { Wait = WaitKind.NoOrders; return false; }

            // Already standing on the goal stop tile (e.g. just turned out of a depot next to it)?
            var path = Seg.Out == RoadSeg.Center ? null : w.Roads.FindPath(Seg, goal, goalExit, hx, hy);
            if (path == null && Pos < 0.6f && Seg.In != RoadSeg.Center && Seg.In != Seg.Out)
            {
                // try turning around within this tile
                var u = new RoadSeg(Seg.Tile, Seg.In, Seg.In);
                var p2 = w.Roads.FindPath(u, goal, goalExit, hx, hy);
                if (p2 != null) { Seg = u; path = p2; }
            }
            if (path == null)
            {
                Path.Clear(); PathIndex = 0; Wait = WaitKind.NoPath;
                if (NoPathNotifiedOrder != OrderIndex)
                {
                    NoPathNotifiedOrder = OrderIndex;
                    w.Notify($"{Name} cannot find a road route to {OrderTargetName(w)}. Check that the roads are connected.", NoticeKind.Warning, this);
                }
                return false;
            }
            Path = path; PathIndex = 0; Wait = WaitKind.None;
            return true;
        }

        const float Accel = 3.5f, Decel = 6f;

        public override void Tick(World w)
        {
            float dt = SimConst.DayLength;
            LastStep = 0;
            if (CargoActivity > 0) CargoActivity = Mathf.Max(0, CargoActivity - dt * 2f);
            if (State == VState.InDepot)
            {
                if (Stopped) { Wait = WaitKind.InDepot; return; }
                if (Orders.Count == 0 && !ManualDepot) { Wait = WaitKind.NoOrders; return; }
                if (!TryLeaveDepot(w)) return;
            }
            if (State == VState.AtStation)
            {
                if (StationTick(w, dt)) { w.PlaySound("road_depart", Seg.Tile % w.Map.W, Seg.Tile / w.Map.W); DepartStation(); Plan(w); }
                return;
            }
            if (Stopped) { Speed = Mathf.Max(0, Speed - Decel * dt); if (Speed <= 0) Wait = WaitKind.Stopped; Advance(w, Speed * dt); return; }
            if (NeedPlan || PlannedVersion != w.Roads.Version) Plan(w);
            if (Wait == WaitKind.NoPath || Wait == WaitKind.InvalidOrder || Wait == WaitKind.NoOrders)
            {
                Speed = Mathf.Max(0, Speed - Decel * dt);
                WaitDays += dt;
                if (WaitDays > 2f) { WaitDays = 0; NeedPlan = true; }
                // keep rolling to the end of the current tile so we don't stall mid-junction
                float rem = Seg.Length - Pos;
                Advance(w, Mathf.Min(Speed * dt, Mathf.Max(0, rem - 0.02f)));
                return;
            }

            float lookahead = Speed * Speed / (2 * Decel) + Speed * dt + 0.35f;
            float limit = Authority(w, lookahead, out WaitKind why, out int other);
            float vmax = MaxSpeed;
            if (Seg.In != RoadSeg.Center && Seg.Out != RoadSeg.Center && (Dir)Seg.Out != ((Dir)Seg.In).Opp()) vmax *= 0.6f;
            float vb = Mathf.Sqrt(2 * Decel * Mathf.Max(0, limit));
            float target = Mathf.Min(vmax, vb);
            if (Speed < target) Speed = Mathf.Min(target, Speed + Accel * dt); else Speed = target;
            float step = Mathf.Min(Speed * dt, Mathf.Max(0, limit));
            if (limit <= 0.002f) { Speed = 0; step = 0; }
            Advance(w, step);
            if (GhostTicks > 0) GhostTicks--;
            if (step <= 0.0001f)
            {
                if (why != WaitKind.None) { Wait = why; WaitOther = other; WaitDays += dt; }
                // deadlock breaker: queue cycle or a very long jam -> pass through briefly
                if ((why == WaitKind.Traffic || why == WaitKind.Intersection) && WaitDays > 3f && w.InWaitCycle(this))
                { GhostTicks = SimConst.TicksPerDay; WaitDays = 0; }
                else if ((why == WaitKind.Traffic || why == WaitKind.Intersection) && WaitDays > 12f)
                { GhostTicks = SimConst.TicksPerDay / 2; WaitDays = 0; }
                if (PathEndsAtStop && PathIndex >= Path.Count - 1 && IsAtStopPoint()) ArriveStop(w);
                else if (PathEndsAtDepot && PathIndex >= Path.Count && Seg.Out == RoadSeg.Center && Pos >= Seg.Length - 0.02f) EnterDepot(w);
            }
            else { if (Wait != WaitKind.None) { Wait = WaitKind.None; WaitOther = -1; } WaitDays = 0; }
            WheelAngle += step * 360f / 0.25f;
        }

        bool IsAtStopPoint()
        {
            if (Path.Count == 0) return false;
            var last = Path[Path.Count - 1];
            return Seg.Equals(last) && Pos >= last.Length * 0.5f - 0.03f;
        }

        void ArriveStop(World w)
        {
            Speed = 0;
            if (TargetStation >= 0 && w.GetStation(TargetStation) != null) BeginStationStop(w, TargetStation);
        }

        void EnterDepot(World w)
        {
            var dep = w.DepotAt(Seg.Tile);
            if (dep == null) { NeedPlan = true; return; }
            w.SetRoadTile(this, -1);
            State = VState.InDepot; DepotId = dep.Id; Speed = 0; Path.Clear(); PathIndex = 0;
            if (ManualDepot) { ManualDepot = false; Stopped = true; Wait = WaitKind.InDepot; w.Notify($"{Name} has arrived in {dep.Name} and stopped.", NoticeKind.Info, this); }
            else AdvanceOrder();
        }

        RoadSeg? NextSeg(int k)
        {
            int i = PathIndex + k;
            if (i < Path.Count && i >= 0) return Path[i];
            return null;
        }

        float Authority(World w, float lookahead, out WaitKind why, out int other)
        {
            why = WaitKind.None; other = -1;
            bool ghost = GhostTicks > 0;
            float myHalf = Length * 0.5f;
            float best = float.MaxValue;
            // stop point on the current tile?
            if (PathEndsAtStop && Path.Count > 0 && PathIndex >= Path.Count - 1 && Seg.Equals(Path[Path.Count - 1]))
                best = Seg.Length * 0.5f - Pos;
            if (PathEndsAtDepot && PathIndex >= Path.Count) best = Mathf.Min(best, Seg.Length - Pos);
            // leaders on our current tile
            if (!ghost)
            {
                foreach (var o in w.RoadVehiclesOnTile(Seg.Tile))
                {
                    if (o == this || o.State != VState.Driving && o.State != VState.AtStation) continue;
                    float gap = float.MaxValue;
                    if (o.Seg.In == Seg.In && o.Pos > Pos) gap = o.Pos - Pos;
                    else if (o.Seg.Out == Seg.Out && Seg.Out != RoadSeg.Center && o.Seg.In != Seg.In)
                    {
                        float myRem = Seg.Length - Pos, theirRem = o.Seg.Length - o.Pos;
                        if (theirRem < myRem) gap = myRem - theirRem;
                    }
                    if (gap == float.MaxValue) continue;
                    float lim = gap - (myHalf + o.Length * 0.5f) - 0.06f;
                    if (lim < best) { best = lim; why = WaitKind.Traffic; other = o.Id; }
                }
            }
            float dist = Seg.Length - Pos;
            int k = 0;
            while (dist < lookahead + 0.5f)
            {
                var ns = NextSeg(k);
                if (ns == null) { if (dist < best && !(PathEndsAtStop || PathEndsAtDepot)) { best = Mathf.Min(best, dist); } break; }
                var n = ns.Value;
                ref var nt = ref w.Map.At(n.Tile);
                if (!ghost)
                {
                    // level crossing
                    if (nt.Rail != 0 && (w.CrossingClosed(n.Tile) || w.TrainOnTile(n.Tile)))
                    {
                        float lim = dist - myHalf - 0.04f;
                        if (lim < best) { best = lim; why = WaitKind.Crossing; other = -1; }
                        break;
                    }
                    int roads = 0; for (int b = 0; b < 4; b++) if ((nt.Road & (1 << b)) != 0) roads++;
                    foreach (var o in w.RoadVehiclesOnTile(n.Tile))
                    {
                        if (o == this) continue;
                        float lim = float.MaxValue;
                        if (o.Seg.In == n.In) lim = dist + o.Pos - (myHalf + o.Length * 0.5f) - 0.06f;
                        else if (o.Seg.Out == n.Out && n.Out != RoadSeg.Center)
                        {
                            float theirRem = o.Seg.Length - o.Pos;
                            lim = dist + n.Length - theirRem - (myHalf + o.Length * 0.5f) - 0.06f;
                        }
                        if (roads >= 3 && o.Seg.Tile == n.Tile && RoadGeom.Conflict[o.Seg.In, o.Seg.Out, n.In, n.Out])
                        {
                            float l2 = dist - myHalf - 0.04f;
                            if (l2 < lim) { lim = l2; if (l2 < best) { best = l2; why = WaitKind.Intersection; other = o.Id; } continue; }
                        }
                        if (lim < best) { best = lim; why = WaitKind.Traffic; other = o.Id; }
                    }
                }
                if (PathEndsAtStop && PathIndex + k == Path.Count - 1)
                {
                    float l = dist + n.Length * 0.5f;
                    if (l < best) { best = l; why = WaitKind.None; other = -1; }
                    break;
                }
                if (PathEndsAtDepot && PathIndex + k == Path.Count - 1)
                {
                    float l = dist + n.Length;
                    if (l < best) { best = l; why = WaitKind.None; }
                    break;
                }
                dist += n.Length;
                k++;
            }
            if (best == float.MaxValue) best = lookahead + 1f;
            return best;
        }

        void Advance(World w, float step)
        {
            if (step <= 0) return;
            LastStep = step; Odometer += step;
            Pos += step;
            while (Pos >= Seg.Length)
            {
                if (PathIndex >= Path.Count || Seg.Out == RoadSeg.Center) { Pos = Seg.Length; break; }
                Pos -= Seg.Length;
                PrevSeg = Seg;
                Seg = Path[PathIndex++];
                w.SetRoadTile(this, Seg.Tile);
                if (PathIndex > 64)
                {
                    Path.RemoveRange(0, PathIndex - 1); PathIndex = 1;
                }
            }
            // When we are now traversing the last path element, PathIndex == Path.Count
        }

        public bool Pose(World w, float back, out Vector3 pos, out Vector3 fwd)
        {
            var seg = Seg; float s = Pos - back;
            if (s < 0 && !PrevSeg.Equals(Seg) && PrevSeg.Out != RoadSeg.Center) { seg = PrevSeg; s += PrevSeg.Length; }
            if (s < 0) s = 0;
            int tx = seg.Tile % w.Map.W, ty = seg.Tile / w.Map.W;
            Vector2 lp = RoadGeom.Point(seg.In, seg.Out, s, out Vector2 d2);
            float wx = tx + lp.x, wz = ty + lp.y;
            pos = new Vector3(wx, w.Map.SurfaceHeight(wx, wz), wz);
            fwd = new Vector3(d2.x, 0, d2.y);
            return true;
        }
    }
}
