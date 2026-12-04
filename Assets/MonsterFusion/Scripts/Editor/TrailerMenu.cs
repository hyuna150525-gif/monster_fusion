using UnityEditor;
using UnityEditor.SceneManagement;

namespace MonsterFusion.EditorTools
{
    public static class TrailerMenu
    {
        /// <summary>Opens the ruined city and plays it; TrailerDirector renders pass 1 there, then pass 2 in the lab,
        /// writing frames to &lt;project&gt;/Trailer/frames. Blender encodes them (Blender/trailer_encode.py).</summary>
        [MenuItem("Monster Fusion/5. Render Trailer Frames")]
        public static void Render()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var dir = System.IO.Path.GetFullPath(TrailerDirector.FrameDir);
            if (System.IO.Directory.Exists(dir)) foreach (var f in System.IO.Directory.GetFiles(dir, "*.jpg")) System.IO.File.Delete(f);
            var done = System.IO.Path.Combine(dir, "..", "frames_done.txt");
            if (System.IO.File.Exists(done)) System.IO.File.Delete(done);
            EditorSceneManager.OpenScene("Assets/MonsterFusion/Scenes/Outside.unity");
            TrailerDirector.Begin();
            EditorApplication.isPlaying = true;
        }
    }
}
