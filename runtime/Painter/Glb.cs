// Glb loader copied from PartsCatalog (originally Exchange); keep changes small so the three stay comparable.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace CarRecolorizator
{
    // A small JSON reader: objects -> Dictionary<string, object>, arrays -> List<object>, numbers -> double.
    static class Json
    {
        internal static object Parse(string s) { int i = 0; var v = Value(s, ref i); return v; }

        static void Ws(string s, ref int i) { while (i < s.Length && char.IsWhiteSpace(s[i])) i++; }

        static object Value(string s, ref int i)
        {
            Ws(s, ref i);
            char c = s[i];
            if (c == '{')
            {
                var d = new Dictionary<string, object>(); i++;
                Ws(s, ref i);
                if (s[i] == '}') { i++; return d; }
                while (true)
                {
                    Ws(s, ref i); string k = Str(s, ref i); Ws(s, ref i); i++;   // ':'
                    d[k] = Value(s, ref i); Ws(s, ref i);
                    if (s[i++] == '}') return d;
                }
            }
            if (c == '[')
            {
                var l = new List<object>(); i++;
                Ws(s, ref i);
                if (s[i] == ']') { i++; return l; }
                while (true)
                {
                    l.Add(Value(s, ref i)); Ws(s, ref i);
                    if (s[i++] == ']') return l;
                }
            }
            if (c == '"') return Str(s, ref i);
            if (s.Substring(i).StartsWith("true")) { i += 4; return true; }
            if (s.Substring(i).StartsWith("false")) { i += 5; return false; }
            if (s.Substring(i).StartsWith("null")) { i += 4; return null; }
            int st = i;
            while (i < s.Length && "+-0123456789.eE".IndexOf(s[i]) >= 0) i++;
            return double.Parse(s.Substring(st, i - st), CultureInfo.InvariantCulture);
        }

        static string Str(string s, ref int i)
        {
            var b = new StringBuilder(); i++;
            while (s[i] != '"')
            {
                if (s[i] == '\\')
                {
                    i++;
                    char e = s[i];
                    if (e == 'u') { b.Append((char)Convert.ToInt32(s.Substring(i + 1, 4), 16)); i += 4; }
                    else b.Append(e == 'n' ? '\n' : e == 't' ? '\t' : e == 'r' ? '\r' : e == 'b' ? '\b' : e == 'f' ? '\f' : e);
                }
                else b.Append(s[i]);
                i++;
            }
            i++;
            return b.ToString();
        }
    }

    // Loads a .glb (as Blender exports the part models) into a GameObject hierarchy with Unity's Standard shader.
    // Conversion matches SigmaMod's import, so the parts come out exactly as they did in the SigmaMod test: glTF X is
    // negated (and rotations' Y and Z), UV v is flipped, and triangle winding is reversed.
    static class Glb
    {
        sealed class Ctx
        {
            internal Dictionary<string, object> J;
            internal byte[] Bin;
            internal readonly Dictionary<int, Texture2D> Tex = new Dictionary<int, Texture2D>();
            internal readonly Dictionary<int, Material> Mat = new Dictionary<int, Material>();
            internal string Name;
        }

        static Dictionary<string, object> O(object o, string k) { object v; return o is Dictionary<string, object> d && d.TryGetValue(k, out v) ? v as Dictionary<string, object> : null; }
        static List<object> L(object o, string k) { object v; return o is Dictionary<string, object> d && d.TryGetValue(k, out v) ? v as List<object> : null; }
        static int I(object o, string k, int def) { object v; return o is Dictionary<string, object> d && d.TryGetValue(k, out v) && v is double x ? (int)x : def; }
        static float F(object o, string k, float def) { object v; return o is Dictionary<string, object> d && d.TryGetValue(k, out v) && v is double x ? (float)x : def; }
        static string S(object o, string k) { object v; return o is Dictionary<string, object> d && d.TryGetValue(k, out v) ? v as string : null; }
        static float[] Fs(object o, string k, float[] def)
        {
            var l = L(o, k);
            if (l == null) return def;
            var r = new float[l.Count];
            for (int i = 0; i < r.Length; i++) r[i] = (float)(double)l[i];
            return r;
        }

        internal static GameObject Load(string path)
        {
            var bytes = File.ReadAllBytes(path);
            if (bytes.Length < 20 || BitConverter.ToUInt32(bytes, 0) != 0x46546C67) throw new Exception(path + " is not a .glb");
            var c = new Ctx { Name = Path.GetFileNameWithoutExtension(path) };
            int off = 12;
            while (off + 8 <= bytes.Length)
            {
                int len = BitConverter.ToInt32(bytes, off); uint type = BitConverter.ToUInt32(bytes, off + 4);
                if (type == 0x4E4F534A) c.J = (Dictionary<string, object>)Json.Parse(Encoding.UTF8.GetString(bytes, off + 8, len));
                else if (type == 0x004E4942) { c.Bin = new byte[len]; Buffer.BlockCopy(bytes, off + 8, c.Bin, 0, len); }
                off += 8 + len;
            }
            var scenes = L(c.J, "scenes");
            int si = I(c.J, "scene", -1);
            if (si < 0) for (int i = 0; i < scenes.Count; i++) if (L(scenes[i], "nodes") != null) { si = i; break; }
            var roots = L(scenes[si], "nodes");
            var nodes = L(c.J, "nodes");
            if (roots.Count == 1) return Node(c, nodes, (int)(double)roots[0]);
            var top = new GameObject(c.Name);
            foreach (var r in roots) Node(c, nodes, (int)(double)r).transform.SetParent(top.transform, false);
            return top;
        }

        static GameObject Node(Ctx c, List<object> nodes, int ni)
        {
            var n = nodes[ni];
            var go = new GameObject(S(n, "name") ?? ("node" + ni));
            var t = Fs(n, "translation", new[] { 0f, 0f, 0f });
            var r = Fs(n, "rotation", new[] { 0f, 0f, 0f, 1f });
            var s = Fs(n, "scale", new[] { 1f, 1f, 1f });
            go.transform.localPosition = new Vector3(-t[0], t[1], t[2]);
            go.transform.localRotation = new Quaternion(r[0], -r[1], -r[2], r[3]);
            go.transform.localScale = new Vector3(s[0], s[1], s[2]);
            int mi = I(n, "mesh", -1);
            if (mi >= 0) MeshOn(c, go, mi);
            var kids = L(n, "children");
            if (kids != null) foreach (var k in kids) Node(c, nodes, (int)(double)k).transform.SetParent(go.transform, false);
            return go;
        }

        static void MeshOn(Ctx c, GameObject go, int mi)
        {
            var m = L(c.J, "meshes")[mi];
            var pos = new List<Vector3>(); var nrm = new List<Vector3>(); var uv = new List<Vector2>();
            var subs = new List<int[]>(); var mats = new List<Material>();
            bool anyMat = false;
            foreach (var p in L(m, "primitives"))
            {
                var at = O(p, "attributes");
                int b = pos.Count;
                var P = Floats(c, I(at, "POSITION", -1));
                int n = P.Length / 3;
                for (int i = 0; i < n; i++) pos.Add(new Vector3(-P[i * 3], P[i * 3 + 1], P[i * 3 + 2]));
                int na = I(at, "NORMAL", -1);
                if (na >= 0) { var N = Floats(c, na); for (int i = 0; i < n; i++) nrm.Add(new Vector3(-N[i * 3], N[i * 3 + 1], N[i * 3 + 2])); }
                else for (int i = 0; i < n; i++) nrm.Add(Vector3.up);
                int ua = I(at, "TEXCOORD_0", -1);
                if (ua >= 0) { var U = Floats(c, ua); for (int i = 0; i < n; i++) uv.Add(new Vector2(U[i * 2], 1f - U[i * 2 + 1])); }
                else for (int i = 0; i < n; i++) uv.Add(Vector2.zero);
                int ia = I(p, "indices", -1);
                int[] idx;
                if (ia >= 0) idx = Ints(c, ia);
                else { idx = new int[n]; for (int i = 0; i < n; i++) idx[i] = i; }
                for (int i = 0; i + 2 < idx.Length; i += 3) { int a = idx[i]; idx[i] = idx[i] + b; int tmp = idx[i + 1]; idx[i + 1] = idx[i + 2] + b; idx[i + 2] = tmp + b; }
                subs.Add(idx);
                int pm = I(p, "material", -1);
                mats.Add(pm >= 0 ? Material(c, pm) : null);
                if (pm >= 0) anyMat = true;
            }
            var mesh = new Mesh { name = S(m, "name") ?? go.name };
            if (pos.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(pos); mesh.SetNormals(nrm); mesh.SetUVs(0, uv);
            mesh.subMeshCount = subs.Count;
            for (int i = 0; i < subs.Count; i++) mesh.SetTriangles(subs[i], i);
            mesh.RecalculateBounds();
            if (uv.Count == pos.Count) try { mesh.RecalculateTangents(); } catch { }
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            if (anyMat) go.AddComponent<MeshRenderer>().sharedMaterials = mats.ToArray();
        }

        static float[] Floats(Ctx c, int ai)
        {
            var a = L(c.J, "accessors")[ai];
            int count = I(a, "count", 0), ct = I(a, "componentType", 5126);
            string type = S(a, "type");
            int comps = type == "SCALAR" ? 1 : type == "VEC2" ? 2 : type == "VEC3" ? 3 : type == "VEC4" ? 4 : 16;
            var bv = L(c.J, "bufferViews")[I(a, "bufferView", 0)];
            int start = I(bv, "byteOffset", 0) + I(a, "byteOffset", 0);
            int size = ct == 5126 ? 4 : ct == 5123 || ct == 5122 ? 2 : ct == 5125 ? 4 : 1;
            int stride = I(bv, "byteStride", 0); if (stride == 0) stride = size * comps;
            var r = new float[count * comps];
            for (int i = 0; i < count; i++)
                for (int k = 0; k < comps; k++)
                {
                    int o = start + i * stride + k * size;
                    r[i * comps + k] = ct == 5126 ? BitConverter.ToSingle(c.Bin, o) : ct == 5123 ? BitConverter.ToUInt16(c.Bin, o) / 65535f : c.Bin[o] / 255f;
                }
            return r;
        }

        static int[] Ints(Ctx c, int ai)
        {
            var a = L(c.J, "accessors")[ai];
            int count = I(a, "count", 0), ct = I(a, "componentType", 5125);
            var bv = L(c.J, "bufferViews")[I(a, "bufferView", 0)];
            int start = I(bv, "byteOffset", 0) + I(a, "byteOffset", 0);
            var r = new int[count];
            for (int i = 0; i < count; i++)
                r[i] = ct == 5125 ? (int)BitConverter.ToUInt32(c.Bin, start + i * 4) : ct == 5123 ? BitConverter.ToUInt16(c.Bin, start + i * 2) : c.Bin[start + i];
            return r;
        }

        // linear = true for data textures (normal maps): no sRGB decode. Cached per image and colour space.
        static Texture2D Texture(Ctx c, Dictionary<string, object> info, bool linear = false)
        {
            if (info == null) return null;
            int ti = I(info, "index", -1);
            if (ti < 0) return null;
            int ii = I(L(c.J, "textures")[ti], "source", -1);
            if (ii < 0) return null;
            int key = linear ? ii + 1000000 : ii;
            Texture2D tex;
            if (c.Tex.TryGetValue(key, out tex)) return tex;
            var im = L(c.J, "images")[ii];
            var bv = L(c.J, "bufferViews")[I(im, "bufferView", 0)];
            var data = new byte[I(bv, "byteLength", 0)];
            Buffer.BlockCopy(c.Bin, I(bv, "byteOffset", 0), data, 0, data.Length);
            tex = new Texture2D(2, 2, TextureFormat.RGBA32, true, linear) { name = S(im, "name") ?? (c.Name + "_tex" + ii) };
            ImageConversion.LoadImage(tex, data, false);
            tex.wrapMode = TextureWrapMode.Repeat;
            tex.filterMode = FilterMode.Trilinear;
            tex.anisoLevel = 4;
            tex.Apply(true, true);   // mipmaps, and free the CPU copy
            c.Tex[key] = tex;
            return tex;
        }

        // Converts a glTF metallic-roughness image (G = roughness, B = metallic) to Standard's layout
        // (R = metallic, A = smoothness = 1 - roughness). Linear data, cached per image.
        static Texture2D MetalGloss(Ctx c, Dictionary<string, object> info)
        {
            if (info == null) return null;
            int ti = I(info, "index", -1);
            if (ti < 0) return null;
            int ii = I(L(c.J, "textures")[ti], "source", -1);
            if (ii < 0) return null;
            int key = ii + 2000000;
            Texture2D tex;
            if (c.Tex.TryGetValue(key, out tex)) return tex;
            var im = L(c.J, "images")[ii];
            var bv = L(c.J, "bufferViews")[I(im, "bufferView", 0)];
            var data = new byte[I(bv, "byteLength", 0)];
            Buffer.BlockCopy(c.Bin, I(bv, "byteOffset", 0), data, 0, data.Length);
            var src = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
            ImageConversion.LoadImage(src, data, false);
            var px = src.GetPixels32();
            for (int i = 0; i < px.Length; i++)
            {
                var p = px[i];
                px[i] = new Color32(p.b, 0, 0, (byte)(255 - p.g));
            }
            tex = new Texture2D(src.width, src.height, TextureFormat.RGBA32, true, true) { name = (S(im, "name") ?? (c.Name + "_mr" + ii)) + "_mg" };
            tex.SetPixels32(px);
            UnityEngine.Object.Destroy(src);
            tex.wrapMode = TextureWrapMode.Repeat;
            tex.filterMode = FilterMode.Trilinear;
            tex.anisoLevel = 4;
            tex.Apply(true, true);
            c.Tex[key] = tex;
            return tex;
        }

        static Material Material(Ctx c, int mi)
        {
            Material mat;
            if (c.Mat.TryGetValue(mi, out mat)) return mat;
            var g = L(c.J, "materials")[mi];
            mat = new Material(Shader.Find("Standard")) { name = S(g, "name") ?? (c.Name + "_mat" + mi) };
            var pbr = O(g, "pbrMetallicRoughness");
            var bc = Fs(pbr, "baseColorFactor", new[] { 1f, 1f, 1f, 1f });
            var col = new Color(bc[0], bc[1], bc[2], 1f).gamma; col.a = bc[3];
            mat.color = col;
            mat.SetFloat("_Metallic", F(pbr, "metallicFactor", 1f));
            mat.SetFloat("_Glossiness", 1f - F(pbr, "roughnessFactor", 1f));
            var bt = Texture(c, O(pbr, "baseColorTexture"));
            if (bt != null) mat.mainTexture = bt;

            // glTF metallicRoughnessTexture (G roughness, B metallic) -> Standard's metallic (R) + smoothness (A) map.
            var mg = MetalGloss(c, O(pbr, "metallicRoughnessTexture"));
            if (mg != null)
            {
                mat.SetTexture("_MetallicGlossMap", mg);
                mat.EnableKeyword("_METALLICGLOSSMAP");
                mat.SetFloat("_GlossMapScale", 1f);
                mat.SetFloat("_SmoothnessTextureChannel", 0f);   // smoothness from the metallic map's alpha, not the albedo's
            }

            // glTF alphaMode: MASK = cutout (alpha test at alphaCutoff), BLEND = fade; OPAQUE (default) leaves the Standard defaults.
            // Standard shader mode switches (the same keywords/values the Standard inspector sets).
            string am = S(g, "alphaMode");
            if (am == "MASK")
            {
                mat.SetFloat("_Mode", 1f);
                mat.SetOverrideTag("RenderType", "TransparentCutout");
                mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.One);
                mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.Zero);
                mat.SetInt("_ZWrite", 1);
                mat.SetFloat("_Cutoff", F(g, "alphaCutoff", 0.5f));
                mat.EnableKeyword("_ALPHATEST_ON"); mat.DisableKeyword("_ALPHABLEND_ON"); mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
                mat.renderQueue = 2450;
            }
            else if (am == "BLEND")
            {
                mat.SetFloat("_Mode", 2f);
                mat.SetOverrideTag("RenderType", "Transparent");
                mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                mat.SetInt("_ZWrite", 0);
                mat.DisableKeyword("_ALPHATEST_ON"); mat.EnableKeyword("_ALPHABLEND_ON"); mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
                mat.renderQueue = 3000;
            }

            // Normal map (OpenGL green-up, as glTF defines): linear data, tangents are recalculated on the mesh.
            var nInfo = O(g, "normalTexture");
            var nt = Texture(c, nInfo, true);
            if (nt != null)
            {
                mat.SetTexture("_BumpMap", nt);
                mat.SetFloat("_BumpScale", F(nInfo, "scale", 1f));
                mat.EnableKeyword("_NORMALMAP");
            }
            var e = Fs(g, "emissiveFactor", new[] { 0f, 0f, 0f });
            var st = O(O(g, "extensions"), "KHR_materials_emissive_strength");
            float k = st != null ? F(st, "emissiveStrength", 1f) : 1f;
            if (Mathf.Max(e[0], Mathf.Max(e[1], e[2])) > 0f)
            {
                mat.SetColor("_EmissionColor", new Color(e[0] * k, e[1] * k, e[2] * k).gamma);
                var et = Texture(c, O(g, "emissiveTexture"));
                if (et != null) mat.SetTexture("_EmissionMap", et);
                mat.EnableKeyword("_EMISSION");
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            }
            c.Mat[mi] = mat;
            return mat;
        }
    }
}
