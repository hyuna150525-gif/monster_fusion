using System.Collections.Generic;
using UnityEngine;

namespace MonsterFusion
{
    /// <summary>Flooded areas of the ruined city (registered by the water surfaces). At runtime the surface gets
    /// its own material instance: visible from both sides, a little lighter and with drifting ripples, so water
    /// reads clearly even with a monster swimming through it.</summary>
    public class Water : MonoBehaviour
    {
        public float radius = 20f;
        static readonly List<Water> all = new List<Water>();
        Material inst; Vector2 o1;

        void OnEnable() => all.Add(this);
        void OnDisable() => all.Remove(this);

        void Start()
        {
            var mr = GetComponent<MeshRenderer>();
            if (!mr || !Application.isPlaying) return;
            inst = new Material(mr.sharedMaterial);
            inst.SetFloat("_Cull", 0);                                         // seen from below too
            inst.SetColor("_BaseColor", new Color(.07f, .19f, .21f, .78f));
            inst.SetFloat("_Smoothness", .93f);
            inst.SetTexture("_BumpMap", WaveNormal()); inst.EnableKeyword("_NORMALMAP");
            // ~9 m per wave tile whatever the mesh's UV layout
            float metersPerUv = radius;
            var mf = GetComponent<MeshFilter>();
            if (mf && mf.sharedMesh)
            {
                var uvs = mf.sharedMesh.uv; float umax = 0; foreach (var u in uvs) umax = Mathf.Max(umax, u.x);
                if (umax > 0) metersPerUv = mf.sharedMesh.bounds.size.x * transform.lossyScale.x / umax;
            }
            // URP Lit tiles every map with _BaseMap_ST
            inst.SetTextureScale("_BaseMap", Vector2.one * Mathf.Max(.2f, metersPerUv / 9f));
            if (inst.HasProperty("_BumpScale")) inst.SetFloat("_BumpScale", .35f);
            inst.SetFloat("_Smoothness", .88f);
            mr.sharedMaterial = inst;
        }

        static Texture2D waveTex;
        /// <summary>Tileable wave normal map: a sum of sine swells in several directions (integer frequencies tile).</summary>
        static Texture2D WaveNormal()
        {
            if (waveTex) return waveTex;
            const int N = 256;
            var h = new float[N, N];
            var rnd = new System.Random(4);
            // many small swells in scattered directions (amplitude ~ 1/frequency) so no single stripe dominates
            var waves = new (int fx, int fy, float a, float ph)[32];
            for (int k = 0; k < waves.Length; k++)
            {
                int fx = rnd.Next(-14, 15), fy = rnd.Next(-14, 15);
                if (fx * fx + fy * fy < 9) fy += 5;
                waves[k] = (fx, fy, 1f / Mathf.Sqrt(fx * fx + fy * fy), (float)rnd.NextDouble() * 6.28f);
            }
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float v = 0;
                    foreach (var w in waves) v += w.a * Mathf.Sin((w.fx * x + w.fy * y) * 2 * Mathf.PI / N + w.ph);
                    h[x, y] = v;
                }
            waveTex = new Texture2D(N, N, TextureFormat.RGBA32, true, true) { wrapMode = TextureWrapMode.Repeat };
            var px = new Color[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float dx = h[(x + 1) % N, y] - h[(x - 1 + N) % N, y], dy = h[x, (y + 1) % N] - h[x, (y - 1 + N) % N];
                    var n = new Vector3(-dx * 2.2f, -dy * 2.2f, 1f).normalized;
                    px[y * N + x] = new Color(n.x * .5f + .5f, n.y * .5f + .5f, n.z * .5f + .5f, 1);
                }
            waveTex.SetPixels(px); waveTex.Apply(true);
            return waveTex;
        }

        void Update()
        {
            if (!inst) return;
            o1 += new Vector2(.012f, .007f) * Time.deltaTime;                 // slow drifting ripples
            inst.SetTextureOffset("_BaseMap", o1 + new Vector2(Mathf.Sin(Time.time * .3f) * .01f, 0));
        }

        void OnDestroy() { if (inst) Destroy(inst); }

        public float SurfaceY => transform.position.y;

        public static bool At(Vector3 p)
        {
            foreach (var w in all)
            {
                var d = p - w.transform.position; float y = d.y; d.y = 0;
                if (d.magnitude < w.radius && y < .4f) return true;
            }
            return false;
        }

