using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace TT.Game
{
    /// <summary>Accumulates flat-shaded, vertex-coloured geometry. uv.x = emission type, uv.y = strength.</summary>
    public sealed class MeshBuilder
    {
        public readonly List<Vector3> V = new List<Vector3>(4096);
        public readonly List<Vector3> N = new List<Vector3>(4096);
        public readonly List<Color32> C = new List<Color32>(4096);
        public readonly List<Vector2> UV = new List<Vector2>(4096);
        public readonly List<int> T = new List<int>(8192);

        public Matrix4x4 M = Matrix4x4.identity;
        Matrix4x4 nm = Matrix4x4.identity;
        public Vector2 Emit;       // current emission channel applied to new vertices
        readonly Stack<Matrix4x4> stack = new Stack<Matrix4x4>();

        public int Count => V.Count;
        public void Clear() { V.Clear(); N.Clear(); C.Clear(); UV.Clear(); T.Clear(); M = Matrix4x4.identity; nm = Matrix4x4.identity; Emit = Vector2.zero; stack.Clear(); }

        public void Push(Matrix4x4 m) { stack.Push(M); SetMatrix(M * m); }
        public void Push(Vector3 pos, float yawDeg = 0, Vector3? scale = null) => Push(Matrix4x4.TRS(pos, Quaternion.Euler(0, yawDeg, 0), scale ?? Vector3.one));
        public void Pop() { SetMatrix(stack.Pop()); }
        public void SetMatrix(Matrix4x4 m) { M = m; nm = m.inverse.transpose; }

        Vector3 P(Vector3 p) => M.MultiplyPoint3x4(p);
        Vector3 Nrm(Vector3 n) => nm.MultiplyVector(n).normalized;

        public void Tri(Vector3 a, Vector3 b, Vector3 c, Color32 col)
        {
            Vector3 pa = P(a), pb = P(b), pc = P(c);
            Vector3 n = Vector3.Cross(pb - pa, pc - pa).normalized;
            int i = V.Count;
            V.Add(pa); V.Add(pb); V.Add(pc);
            N.Add(n); N.Add(n); N.Add(n);
            C.Add(col); C.Add(col); C.Add(col);
            UV.Add(Emit); UV.Add(Emit); UV.Add(Emit);
            T.Add(i); T.Add(i + 1); T.Add(i + 2);
        }

        public void TriN(Vector3 a, Vector3 b, Vector3 c, Vector3 na, Vector3 nb, Vector3 nc, Color32 ca, Color32 cb, Color32 cc)
        {
            int i = V.Count;
            V.Add(P(a)); V.Add(P(b)); V.Add(P(c));
            N.Add(Nrm(na)); N.Add(Nrm(nb)); N.Add(Nrm(nc));
            C.Add(ca); C.Add(cb); C.Add(cc);
            UV.Add(Emit); UV.Add(Emit); UV.Add(Emit);
            T.Add(i); T.Add(i + 1); T.Add(i + 2);
        }

        /// <summary>Quad a-b-c-d in clockwise order when seen from the front (Unity winding).</summary>
        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color32 col)
        {
            Vector3 pa = P(a), pb = P(b), pc = P(c), pd = P(d);
            Vector3 n = Vector3.Cross(pb - pa, pc - pa);
            if (n.sqrMagnitude < 1e-12f) n = Vector3.Cross(pc - pa, pd - pa);
            n.Normalize();
            int i = V.Count;
            V.Add(pa); V.Add(pb); V.Add(pc); V.Add(pd);
            for (int k = 0; k < 4; k++) { N.Add(n); C.Add(col); UV.Add(Emit); }
            T.Add(i); T.Add(i + 1); T.Add(i + 2); T.Add(i); T.Add(i + 2); T.Add(i + 3);
        }

        /// <summary>Quad with per-vertex colours and a shared up normal.</summary>
        public void QuadC(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color32 ca, Color32 cb, Color32 cc, Color32 cd)
        {
            int i = V.Count;
            V.Add(P(a)); V.Add(P(b)); V.Add(P(c)); V.Add(P(d));
            for (int k = 0; k < 4; k++) { N.Add(Vector3.up); UV.Add(Emit); }
            C.Add(ca); C.Add(cb); C.Add(cc); C.Add(cd);
            T.Add(i); T.Add(i + 1); T.Add(i + 2); T.Add(i); T.Add(i + 2); T.Add(i + 3);
        }

        /// <summary>Quad with explicit per-vertex normal (smooth terrain style).</summary>
        public void QuadN(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color32 col, Vector3 n)
        {
            int i = V.Count;
            V.Add(P(a)); V.Add(P(b)); V.Add(P(c)); V.Add(P(d));
            Vector3 wn = Nrm(n);
            for (int k = 0; k < 4; k++) { N.Add(wn); C.Add(col); UV.Add(Emit); }
            T.Add(i); T.Add(i + 1); T.Add(i + 2); T.Add(i); T.Add(i + 2); T.Add(i + 3);
        }

        /// <summary>Axis-aligned box from min to max (local space). Bottom face skipped unless requested.</summary>
        public void Box(Vector3 min, Vector3 max, Color32 col, bool bottom = false, Color32? top = null)
        {
            Vector3 a = new Vector3(min.x, min.y, min.z), b = new Vector3(max.x, min.y, min.z), c = new Vector3(max.x, min.y, max.z), d = new Vector3(min.x, min.y, max.z);
            Vector3 e = new Vector3(min.x, max.y, min.z), f = new Vector3(max.x, max.y, min.z), g = new Vector3(max.x, max.y, max.z), h = new Vector3(min.x, max.y, max.z);
            Quad(e, h, g, f, top ?? col);         // top
            Quad(a, e, f, b, col);                // -z
            Quad(b, f, g, c, col);                // +x
            Quad(c, g, h, d, col);                // +z
            Quad(d, h, e, a, col);                // -x
            if (bottom) Quad(a, b, c, d, col);
        }
        public void BoxC(Vector3 center, Vector3 size, Color32 col, bool bottom = false, Color32? top = null)
            => Box(center - size * 0.5f, center + size * 0.5f, col, bottom, top);

        /// <summary>Gable roof over a box footprint (ridge along x), eaves at y0, ridge at y1.</summary>
        public void GableRoof(float x0, float x1, float z0, float z1, float y0, float y1, Color32 roof, Color32 gable, float overhang = 0.03f)
        {
            float zm = (z0 + z1) * 0.5f;
            Vector3 a = new Vector3(x0 - overhang, y0, z0 - overhang), b = new Vector3(x1 + overhang, y0, z0 - overhang);
            Vector3 c = new Vector3(x1 + overhang, y0, z1 + overhang), d = new Vector3(x0 - overhang, y0, z1 + overhang);
            Vector3 r0 = new Vector3(x0 - overhang, y1, zm), r1 = new Vector3(x1 + overhang, y1, zm);
            Quad(a, r0, r1, b, roof);
            Quad(c, r1, r0, d, roof);
            Tri(new Vector3(x0, y0, z0), new Vector3(x0, y0, z1), new Vector3(x0, y1, zm), gable);
            Tri(new Vector3(x1, y0, z1), new Vector3(x1, y0, z0), new Vector3(x1, y1, zm), gable);
            // underside (visible from low angles)
            Quad(b, c, d, a, Darken(roof, 0.5f));
        }

        /// <summary>Hip roof (pyramid-like) over a footprint.</summary>
        public void HipRoof(float x0, float x1, float z0, float z1, float y0, float y1, Color32 roof, float overhang = 0.03f)
        {
            x0 -= overhang; x1 += overhang; z0 -= overhang; z1 += overhang;
            float inset = Mathf.Min(x1 - x0, z1 - z0) * 0.5f;
            Vector3 a = new Vector3(x0, y0, z0), b = new Vector3(x1, y0, z0), c = new Vector3(x1, y0, z1), d = new Vector3(x0, y0, z1);
            bool alongX = (x1 - x0) >= (z1 - z0);
            Vector3 r0, r1;
            if (alongX) { r0 = new Vector3(x0 + inset, y1, (z0 + z1) / 2); r1 = new Vector3(x1 - inset, y1, (z0 + z1) / 2); }
            else { r0 = new Vector3((x0 + x1) / 2, y1, z0 + inset); r1 = new Vector3((x0 + x1) / 2, y1, z1 - inset); }
            if (alongX)
            {
                Quad(a, r0, r1, b, roof); Quad(c, r1, r0, d, roof);
                Tri(d, r0, a, Darken(roof, 0.92f)); Tri(b, r1, c, Darken(roof, 0.92f));
            }
            else
            {
                Quad(d, r1, r0, a, roof); Quad(b, r0, r1, c, roof);
                Tri(a, r0, b, Darken(roof, 0.92f)); Tri(c, r1, d, Darken(roof, 0.92f));
            }
        }

        public void Cylinder(Vector3 baseCenter, float radius, float height, int sides, Color32 col, bool cap = true, Color32? capCol = null, float topRadius = -1)
        {
            if (topRadius < 0) topRadius = radius;
            for (int i = 0; i < sides; i++)
            {
                float a0 = i * Mathf.PI * 2 / sides, a1 = (i + 1) * Mathf.PI * 2 / sides;
                Vector3 p0 = baseCenter + new Vector3(Mathf.Cos(a0) * radius, 0, Mathf.Sin(a0) * radius);
                Vector3 p1 = baseCenter + new Vector3(Mathf.Cos(a1) * radius, 0, Mathf.Sin(a1) * radius);
                Vector3 q0 = baseCenter + new Vector3(Mathf.Cos(a0) * topRadius, height, Mathf.Sin(a0) * topRadius);
                Vector3 q1 = baseCenter + new Vector3(Mathf.Cos(a1) * topRadius, height, Mathf.Sin(a1) * topRadius);
                Quad(p0, q0, q1, p1, col);
                if (cap && topRadius > 0.0001f) Tri(baseCenter + Vector3.up * height, q1, q0, capCol ?? col);
            }
        }

        /// <summary>Cylinder lying along the local X axis (wheels, boilers).</summary>
        public void CylinderX(Vector3 center, float radius, float length, int sides, Color32 side, Color32 cap)
        {
            float hx = length * 0.5f;
            for (int i = 0; i < sides; i++)
            {
                float a0 = i * Mathf.PI * 2 / sides, a1 = (i + 1) * Mathf.PI * 2 / sides;
                Vector3 o0 = new Vector3(0, Mathf.Cos(a0) * radius, Mathf.Sin(a0) * radius);
                Vector3 o1 = new Vector3(0, Mathf.Cos(a1) * radius, Mathf.Sin(a1) * radius);
                Vector3 l = center - new Vector3(hx, 0, 0), r = center + new Vector3(hx, 0, 0);
                Quad(l + o0, l + o1, r + o1, r + o0, side);
                Tri(r, r + o0, r + o1, cap);
                Tri(l, l + o1, l + o0, cap);
            }
        }
        /// <summary>Cylinder lying along local Z.</summary>
        public void CylinderZ(Vector3 center, float radius, float length, int sides, Color32 side, Color32 cap)
        {
            Push(Matrix4x4.TRS(center, Quaternion.Euler(0, 90, 0), Vector3.one));
            CylinderX(Vector3.zero, radius, length, sides, side, cap);
            Pop();
        }

        public void Cone(Vector3 baseCenter, float radius, float height, int sides, Color32 col) => Cylinder(baseCenter, radius, height, sides, col, true, col, 0f);

        /// <summary>Low-poly blob (octahedron-ish sphere) for tree crowns and bushes.</summary>
        public void Blob(Vector3 c, Vector3 r, Color32 col, Color32 col2)
        {
            Vector3 top = c + new Vector3(0, r.y, 0), bot = c - new Vector3(0, r.y * 0.6f, 0);
            int sides = 6;
            Vector3[] ring = new Vector3[sides];
            Vector3[] ring2 = new Vector3[sides];
            for (int i = 0; i < sides; i++)
            {
                float a = i * Mathf.PI * 2 / sides;
                ring[i] = c + new Vector3(Mathf.Cos(a) * r.x, r.y * 0.1f, Mathf.Sin(a) * r.z);
                float a2 = a + Mathf.PI / sides;
                ring2[i] = c + new Vector3(Mathf.Cos(a2) * r.x * 0.75f, r.y * 0.6f, Mathf.Sin(a2) * r.z * 0.75f);
            }
            for (int i = 0; i < sides; i++)
            {
                int j = (i + 1) % sides;
                Tri(top, ring2[j], ring2[i], col2);
                Tri(ring[i], ring2[i], ring[j], col);
                Tri(ring[j], ring2[i], ring2[j], col);
                Tri(bot, ring[i], ring[j], Darken(col, 0.7f));
            }
        }

        public static Color32 Darken(Color32 c, float k) => new Color32((byte)(c.r * k), (byte)(c.g * k), (byte)(c.b * k), c.a);
        public static Color32 Lerp(Color32 a, Color32 b, float t) => Color32.Lerp(a, b, t);
        public static Color32 Hex(uint rgb) => new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);

        public Mesh ToMesh(Mesh m = null, string name = "mesh")
        {
            if (m == null) { m = new Mesh { name = name }; m.MarkDynamic(); }
            m.Clear();
            m.indexFormat = V.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            m.SetVertices(V); m.SetNormals(N); m.SetColors(C); m.SetUVs(0, UV);
            m.SetTriangles(T, 0, true);
            return m;
        }
        public void Append(MeshBuilder o)
        {
            int baseIdx = V.Count;
            V.AddRange(o.V); N.AddRange(o.N); C.AddRange(o.C); UV.AddRange(o.UV);
            foreach (int t in o.T) T.Add(t + baseIdx);
        }
        /// <summary>Append a cached mesh-builder transformed by the current matrix.</summary>
        public void AppendTransformed(MeshBuilder o)
        {
            int baseIdx = V.Count;
            for (int i = 0; i < o.V.Count; i++) { V.Add(P(o.V[i])); N.Add(Nrm(o.N[i])); }
            C.AddRange(o.C); UV.AddRange(o.UV);
            foreach (int t in o.T) T.Add(t + baseIdx);
        }
    }
}
