using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;

namespace MonsterFusion.EditorTools
{
    /// <summary>Browser build for GitHub Pages: textures capped for the web, Brotli with JS decompression
    /// fallback (Pages can't send Content-Encoding headers), output into the GitHub repo's docs/ folder.
    /// Progress and the result go to Logs/webgl_build.txt.</summary>
    public static class WebGLBuild
    {
        const string Out = "../monster_fusion_github/docs";
        const string LogPath = "Logs/webgl_build.txt";
        const int MaxTex = 512;           // GitHub rejects files > 100 MB; keeps the download small too

        static void Log(string m)
        {
            Directory.CreateDirectory("Logs");
            File.AppendAllText(LogPath, System.DateTime.Now.ToString("HH:mm:ss ") + m + "\n");
            Debug.Log("[WebGLBuild] " + m);
        }

        [MenuItem("Monster Fusion/6. Build WebGL (GitHub Pages)")]
        public static void Build()
        {
            File.WriteAllText(LogPath, "");
            Log("start");
            Prepare();
            var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            Log("scenes: " + string.Join(", ", scenes));
            var full = Path.GetFullPath(Out);
            if (Directory.Exists(full)) Directory.Delete(full, true);
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = full,
                target = BuildTarget.WebGL,
                targetGroup = BuildTargetGroup.WebGL,
                options = BuildOptions.None,
            });
            var sum = report.summary;
            Log($"RESULT {sum.result} size {sum.totalSize / (1024 * 1024)}MB errors {sum.totalErrors} time {sum.totalTime}");
            if (sum.result != BuildResult.Succeeded)
                foreach (var st in report.steps)
                    foreach (var msg in st.messages)
                        if (msg.type == LogType.Error || msg.type == LogType.Exception) Log("ERR " + msg.content);
            // GitHub Pages: skip Jekyll so folders/files starting with '_' are served
            if (Directory.Exists(full)) File.WriteAllText(Path.Combine(full, ".nojekyll"), "");
            PatchLoader(full);
            Log("done");
        }

        /// <summary>Diagnostic build: battle scene only, development build with full exceptions, uncompressed,
        /// into the folder given by -diagOut (batch mode). Used to read the browser console of the battle.</summary>
        [MenuItem("Monster Fusion/Dev/WebGL Diagnostic Build (auto sortie)")]
        public static void BuildDiag()
        {
            File.WriteAllText(LogPath, "");
            Log("diag start");
            Prepare();
            var args = System.Environment.GetCommandLineArgs();
            int ai = System.Array.IndexOf(args, "-diagOut");
            string outDir = ai >= 0 && ai + 1 < args.Length ? args[ai + 1] : Path.GetFullPath("Temp/webgl_diag");
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Disabled;
            PlayerSettings.WebGL.decompressionFallback = false;
            PlayerSettings.WebGL.exceptionSupport = WebGLExceptionSupport.FullWithStacktrace;
            if (Directory.Exists(outDir)) Directory.Delete(outDir, true);
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { "Assets/MonsterFusion/Scenes/Lab.unity", "Assets/MonsterFusion/Scenes/Outside.unity" },
                extraScriptingDefines = new[] { "MF_AUTOSORTIE" },     // DevAutoSortie: lab -> sortie by itself
                locationPathName = outDir,
                target = BuildTarget.WebGL,
                targetGroup = BuildTargetGroup.WebGL,
                options = BuildOptions.Development,
            });
            Log($"DIAG RESULT {report.summary.result} errors {report.summary.totalErrors}");
            foreach (var st in report.steps)
                foreach (var msg in st.messages)
                    if (msg.type == LogType.Error || msg.type == LogType.Exception) Log("ERR " + msg.content);
            // put the real settings back
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Brotli;
            PlayerSettings.WebGL.decompressionFallback = true;
            PlayerSettings.WebGL.exceptionSupport = WebGLExceptionSupport.FullWithoutStacktrace;
            EditorBuildSettings.scenes = new[] { "Assets/MonsterFusion/Scenes/Lab.unity", "Assets/MonsterFusion/Scenes/Outside.unity" }
                .Select(p => new EditorBuildSettingsScene(p, true)).ToArray();
            AssetDatabase.SaveAssets();
            Log("diag done");
        }

        /// <summary>Unity 6000.0.35 bug: with decompression fallback the loader always downloads "workerUrl"
        /// (only multithreaded builds have one), throws on the undefined URL and never loads the data file.
        /// Replace that download with a resolved promise.</summary>
        static void PatchLoader(string dir)
        {
            var path = Path.Combine(dir, "Build", Path.GetFileName(dir) + ".loader.js");
            if (!File.Exists(path)) { Log("loader not found " + path); return; }
            var s = File.ReadAllText(path);
            const string bad = "R(\"workerUrl\").then(function(e){var t=URL.createObjectURL(new Blob([e],{type:\"application/javascript\"}));w.compressedWorkerUrl=w.workerUrl,w.workerUrl=t,w.deinitializers.push(function(){URL.revokeObjectURL(t)})})";
            if (s.Contains(bad)) { File.WriteAllText(path, s.Replace(bad, "Promise.resolve()")); Log("loader patched (workerUrl)"); }
            else Log("loader patch not needed / pattern not found");
        }

        static void Prepare()
        {
            // only the game's scenes, Lab first
            var keep = new[] { "Assets/MonsterFusion/Scenes/Lab.unity", "Assets/MonsterFusion/Scenes/Outside.unity" };
            EditorBuildSettings.scenes = keep.Where(File.Exists).Select(p => new EditorBuildSettingsScene(p, true)).ToArray();

            // shaders created at runtime with Shader.Find must be in the build
            var gs = AssetDatabase.LoadAssetAtPath<GraphicsSettings>("ProjectSettings/GraphicsSettings.asset");
            var so = new SerializedObject(gs);
            var arr = so.FindProperty("m_AlwaysIncludedShaders");
            // URP/Lit must NOT be always-included (millions of variants); the game's materials already pull it in
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            for (int i = arr.arraySize - 1; i >= 0; i--)
                if (lit && arr.GetArrayElementAtIndex(i).objectReferenceValue == lit) { arr.GetArrayElementAtIndex(i).objectReferenceValue = null; arr.DeleteArrayElementAtIndex(i); }
            foreach (var name in new[] { "Universal Render Pipeline/Unlit", "Universal Render Pipeline/Particles/Unlit" })
            {
                var sh = Shader.Find(name);
                if (!sh) { Log("missing shader " + name); continue; }
                bool has = false;
                for (int i = 0; i < arr.arraySize; i++) if (arr.GetArrayElementAtIndex(i).objectReferenceValue == sh) has = true;
                if (has) continue;
                arr.InsertArrayElementAtIndex(arr.arraySize);
                arr.GetArrayElementAtIndex(arr.arraySize - 1).objectReferenceValue = sh;
            }
            so.ApplyModifiedProperties();

            // web texture cap (WebGL override only; desktop textures are untouched)
            int changed = 0;
            foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets/MonsterFusion" }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (!(AssetImporter.GetAtPath(path) is TextureImporter ti)) continue;
                var ps = ti.GetPlatformTextureSettings("WebGL");
                int want = Mathf.Min(MaxTex, ti.maxTextureSize);
                if (ps.overridden && ps.maxTextureSize == want && ps.crunchedCompression) continue;
                ps.overridden = true;
                ps.maxTextureSize = want;
                ps.format = TextureImporterFormat.Automatic;
                ps.textureCompression = TextureImporterCompression.Compressed;
                ps.compressionQuality = 50;
                ps.crunchedCompression = true;
                ti.SetPlatformTextureSettings(ps);
                ti.SaveAndReimport();
                changed++;
            }
            Log("texture overrides set: " + changed);

            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Brotli;
            PlayerSettings.WebGL.decompressionFallback = true;
            PlayerSettings.WebGL.dataCaching = true;
            PlayerSettings.WebGL.exceptionSupport = WebGLExceptionSupport.FullWithoutStacktrace;
            PlayerSettings.WebGL.memorySize = 512;
            PlayerSettings.WebGL.maximumMemorySize = 4096;
            PlayerSettings.WebGL.template = "APPLICATION:Default";
            PlayerSettings.defaultWebScreenWidth = 1280;
            PlayerSettings.defaultWebScreenHeight = 720;
            PlayerSettings.SetManagedStrippingLevel(BuildTargetGroup.WebGL, ManagedStrippingLevel.Minimal);
            PlayerSettings.productName = "Monster Fusion";
            AssetDatabase.SaveAssets();
        }
    }
}
