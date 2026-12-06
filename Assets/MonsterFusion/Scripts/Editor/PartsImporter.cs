using System.IO;
using UnityEditor;
using UnityEngine;

namespace MonsterFusion.EditorTools
{
    /// <summary>
    /// Sets up the creature parts exported from Blender (Resources/Parts/{species}_{slot}.fbx):
    /// texture import types, one CreatureSkin material per part, and FBX material remapping.
    /// </summary>
    public static class PartsImporter
    {
        const string PartsDir = "Assets/MonsterFusion/Resources/Parts";
        const string TexDir = "Assets/MonsterFusion/Textures/Parts";
        const string MatDir = "Assets/MonsterFusion/Materials/Parts";

        [MenuItem("Monster Fusion/3. Import Monster Parts")]
        public static void Run()
        {
            AssetDatabase.Refresh();
            Directory.CreateDirectory(MatDir);
            var shader = Shader.Find("MonsterFusion/CreatureSkin");
            if (!shader) { Debug.LogError("[MonsterFusion] CreatureSkin shader not found"); return; }
            int n = 0;
            try
            {
                var guids = AssetDatabase.FindAssets("t:Model", new[] { PartsDir, "Assets/MonsterFusion/Resources/Player", "Assets/MonsterFusion/Resources/Bosses" });
                for (int i = 0; i < guids.Length; i++)
                {
                    var path = AssetDatabase.GUIDToAssetPath(guids[i]);
                    var name = Path.GetFileNameWithoutExtension(path);           // torso_mid, acc_horns_long …
                    EditorUtility.DisplayProgressBar("Monster Fusion", "부위 가져오기: " + name, i / (float)guids.Length);
                    bool acc = name.StartsWith("acc_") || name.StartsWith("shell_") || name.StartsWith("antenna_");
                    int size = name.StartsWith("torso") || name.StartsWith("head") || name == "researcher" || name.StartsWith("boss_") ? 2048 : 1024;
                    var alb = Tex($"{TexDir}/{name}_albedo.png", false, true, size);
                    var nrm = Tex($"{TexDir}/{name}_normal.png", true, false, size);
                    var msk = Tex($"{TexDir}/{name}_mask.png", false, false, size);
                    var emi = Tex($"{TexDir}/{name}_emission.png", false, true, 1024);

                    var matPath = $"{MatDir}/MP_{name}.mat";
                    var m = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                    if (!m) { m = new Material(shader); AssetDatabase.CreateAsset(m, matPath); }
                    m.shader = shader;
                    m.SetTexture("_BaseMap", alb); m.SetTexture("_BumpMap", nrm); m.SetTexture("_MaskMap", msk);
                    m.SetTexture("_EmissionMap", emi ? emi : Texture2D.blackTexture);
                    var meta = AssetDatabase.LoadAssetAtPath<TextAsset>($"{Path.GetDirectoryName(path).Replace('\\', '/')}/{name}.json");
                    if (meta) m.SetFloat("_LumRef", JsonUtility.FromJson<PartsData>(meta.text).lum);
                    EditorUtility.SetDirty(m);

                    var imp = (ModelImporter)AssetImporter.GetAtPath(path);
                    imp.animationType = acc ? ModelImporterAnimationType.None : ModelImporterAnimationType.Generic;
                    imp.avatarSetup = ModelImporterAvatarSetup.NoAvatar;
                    imp.importAnimation = false;
                    imp.importBlendShapes = false;
                    imp.importCameras = false; imp.importLights = false;
                    imp.importNormals = ModelImporterNormals.Import;
                    imp.importTangents = ModelImporterTangents.CalculateMikk;
                    imp.isReadable = false;
                    imp.optimizeGameObjects = false;
                    imp.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
                    imp.materialLocation = ModelImporterMaterialLocation.InPrefab;
                    foreach (var o in AssetDatabase.LoadAllAssetsAtPath(path))
                        if (o is Material em) imp.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), em.name), m);
                    imp.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "MP_" + name), m);
                    imp.SaveAndReimport();
                    n++;
                }
            }
            finally { EditorUtility.ClearProgressBar(); }
            // skin-gene detail maps: linear data, tiling
            foreach (var g in AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets/MonsterFusion/Resources/Skin" }))
            {
                var ti = (TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GUIDToAssetPath(g));
                ti.textureType = TextureImporterType.Default; ti.sRGBTexture = false; ti.alphaIsTransparency = false;
                ti.wrapMode = TextureWrapMode.Repeat; ti.anisoLevel = 8; ti.mipmapEnabled = true;
                ti.textureCompression = TextureImporterCompression.CompressedHQ;
                ti.SaveAndReimport();
            }
            AssetDatabase.SaveAssets();
            Debug.Log($"[MonsterFusion] {n} monster parts imported.");
        }

        static Texture2D Tex(string path, bool normal, bool srgb, int maxSize)
        {
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti == null) return null;
            bool dirty = false;
            var type = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            if (ti.textureType != type) { ti.textureType = type; dirty = true; }
            if (!normal && ti.sRGBTexture != srgb) { ti.sRGBTexture = srgb; dirty = true; }
            if (ti.alphaIsTransparency) { ti.alphaIsTransparency = false; dirty = true; }
            if (ti.maxTextureSize != maxSize) { ti.maxTextureSize = maxSize; dirty = true; }
            if (ti.anisoLevel < 4) { ti.anisoLevel = 4; dirty = true; }
            if (dirty) ti.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }
    }
}
