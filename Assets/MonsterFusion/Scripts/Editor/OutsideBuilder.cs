using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace MonsterFusion.EditorTools
{
    /// <summary>
    /// Builds Assets/MonsterFusion/Scenes/Outside.unity — the ruined city outside the lab where monsters fight the
    /// invader bosses. Buildings come from City.fbx (Blender); vegetation, rocks and trees are the same props as the
    /// biodome (cloned from Lab.fbx and Vegetation.fbx). Rerunnable.
    /// </summary>
    public static class OutsideBuilder
    {
        const string ScenePath = "Assets/MonsterFusion/Scenes/Outside.unity";
        const string CityFbx = "Assets/MonsterFusion/Models/City.fbx";
        const string MatDir = "Assets/MonsterFusion/Materials/City";
        const string TexDir = "Assets/MonsterFusion/Textures/City";
        const int TerrainLayer = 6;
        static readonly (Vector2 c, float r)[] Lakes = { (new Vector2(-46, -34), 20f), (new Vector2(44, 30), 13f) };
        const float WaterY = -.7f;
        static bool InLake(Vector3 p, float pad) { foreach (var (c, r) in Lakes) if (new Vector2(p.x - c.x, p.z - c.y).magnitude < r + pad) return true; return false; }

        [MenuItem("Monster Fusion/4. Build Outside (Ruined City)")]
        public static void Build()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var mats = CityMaterials();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var rng = new System.Random(42);

            // ── ground: gently uneven, same soil material as the biodome ──
            var ground = new GameObject("Ground", typeof(MeshFilter), typeof(MeshRenderer), typeof(MeshCollider));
            ground.layer = TerrainLayer;
            var gm = GroundMesh(280f, 96);
            ground.GetComponent<MeshFilter>().sharedMesh = gm; ground.GetComponent<MeshCollider>().sharedMesh = gm;
            ground.GetComponent<MeshRenderer>().sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/MonsterFusion/Materials/MF_Ground.mat");
            // cracked roads crossing the plaza
            foreach (var (pos, size) in new[] { (new Vector3(0, .03f, 0), new Vector2(16, 280)), (new Vector3(0, .035f, 0), new Vector2(280, 14)) })
            {
                var road = new GameObject("Road", typeof(MeshFilter), typeof(MeshRenderer));
                road.transform.position = pos;
                road.GetComponent<MeshFilter>().sharedMesh = Quad(size.x, size.y, 6f);
                road.GetComponent<MeshRenderer>().sharedMaterial = mats["City_Asphalt"];
            }

            // ── ruined buildings around a central plaza (arena radius ~38 m) ──
            var city = AssetDatabase.LoadAllAssetsAtPath(CityFbx).OfType<GameObject>().FirstOrDefault(g => g.transform.parent == null);
            var pieces = new Dictionary<string, GameObject>();
            if (city) foreach (Transform c in city.transform) pieces[c.name] = c.gameObject;
            var cityRoot = new GameObject("City").transform;
            GameObject Place(string name, Vector3 p, float yaw, float scale = 1f)
            {
                if (!pieces.TryGetValue(name, out var src) || InLake(p, 12)) return null;
                var go = Object.Instantiate(src, cityRoot);
                go.name = name;
                p.y = Height(p.x, p.z) - .3f;
                go.transform.SetPositionAndRotation(p, Quaternion.Euler(0, yaw, 0) * src.transform.localRotation);   // keep the FBX axis rotation
                go.transform.localScale = src.transform.localScale * scale;
                foreach (var mf in go.GetComponentsInChildren<MeshFilter>()) mf.gameObject.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh;
                foreach (var r in go.GetComponentsInChildren<MeshRenderer>())
                    r.sharedMaterials = r.sharedMaterials.Select(m => m && mats.TryGetValue(m.name.Replace(" (Instance)", ""), out var cm) ? cm : m).ToArray();
                GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic);
                return go;
            }
            string[] towers = { "tower_a", "tower_b", "tower_c", "tower_d", "tower_e" };
            for (int i = 0; i < 18; i++)
            {
                float a = i / 18f * Mathf.PI * 2 + (float)rng.NextDouble() * .2f;
                float r = 62 + (float)rng.NextDouble() * 50;
                var p = new Vector3(Mathf.Cos(a) * r, 0, Mathf.Sin(a) * r);
                if (Mathf.Abs(p.x) < 14 || Mathf.Abs(p.z) < 14) p += new Vector3(Mathf.Sign(p.x) * 14, 0, Mathf.Sign(p.z) * 14);   // keep the roads open
                Place(towers[rng.Next(towers.Length)], p, rng.Next(4) * 90 + (float)rng.NextDouble() * 8 - 4, .9f + (float)rng.NextDouble() * .3f);
            }
            Place("overpass", new Vector3(0, 0, 70), 90);
            for (int i = 0; i < 9; i++)
            {
                float a = (float)rng.NextDouble() * Mathf.PI * 2, r = 36 + (float)rng.NextDouble() * 40;
                Place(rng.Next(2) == 0 ? "rubble_a" : "rubble_b", new Vector3(Mathf.Cos(a) * r, 0, Mathf.Sin(a) * r), (float)rng.NextDouble() * 360);
            }
            for (int i = 0; i < 16; i++)
            {
                float z = -120 + i * 16;
                if (Mathf.Abs(z) < 40) continue;
                Place("lamppost", new Vector3(i % 2 == 0 ? 9.5f : -9.5f, 0, z), i % 2 == 0 ? 180 : 0);
                if (rng.Next(3) == 0) Place("barrier", new Vector3((float)rng.NextDouble() * 10 - 5, 0, z + 5), (float)rng.NextDouble() * 60 - 30);
            }

            // ── vegetation and rocks: the same props as the biodome, reclaiming the ruins ──
            var lab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/MonsterFusion/Models/Lab.fbx");
            var props = new Dictionary<string, List<GameObject>>();
            foreach (var mf in lab.GetComponentsInChildren<MeshFilter>(true))
            {
                string n = mf.name.ToLowerInvariant();
                string key = n.StartsWith("island_tree") || n.StartsWith("tree") ? "tree" : n.StartsWith("dead") ? "dead" : n.StartsWith("boulder") ? "boulder" :
                             n.StartsWith("rock") ? "rock" : n.StartsWith("fern") ? "fern" : n.StartsWith("moss") ? "moss" : n.StartsWith("nettle") ? "nettle" :
                             n.StartsWith("root") ? "root" : n.StartsWith("tree_stump") ? "dead" : null;
                if (key == null) continue;
                if (!props.TryGetValue(key, out var l)) props[key] = l = new List<GameObject>();
                l.Add(mf.gameObject);
            }
            var veg = new GameObject("Vegetation").transform;
            void Scatter(string key, int count, float rMin, float rMax, float sMin, float sMax, bool collider)
            {
                if (!props.TryGetValue(key, out var list) || list.Count == 0) return;
                for (int i = 0; i < count; i++)
                {
                    float a = (float)rng.NextDouble() * Mathf.PI * 2, r = Mathf.Lerp(rMin, rMax, Mathf.Sqrt((float)rng.NextDouble()));
                    var p = new Vector3(Mathf.Cos(a) * r, 0, Mathf.Sin(a) * r);
                    if ((Mathf.Abs(p.x) < 8.5f || Mathf.Abs(p.z) < 7.5f) && key != "moss" && key != "fern") continue;     // roads stay mostly clear
                    if (InLake(p, key == "fern" || key == "moss" ? -2 : 1)) continue;
                    p.y = Height(p.x, p.z) - .05f;
                    var src = list[rng.Next(list.Count)];
                    var go = new GameObject(src.name, typeof(MeshFilter), typeof(MeshRenderer));
                    go.transform.SetParent(veg);
                    go.GetComponent<MeshFilter>().sharedMesh = src.GetComponent<MeshFilter>().sharedMesh;
                    go.GetComponent<MeshRenderer>().sharedMaterials = src.GetComponent<MeshRenderer>().sharedMaterials;
                    go.transform.SetPositionAndRotation(p, Quaternion.Euler(0, (float)rng.NextDouble() * 360, 0) * src.transform.rotation);
                    go.transform.localScale = src.transform.lossyScale * Mathf.Lerp(sMin, sMax, (float)rng.NextDouble());
                    if (collider) go.AddComponent<MeshCollider>().sharedMesh = go.GetComponent<MeshFilter>().sharedMesh;
                    GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
                }
            }
            Scatter("tree", 34, 40, 135, .9f, 1.6f, true);
            Scatter("dead", 22, 30, 130, .9f, 1.5f, true);
            Scatter("boulder", 26, 36, 130, .8f, 1.8f, true);
            Scatter("rock", 70, 20, 135, .7f, 1.6f, true);
            Scatter("root", 10, 40, 120, 1f, 1.5f, false);
            Scatter("fern", 260, 14, 135, .8f, 1.5f, false);
            Scatter("nettle", 180, 18, 135, .8f, 1.4f, false);
            Scatter("moss", 160, 10, 135, .9f, 1.8f, false);
            var area = new GameObject("GrassArea").transform; area.localScale = new Vector3(130, 1, 130);
            var vegMeshes = AssetDatabase.LoadAllAssetsAtPath("Assets/MonsterFusion/Models/Vegetation.fbx").OfType<Mesh>().ToList();
            void Grass(string mat, string[] names, int count)
            {
                var gf = new GameObject("Grass_" + mat).AddComponent<GrassField>();
                gf.meshes = names.Select(n => vegMeshes.FirstOrDefault(m => m.name == n)).Where(m => m).ToArray();
                gf.weights = gf.meshes.Select(_ => 1f).ToArray();
                gf.count = count; gf.area = area; gf.terrain = 1 << TerrainLayer;
                gf.material = AssetDatabase.LoadAssetAtPath<Material>($"Assets/MonsterFusion/Materials/{mat}.mat");
            }
            Grass("grass_medium_01", new[] { "Grass_01_small_a", "Grass_01_small_b", "Grass_01_tall_a", "Grass_01_tall_b", "Grass_01_mid_b", "Grass_01_tiny_a" }, 5000);
            Grass("grass_medium_02", new[] { "Grass_02_a", "Grass_02_c" }, 1600);

            // ── flooded craters: sea parts swim fast and heal here ──
            var waterMat = AssetDatabase.LoadAssetAtPath<Material>($"{MatDir}/City_Water.mat");
            if (!waterMat) { waterMat = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(waterMat, $"{MatDir}/City_Water.mat"); }
            waterMat.SetFloat("_Surface", 1); waterMat.SetFloat("_Blend", 0);
            waterMat.SetOverrideTag("RenderType", "Transparent"); waterMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            waterMat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); waterMat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha); waterMat.SetFloat("_ZWrite", 0);
            waterMat.renderQueue = 3000;
            waterMat.SetColor("_BaseColor", new Color(.04f, .08f, .085f, .82f)); waterMat.SetFloat("_Smoothness", .96f); waterMat.SetFloat("_Metallic", .1f);
            var conc = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexDir}/concrete_normal.png");
            if (conc) { waterMat.SetTexture("_BumpMap", conc); waterMat.SetFloat("_BumpScale", .15f); waterMat.SetTextureScale("_BumpMap", new Vector2(6, 6)); waterMat.EnableKeyword("_NORMALMAP"); }
            EditorUtility.SetDirty(waterMat);
            foreach (var (c, r) in Lakes)
            {
                var w = new GameObject("FloodWater", typeof(MeshFilter), typeof(MeshRenderer));
                w.transform.position = new Vector3(c.x, WaterY, c.y);
                w.GetComponent<MeshFilter>().sharedMesh = Quad(r * 2.4f, r * 2.4f, 10f);
                var mr = w.GetComponent<MeshRenderer>(); mr.sharedMaterial = waterMat; mr.shadowCastingMode = ShadowCastingMode.Off;
                w.AddComponent<Water>().radius = r * .92f;
            }

            // ── light: hazy, smoke-filtered sun over a dead city, still bright enough to read the fight ──
            var sun = new GameObject("Sun", typeof(Light)).GetComponent<Light>();
            sun.type = LightType.Directional; sun.color = new Color(1f, .82f, .64f); sun.intensity = 2.6f; sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(32, -38, 0);
            var sky = new Material(Shader.Find("Skybox/Procedural"));
            sky.SetFloat("_SunSize", .025f); sky.SetFloat("_AtmosphereThickness", 2.8f); sky.SetColor("_SkyTint", new Color(.42f, .38f, .36f));
            sky.SetColor("_GroundColor", new Color(.16f, .14f, .12f)); sky.SetFloat("_Exposure", .7f);
            AssetDatabase.CreateAsset(sky, "Assets/MonsterFusion/Materials/City/OutsideSky.mat");
            RenderSettings.skybox = sky; RenderSettings.sun = sun;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(.42f, .4f, .38f); RenderSettings.ambientEquatorColor = new Color(.3f, .28f, .26f); RenderSettings.ambientGroundColor = new Color(.14f, .12f, .1f);
            RenderSettings.fog = true; RenderSettings.fogMode = FogMode.ExponentialSquared; RenderSettings.fogDensity = .0075f; RenderSettings.fogColor = new Color(.4f, .37f, .34f);
            var vol = new GameObject("PostProcess", typeof(Volume)).GetComponent<Volume>();
            vol.isGlobal = true;
            vol.sharedProfile = OutsideProfile();

            // ── camera, spawns, battle ──
            var camGo = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener));
            camGo.tag = "MainCamera";
            var cam = camGo.GetComponent<Camera>(); cam.farClipPlane = 600; cam.nearClipPlane = .1f;
            camGo.AddComponent<UniversalAdditionalCameraData>().renderPostProcessing = true;
            camGo.AddComponent<ThirdPersonCamera>();
            camGo.transform.position = new Vector3(0, 6, -42);
            var bmGo = new GameObject("Battle");
            var bm = bmGo.AddComponent<BattleManager>();
            bm.monsterSpawn = new GameObject("MonsterSpawn").transform; bm.monsterSpawn.position = new Vector3(0, 0, -28);
            bm.bossSpawn = new GameObject("BossSpawn").transform; bm.bossSpawn.SetPositionAndRotation(new Vector3(0, 0, 22), Quaternion.Euler(0, 180, 0));

            EditorSceneManager.SaveScene(scene, ScenePath);
            var list = EditorBuildSettings.scenes.Where(s => s.path != ScenePath).ToList();
            list.Add(new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = list.ToArray();
            Debug.Log("[MonsterFusion] Outside scene built: " + ScenePath);
        }

        /// <summary>Ground height: flat arena and roads in the middle, gentle rolling rubble ground further out.</summary>
        static float Height(float px, float pz)
        {
            float r = new Vector2(px, pz).magnitude;
            float h = (Mathf.PerlinNoise(px * .02f + 3, pz * .02f + 7) - .5f) * 2.2f + (Mathf.PerlinNoise(px * .08f, pz * .08f) - .5f) * .5f;
            h *= Mathf.SmoothStep(0, 1, (r - 30) / 30f);
            if (Mathf.Abs(px) < 9 || Mathf.Abs(pz) < 8) h *= .15f;
            foreach (var (lc, lr) in Lakes)                                     // flooded craters
            {
                float d = new Vector2(px - lc.x, pz - lc.y).magnitude / lr;
                h -= 3.2f * Mathf.SmoothStep(1f, 0f, d);
            }
            return h;
        }

        /// <summary>The lab's grade, darker and dustier for the open sky (the lab profile is pushed bright for interiors).</summary>
        static VolumeProfile OutsideProfile()
        {
            const string path = "Assets/MonsterFusion/Settings/OutsideVolume.asset";
            AssetDatabase.DeleteAsset(path);
            var src = AssetDatabase.LoadAssetAtPath<VolumeProfile>("Assets/MonsterFusion/Settings/LabVolume.asset");
            var p = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(p, path);
            foreach (var c in src.components)
            {
                var copy = Object.Instantiate(c); copy.name = c.name;
                AssetDatabase.AddObjectToAsset(copy, p);
                p.components.Add(copy);
            }
            if (p.TryGet(out ColorAdjustments ca)) { ca.postExposure.value = .55f; ca.contrast.value = 16f; ca.saturation.value = -14f; ca.colorFilter.value = new Color(1f, .96f, .9f); }
            if (p.TryGet(out Vignette vg)) vg.intensity.value = .3f;
            if (p.TryGet(out Bloom bl)) bl.threshold.value = 1.2f;
            EditorUtility.SetDirty(p); AssetDatabase.SaveAssets();
            return p;
        }

        static Mesh GroundMesh(float size, int n)
        {
            var v = new Vector3[(n + 1) * (n + 1)]; var uv = new Vector2[v.Length]; var t = new int[n * n * 6]; var col = new Color[v.Length];
            for (int z = 0, i = 0; z <= n; z++)
                for (int x = 0; x <= n; x++, i++)
                {
                    float px = (x / (float)n - .5f) * size, pz = (z / (float)n - .5f) * size;
                    v[i] = new Vector3(px, Height(px, pz), pz); uv[i] = new Vector2(px, pz) / 8f;
                    // ground shader layers: R = wet mud (low ground, around the floods), G = moss (patches away from the roads)
                    float wet = Mathf.Clamp01((WaterY + .9f - v[i].y) / 1.2f);
                    float moss = Mathf.Clamp01((Mathf.PerlinNoise(px * .045f + 11, pz * .045f + 5) - .48f) * 3.5f) * Mathf.Clamp01((new Vector2(px, pz).magnitude - 12) / 15f);
                    if (Mathf.Abs(px) < 10 || Mathf.Abs(pz) < 9) moss *= .2f;
                    col[i] = new Color(wet, moss * (1 - wet), 0, 1);
                }
            for (int z = 0, k = 0; z < n; z++)
                for (int x = 0; x < n; x++)
                {
                    int i = z * (n + 1) + x;
                    t[k++] = i; t[k++] = i + n + 1; t[k++] = i + 1; t[k++] = i + 1; t[k++] = i + n + 1; t[k++] = i + n + 2;
                }
            var m = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32, vertices = v, uv = uv, colors = col, triangles = t, name = "OutsideGround" };
            m.RecalculateNormals(); m.RecalculateTangents();
            AssetDatabase.CreateAsset(m, "Assets/MonsterFusion/Models/OutsideGround.asset");
            return m;
        }

        static Mesh Quad(float w, float l, float uvScale)
        {
            var m = new Mesh { name = "Road" };
            m.vertices = new[] { new Vector3(-w / 2, 0, -l / 2), new Vector3(w / 2, 0, -l / 2), new Vector3(w / 2, 0, l / 2), new Vector3(-w / 2, 0, l / 2) };
            m.uv = new[] { new Vector2(0, 0), new Vector2(w / uvScale, 0), new Vector2(w / uvScale, l / uvScale), new Vector2(0, l / uvScale) };
            m.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            m.RecalculateNormals(); m.RecalculateTangents();
            AssetDatabase.CreateAsset(m, $"Assets/MonsterFusion/Models/Road_{w:0}x{l:0}.asset");
            return m;
        }

        /// <summary>URP Lit materials for the city kit, using the tileable textures from Blender.</summary>
        static Dictionary<string, Material> CityMaterials()
        {
            System.IO.Directory.CreateDirectory(MatDir);
            AssetDatabase.Refresh();
            Texture2D Tex(string n, bool normal)
            {
                var path = $"{TexDir}/{n}.png";
                var ti = AssetImporter.GetAtPath(path) as TextureImporter;
                if (ti == null) return null;
                ti.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
                if (!normal) ti.sRGBTexture = !n.EndsWith("_ms");
                ti.wrapMode = TextureWrapMode.Repeat; ti.anisoLevel = 8; ti.SaveAndReimport();
                return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            }
            Material Mat(string name, string tex, Color tint, float metal = 0, float smooth = -1)
            {
                var path = $"{MatDir}/{name}.mat";
                var m = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (!m) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
                if (tex != null)
                {
                    m.SetTexture("_BaseMap", Tex(tex + "_albedo", false));
                    var n = Tex(tex + "_normal", true); if (n) { m.SetTexture("_BumpMap", n); m.EnableKeyword("_NORMALMAP"); }
                    var ms = Tex(tex + "_ms", false); if (ms) { m.SetTexture("_MetallicGlossMap", ms); m.EnableKeyword("_METALLICSPECGLOSSMAP"); m.SetFloat("_Smoothness", 1); }
                }
                m.SetColor("_BaseColor", tint); m.SetFloat("_Metallic", metal);
                if (smooth >= 0) m.SetFloat("_Smoothness", smooth);
                EditorUtility.SetDirty(m);
                return m;
            }
            var d = new Dictionary<string, Material>
            {
                ["City_Concrete"] = Mat("City_Concrete", "concrete", Color.white),
                ["City_Dark"] = Mat("City_Dark", "concrete", new Color(.22f, .21f, .2f)),
                ["City_Rebar"] = Mat("City_Rebar", null, new Color(.3f, .18f, .11f), .55f, .32f),
                ["City_Asphalt"] = Mat("City_Asphalt", "asphalt", Color.white),
            };
            // FBX material remap so the imported pieces use these
            var imp = AssetImporter.GetAtPath(CityFbx) as ModelImporter;
            if (imp != null)
            {
                imp.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
                foreach (var kv in d) imp.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), kv.Key), kv.Value);
                imp.SaveAndReimport();
            }
            AssetDatabase.SaveAssets();
            return d;
        }
    }
}
