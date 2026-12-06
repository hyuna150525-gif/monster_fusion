using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace MonsterFusion.EditorTools
{
    /// <summary>Batch tool: imports the part library, assembles test monsters with the new genes in an empty scene
    /// and renders them to Captures/newparts_*.png (skinned meshes baked so the welded pose shows).</summary>
    public static class NewPartsPreview
    {
        static Genome G(string torso, string head, string leg, string tail, params (Gene g, string id)[] extra)
        {
            var g = new Genome { torso = torso, head = head, front = leg, hind = leg, tail = tail, skin = "skin_scales", size = 1 };
            foreach (var (k, id) in extra) g[k] = id;
            float h = Mathf.Abs(head.GetHashCode() % 100) / 100f;
            var d = Color.HSVToRGB(h, .45f, .3f); var v = Color.HSVToRGB(h, .25f, .6f); var a = Color.HSVToRGB(Mathf.Repeat(h + .3f, 1), .7f, .5f);
            g.dorsal = new[] { d.r, d.g, d.b }; g.ventral = new[] { v.r, v.g, v.b }; g.accent = new[] { a.r, a.g, a.b };
            return g;
        }

        [MenuItem("Monster Fusion/Preview New Parts")]
        public static void Run()
        {
            PartsImporter.Run();
            AssetDatabase.Refresh();
            var sets = new[]
            {
                new[] {
                    G("torso_raptor", "head_raptor", "leg_talon", "tail_whip", (Gene.Back, "acc_back_quills")),
                    G("torso_upright", "head_ape", "leg_pillar", "tail_stub", (Gene.Shell, "shell_spiked")),
                    G("torso_hound", "head_boar", "leg_hoof", "tail_rattle", (Gene.Tusk, "acc_tusks_boar"), (Gene.Frill, "acc_frill_mane")),
                    G("torso_low", "head_chameleon", "leg_frog", "tail_scorpion", (Gene.Antenna, "antenna_plume")),
                },
                new[] {
                    G("torso_mid", "head_dragon", "leg_crab", "tail_blade", (Gene.Horn, "acc_horns_ram"), (Gene.Back, "acc_back_crystal")),
                    G("torso_lean", "head_viper", "leg_clawed", "tail_whip", (Gene.Tusk, "acc_fangs_venom"), (Gene.Frill, "acc_frill_spiked")),
                    G("torso_heavy", "head_bat", "leg_pillar", "tail_club", (Gene.Horn, "acc_horns_antler"), (Gene.Shell, "shell_turtle")),
                    G("torso_hexa", "head_mantis", "leg_insect", "tail_spiked", (Gene.Antenna, "antenna_long"), (Gene.Fin, "acc_fins_spined"), (Gene.Horn, "acc_horns_crown")),
                },
            };
            Directory.CreateDirectory("Captures");
            for (int si = 0; si < sets.Length; si++)
            {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat; RenderSettings.ambientLight = new Color(.55f, .58f, .6f);
                var sun = new GameObject("Sun", typeof(Light)).GetComponent<Light>();
                sun.type = LightType.Directional; sun.intensity = 1.6f; sun.transform.rotation = Quaternion.Euler(40, 150, 0);
                var ground = GameObject.CreatePrimitive(PrimitiveType.Plane); ground.transform.localScale = Vector3.one * 5;
                float x = 0;
                foreach (var g in sets[si])
                {
                    var m = new MonsterInst { uid = 1, g = g };
                    var root = MonsterFactory.Build(m, null);
                    root.transform.position = new Vector3(x, 0, 0);
                    root.transform.rotation = Quaternion.Euler(0, 90, 0);      // facing +X: side view from the camera
                    foreach (var smr in root.GetComponentsInChildren<SkinnedMeshRenderer>())
                    {
                        var baked = new Mesh(); smr.BakeMesh(baked, true);
                        var go = new GameObject(smr.name + "_baked", typeof(MeshFilter), typeof(MeshRenderer));
                        go.transform.SetPositionAndRotation(smr.transform.position, smr.transform.rotation);
                        go.GetComponent<MeshFilter>().sharedMesh = baked;
                        var mr = go.GetComponent<MeshRenderer>(); mr.sharedMaterials = smr.sharedMaterials;
                        var mpb = new MaterialPropertyBlock(); smr.GetPropertyBlock(mpb); mr.SetPropertyBlock(mpb);
                        smr.enabled = false;
                    }
                    x += 3.2f;
                }
                var cam = new GameObject("Cam", typeof(Camera)).GetComponent<Camera>();
                cam.transform.position = new Vector3(x * .5f - 1.6f, 2.4f, -9.5f);
                cam.transform.LookAt(new Vector3(x * .5f - 1.6f, .8f, 0));
                cam.fieldOfView = 40; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(.25f, .28f, .3f);
                var rt = new RenderTexture(1800, 700, 24); cam.targetTexture = rt; cam.Render();
                RenderTexture.active = rt;
                var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); tex.Apply();
                File.WriteAllBytes($"Captures/newparts_{si}.png", tex.EncodeToPNG());
                RenderTexture.active = null;
            }
            Debug.Log("[NewPartsPreview] done");
        }
    }
}
