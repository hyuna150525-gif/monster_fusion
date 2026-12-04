using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace MonsterFusion.EditorTools
{
    /// <summary>
    /// Turns the downloaded Poly Haven texture sets (name_diff / name_nor_gl / name_arm|rough [/ name_alpha])
    /// into URP Lit materials and remaps the FBX materials of the same name onto them.
    /// </summary>
    public static class MaterialBuilder
    {
        const string TexRoot = "Assets/MonsterFusion/Textures";
        const string GenDir = "Assets/MonsterFusion/Textures/_gen";
        const string MatDir = "Assets/MonsterFusion/Materials";
        static readonly string[] Models = { "Assets/MonsterFusion/Models/Lab.fbx", "Assets/MonsterFusion/Models/Vegetation.fbx" };

        class TexSet { public string diff, nor, arm, rough, alpha; }

        static readonly string[] Foliage = { "leaves", "fern", "grass", "moss_01", "nettle" };
        static bool IsFoliage(string n) => Foliage.Any(f => n.Contains(f));

        [MenuItem("Monster Fusion/1. Build Materials")]
        public static void BuildAll()
        {
            Directory.CreateDirectory(GenDir); Directory.CreateDirectory(MatDir);
            var sets = FindSets();
            var mats = new Dictionary<string, Material>();
            try
            {
                int i = 0;
                foreach (var kv in sets)
                {
                    EditorUtility.DisplayProgressBar("Monster Fusion", "재질 생성: " + kv.Key, i++ / (float)sets.Count);
                    mats[kv.Key] = BuildPbr(kv.Key, kv.Value);
                }
                foreach (var kv in LabMaterials(sets)) mats[kv.Key] = kv.Value;
            }
            finally { EditorUtility.ClearProgressBar(); }
            AssetDatabase.SaveAssets();
            foreach (var m in Models) Remap(m, mats);
            Debug.Log($"[MonsterFusion] {mats.Count} materials built and remapped.");
        }

        // ───────────────────────── texture sets ─────────────────────────
        static Dictionary<string, TexSet> FindSets()
        {
            var sets = new Dictionary<string, TexSet>();
            foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { TexRoot }))
            {
                var p = AssetDatabase.GUIDToAssetPath(guid);
                if (p.StartsWith(GenDir)) continue;
                var f = Path.GetFileNameWithoutExtension(p); // e.g. rock_moss_set_01_nor_gl_2k
                string[] keys = { "_diff_", "_nor_gl_", "_arm_", "_rough_", "_alpha_" };
                foreach (var k in keys)
                {
                    int at = f.LastIndexOf(k);
                    if (at < 0) continue;
                    var name = f.Substring(0, at);
                    if (!sets.TryGetValue(name, out var s)) sets[name] = s = new TexSet();
                    switch (k)
                    {
                        case "_diff_": s.diff = p; break;
                        case "_nor_gl_": s.nor = p; break;
                        case "_arm_": s.arm = p; break;
                        case "_rough_": s.rough = p; break;
                        case "_alpha_": s.alpha = p; break;
                    }
                    break;
                }
            }
            return sets.Where(kv => kv.Value.diff != null).ToDictionary(kv => kv.Key, kv => kv.Value);
        }

        static Texture2D ReadRaw(string assetPath)
        {
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
            t.LoadImage(File.ReadAllBytes(assetPath));
            return t;
        }

        static void SetImporter(string path, bool normal, bool linear, bool alpha = false, int maxSize = 2048)
        {
            var ti = (TextureImporter)AssetImporter.GetAtPath(path);
            if (ti == null) return;
            bool dirty = false;
            var type = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            if (ti.textureType != type) { ti.textureType = type; dirty = true; }
            if (!normal && ti.sRGBTexture == linear) { ti.sRGBTexture = !linear; dirty = true; }
            if (ti.alphaIsTransparency != alpha) { ti.alphaIsTransparency = alpha; dirty = true; }
            if (ti.maxTextureSize != maxSize) { ti.maxTextureSize = maxSize; dirty = true; }
            if (ti.mipmapEnabled == false) { ti.mipmapEnabled = true; dirty = true; }
            if (ti.anisoLevel < 4) { ti.anisoLevel = 4; dirty = true; }
            if (alpha && !ti.mipMapsPreserveCoverage) { ti.mipMapsPreserveCoverage = true; ti.alphaTestReferenceValue = .5f; dirty = true; }
            if (dirty) ti.SaveAndReimport();
        }

        /// <summary>R = metallic, G = occlusion, A = smoothness (works for URP _MetallicGlossMap and _OcclusionMap).</summary>
        static string MakeMask(string name, TexSet s)
        {
            var outPath = $"{GenDir}/{name}_mask.png";
            if (File.Exists(outPath)) return outPath;
            var src = ReadRaw(s.arm ?? s.rough);
            var px = src.GetPixels32();
            for (int i = 0; i < px.Length; i++)
            {
                var c = px[i];
                if (s.arm != null) px[i] = new Color32(c.b, c.r, 0, (byte)(255 - c.g));
                else px[i] = new Color32(0, 255, 0, (byte)(255 - c.r));
            }
            var o = new Texture2D(src.width, src.height, TextureFormat.RGBA32, false, true);
            o.SetPixels32(px); File.WriteAllBytes(outPath, o.EncodeToPNG());
            Object.DestroyImmediate(src); Object.DestroyImmediate(o);
            AssetDatabase.ImportAsset(outPath);
            return outPath;
        }

        static string MakeAlbedoAlpha(string name, TexSet s)
        {
            var outPath = $"{GenDir}/{name}_albedo.png";
            if (File.Exists(outPath)) return outPath;
            var d = ReadRaw(s.diff); var a = ReadRaw(s.alpha);
            if (a.width != d.width) { var tmp = Resize(a, d.width, d.height); Object.DestroyImmediate(a); a = tmp; }
            var dp = d.GetPixels32(); var ap = a.GetPixels32();
            for (int i = 0; i < dp.Length; i++) dp[i].a = ap[i].r;
            var o = new Texture2D(d.width, d.height, TextureFormat.RGBA32, false);
            o.SetPixels32(dp); File.WriteAllBytes(outPath, o.EncodeToPNG());
            Object.DestroyImmediate(d); Object.DestroyImmediate(a); Object.DestroyImmediate(o);
            AssetDatabase.ImportAsset(outPath);
            return outPath;
        }

        static Texture2D Resize(Texture2D src, int w, int h)
        {
            var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            Graphics.Blit(src, rt);
            var prev = RenderTexture.active; RenderTexture.active = rt;
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false, true); t.ReadPixels(new Rect(0, 0, w, h), 0, 0); t.Apply();
            RenderTexture.active = prev; RenderTexture.ReleaseTemporary(rt);
            return t;
        }

        static Material NewLit(string name)
        {
            var path = $"{MatDir}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            if (m == null) { m = new Material(lit); AssetDatabase.CreateAsset(m, path); }
            else if (m.shader != lit) m.shader = lit;
            m.enableInstancing = true;
            return m;
        }

        static Material BuildPbr(string name, TexSet s)
        {
            bool foliage = IsFoliage(name) && s.alpha != null;
            string albedo = foliage ? MakeAlbedoAlpha(name, s) : s.diff;
            SetImporter(albedo, false, false, foliage);
            if (s.nor != null) SetImporter(s.nor, true, true);
            string mask = (s.arm != null || s.rough != null) ? MakeMask(name, s) : null;
            if (mask != null) SetImporter(mask, false, true);

            var m = NewLit(name);
            m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(albedo));
            m.SetColor("_BaseColor", Color.white);
            if (s.nor != null) { m.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(s.nor)); m.SetFloat("_BumpScale", 1f); m.EnableKeyword("_NORMALMAP"); }
            if (mask != null)
            {
                var mt = AssetDatabase.LoadAssetAtPath<Texture2D>(mask);
                m.SetTexture("_MetallicGlossMap", mt); m.EnableKeyword("_METALLICSPECGLOSSMAP");
                m.SetTexture("_OcclusionMap", mt); m.EnableKeyword("_OCCLUSIONMAP");
                m.SetFloat("_Smoothness", 1f); m.SetFloat("_OcclusionStrength", 1f);
            }
            if (foliage)
            {
                m.SetFloat("_AlphaClip", 1); m.SetFloat("_Cutoff", .45f); m.EnableKeyword("_ALPHATEST_ON");
                m.SetFloat("_Cull", 0); m.doubleSidedGI = true;
                m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
                m.SetOverrideTag("RenderType", "TransparentCutout");
            }
            EditorUtility.SetDirty(m);
            return m;
        }

        // ───────────────────────── materials authored in Blender (MF_*) ─────────────────────────
        static Dictionary<string, Material> LabMaterials(Dictionary<string, TexSet> sets)
        {
            var r = new Dictionary<string, Material>();
            Material FromSet(string mf, string set, Color tint, float tile = 1, float metalOverride = -1, float smoothMul = 1)
            {
                var src = AssetDatabase.LoadAssetAtPath<Material>($"{MatDir}/{set}.mat");
                var m = NewLit(mf);
                if (src) m.CopyPropertiesFromMaterial(src);
                m.SetColor("_BaseColor", tint);
                m.SetTextureScale("_BaseMap", Vector2.one * tile);
                if (metalOverride >= 0) { m.SetTexture("_MetallicGlossMap", null); m.DisableKeyword("_METALLICSPECGLOSSMAP"); m.SetFloat("_Metallic", metalOverride); m.SetFloat("_Smoothness", .45f * smoothMul); }
                else m.SetFloat("_Smoothness", smoothMul);
                EditorUtility.SetDirty(m); r[mf] = m; return m;
            }
            Material Plain(string mf, Color c, float metal, float smooth)
            {
                var m = NewLit(mf); m.SetColor("_BaseColor", c); m.SetFloat("_Metallic", metal); m.SetFloat("_Smoothness", smooth);
                m.SetTexture("_BaseMap", null); m.SetTexture("_BumpMap", null); m.SetTexture("_MetallicGlossMap", null);
                EditorUtility.SetDirty(m); r[mf] = m; return m;
            }
            Material Emissive(string mf, Color c, float intensity)
            {
                var m = Plain(mf, c * .2f, 0, .6f);
                m.SetColor("_EmissionColor", c * intensity); m.EnableKeyword("_EMISSION");
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                return m;
            }
            Material Transparent(string mf, Color c, float smooth, Color emit)
            {
                var m = Plain(mf, c, 0, smooth);
                m.SetFloat("_Surface", 1); m.SetFloat("_Blend", 0);
                m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                m.SetFloat("_ZWrite", 0); m.SetFloat("_Cull", 2);
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
                m.SetOverrideTag("RenderType", "Transparent");
                if (emit.maxColorComponent > 0) { m.SetColor("_EmissionColor", emit); m.EnableKeyword("_EMISSION"); }
                return m;
            }

            FromSet("MF_LabFloor", "hangar_concrete_floor", new Color(.75f, .75f, .73f));
            FromSet("MF_LabWall", "concrete", new Color(.62f, .63f, .63f));
            FromSet("MF_LabCeiling", "metal_plate", new Color(.35f, .36f, .37f));
            FromSet("MF_BioWall", "concrete_moss", new Color(.7f, .72f, .68f));
            FromSet("MF_TankMetal", "metal_plate", new Color(.75f, .77f, .78f), 1);
            FromSet("MF_PanelMetal", "metal_plate", new Color(.42f, .45f, .46f), 1);
            FromSet("MF_DarkMetal", "metal_plate_02", new Color(.22f, .23f, .24f), 1);
            FromSet("MF_PipeMetal", "rusty_metal_02", new Color(.75f, .72f, .68f), 1);
            FromSet("MF_RackOrange", "rusty_metal_02", new Color(1f, .45f, .12f), 1);
            FromSet("MF_CrateWood", "brown_planks_04", Color.white, 1);
            FromSet("MF_Cardboard", "brown_planks_04", new Color(.9f, .75f, .55f), 1);
            FromSet("MF_DrumPaint", "rusty_metal_02", new Color(.25f, .38f, .6f), 1);
            FromSet("MF_DrumYellow", "rusty_metal_02", new Color(1f, .78f, .2f), 1);
            Plain("MF_Rubber", new Color(.03f, .03f, .03f), 0, .25f);
            r["MF_Hazard"] = HazardMaterial();

            Transparent("MF_Glass", new Color(.75f, .9f, .92f, .12f), .97f, Color.black);
            Transparent("MF_Liquid", new Color(.12f, .55f, .48f, .38f), .9f, new Color(.05f, .35f, .28f));
            Transparent("MF_LiquidDim", new Color(.12f, .35f, .3f, .5f), .9f, new Color(.03f, .18f, .14f));
            Transparent("MF_Water", new Color(.03f, .06f, .05f, .82f), .96f, Color.black);

            Emissive("MF_EmitCyan", new Color(.25f, 1f, .85f), 3f);
            Emissive("MF_EmitRed", new Color(1f, .15f, .05f), 4f);
            Emissive("MF_EmitAmber", new Color(1f, .6f, .12f), 3f);
            Emissive("MF_LampWarm", new Color(1f, .8f, .58f), 6f);
            Emissive("MF_LampCold", new Color(.78f, .92f, 1f), 6f);
            Emissive("MF_SunPanel", new Color(1f, .9f, .75f), 8f);
            foreach (var s in new[] { "MF_Screen1", "MF_Screen2", "MF_Screen3", "MF_Screen4", "MF_Screen5", "MF_ScreenOrder", "MF_ScreenArchive" })
                Emissive(s, new Color(.02f, .09f, .085f), 1f);
            Emissive("MF_ScreenRelease", new Color(.1f, .045f, .02f), 1f);

            // biodome ground
            var gpath = $"{MatDir}/MF_Ground.mat";
            var g = AssetDatabase.LoadAssetAtPath<Material>(gpath);
            var gs = Shader.Find("MonsterFusion/GroundBlend");
            if (g == null) { g = new Material(gs); AssetDatabase.CreateAsset(g, gpath); } else g.shader = gs;
            void Layer(string suffix, string set)
            {
                if (!sets.TryGetValue(set, out var s)) return;
                g.SetTexture("_Base" + suffix, AssetDatabase.LoadAssetAtPath<Texture2D>(s.diff));
                if (s.nor != null) g.SetTexture("_Norm" + suffix, AssetDatabase.LoadAssetAtPath<Texture2D>(s.nor));
                g.SetTexture("_Mask" + suffix, AssetDatabase.LoadAssetAtPath<Texture2D>($"{GenDir}/{set}_mask.png"));
            }
            Layer("A", "forest_ground_04"); Layer("B", "forrest_ground_01"); Layer("C", "brown_mud_leaves_01");
            EditorUtility.SetDirty(g); r["MF_Ground"] = g;
            return r;
        }

        static Material HazardMaterial()
        {
            var path = $"{GenDir}/hazard_stripes.png";
            if (!File.Exists(path))
            {
                int n = 256; var t = new Texture2D(n, n, TextureFormat.RGBA32, false);
                for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++)
                    {
                        float s = Mathf.Repeat((x + y) / (float)n * 4f, 1f);
                        float grime = Mathf.PerlinNoise(x * .05f, y * .05f) * .25f + Mathf.PerlinNoise(x * .3f, y * .3f) * .1f;
                        Color c = s < .5f ? new Color(.85f, .62f, .08f) : new Color(.06f, .06f, .06f);
                        t.SetPixel(x, y, Color.Lerp(c, new Color(.2f, .17f, .12f), grime));
                    }
                File.WriteAllBytes(path, t.EncodeToPNG()); Object.DestroyImmediate(t);
                AssetDatabase.ImportAsset(path);
            }
            var m = NewLit("MF_Hazard");
            m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(path));
            m.SetColor("_BaseColor", Color.white); m.SetFloat("_Smoothness", .3f); m.SetFloat("_Metallic", .3f);
            EditorUtility.SetDirty(m);
            return m;
        }

        // ───────────────────────── FBX remap ─────────────────────────
        static void Remap(string modelPath, Dictionary<string, Material> mats)
        {
            var imp = AssetImporter.GetAtPath(modelPath) as ModelImporter;
            if (imp == null) { Debug.LogWarning("[MonsterFusion] model missing: " + modelPath); return; }
            imp.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            imp.materialLocation = ModelImporterMaterialLocation.InPrefab;
            imp.importCameras = false; imp.importLights = false;
            imp.isReadable = modelPath.EndsWith("Vegetation.fbx");
            int n = 0; var missing = new List<string>();
            foreach (var o in AssetDatabase.LoadAllAssetsAtPath(modelPath))
            {
                if (!(o is Material em)) continue;
                var key = em.name;
                if (!mats.TryGetValue(key, out var m))
                {
                    // Blender may suffix duplicates (".001")
                    var dot = key.LastIndexOf('.'); if (dot > 0) mats.TryGetValue(key.Substring(0, dot), out m);
                }
                if (m) { imp.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), key), m); n++; }
                else missing.Add(key);
            }
            imp.SaveAndReimport();
            Debug.Log($"[MonsterFusion] {Path.GetFileName(modelPath)}: remapped {n} materials" + (missing.Count > 0 ? "; no match for: " + string.Join(", ", missing) : ""));
        }
    }
}
