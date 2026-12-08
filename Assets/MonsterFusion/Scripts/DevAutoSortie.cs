#if MF_AUTOSORTIE
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace MonsterFusion
{
    /// <summary>Diagnostic builds only (MF_AUTOSORTIE): a few seconds after the Lab loads, sorties a monster
    /// through GameManager.Sortie exactly like the release gate button, so the browser console shows what breaks.
    /// URL "?coop" sorties two monsters, "?possess" uses the possession machine.</summary>
    public class DevAutoSortie : MonoBehaviour
    {
        static bool done;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Hook()
        {
            if (done || SceneManager.GetActiveScene().name != "Lab") return;
            done = true;
            var go = new GameObject("DevAutoSortie"); DontDestroyOnLoad(go); go.AddComponent<DevAutoSortie>();
        }

        IEnumerator Start()
        {
            yield return new WaitForSeconds(6f);
            var gm = GameManager.I;
            Debug.Log("[AutoSortie] gm=" + (gm != null) + " url=" + Application.absoluteURL);
            if (gm == null) yield break;
            var rnd = new System.Random(7);
            while (gm.D.owned.Count < 2)
                gm.D.owned.Add(new MonsterInst { uid = gm.D.nextUid++, g = MonsterDB.Wild(100f, true, rnd) });
            string url = Application.absoluteURL ?? "", why;
            bool ok;
            if (url.Contains("possess")) ok = gm.Possess(gm.D.owned[0], out why);
            else ok = gm.Sortie(gm.D.owned[0], Combat.Bosses[0], out why, url.Contains("coop") ? gm.D.owned[1] : null);
            Debug.Log("[AutoSortie] sortie=" + ok + " " + why);
            yield return new WaitForSeconds(5f);
            var bm = BattleManager.I;
            Debug.Log("[AutoSortie] scene=" + SceneManager.GetActiveScene().name + " bm=" + (bm != null) + (bm != null ? " pilots=" + bm.Pilots.Count : ""));
            for (int i = 0; i < 6; i++) { yield return new WaitForSeconds(10f); Debug.Log("[AutoSortie] alive t=" + Time.time.ToString("0")); }
        }
    }
}
#endif
