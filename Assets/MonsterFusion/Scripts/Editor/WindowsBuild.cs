using System.IO;
using System.IO.Compression;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace MonsterFusion.EditorTools
{
    /// <summary>Downloadable Windows build (Mono backend: no IL2CPP/Emscripten step, so it builds in minutes).
    /// Output: Builds/Windows/MonsterFusion.exe and a zip next to it (Builds/MonsterFusion_Windows.zip).
    /// Progress goes to Logs/windows_build.txt.</summary>
    public static class WindowsBuild
    {
        const string LogPath = "Logs/windows_build.txt";
        const string OutDir = "Builds/Windows";
        const string Zip = "Builds/MonsterFusion_Windows.zip";

        static void Log(string m)
        {
            Directory.CreateDirectory("Logs");
            File.AppendAllText(LogPath, System.DateTime.Now.ToString("HH:mm:ss ") + m + "\n");
            Debug.Log("[WindowsBuild] " + m);
        }

        [MenuItem("Monster Fusion/7. Build Windows (download)")]
        public static void Build()
        {
            File.WriteAllText(LogPath, "");
            Log("start");
            var scenes = new[] { "Assets/MonsterFusion/Scenes/Lab.unity", "Assets/MonsterFusion/Scenes/Outside.unity" };
            EditorBuildSettings.scenes = scenes.Select(p => new EditorBuildSettingsScene(p, true)).ToArray();
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone, ScriptingImplementation.Mono2x);
            PlayerSettings.productName = "Monster Fusion";
            PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;
            PlayerSettings.resizableWindow = true;

            var full = Path.GetFullPath(OutDir);
            if (Directory.Exists(full)) Directory.Delete(full, true);
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = Path.Combine(full, "MonsterFusion.exe"),
                target = BuildTarget.StandaloneWindows64,
                targetGroup = BuildTargetGroup.Standalone,
                options = BuildOptions.None,
            });
            var sum = report.summary;
            Log($"RESULT {sum.result} size {sum.totalSize / (1024 * 1024)}MB errors {sum.totalErrors} time {sum.totalTime}");
            if (sum.result != BuildResult.Succeeded)
            {
                foreach (var st in report.steps)
                    foreach (var msg in st.messages)
                        if (msg.type == LogType.Error || msg.type == LogType.Exception) Log("ERR " + msg.content);
                Log("done");
                return;
            }
            // the burst/il2cpp "DoNotShip" folders are debug info only
            foreach (var d in Directory.GetDirectories(full, "*DoNotShip*")) Directory.Delete(d, true);
            var zip = Path.GetFullPath(Zip);
            if (File.Exists(zip)) File.Delete(zip);
            ZipFile.CreateFromDirectory(full, zip, System.IO.Compression.CompressionLevel.Optimal, false);
            Log($"zip {new FileInfo(zip).Length / (1024 * 1024)}MB -> {zip}");
            // single-file download: launcher stub + zip -> Builds/MonsterFusion.exe (Launcher/build_launcher.ps1)
            try
            {
                var psi = new System.Diagnostics.ProcessStartInfo("powershell.exe",
                    "-NoProfile -ExecutionPolicy Bypass -File \"" + Path.GetFullPath("Launcher/build_launcher.ps1") + "\"")
                { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
                using (var p = System.Diagnostics.Process.Start(psi))
                {
                    string o = p.StandardOutput.ReadToEnd(), e = p.StandardError.ReadToEnd();
                    p.WaitForExit();
                    Log("launcher exit " + p.ExitCode + " " + o.Trim() + (e.Length > 0 ? " ERR " + e.Trim() : ""));
                }
            }
            catch (System.Exception ex) { Log("launcher failed " + ex.Message); }
            Log("done");
        }
    }
}
