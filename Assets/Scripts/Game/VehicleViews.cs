using System.Collections.Generic;
using TT.Sim;
using UnityEngine;
using UnityEngine.Rendering;

namespace TT.Game
{
    /// <summary>Draws every vehicle with GPU instancing each frame. No per-vehicle GameObjects.</summary>
    public sealed class VehicleViews : MonoBehaviour
    {
        public World W;
        public float Alpha;            // render interpolation within the current tick (0..1)
        public float Night;
        public int DrawnVehicles, DrawnInstances;

        public struct Info { public Vector3 Pos, Fwd; public float Radius; public bool Visible; }
        public readonly Dictionary<int, Info> Infos = new Dictionary<int, Info>();
        public readonly List<(Vector3 pos, Vector3 fwd, bool steam, float power, int vid)> Exhausts = new List<(Vector3, Vector3, bool, float, int)>();

        readonly Dictionary<Mesh, List<Matrix4x4>> batches = new Dictionary<Mesh, List<Matrix4x4>>();
        readonly List<Matrix4x4> beams = new List<Matrix4x4>();
        readonly Plane[] planes = new Plane[6];
        Mesh beamMesh;
        Camera cam;

        void Awake() { BuildBeamMesh(); }

        void BuildBeamMesh()
        {
            var mb = new MeshBuilder();
            // flat fan on the ground: unit length along +z, fades by vertex alpha
            Color32 near = new Color32(255, 236, 190, 120), far = new Color32(255, 236, 190, 0);
            int n = 6;
            for (int i = 0; i < n; i++)
            {
                float a0 = Mathf.Lerp(-0.35f, 0.35f, i / (float)n), a1 = Mathf.Lerp(-0.35f, 0.35f, (i + 1) / (float)n);
                int b = mb.V.Count;
                mb.V.Add(new Vector3(0, 0, 0)); mb.V.Add(new Vector3(Mathf.Sin(a0), 0, Mathf.Cos(a0))); mb.V.Add(new Vector3(Mathf.Sin(a1), 0, Mathf.Cos(a1)));
                for (int k = 0; k < 3; k++) { mb.N.Add(Vector3.up); mb.UV.Add(Vector2.zero); }
                mb.C.Add(near); mb.C.Add(far); mb.C.Add(far);
                mb.T.Add(b); mb.T.Add(b + 1); mb.T.Add(b + 2);
            }
            beamMesh = mb.ToMesh(null, "beam");
        }

        void Add(Mesh m, Matrix4x4 mat)
        {
            if (m == null) return;
            if (!batches.TryGetValue(m, out var l)) { l = new List<Matrix4x4>(64); batches[m] = l; }
            l.Add(mat);
        }

        bool InView(Vector3 p, float r)
        {
            for (int i = 0; i < 6; i++) if (planes[i].GetDistanceToPoint(p) < -r) return false;
            return true;
        }

        void LateUpdate()
        {
            if (W == null) return;
            if (cam == null) cam = Camera.main;
            if (cam == null) return;
            GeometryUtility.CalculateFrustumPlanes(cam, planes);
            foreach (var l in batches.Values) l.Clear();
            beams.Clear(); Exhausts.Clear(); Infos.Clear();
            DrawnVehicles = 0;
            float camDist = cam.transform.position.y;
            bool detail = camDist < 45f; // wheels only when reasonably close
            bool beamsOn = Night > 0.08f;

            foreach (var v in W.Vehicles)
            {
                if (v.State == VState.InDepot) continue;
                if (v is Train t) DrawTrain(t, detail, beamsOn);
                else if (v is RoadVehicle rv) DrawRoad(rv, detail, beamsOn);
            }
            Flush();
        }

        void DrawTrain(Train t, bool detail, bool beamsOn)
        {
            float lag = t.LastStep * (1f - Alpha);
            float back = lag;
            bool any = false; Vector3 first = default, firstFwd = default;
            for (int i = 0; i < t.Cars.Count; i++)
            {
                var car = t.Cars[i];
                var def = car.Def;
                float L = def.Length;
                float bogie = L * 0.5f - 0.08f;
                float centre = back + L * 0.5f;
                back += L + Train.CarGap;
                if (!t.PoseAt(W, centre - bogie, out var pf, out var ff)) continue;
                if (!t.PoseAt(W, centre + bogie, out var pb, out _)) pb = pf - ff * (bogie * 2);
                Vector3 pos = (pf + pb) * 0.5f;
                Vector3 dir = pf - pb; if (dir.sqrMagnitude < 1e-6f) dir = ff;
                if (!any) { any = true; first = pf; firstFwd = ff; }
                if (!InView(pos, L)) continue;
                var rot = Quaternion.LookRotation(dir.normalized, Vector3.up);
                if (car.Flipped) rot *= Quaternion.Euler(0, 180, 0);
                var m = Matrix4x4.TRS(pos, rot, Vector3.one);
                var model = Models.Vehicle(car.DefId, car.Cargo, t.Id);
                Add(model.Body, m);
                if (model.Load != null && car.Capacity > 0 && car.Load.Total > 0)
                {
                    float fill = Mathf.Clamp01(car.Load.Total / (float)car.Capacity);
                    Add(model.Load, m * Matrix4x4.Translate(new Vector3(0, -(1 - fill) * 0.07f, 0)));
                }
                if (detail) Wheels(model, m, t.Odometer, 0, Models.BogieWheelMesh, car.Flipped);
                if (def.Kind == VehicleKind.Locomotive)
                {
                    float power = t.Speed > 0.05f || t.Wait == WaitKind.None ? Mathf.Clamp01(0.3f + t.Speed / Mathf.Max(0.1f, t.MaxSpeed)) : 0.15f;
                    Exhausts.Add((m.MultiplyPoint3x4(model.Exhaust), dir.normalized, model.Steam, power, t.Id));
                    if (beamsOn && i == 0 && !car.Flipped) Beam(m, def.Length * 0.5f, 1.6f);
                }
                DrawnVehicles++;
            }
            if (any) Infos[t.Id] = new Info { Pos = first, Fwd = firstFwd, Radius = Mathf.Max(0.5f, t.Length * 0.5f), Visible = true };
        }

