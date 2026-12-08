using UnityEngine;

namespace MonsterFusion
{
    /// <summary>Players can't open the browser console, so in builds the first script exceptions are shown in a
    /// small box at the top of the screen (click it to hide). Lets a player report what broke.</summary>
    public class ErrorOverlay : MonoBehaviour
    {
        static ErrorOverlay I;
        readonly System.Collections.Generic.List<string> lines = new System.Collections.Generic.List<string>();
        bool hidden; GUIStyle style;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Init()
        {
            if (Application.isEditor || I) return;
            var go = new GameObject("MF_ErrorOverlay"); DontDestroyOnLoad(go);
            I = go.AddComponent<ErrorOverlay>();
            Application.logMessageReceived += I.OnLog;
        }

        void OnLog(string msg, string stack, LogType type)
        {
            if (type != LogType.Exception || lines.Count >= 6) return;
            var first = (stack ?? "").Split('\n')[0].Trim();
            lines.Add(msg + (first.Length > 0 ? "  @ " + first : ""));
            hidden = false;
        }

        void OnGUI()
        {
            if (hidden || lines.Count == 0) return;
            if (style == null) style = new GUIStyle(GUI.skin.box) { alignment = TextAnchor.UpperLeft, wordWrap = true, fontSize = 14, richText = false };
            style.normal.textColor = new Color(1f, .75f, .6f);
            var r = new Rect(10, 130, Mathf.Min(Screen.width - 20, 900), 26 + 22 * lines.Count);
            if (GUI.Button(r, "ERROR (click to hide) - please report this:\n" + string.Join("\n", lines), style)) hidden = true;
        }
    }
}
