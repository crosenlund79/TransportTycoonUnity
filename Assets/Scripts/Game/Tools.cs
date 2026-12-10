using System;
using System.Collections.Generic;
using System.Text;
using TT.Sim;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TT.Game
{
    /// <summary>
    /// Mouse interaction on the map: selection, construction with live previews (valid/invalid colouring,
    /// cost before commit), drag construction, rotation, and station picking for the order editor.
    /// </summary>
    public sealed class ToolController : MonoBehaviour
    {
        public GameSession S;
        public BuildTool Tool = BuildTool.None;
        public Dir Orientation = Dir.N;
        public int RailPieceIndex;
        public bool PieceMode;               // rail tool places single pieces (R cycles shape)
        public BuildPlan Plan;
        public string Hint = "", Status = "";
        public float StatusTime;
        public bool HasHover;
        public int HoverX, HoverY;
        public Vector3 HoverPoint;

        public Func<bool> PointerOverUI = () => false;
        public Func<bool> KeyboardCaptured = () => false;
        public Action<Vehicle> OnSelectVehicle;
        public Action<Station> OnSelectStation;
        public Action<Industry> OnSelectIndustry;
        public Action<Town> OnSelectTown;
        public Action<Depot> OnSelectDepot;
        public Action<string, bool> OnMessage;     // text, isError
        public Action<long, Vector3> OnSpent;

        public int SelectedVehicle = -1;
        public int HighlightStation = -1;
        Action<int, bool> pickCallback;   // (id, isDepot)
        public bool Picking => pickCallback != null;
        public string PickPrompt;

        Construction cons;
        World consWorld;
        bool dragging; int dragX, dragY;
        string planKey;
        int planVersion = -1;
        GameObject previewGo; Mesh previewMesh; MeshRenderer previewMr;
        GameObject hoverGo; Mesh hoverMesh;
        readonly MeshBuilder mb = new MeshBuilder(), hb = new MeshBuilder();

        void Start()
        {
            previewGo = MakeOverlay("BuildPreview", WorldView.OverlayMat, out previewMesh);
            previewMr = previewGo.GetComponent<MeshRenderer>();
            hoverGo = MakeOverlay("Hover", WorldView.OverlayTopMat, out hoverMesh);
        }
        GameObject MakeOverlay(string name, Material m, out Mesh mesh)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var mf = go.AddComponent<MeshFilter>(); var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = m; mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mr.receiveShadows = false;
            mesh = new Mesh { name = name }; mesh.MarkDynamic(); mf.sharedMesh = mesh;
            return go;
        }

        public void SetTool(BuildTool t, bool pieceMode = false)
        {
            CancelPick();
            Tool = t; PieceMode = pieceMode; dragging = false; Plan = null; planKey = null;
            ClearPreview();
        }
        public void PickStation(string prompt, Action<int, bool> cb)
        {
            SetTool(BuildTool.None);
            pickCallback = cb; PickPrompt = prompt;
        }
        public void CancelPick() { pickCallback = null; PickPrompt = null; }

        void ClearPreview() { previewMesh.Clear(); }
        public void Message(string text, bool error) { Status = text; StatusTime = Time.unscaledTime; OnMessage?.Invoke(text, error); }

        World W => S.W;

        void Update()
        {
            if (W == null || (Bootstrap.I != null && Bootstrap.I.Backdrop)) { ClearPreview(); hoverMesh.Clear(); Hint = ""; return; }
            if (cons == null || consWorld != W) { cons = new Construction(W); consWorld = W; }
            var kb = Keyboard.current; var mouse = Mouse.current;
            if (kb != null && !KeyboardCaptured())
            {
                if (kb.escapeKey.wasPressedThisFrame && (Tool != BuildTool.None || Picking)) { SetTool(BuildTool.None); }
                if (kb.rKey.wasPressedThisFrame)
                {
                    if (Tool == BuildTool.Rail && PieceMode) RailPieceIndex = (RailPieceIndex + 1) % Track.PieceCount;
                    else Orientation = Orientation.Right();
                    planKey = null;
                }
            }
            bool overUI = PointerOverUI();
            HasHover = false;
            if (mouse != null && !overUI && S.Rig.ScreenRayToGround(mouse.position.ReadValue(), out var hit))
            {
                int x = Mathf.FloorToInt(hit.x), y = Mathf.FloorToInt(hit.z);
                if (W.Map.In(x, y)) { HasHover = true; HoverX = x; HoverY = y; HoverPoint = hit; }
            }

            if (Tool == BuildTool.None) UpdateSelect(mouse, overUI);
            else UpdateBuild(mouse, overUI);
            DrawHover();
        }

        // ------------------------------------------------------------ selection
        void UpdateSelect(Mouse mouse, bool overUI)
        {
            ClearPreview();
            Hint = Picking ? PickPrompt : "";
            if (mouse == null || overUI || !mouse.leftButton.wasPressedThisFrame) return;
            if (Picking)
            {
                if (!HasHover) return;
                int idx = W.Map.Idx(HoverX, HoverY);
                ref var t = ref W.Map.At(idx);
                if ((t.Struct == StructType.RailStation || t.Struct == StructType.RoadStop) && W.GetStation(t.StructId) != null) { var cb = pickCallback; CancelPick(); cb(t.StructId, false); }
                else if (t.Struct == StructType.RailDepot || t.Struct == StructType.RoadDepot) { var d = W.DepotAt(idx); if (d != null) { var cb = pickCallback; CancelPick(); cb(d.Id, true); } }
                else Message("Click a station or depot to add it to the orders (Esc to cancel).", true);
                return;
            }
            // vehicles first (screen-space proximity)
            var cam = S.Rig.Cam; Vector2 mp = mouse.position.ReadValue();
            int best = -1; float bd = 28f * Mathf.Max(1f, Screen.height / 1080f);
            foreach (var kv in S.Vehicles.Infos)
            {
                Vector3 sp = cam.WorldToScreenPoint(kv.Value.Pos);
                if (sp.z <= 0) continue;
                float d = Vector2.Distance(mp, sp);
                if (d < bd) { bd = d; best = kv.Key; }
            }
            if (best >= 0) { var v = W.GetVehicle(best); if (v != null) { SelectedVehicle = best; OnSelectVehicle?.Invoke(v); return; } }
            if (!HasHover) return;
            int tile = W.Map.Idx(HoverX, HoverY);
            ref var tt = ref W.Map.At(tile);
            switch (tt.Struct)
            {
                case StructType.RailStation: case StructType.RoadStop: { var st = W.GetStation(tt.StructId); if (st != null) OnSelectStation?.Invoke(st); return; }
                case StructType.RailDepot: case StructType.RoadDepot: { var d = W.DepotAt(tile); if (d != null) OnSelectDepot?.Invoke(d); return; }
                case StructType.Industry: { var ind = W.IndustryAt(HoverX, HoverY); if (ind != null) OnSelectIndustry?.Invoke(ind); return; }
                case StructType.House: { var town = W.NearestTown(HoverX, HoverY, out _); if (town != null) OnSelectTown?.Invoke(town); return; }
            }
            if (tt.Road != 0 && tt.RoadOwner == Owner.Town) { var town = W.NearestTown(HoverX, HoverY, out int d); if (town != null && d <= town.Radius + 2) OnSelectTown?.Invoke(town); }
        }

        // ------------------------------------------------------------ construction
        static string ToolName(BuildTool t) => t switch
        {
            BuildTool.Road => "Road", BuildTool.Rail => "Railway track", BuildTool.RailStation => "Railway station",
            BuildTool.BusStop => "Bus stop", BuildTool.TruckStop => "Truck loading bay", BuildTool.RailDepot => "Train depot",
            BuildTool.RoadDepot => "Road vehicle depot", BuildTool.Signal => "Signal", BuildTool.Demolish => "Demolish", _ => ""
        };

        string ToolHint()
        {
            switch (Tool)
            {
                case BuildTool.Road: return "Road: click or drag to build (L-shaped drags allowed, bridges over the river are automatic). Esc to stop.";
                case BuildTool.Rail: return PieceMode ? "Track piece: click to place the shown piece, R cycles straight/curve shapes. Esc to stop." : "Railway: click and drag to lay track; drag from existing track to make junctions. Esc to stop.";
                case BuildTool.RailStation: return "Railway station: drag along the track direction (1–10 tiles), R rotates single tiles. Shows catchment area.";
                case BuildTool.BusStop: return "Bus stop: click on a straight road. Catchment shown in blue.";
                case BuildTool.TruckStop: return "Truck loading bay: click on a straight road near an industry.";
                case BuildTool.RailDepot: return "Train depot: click next to track; it turns to face the line (R rotates).";
                case BuildTool.RoadDepot: return "Road depot: click next to a road; it turns to face the road (R rotates).";
                case BuildTool.Signal: return "Signal: click a track tile near the edge to place; click again to cycle one-way / other direction / two-way / remove.";
                case BuildTool.Demolish: return "Demolish: click or drag a rectangle. Town buildings and industries cannot be removed.";
            }
            return "";
        }

        void UpdateBuild(Mouse mouse, bool overUI)
        {
            Hint = ToolHint();
            if (mouse == null) return;
            bool down = mouse.leftButton.wasPressedThisFrame && !overUI && HasHover;
            if (down && (Tool == BuildTool.Road || Tool == BuildTool.Rail && !PieceMode || Tool == BuildTool.RailStation || Tool == BuildTool.Demolish))
            { dragging = true; dragX = HoverX; dragY = HoverY; }
            if (!HasHover && !dragging) { ClearPreview(); Plan = null; planKey = null; return; }

            int x0 = dragging ? dragX : HoverX, y0 = dragging ? dragY : HoverY;
            int x1 = HoverX, y1 = HoverY;
            float u = HoverPoint.x - HoverX, v = HoverPoint.z - HoverY;
            string key = $"{Tool}|{x0},{y0},{x1},{y1}|{Orientation}|{RailPieceIndex}|{PieceMode}|{(Tool == BuildTool.Signal ? ((int)(u * 3)) + "," + (int)(v * 3) : "")}|{W.Map.ChunkVersionSum()}|{W.Company.Money >= (Plan?.Cost ?? 0)}";
            if (key != planKey)
            {
                planKey = key;
                Plan = MakePlan(x0, y0, x1, y1, u, v);
                BuildPreview();
            }
            bool commit = Tool == BuildTool.Road || (Tool == BuildTool.Rail && !PieceMode) || Tool == BuildTool.RailStation || Tool == BuildTool.Demolish
                ? dragging && mouse.leftButton.wasReleasedThisFrame
                : down;
            if (dragging && mouse.rightButton.wasPressedThisFrame) { dragging = false; planKey = null; }
            if (commit)
            {
                dragging = false;
                if (Plan != null)
                {
                    long cost = Plan.Cost;
                    if (cons.Execute(Plan, out string err))
                    {
                        if (cost != 0) OnSpent?.Invoke(cost, Plan.Tiles.Count > 0 ? new Vector3(Plan.Tiles[0].X + 0.5f, S.SafeHeight(Plan.Tiles[0].X + 0.5f, Plan.Tiles[0].Y + 0.5f) + 0.4f, Plan.Tiles[0].Y + 0.5f) : HoverPoint);
                        Message($"{(Tool == BuildTool.Demolish ? "Demolished" : "Built")} — {U(cost)}", false);
                    }
                    else Message(err, true);
                }
                planKey = null;
            }
        }
        static string U(long c) => c < 0 ? "refund " + Money.Format(-c) : "cost " + Money.Format(c);

        BuildPlan MakePlan(int x0, int y0, int x1, int y1, float u, float v)
        {
            switch (Tool)
            {
                case BuildTool.Road: return cons.PlanRoad(x0, y0, x1, y1);
                case BuildTool.Rail: return PieceMode ? cons.PlanRailPiece(x1, y1, RailPieceIndex) : cons.PlanRail(x0, y0, x1, y1);
                case BuildTool.RailStation: return cons.PlanRailStation(x0, y0, x1, y1, Orientation);
                case BuildTool.BusStop: return cons.PlanRoadStop(x1, y1, StopKind.Bus, Orientation);
                case BuildTool.TruckStop: return cons.PlanRoadStop(x1, y1, StopKind.Truck, Orientation);
                case BuildTool.RailDepot: return cons.PlanDepot(x1, y1, DepotKind.Rail, Orientation);
                case BuildTool.RoadDepot: return cons.PlanDepot(x1, y1, DepotKind.Road, Orientation);
                case BuildTool.Signal: return cons.PlanSignal(x1, y1, u, v);
                case BuildTool.Demolish: return cons.PlanDemolish(Mathf.Min(x0, x1), Mathf.Min(y0, y1), Mathf.Max(x0, x1), Mathf.Max(y0, y1));
            }
            return null;
        }

        /// <summary>One-line description of the current plan for the cost label.</summary>
        public string PlanLabel(out bool ok)
        {
            ok = true;
            if (Plan == null) return null;
            if (!Plan.Valid) { ok = false; return Plan.Error ?? "Cannot build here"; }
            var sb = new StringBuilder();
            bool summaryHasCost = !string.IsNullOrEmpty(Plan.Summary) && Plan.Summary.Contains(Money.Format(System.Math.Abs(Plan.Cost)));
            if (!string.IsNullOrEmpty(Plan.Summary)) sb.Append(Plan.Summary);
            if (!summaryHasCost) sb.Append(sb.Length > 0 ? "  " : "").Append(Plan.Cost < 0 ? "Refund " + Money.Format(-Plan.Cost) : "Cost " + Money.Format(Plan.Cost));
            if (Plan.Cost > 0 && !W.CanAfford(Plan.Cost)) { ok = false; sb.Append(" — not enough money"); }
            if (Tool == BuildTool.RailStation || Tool == BuildTool.BusStop || Tool == BuildTool.TruckStop) sb.Append("\n").Append(CatchmentSummary());
            return sb.ToString();
        }

        string CatchmentSummary()
        {
            int r = Tool == BuildTool.RailStation ? SimConst.RailCatchment : SimConst.RoadCatchment;
            int pop = 0; var inds = new HashSet<int>();
            foreach (var pt in Plan.Tiles)
                for (int dy = -r; dy <= r; dy++) for (int dx = -r; dx <= r; dx++)
                    {
                        int x = pt.X + dx, y = pt.Y + dy;
                        if (!W.Map.In(x, y)) continue;
                        ref var t = ref W.Map.At(x, y);
                        if (t.Struct == StructType.House) pop += HouseDef.All[t.Variant].Population;
                        else if (t.Struct == StructType.Industry) inds.Add(t.StructId);
                    }
            // houses may be counted more than once for multi-tile stations; good enough for a preview
            var acc = new List<string>(); var sup = new List<string>();
            bool pax = Tool != BuildTool.TruckStop, freight = Tool != BuildTool.BusStop;
            if (pax && pop >= 20) { acc.Add("Passengers"); sup.Add("Passengers"); }
            if (freight && pop >= 60) acc.Add("Goods");
            if (freight)
                foreach (int id in inds)
                {
                    var ind = W.Industries[id];
                    foreach (var c in ind.Def.Accepts) if (!acc.Contains(CargoInfo.Get(c).Name)) acc.Add(CargoInfo.Get(c).Name);
                    foreach (var c in ind.Def.Produces) if (!sup.Contains(CargoInfo.Get(c).Name)) sup.Add(CargoInfo.Get(c).Name);
                }
            return $"Accepts: {(acc.Count > 0 ? string.Join(", ", acc) : "nothing")}   Supplies: {(sup.Count > 0 ? string.Join(", ", sup) : "nothing")}";
        }

        // ------------------------------------------------------------ preview meshes
        static readonly Color32 OkCol = new Color32(90, 230, 120, 110), BadCol = new Color32(240, 80, 70, 120), DemCol = new Color32(250, 150, 50, 120), CatchCol = new Color32(90, 160, 255, 38);
        static readonly Color32 GhostRail = new Color32(220, 240, 255, 200), GhostRoad = new Color32(200, 220, 240, 190);

        void BuildPreview()
        {
            mb.Clear();
            if (Plan == null) { previewMesh.Clear(); return; }
            bool afford = Plan.Cost <= 0 || W.CanAfford(Plan.Cost);
            if (Tool == BuildTool.RailStation || Tool == BuildTool.BusStop || Tool == BuildTool.TruckStop)
            {
                int r = Tool == BuildTool.RailStation ? SimConst.RailCatchment : SimConst.RoadCatchment;
                var seen = new HashSet<int>();
                foreach (var pt in Plan.Tiles)
                    for (int dy = -r; dy <= r; dy++) for (int dx = -r; dx <= r; dx++)
                        {
                            int x = pt.X + dx, y = pt.Y + dy;
                            if (W.Map.In(x, y) && seen.Add(W.Map.Idx(x, y))) TileQuad(mb, x, y, 0.02f, CatchCol, 0f);
                        }
            }
            foreach (var pt in Plan.Tiles)
            {
                if (!W.Map.In(pt.X, pt.Y)) continue;
                Color32 c = !pt.Ok || !Plan.Valid || !afford ? BadCol : pt.Demolish || Tool == BuildTool.Demolish ? DemCol : OkCol;
                TileQuad(mb, pt.X, pt.Y, 0.03f, c, 0.04f);
                if (pt.Rail != 0) for (int p = 0; p < Track.PieceCount; p++) if ((pt.Rail & (1 << p)) != 0) PieceGhost(pt.X, pt.Y, p, pt.Bridge);
                if (pt.Road != 0) RoadGhost(pt.X, pt.Y, pt.Road, pt.Bridge);
                if (pt.Struct == StructType.RailDepot || pt.Struct == StructType.RoadDepot) Arrow(pt.X, pt.Y, pt.Dir);
            }
            if (Tool == BuildTool.Signal && Plan.Valid && Plan.Tiles.Count > 0) { var pt = Plan.Tiles[0]; Arrow(pt.X, pt.Y, pt.Dir); }
            mb.ToMesh(previewMesh);
        }

        float H(float x, float z) => S.SafeHeight(x, z);

        void TileQuad(MeshBuilder b, int x, int y, float off, Color32 c, float inset)
        {
            Vector3 P(float u, float v) => new Vector3(x + u, H(x + u, y + v) + off, y + v);
            float a = inset, z = 1 - inset;
            b.Quad(P(a, a), P(a, z), P(z, z), P(z, a), c);
        }

        void PieceGhost(int x, int y, int p, bool bridge)
        {
            float len = Track.Length(p); int n = p < 2 ? 2 : 8;
            Vector3 prevL = default, prevR = default;
            for (int i = 0; i <= n; i++)
            {
                Vector2 lp = Track.Point(p, Track.A[p], len * i / n, out Vector2 d2);
                float wx = x + lp.x, wz = y + lp.y;
                Vector3 c = new Vector3(wx, H(wx, wz) + 0.07f, wz);
                Vector3 r = new Vector3(d2.y, 0, -d2.x) * 0.09f;
                if (i > 0) mb.Quad(prevL, c - r, c + r, prevR, GhostRail);
                prevL = c - r; prevR = c + r;
            }
        }
        void RoadGhost(int x, int y, byte bits, bool bridge)
        {
            Vector3 c = new Vector3(x + 0.5f, H(x + 0.5f, y + 0.5f) + 0.06f, y + 0.5f);
            for (int d = 0; d < 4; d++)
            {
                if ((bits & (1 << d)) == 0) continue;
                Vector2 e = DirUtil.EdgeMid((Dir)d);
                Vector3 end = new Vector3(x + e.x, H(x + e.x, y + e.y) + 0.06f, y + e.y);
                Vector3 dir = (end - c); dir.y = 0; dir.Normalize();
                Vector3 r = new Vector3(dir.z, 0, -dir.x) * 0.2f;
                mb.Quad(c - r, end - r, end + r, c + r, GhostRoad);
            }
        }
        void Arrow(int x, int y, Dir d)
        {
            Vector3 c = new Vector3(x + 0.5f, H(x + 0.5f, y + 0.5f) + 0.12f, y + 0.5f);
            Vector2 f = DirUtil.Vec(d); Vector3 fw = new Vector3(f.x, 0, f.y);
            Vector3 r = new Vector3(fw.z, 0, -fw.x);
            Color32 ac = new Color32(255, 230, 120, 230);
            mb.Tri(c + fw * 0.45f, c + r * 0.22f + fw * 0.1f, c - r * 0.22f + fw * 0.1f, ac);
            mb.Tri(c + fw * 0.45f, c - r * 0.22f + fw * 0.1f, c + r * 0.22f + fw * 0.1f, ac);
        }

        void DrawHover()
        {
            hb.Clear();
            if (HasHover && Tool == BuildTool.None)
            {
                Color32 c = Picking ? new Color32(255, 220, 90, 110) : new Color32(255, 255, 255, 45);
                int tile = W.Map.Idx(HoverX, HoverY);
                ref var t = ref W.Map.At(tile);
                if (t.Struct == StructType.Industry)
                {
                    var ind = W.IndustryAt(HoverX, HoverY);
                    if (ind != null) for (int y = ind.Y; y < ind.Y + ind.H; y++) for (int x = ind.X; x < ind.X + ind.W; x++) TileQuad(hb, x, y, 0.05f, c, 0.02f);
                }
                else if ((t.Struct == StructType.RailStation || t.Struct == StructType.RoadStop) && W.GetStation(t.StructId) != null)
                    foreach (int st in W.GetStation(t.StructId).Tiles) TileQuad(hb, W.Map.X(st), W.Map.Y(st), 0.05f, c, 0.02f);
                else TileQuad(hb, HoverX, HoverY, 0.05f, c, 0.04f);
            }
            if (HighlightStation >= 0)
            {
                var st = W.GetStation(HighlightStation);
                if (st != null)
                {
                    foreach (int tile in st.Catchment) TileQuad(hb, W.Map.X(tile), W.Map.Y(tile), 0.04f, new Color32(90, 160, 255, 22), 0f);
                    foreach (int tile in st.Tiles) TileQuad(hb, W.Map.X(tile), W.Map.Y(tile), 0.06f, new Color32(255, 220, 90, 90), 0.02f);
                }
                else HighlightStation = -1;
            }
            if (SelectedVehicle >= 0 && S.Vehicles.Infos.TryGetValue(SelectedVehicle, out var info))
            {
                // pulsing ring around the selected vehicle
                float r = 0.32f + 0.04f * Mathf.Sin(Time.unscaledTime * 5f);
                Vector3 c = info.Pos + Vector3.up * 0.03f;
                int n = 24; Color32 rc = new Color32(255, 220, 90, 200);
                for (int i = 0; i < n; i++)
                {
                    float a0 = i * Mathf.PI * 2 / n, a1 = (i + 1) * Mathf.PI * 2 / n;
                    Vector3 o0 = new Vector3(Mathf.Cos(a0), 0, Mathf.Sin(a0)), o1 = new Vector3(Mathf.Cos(a1), 0, Mathf.Sin(a1));
                    hb.Quad(c + o0 * r, c + o0 * (r + 0.05f), c + o1 * (r + 0.05f), c + o1 * r, rc);
                }
            }
            hb.ToMesh(hoverMesh);
        }
    }
}