        /// <summary>Water surface height above/below the point p (horizontal test only).</summary>
        public static bool SurfaceAt(Vector3 p, out float y)
        {
            y = float.MinValue; bool any = false;
            foreach (var w in all)
            {
                var d = p - w.transform.position; d.y = 0;
                if (d.magnitude < w.radius * 1.08f && w.SurfaceY > y) { y = w.SurfaceY; any = true; }
            }
            return any;
        }

        /// <summary>A whole-arena sea (the leviathan floods the city).</summary>
        public static Water Flood(float y, float radius, Material like)
        {
            var go = new GameObject("FloodSea", typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.position = new Vector3(0, y, 0);
            var m = new Mesh();
            const int n = 40; float s = radius * 2.2f;
            var v = new Vector3[(n + 1) * (n + 1)]; var uv = new Vector2[v.Length]; var t = new int[n * n * 6];
            for (int j = 0, k = 0; j <= n; j++)
                for (int i = 0; i <= n; i++, k++)
                {
                    v[k] = new Vector3((i / (float)n - .5f) * s, 0, (j / (float)n - .5f) * s);
                    uv[k] = new Vector2(i / (float)n, j / (float)n);             // 0..1 like the crater quads
                }
            for (int j = 0, q = 0; j < n; j++)
                for (int i = 0; i < n; i++)
                {
                    int a = j * (n + 1) + i;
                    t[q++] = a; t[q++] = a + n + 1; t[q++] = a + 1; t[q++] = a + 1; t[q++] = a + n + 1; t[q++] = a + n + 2;
                }
            m.vertices = v; m.uv = uv; m.triangles = t; m.RecalculateNormals(); m.RecalculateTangents(); m.RecalculateBounds();
            go.GetComponent<MeshFilter>().sharedMesh = m;
            var mr = go.GetComponent<MeshRenderer>(); mr.sharedMaterial = like; mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var w = go.AddComponent<Water>(); w.radius = radius;
            return w;
        }
    }

    /// <summary>Expanding ring on the water surface (wakes, splashes).</summary>
    public class Ripple : MonoBehaviour
    {
        static Material mat; static Mesh quad;
        float t, life, size; Material inst;

        public static void At(Vector3 p, float size, float life = 1.4f)
        {
            if (!mat)
            {
                mat = new Material(Fx.FindShader("Universal Render Pipeline/Unlit"));
                mat.SetFloat("_Surface", 1); mat.SetFloat("_Blend", 0); mat.SetOverrideTag("RenderType", "Transparent"); mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha); mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                mat.SetFloat("_ZWrite", 0); mat.SetFloat("_Cull", 0); mat.renderQueue = 3010;
                var tex = new Texture2D(128, 128, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                for (int y = 0; y < 128; y++)
                    for (int x = 0; x < 128; x++)
                    {
                        float r = new Vector2(x - 63.5f, y - 63.5f).magnitude / 63.5f;
                        float a = Mathf.Exp(-Mathf.Pow((r - .85f) / .07f, 2)) + .35f * Mathf.Exp(-Mathf.Pow((r - .62f) / .05f, 2));
                        tex.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01(a) * (r < 1 ? 1 : 0)));
                    }
                tex.Apply();
                mat.SetTexture("_BaseMap", tex);
                quad = new Mesh
                {
                    vertices = new[] { new Vector3(-1, 0, -1), new Vector3(1, 0, -1), new Vector3(1, 0, 1), new Vector3(-1, 0, 1) },
                    uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) },
                    triangles = new[] { 0, 2, 1, 0, 3, 2 }
                };
            }
            var go = new GameObject("Ripple");
            go.transform.position = p + Vector3.up * .03f;
            go.AddComponent<MeshFilter>().sharedMesh = quad;
            var mr = go.AddComponent<MeshRenderer>(); mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var r2 = go.AddComponent<Ripple>(); r2.life = life; r2.size = size; r2.inst = new Material(mat); mr.sharedMaterial = r2.inst;
            go.transform.localScale = Vector3.one * size * .3f;
        }

        void Update()
        {
            t += Time.deltaTime;
            float k = t / life;
            transform.localScale = Vector3.one * size * Mathf.Lerp(.3f, 1f, 1 - (1 - k) * (1 - k));
            inst.SetColor("_BaseColor", new Color(.85f, .95f, 1f, .55f * (1 - k)));
            if (t > life) { Destroy(inst); Destroy(gameObject); }
        }
    }
}
