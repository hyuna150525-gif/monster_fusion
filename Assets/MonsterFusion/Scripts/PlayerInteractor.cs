using UnityEngine;
using UnityEngine.InputSystem;

namespace MonsterFusion
{
    /// <summary>Finds the closest station in front of the player and opens its panel.</summary>
    public class PlayerInteractor : MonoBehaviour
    {
        public Interactable Current { get; private set; }
        Interactable[] all;

        void Start() => Refresh();
        public void Refresh() => all = FindObjectsByType<Interactable>(FindObjectsSortMode.None);

        void Update()
        {
            var gm = GameManager.I;
            if (gm == null || gm.UIBlocking) { Current = null; return; }

            Interactable best = null; float bestScore = float.MaxValue;
            foreach (var it in all)
            {
                if (!it || !it.isActiveAndEnabled) continue;
                Vector3 d = it.transform.position - transform.position; d.y = 0;
                float dist = d.magnitude;
                if (dist > it.radius) continue;
                float facing = dist < .01f ? 1 : Vector3.Dot(transform.forward, d / dist);
                if (facing < -.2f) continue;
                float score = dist - facing;
                if (score < bestScore) { bestScore = score; best = it; }
            }
            Current = best;

            var kb = Keyboard.current;
            bool tap = MobileControls.Active && MobileControls.TakeInteract();
            if (best && GameUI.I && (tap || (kb != null && kb.eKey.wasPressedThisFrame))) GameUI.I.Open(best.station);
        }
    }
}