        void DrawRoad(RoadVehicle rv, bool detail, bool beamsOn)
        {
            float lag = rv.LastStep * (1f - Alpha);
            float L = rv.Length;
            rv.Pose(W, lag, out var pf, out var ff);
            rv.Pose(W, lag + L * 0.8f, out var pb, out _);
            Vector3 dir = pf - pb; if (dir.sqrMagnitude < 1e-6f) dir = ff;
            Vector3 pos = pf - dir.normalized * (L * 0.5f);
            pos.y = (pf.y + pb.y) * 0.5f;
            Infos[rv.Id] = new Info { Pos = pos, Fwd = dir.normalized, Radius = 0.35f, Visible = true };
            if (!InView(pos, 0.5f)) return;
            var m = Matrix4x4.TRS(pos, Quaternion.LookRotation(dir.normalized, Vector3.up), Vector3.one);
            var model = Models.Vehicle(rv.DefId, rv.Cargo, rv.Id);
            Add(model.Body, m);
            if (model.Load != null && rv.Load.Total > 0)
            {
                float fill = Mathf.Clamp01(rv.Load.Total / (float)Mathf.Max(1, rv.Capacity));
                Add(model.Load, m * Matrix4x4.Translate(new Vector3(0, -(1 - fill) * 0.05f, 0)));
            }
            if (detail) Wheels(model, m, rv.Odometer, rv.WheelAngle, Models.WheelMesh, false);
            float power = rv.Speed > 0.05f ? 0.4f + 0.6f * Mathf.Clamp01(rv.Speed / rv.MaxSpeed) : 0.12f;
            Exhausts.Add((m.MultiplyPoint3x4(model.Exhaust), dir.normalized, false, power, rv.Id));
            if (beamsOn) Beam(m, L * 0.5f, 0.9f);
            DrawnVehicles++;
        }

        void Wheels(Models.VehicleModel model, Matrix4x4 m, float odometer, float steer, Mesh mesh, bool flipped)
        {
            if (model.Wheels == null) return;
            float r = model.WheelRadius;
            float spin = odometer / Mathf.Max(0.005f, r) * Mathf.Rad2Deg;
            if (flipped) spin = -spin;
            for (int i = 0; i < model.Wheels.Length; i++)
            {
                var w = model.Wheels[i];
                float yaw = i < 2 ? steer : 0f;
                Add(mesh, m * Matrix4x4.TRS(w, Quaternion.Euler(0, yaw, 0) * Quaternion.Euler(spin, 0, 0), new Vector3(0.035f, r, r)));
            }
        }

        void Beam(Matrix4x4 m, float frontZ, float length)
        {
            beams.Add(m * Matrix4x4.TRS(new Vector3(0, 0.012f, frontZ), Quaternion.identity, new Vector3(length * 0.6f, 1, length)));
        }

        void Flush()
        {
            if (WorldView.WorldMat == null) return;
            var rp = new RenderParams(WorldView.WorldMat) { shadowCastingMode = ShadowCastingMode.On, receiveShadows = true, worldBounds = new Bounds(new Vector3(W.Map.W / 2f, 0, W.Map.H / 2f), new Vector3(W.Map.W + 4, 40, W.Map.H + 4)) };
            DrawnInstances = 0;
            foreach (var kv in batches)
            {
                var list = kv.Value;
                for (int start = 0; start < list.Count; start += 1000)
                {
                    int n = Mathf.Min(1000, list.Count - start);
                    Graphics.RenderMeshInstanced(rp, kv.Key, 0, list, n, start);
                }
                DrawnInstances += list.Count;
            }
            if (beams.Count > 0 && WorldView.BeamMat != null)
            {
                var bp = new RenderParams(WorldView.BeamMat) { shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false, worldBounds = rp.worldBounds };
                for (int start = 0; start < beams.Count; start += 1000)
                    Graphics.RenderMeshInstanced(bp, beamMesh, 0, beams, Mathf.Min(1000, beams.Count - start), start);
            }
        }
    }
}
