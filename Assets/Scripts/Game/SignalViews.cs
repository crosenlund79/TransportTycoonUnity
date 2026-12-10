using System.Collections.Generic;
using TT.Sim;
using UnityEngine;
using UnityEngine.Rendering;

namespace TT.Game
{
    /// <summary>Draws block signals (instanced) with their live aspect: green when the block ahead is free.</summary>
    public sealed class SignalViews : MonoBehaviour
    {
        public GameSession S;
        Mesh post, red, green;
        readonly List<Matrix4x4> posts = new List<Matrix4x4>(), reds = new List<Matrix4x4>(), greens = new List<Matrix4x4>();
        public int Count;

        void Start()
        {
            var mb = new MeshBuilder();
            mb.Box(new Vector3(-0.012f, 0, -0.012f), new Vector3(0.012f, 0.3f, 0.012f), Pal.H(0x3A3D42));
            mb.Box(new Vector3(-0.035f, 0.26f, -0.02f), new Vector3(0.035f, 0.4f, 0.02f), Pal.H(0x1C1D20));
            mb.Box(new Vector3(-0.045f, 0.4f, -0.025f), new Vector3(0.045f, 0.41f, 0.03f), Pal.H(0x1C1D20));
            mb.Box(new Vector3(-0.05f, 0f, -0.05f), new Vector3(0.05f, 0.02f, 0.05f), Pal.H(0x8E8A84));
            post = mb.ToMesh(null, "signal");
            mb.Clear(); mb.Emit = new Vector2(2, 2.2f);
            mb.Box(new Vector3(-0.022f, 0.355f, 0.02f), new Vector3(0.022f, 0.39f, 0.03f), Pal.H(0xFF3020));
            red = mb.ToMesh(null, "sigRed");
            mb.Clear(); mb.Emit = new Vector2(2, 2.2f);
            mb.Box(new Vector3(-0.022f, 0.275f, 0.02f), new Vector3(0.022f, 0.31f, 0.03f), Pal.H(0x30FF60));
            green = mb.ToMesh(null, "sigGreen");
        }

        void LateUpdate()
        {
            var w = S.W;
            posts.Clear(); reds.Clear(); greens.Clear(); Count = 0;
            if (w == null || post == null || WorldView.WorldMat == null) return;
            var cam = S.Rig.Cam;
            if (cam.transform.position.y > 90f) return;
            var m = w.Map; var net = w.Rail;
            Vector3 cpos = cam.transform.position; float maxD = 30f + cpos.y * 1.6f;
            foreach (var kv in net.Signals)
            {
                int key = kv.Key; if (key < 0) continue;
                int tile = key >> 1; bool east = (key & 1) == 1;
                int x = tile % m.W, y = tile / m.W;
                if (Mathf.Abs(x - cpos.x) > maxD || Mathf.Abs(y - cpos.z) > maxD) continue;
                byte mask = kv.Value;
                if (!east)
                {
                    // edge between (x,y) and (x,y+1)
                    if ((mask & 1) != 0) Add(net, m, tile, Dir.N, new Vector2(x + 0.5f + 0.3f, y + 1f - 0.08f), Dir.N);
                    if ((mask & 2) != 0 && y + 1 < m.H) Add(net, m, m.Idx(x, y + 1), Dir.S, new Vector2(x + 0.5f - 0.3f, y + 1f + 0.08f), Dir.S);
                }
                else
                {
                    if ((mask & 1) != 0) Add(net, m, tile, Dir.E, new Vector2(x + 1f - 0.08f, y + 0.5f - 0.3f), Dir.E);
                    if ((mask & 2) != 0 && x + 1 < m.W) Add(net, m, m.Idx(x + 1, y), Dir.W, new Vector2(x + 1f + 0.08f, y + 0.5f + 0.3f), Dir.W);
                }
            }
            var rp = new RenderParams(WorldView.WorldMat) { shadowCastingMode = ShadowCastingMode.On, receiveShadows = true, worldBounds = new Bounds(new Vector3(m.W / 2f, 0, m.H / 2f), new Vector3(m.W, 40, m.H)) };
            Draw(rp, post, posts); Draw(rp, red, reds); Draw(rp, green, greens);
        }

        void Add(RailNet net, TileMap m, int fromTile, Dir travel, Vector2 p, Dir faceAgainst)
        {
            float h = S.SafeHeight(p.x, p.y);
            Vector2 tv = DirUtil.Vec(travel);
            var rot = Quaternion.LookRotation(new Vector3(-tv.x, 0, -tv.y), Vector3.up);
            var mat = Matrix4x4.TRS(new Vector3(p.x, h, p.y), rot, Vector3.one);
            posts.Add(mat);
            (net.SignalGreen(fromTile, travel) ? greens : reds).Add(mat);
            Count++;
        }

        static void Draw(RenderParams rp, Mesh mesh, List<Matrix4x4> list)
        {
            for (int s = 0; s < list.Count; s += 1000) Graphics.RenderMeshInstanced(rp, mesh, 0, list, Mathf.Min(1000, list.Count - s), s);
        }
    }
}
