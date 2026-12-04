using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace MonsterFusion.EditorTools
{
    /// <summary>Pressing Play always starts the game from the Lab, whichever scene is open in the editor
    /// (the Outside scene alone would start a test boss fight). The trailer render still starts in Outside.</summary>
    [InitializeOnLoad]
    public static class PlayFromLab
    {
        const string LabPath = "Assets/MonsterFusion/Scenes/Lab.unity";

        static PlayFromLab()
        {
            Apply();
            EditorApplication.playModeStateChanged += s =>
            {
                if (s == PlayModeStateChange.ExitingEditMode || s == PlayModeStateChange.EnteredEditMode) Apply();
            };
        }

        static void Apply()
        {
            bool trailer = PlayerPrefs.GetInt("MF_TrailerPass", 0) != 0;
            EditorSceneManager.playModeStartScene = trailer ? null : AssetDatabase.LoadAssetAtPath<SceneAsset>(LabPath);
        }
    }
}
