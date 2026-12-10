using TT.Sim;
using UnityEngine;
using UnityEngine.UIElements;

namespace TT.Game.UI
{
    /// <summary>Top-down map texture with live vehicles and the camera view; click or drag to navigate.</summary>
    public sealed class Minimap
    {
        readonly UiRoot ui;
        public readonly VisualElement Root;
        readonly Image img;
        readonly VisualElement view;
        Texture2D tex;
        Color32[] basePx, px;
        int version = -1;
        float nextUpdate;
        bool dragging;
        const int Size = 220;

        public Minimap(UiRoot ui)
        {
            this.ui = ui;
            Root = new VisualElement();
            Root.style.position = Position.Absolute; Root.style.right = 8; Root.style.bottom = 8;
            Root.style.width = Size + 8; Root.style.height = Size + 8;
            Root.style.backgroundColor = new Color(0.08f, 0.1f, 0.12f, 0.92f); U.Pad(Root, 4); U.Radius(Root, 6);
            img = new Image { scaleMode = ScaleMode.StretchToFill };
            img.style.width = Size; img.style.height = Size;
            Root.Add(img);
            view = new VisualElement(); view.style.position = Position.Absolute; U.Border(view, new Color(1, 1, 1, 0.9f), 1); view.pickingMode = PickingMode.Ignore;
            Root.Add(view);
            Tooltips.Set(Root, "Minimap: click or drag to move the camera. Dots: yellow trains, white road vehicles.");
            img.RegisterCallback<PointerDownEvent>(e => { dragging = true; img.CapturePointer(e.pointerId); Jump(e.localPosition); });
            img.RegisterCallback<PointerMoveEvent>(e => { if (dragging) Jump(e.localPosition); });
            img.RegisterCallback<PointerUpEvent>(e => { dragging = false; img.ReleasePointer(e.pointerId); });
        }

        void Jump(Vector2 local)
        {
            var w = ui.S.W; if (w == null) return;
            float x = local.x / Size * w.Map.W, z = (1 - local.y / Size) * w.Map.H;
            ui.S.Rig.JumpTo(new Vector3(x, 0, z));
        }

        public void Rebuild() { version = -1; }

        public void Update()
        {
            var w = ui.S.W; if (w == null) return;
            if (Time.unscaledTime < nextUpdate) return;
            nextUpdate = Time.unscaledTime + 0.25f;
            var m = w.Map;
            if (tex == null || tex.width != m.W) { tex = new Texture2D(m.W, m.H, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp }; basePx = new Color32[m.W * m.H]; px = new Color32[m.W * m.H]; img.image = tex; version = -1; }
            int v = m.ChunkVersionSum();
            if (v != version)
            {
                version = v;
                for (int y = 0; y < m.H; y++)
                    for (int x = 0; x < m.W; x++)
                    {
                        ref var t = ref m.At(x, y);
                        Color32 c;
                        float hh = m.MaxH(x, y) / 15f;
                        if (t.Terrain == TT.Sim.Terrain.Water) c = new Color32(60, 110, 150, 255);
                        else if (t.Struct == StructType.Industry) c = Color.Lerp(w.Industries[t.StructId].Def.Color, Color.white, 0.15f);
                        else if (t.Struct == StructType.House) c = new Color32(196, 120, 96, 255);
                        else if (t.Struct == StructType.RailStation || t.Struct == StructType.RoadStop) c = new Color32(250, 210, 80, 255);
                        else if (t.Struct == StructType.RailDepot || t.Struct == StructType.RoadDepot) c = new Color32(240, 170, 60, 255);
                        else if (t.Rail != 0) c = new Color32(60, 50, 45, 255);
                        else if (t.Road != 0) c = new Color32(120, 120, 125, 255);
                        else if (t.Trees > 1) c = Color.Lerp(new Color(0.22f, 0.4f, 0.2f), new Color(0.3f, 0.45f, 0.3f), hh);
                        else if (t.Terrain == TT.Sim.Terrain.Field) c = new Color32(190, 175, 100, 255);
                        else if (t.Terrain == TT.Sim.Terrain.Sand) c = new Color32(205, 190, 140, 255);
                        else if (t.Terrain == TT.Sim.Terrain.Rock) c = new Color32(140, 136, 130, 255);
                        else c = Color.Lerp(new Color(0.42f, 0.6f, 0.3f), new Color(0.62f, 0.66f, 0.42f), hh);
                        basePx[y * m.W + x] = c;
                    }
            }
            System.Array.Copy(basePx, px, px.Length);
            foreach (var kv in ui.S.Vehicles.Infos)
            {
                int x = Mathf.Clamp((int)kv.Value.Pos.x, 0, m.W - 1), y = Mathf.Clamp((int)kv.Value.Pos.z, 0, m.H - 1);
                var veh = w.GetVehicle(kv.Key);
                px[y * m.W + x] = veh != null && veh.IsTrain ? new Color32(255, 230, 60, 255) : new Color32(255, 255, 255, 255);
            }
            tex.SetPixels32(px); tex.Apply(false);
            // camera footprint
            var rig = ui.S.Rig;
            float span = rig.Distance * 0.9f;
            float fx = rig.Focus.x / m.W * Size, fz = (1 - rig.Focus.z / m.H) * Size;
            float hs = Mathf.Clamp(span / m.W * Size, 4, Size);
            view.style.left = 4 + fx - hs / 2; view.style.top = 4 + fz - hs / 2; view.style.width = hs; view.style.height = hs;
        }
    }
}
