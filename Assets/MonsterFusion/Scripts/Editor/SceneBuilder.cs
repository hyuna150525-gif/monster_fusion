using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace MonsterFusion.EditorTools
{
    /// <summary>Builds Assets/MonsterFusion/Scenes/Lab.unity from Lab.fbx (Blender) — rerunnable.</summary>
    public static class SceneBuilder
    {
        const string ScenePath = "Assets/MonsterFusion/Scenes/Lab.unity";
        const string VolumePath = "Assets/MonsterFusion/Settings/LabVolume.asset";
        const int TerrainLayer = 6, ObstacleLayer = 7;

        static Vector3 B2U(float x, float y, float z) => new Vector3(-x, z, -y);

        [MenuItem("Monster Fusion/2. Build Scene")]
        public static void Build()
        {
            EnsureLayers();
            TuneUrp();
            System.IO.Directory.CreateDirectory("Assets/MonsterFusion/Scenes");
            System.IO.Directory.CreateDirectory("Assets/MonsterFusion/Settings");
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // ── environment ──
            var labPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/MonsterFusion/Models/Lab.fbx");
            var lab = (GameObject)PrefabUtility.InstantiatePrefab(labPrefab);
            lab.name = "Lab";
            var all = lab.GetComponentsInChildren<Transform>(true);
            Transform T(string n) => all.FirstOrDefault(t => t.name == n);
            SetupGeometry(lab);

            // ── lighting ──
            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(.3f, .32f, .33f);
            RenderSettings.ambientEquatorColor = new Color(.2f, .2f, .2f);
            RenderSettings.ambientGroundColor = new Color(.11f, .1f, .09f);
            RenderSettings.fog = true; RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = .014f; RenderSettings.fogColor = new Color(.09f, .11f, .12f);
            RenderSettings.reflectionIntensity = .8f;

            var lights = new GameObject("Lights").transform;
            // the biodome's artificial sun: a directional light; the lab ceilings shadow it out of the rooms
            var sunGo = new GameObject("BiodomeSun", typeof(Light)); sunGo.transform.SetParent(lights);
            var sun = sunGo.GetComponent<Light>(); sun.type = LightType.Directional; sun.color = new Color(1f, .9f, .76f); sun.intensity = 3.2f;
            sun.shadows = LightShadows.Soft; sun.shadowStrength = .92f; sun.shadowBias = .03f; sun.shadowNormalBias = .25f;
            sunGo.transform.rotation = Quaternion.Euler(62, -35, 0);

            var fusionLights = new Dictionary<string, Light>();
            var flicker = new List<Light>(); var pulse = new List<Light>();
            int shadowed = 0;
            foreach (var a in all.Where(t => t.name.StartsWith("MFL_")))
            {
                var parts = a.name.Split('_'); string kind = parts[1];
                if (kind == "sun") continue;
                var go = new GameObject(a.name.Replace("MFL_", "Light_"), typeof(Light)); go.transform.SetParent(lights);
                go.transform.position = a.position;
                var l = go.GetComponent<Light>();
                switch (kind)
                {
                    case "cold":
                    case "warm":
                        l.type = LightType.Spot; l.spotAngle = 130; l.innerSpotAngle = 50; l.range = 11f;
                        l.color = kind == "cold" ? new Color(.78f, .9f, 1f) : new Color(1f, .78f, .55f);
                        float hgt = Mathf.Max(2.5f, a.position.y); l.intensity = (kind == "cold" ? 3.6f : 3.2f) * hgt * hgt; l.range = 14f;
                        go.transform.rotation = Quaternion.Euler(90, 0, 0);
                        // shadows on a handful of key fixtures (integrated GPU budget)
                        bool inFusion = a.position.x < -3 && a.position.z < 8;
                        if (inFusion && shadowed < 4) { l.shadows = LightShadows.Soft; shadowed++; }
                        if (a.name.EndsWith("_02") || a.name.EndsWith("_06")) flicker.Add(l);
                        break;
                    case "tank":
                        l.type = LightType.Point; l.range = 6f; l.intensity = 9f; l.color = new Color(.4f, 1f, .9f);
                        fusionLights[parts[2]] = l; pulse.Add(l);
                        break;
                    case "screen":
                        l.type = LightType.Point; l.range = 5f; l.intensity = 4f; l.color = new Color(.4f, 1f, .9f);
                        break;
                    case "alarm":
                        l.type = LightType.Point; l.range = 7f; l.intensity = 5f; l.color = new Color(1f, .2f, .08f);
                        fusionLights["Gate"] = l;
                        break;
                }
            }
            // dim fill for the biodome so shaded areas under trees aren't pitch black
            foreach (var p in new[] { B2U(-20, -20, 6), B2U(-8, -20, 6), B2U(-20, -8, 6), B2U(-8, -8, 6) })
            {
                var f = new GameObject("BiodomeFill", typeof(Light)); f.transform.SetParent(lights); f.transform.position = p;
                var l = f.GetComponent<Light>(); l.type = LightType.Point; l.range = 22; l.intensity = 38f; l.color = new Color(.7f, .85f, .75f);
            }
            // soft fill along the entrance corridor
            for (float z = -24f; z <= -4f; z += 5f)
            {
                var f = new GameObject("CorridorFill", typeof(Light)); f.transform.SetParent(lights); f.transform.position = new Vector3(0, 2.6f, z);
                var l = f.GetComponent<Light>(); l.type = LightType.Point; l.range = 8f; l.intensity = 7f; l.color = new Color(.85f, .92f, 1f); l.shadows = LightShadows.None;
            }

            // reflection probes per room (refreshed once on load)
            var probes = new GameObject("ReflectionProbes").transform;
            var rooms = new (string n, float x0, float x1, float y0, float y1, float h)[]
            {
                ("Entrance", -3, 3, 18, 24, 5), ("Corridor", -2, 2, -14, 18, 4), ("Warehouse", -14, -2, 8, 18, 5), ("Vault", -14, -2, -2, 8, 5),
                ("Order", 2, 14, 8, 18, 5), ("Fusion", 2, 18, -14, 8, 7), ("Biodome", -26, -2, -26, -2, 10)
            };
            foreach (var r in rooms)
            {
                var go = new GameObject("Probe_" + r.n, typeof(ReflectionProbe)); go.transform.SetParent(probes);
                go.transform.position = B2U((r.x0 + r.x1) / 2, (r.y0 + r.y1) / 2, r.h * .45f);
                var rp = go.GetComponent<ReflectionProbe>();
                rp.mode = ReflectionProbeMode.Realtime; rp.refreshMode = ReflectionProbeRefreshMode.OnAwake;
                rp.timeSlicingMode = ReflectionProbeTimeSlicingMode.IndividualFaces;
                rp.size = new Vector3(Mathf.Abs(r.x1 - r.x0), r.h, Mathf.Abs(r.y1 - r.y0)); rp.boxProjection = true;
                rp.resolution = 128; rp.hdr = true; rp.clearFlags = ReflectionProbeClearFlags.SolidColor; rp.backgroundColor = Color.black;
                rp.cullingMask = ~(1 << ObstacleLayer);
            }

            // ── post-processing ──
            var volGo = new GameObject("PostProcess", typeof(Volume));
            var vol = volGo.GetComponent<Volume>(); vol.isGlobal = true; vol.sharedProfile = BuildVolume();

            // ── game systems ──
            var game = new GameObject("Game");
            game.AddComponent<GameManager>();
            game.AddComponent<GameUI>();

            // stations
            void Station(string anchor, Station s)
            {
                var t = T(anchor); if (!t) { Debug.LogWarning("missing anchor " + anchor); return; }
                var it = t.gameObject.AddComponent<Interactable>(); it.station = s; it.radius = 2.4f;
            }
            Station("MF_Order", MonsterFusion.Station.Order);
            Station("MF_Fusion", MonsterFusion.Station.Fusion);
            Station("MF_Release", MonsterFusion.Station.Release);
            Station("MF_Archive", MonsterFusion.Station.Archive);

            // fusion machine
            var fm = new GameObject("FusionMachine").AddComponent<FusionMachine>();
            fm.tankA = T("MF_TankA"); fm.tankB = T("MF_TankB"); fm.tankOut = T("MF_TankOut");
            Renderer R(string n) { var t = T(n); return t ? t.GetComponent<Renderer>() : null; }
            fm.liqA = R("TankA_Liquid"); fm.liqB = R("TankB_Liquid"); fm.liqOut = R("TankOut_Liquid");
            fm.glowA = R("TankA_Glow"); fm.glowB = R("TankB_Glow"); fm.glowOut = R("TankOut_Glow");
            fusionLights.TryGetValue("A", out fm.lightA); fusionLights.TryGetValue("B", out fm.lightB); fusionLights.TryGetValue("Out", out fm.lightOut);
            fusionLights.TryGetValue("Gate", out fm.gateAlarm);
            fm.gateDoor = T("Gate_Door");

            // live screens
            var screens = new GameObject("Screens").AddComponent<LabScreens>();
            void Screen(string n, LabScreens.Kind k)
            {
                var r = R(n); if (!r) { Debug.LogWarning("missing screen " + n); return; }
                var e = new LabScreens.Entry { screen = r, kind = k }; LabScreens.Measure(e); screens.screens.Add(e);
            }
            Screen("Order_WallScreen", LabScreens.Kind.OrderWall);
            Screen("Order_Terminal_Screen", LabScreens.Kind.OrderTerminal);
            Screen("Console_Screen1", LabScreens.Kind.Diagnostics);
            Screen("Console_Screen2", LabScreens.Kind.Sequence);
            Screen("Console_Screen3", LabScreens.Kind.FusionStatus);
            Screen("Console_Screen4", LabScreens.Kind.TankA);
            Screen("Console_Screen5", LabScreens.Kind.TankB);
            Screen("Archive_Screen", LabScreens.Kind.Archive);
            Screen("Gate_Terminal_Screen", LabScreens.Kind.Gate);

            // biodome
            var bio = new GameObject("Biodome");
            var hab = bio.AddComponent<Habitat>();
            hab.area = T("MF_Habitat"); hab.entry = T("MF_BioEntry");
            hab.ground = 1 << TerrainLayer; hab.obstacles = (1 << ObstacleLayer) | 1;
            AddGrass(bio, "grass_medium_01", new[] { "Grass_01_small_a", "Grass_01_small_b", "Grass_01_tall_a", "Grass_01_tall_b", "Grass_01_tall_c", "Grass_01_tiny_a", "Grass_01_tiny_c", "Grass_01_mid_b" },
                new[] { 1f, 1f, 2f, 2f, 2f, 1.5f, 1.5f, .6f }, 1000, hab.area);
            AddGrass(bio, "grass_medium_02", new[] { "Grass_02_a", "Grass_02_c" }, new[] { 2f, 1f }, 380, hab.area);

            // ambience
            var amb = new GameObject("Ambience").AddComponent<LabAmbience>();
            amb.flicker = flicker; amb.pulse = pulse; amb.sun = sun;
            var dust = new List<Transform>();
            foreach (var (n, c, s) in new[] { ("DustBio", B2U(-14, -14, 4), new Vector3(22, 7, 22)), ("DustFusion", B2U(10, -3, 3), new Vector3(14, 5, 20)), ("DustCorr", B2U(0, 2, 2), new Vector3(3.5f, 3.5f, 30)) })
            {
                var d = new GameObject(n).transform; d.SetParent(amb.transform); d.position = c; d.localScale = s; dust.Add(d);
            }
            amb.dustVolumes = dust.ToArray();

            // ── player & camera ──
            var spawn = T("MF_Spawn");
            var player = new GameObject("Player");
            player.transform.SetPositionAndRotation(spawn ? spawn.position + Vector3.up * .1f : Vector3.zero, Quaternion.Euler(0, 0, 0));
            var cc = player.AddComponent<CharacterController>(); cc.height = 1.8f; cc.radius = .32f; cc.center = new Vector3(0, .9f, 0); cc.stepOffset = .35f; cc.slopeLimit = 50;
            var pc = player.AddComponent<PlayerController>();
            player.AddComponent<PlayerInteractor>();
            PlayerPlaceholder(player.transform);

            var camGo = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener)); camGo.tag = "MainCamera";
            var cam = camGo.GetComponent<Camera>(); cam.fieldOfView = 55; cam.nearClipPlane = .08f; cam.farClipPlane = 120;
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Color.black;
            var cd = camGo.AddComponent<UniversalAdditionalCameraData>();
            cd.renderPostProcessing = true; cd.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            cd.antialiasingQuality = AntialiasingQuality.High; cd.stopNaN = true; cd.dithering = true;
            var tpc = camGo.AddComponent<ThirdPersonCamera>(); tpc.target = player.transform;
            tpc.collide = ~(1 << 2);   // everything except Ignore Raycast (the player's own body)
            camGo.transform.position = player.transform.position + new Vector3(0, 2, -3);
            pc.cam = camGo.transform;

            EditorSceneManager.SaveScene(scene, ScenePath);
            var list = EditorBuildSettings.scenes.Where(s => s.path != ScenePath).ToList();
            list.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = list.ToArray();
            Debug.Log("[MonsterFusion] Scene built: " + ScenePath);
        }

        // ───────────────────────── geometry: colliders, layers, static, shadows ─────────────────────────
        static readonly string[] NoCollider = { "Liquid", "Glow", "Screen", "Lamp_Strips", "Btn", "Bio_Stream", "fern", "grass", "moss_01", "nettle", "SunPanels", "Hazard", "Cables", "Sliders", "Bezel", "Bio_Truss", "Lamp_Housings", "Corr_Ribs" };
        static readonly string[] Obstacles = { "rock_moss", "boulder", "dead_tree", "tree_stump", "root_cluster", "island_tree" };

        static void SetupGeometry(GameObject lab)
        {
            foreach (var mr in lab.GetComponentsInChildren<MeshRenderer>(true))
            {
                var go = mr.gameObject; var n = go.name;
                bool moving = n.StartsWith("Gate_Door");
                if (!moving) GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic);
                if (n == "Bio_Terrain") go.layer = TerrainLayer;
                else if (Obstacles.Any(o => n.Contains(o))) go.layer = ObstacleLayer;

                bool foliage = n.Contains("fern") || n.Contains("moss_01") || n.Contains("nettle");
                if (foliage) mr.shadowCastingMode = ShadowCastingMode.Off;
                if (n == "Bio_Ceiling" || n.StartsWith("Bio_SunPanels") || n.StartsWith("Bio_Truss")) mr.shadowCastingMode = ShadowCastingMode.Off;
                if (n.Contains("Glass") || n.Contains("Liquid") || n.Contains("Glow") || n.Contains("Screen") || n.Contains("Lamp_Strips") || n == "Bio_Stream")
                    mr.shadowCastingMode = ShadowCastingMode.Off;
                if (n.Contains("Glass") || n.Contains("Liquid")) mr.reflectionProbeUsage = ReflectionProbeUsage.BlendProbes;

                if (NoCollider.Any(x => n.Contains(x))) continue;
                if (n.Contains("island_tree"))
                {
                    var cap = go.AddComponent<CapsuleCollider>(); cap.direction = 1;
                    var b = mr.bounds; cap.center = go.transform.InverseTransformPoint(new Vector3(b.center.x, b.min.y + 1.5f, b.center.z));
                    cap.radius = .45f / Mathf.Max(.01f, go.transform.lossyScale.x); cap.height = 3f / Mathf.Max(.01f, go.transform.lossyScale.y);
                    continue;
                }
                var mc = go.AddComponent<MeshCollider>();
                mc.sharedMesh = go.GetComponent<MeshFilter>().sharedMesh;
            }
        }

        static void PlayerPlaceholder(Transform player)
        {
            // TEMPORARY until the researcher character model is made — not a final asset
            var body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            body.name = "TEMP_ResearcherPlaceholder";
            Object.DestroyImmediate(body.GetComponent<Collider>());
            body.transform.SetParent(player, false); body.transform.localPosition = new Vector3(0, .9f, 0); body.transform.localScale = new Vector3(.6f, .9f, .6f);
            var m = AssetDatabase.LoadAssetAtPath<Material>("Assets/MonsterFusion/Materials/MF_DarkMetal.mat");
            if (m) body.GetComponent<Renderer>().sharedMaterial = m;
            body.layer = 2;
        }

        static void AddGrass(GameObject parent, string matName, string[] meshNames, float[] weights, int count, Transform area)
        {
            var veg = AssetDatabase.LoadAllAssetsAtPath("Assets/MonsterFusion/Models/Vegetation.fbx").OfType<Mesh>().ToList();
            var meshes = new List<Mesh>(); var w = new List<float>();
            for (int i = 0; i < meshNames.Length; i++)
            {
                var m = veg.FirstOrDefault(x => x.name == meshNames[i]);
                if (m) { meshes.Add(m); w.Add(weights[i]); } else Debug.LogWarning("grass mesh missing " + meshNames[i]);
            }
            var gf = new GameObject("Grass_" + matName).AddComponent<GrassField>();
            gf.transform.SetParent(parent.transform);
            gf.meshes = meshes.ToArray(); gf.weights = w.ToArray(); gf.count = count; gf.area = area;
            gf.material = AssetDatabase.LoadAssetAtPath<Material>($"Assets/MonsterFusion/Materials/{matName}.mat");
            gf.terrain = 1 << TerrainLayer;
        }

        // ───────────────────────── post-processing ─────────────────────────
        static VolumeProfile BuildVolume()
        {
            var p = AssetDatabase.LoadAssetAtPath<VolumeProfile>(VolumePath);
            if (p == null) { p = ScriptableObject.CreateInstance<VolumeProfile>(); AssetDatabase.CreateAsset(p, VolumePath); }
            foreach (var c in p.components.ToList()) { p.Remove(c.GetType()); }
            foreach (var o in AssetDatabase.LoadAllAssetsAtPath(VolumePath)) if (o != p) Object.DestroyImmediate(o, true);

            T Add<T>() where T : VolumeComponent { var c = p.Add<T>(true); AssetDatabase.AddObjectToAsset(c, p); c.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy; return c; }
            var tm = Add<Tonemapping>(); tm.mode.value = TonemappingMode.ACES;
            var bl = Add<Bloom>(); bl.threshold.value = 1.1f; bl.intensity.value = .55f; bl.scatter.value = .72f; bl.tint.value = new Color(.9f, 1f, .98f);
            var ca = Add<ColorAdjustments>(); ca.postExposure.value = 1.4f; ca.contrast.value = 12f; ca.saturation.value = -8f; ca.colorFilter.value = new Color(.95f, 1f, 1f);
            var lgg = Add<LiftGammaGain>(); lgg.lift.value = new Vector4(.95f, 1f, 1.03f, .03f); lgg.gain.value = new Vector4(1.04f, 1f, .95f, 0f);
            var sm = Add<ShadowsMidtonesHighlights>(); sm.shadows.value = new Vector4(.9f, 1f, 1.06f, 0f); sm.highlights.value = new Vector4(1.05f, 1f, .94f, 0f);
            var vg = Add<Vignette>(); vg.intensity.value = .2f; vg.smoothness.value = .45f;
            var fg = Add<FilmGrain>(); fg.type.value = FilmGrainLookup.Thin1; fg.intensity.value = .22f; fg.response.value = .8f;
            var chr = Add<ChromaticAberration>(); chr.intensity.value = .06f;
            var wb = Add<WhiteBalance>(); wb.temperature.value = 0f; wb.tint.value = 2f;
            EditorUtility.SetDirty(p); AssetDatabase.SaveAssets();
            return p;
        }

        // ───────────────────────── project settings ─────────────────────────
        static void EnsureLayers()
        {
            var tm = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
            var layers = tm.FindProperty("layers");
            void Set(int i, string n) { var e = layers.GetArrayElementAtIndex(i); if (string.IsNullOrEmpty(e.stringValue)) e.stringValue = n; }
            Set(TerrainLayer, "Terrain"); Set(ObstacleLayer, "Obstacle");
            tm.ApplyModifiedProperties();
        }

        static void TuneUrp()
        {
            var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (!urp) return;
            urp.shadowDistance = 45f; urp.shadowCascadeCount = 3; urp.msaaSampleCount = 1; urp.renderScale = 1f;
            var so = new SerializedObject(urp);
            void SetInt(string n, int v) { var p = so.FindProperty(n); if (p != null) p.intValue = v; else Debug.LogWarning("URP prop missing " + n); }
            void SetBool(string n, bool v) { var p = so.FindProperty(n); if (p != null) p.boolValue = v; else Debug.LogWarning("URP prop missing " + n); }
            SetInt("m_AdditionalLightsRenderingMode", 1);          // per pixel
            SetBool("m_AdditionalLightShadowsSupported", true);
            SetInt("m_AdditionalLightsShadowmapResolution", 2048);
            SetInt("m_MainLightShadowmapResolution", 2048);
            SetBool("m_SoftShadowsSupported", true);
            SetInt("m_AdditionalLightsPerObjectLimit", 8);
            so.ApplyModifiedProperties();
            var rdl = so.FindProperty("m_RendererDataList");
            if (rdl != null && rdl.arraySize > 0 && rdl.GetArrayElementAtIndex(0).objectReferenceValue is UniversalRendererData rd)
            {
                var rso = new SerializedObject(rd);
                var mode = rso.FindProperty("m_RenderingMode"); if (mode != null) mode.intValue = 2; // Forward+
                rso.ApplyModifiedProperties();
            }
            EditorUtility.SetDirty(urp);
        }
    }
}
