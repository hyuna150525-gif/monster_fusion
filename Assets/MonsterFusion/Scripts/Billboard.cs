using UnityEngine;

namespace MonsterFusion
{
    /// <summary>Keeps a world-space element facing the main camera (yaw only).</summary>
    public class Billboard : MonoBehaviour
    {
        void LateUpdate()
        {
            var cam = Camera.main; if (!cam) return;
            Vector3 d = transform.position - cam.transform.position; d.y = 0;
            if (d.sqrMagnitude > 1e-4f) transform.rotation = Quaternion.LookRotation(d);
        }
    }
}
