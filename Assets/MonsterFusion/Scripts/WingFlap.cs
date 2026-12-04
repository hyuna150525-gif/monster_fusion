using UnityEngine;

namespace MonsterFusion
{
    /// <summary>Animates a mounted wing (or gill) about the socket's forward axis. Wings follow the creature rig's
    /// flight state: powerful asymmetric beats while climbing, held out and gliding when descending, raised and
    /// swept back on the ground. Gills pulse gently. sign mirrors the right-side copy.</summary>
    public class WingFlap : MonoBehaviour
    {
        float sign = 1, amount = 1, phase;
        CreatureRig rig;
        Quaternion rest;

        public void Init(float s, float k) { sign = s; amount = k; phase = Random.value * 3f; rest = transform.localRotation; }

        void Start() => rig = GetComponentInParent<CreatureRig>();

        void LateUpdate()
        {
            if (amount < .5f || !rig)
            {
                // gill flaps: a quick breathing pulse
                phase += Time.deltaTime * 1.4f * Mathf.PI * 2;
                float g = -10f * amount + Mathf.Sin(phase) * 14f * amount;
                transform.localRotation = rest * Quaternion.AngleAxis(g * sign, Vector3.forward);
                return;
            }
            // socket frame: Z = body forward, Y = out of the skin; a positive angle about Z lowers the wing
            // the mount holds the wing raised; in flight it spreads out toward horizontal and beats about that
            float up = rig.WingAngle - 6f - 48f * rig.FlyBlend;
            transform.localRotation = rest * Quaternion.AngleAxis(-up * sign, Vector3.forward) * Quaternion.AngleAxis(rig.WingSweep * .6f * sign, Vector3.right);
        }
    }
}
