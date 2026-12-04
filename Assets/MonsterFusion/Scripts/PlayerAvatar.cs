using System.Collections.Generic;
using UnityEngine;

namespace MonsterFusion
{
    /// <summary>
    /// The researcher the player controls (Resources/Player/researcher.fbx, built in Blender).
    /// Replaces the temporary capsule and animates the humanoid rig procedurally: walk/run cycle driven by the
    /// controller's speed (legs swing and fold, arms counter-swing, hips bob and twist), breathing and idle
    /// glances when standing, a tucked pose in the air. Rotations are applied in the character's own axes,
    /// so the FBX bone orientation does not matter.
    /// </summary>
    [DefaultExecutionOrder(100)]
    public class PlayerAvatar : MonoBehaviour
    {
        PlayerController pc; CharacterController cc;
        Transform model;
        Transform hips, spine, chest, neck, head;
        readonly Transform[] upper = new Transform[2], fore = new Transform[2], hand = new Transform[2],
                             thigh = new Transform[2], shin = new Transform[2], foot = new Transform[2];
        readonly Dictionary<Transform, Quaternion> rest = new Dictionary<Transform, Quaternion>();
        readonly Dictionary<Transform, Quaternion> restRel = new Dictionary<Transform, Quaternion>();
        Vector3 hipsRest;
        float phase, breath, air, look, offGround;
        bool ready;
        public static float DebugSpeed = -1;      // test hook: force a ground speed (m/s)

        void Start()
        {
            pc = GetComponent<PlayerController>(); cc = GetComponent<CharacterController>();
            var prefab = Resources.Load<GameObject>("Player/researcher");
            if (!prefab) return;
            var temp = transform.Find("TEMP_ResearcherPlaceholder");
            if (temp) temp.gameObject.SetActive(false);
            model = Instantiate(prefab, transform, false).transform;
            model.name = "Researcher";
            foreach (var t in model.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = gameObject.layer;
            foreach (var r in model.GetComponentsInChildren<SkinnedMeshRenderer>()) { r.updateWhenOffscreen = true; }
            var map = new Dictionary<string, Transform>();
            foreach (var t in model.GetComponentsInChildren<Transform>(true)) map[t.name.ToLowerInvariant()] = t;
            Transform B(string n) => map.TryGetValue(n, out var t) ? t : null;
            hips = B("hips"); spine = B("spine"); chest = B("chest"); neck = B("neck"); head = B("head");
            string[] side = { "l", "r" };
            for (int i = 0; i < 2; i++)
            {
                upper[i] = B("upperarm_" + side[i]); fore[i] = B("forearm_" + side[i]); hand[i] = B("hand_" + side[i]);
                thigh[i] = B("thigh_" + side[i]); shin[i] = B("shin_" + side[i]); foot[i] = B("foot_" + side[i]);
            }
            if (!hips) return;
            foreach (var t in model.GetComponentsInChildren<Transform>(true))
            {
                rest[t] = t.localRotation;
                restRel[t] = Quaternion.Inverse(transform.rotation) * t.rotation;   // character axes = the player root (the FBX root carries an axis rotation)
            }
            hipsRest = hips.localPosition;
            ready = true;
        }

        /// <summary>Rest pose rotated by pitch (about the character's right axis), yaw (up) and roll (forward).</summary>
        void Pose(Transform t, float pitch, float yaw = 0, float roll = 0)
        {
            if (!t) return;
            var rr = restRel[t];
            var q = Quaternion.AngleAxis(yaw, Vector3.up) * Quaternion.AngleAxis(pitch, Vector3.right) * Quaternion.AngleAxis(roll, Vector3.forward);
            t.localRotation = rest[t] * (Quaternion.Inverse(rr) * q * rr);
        }

        void LateUpdate()
        {
            if (!ready) return;
            float dt = Time.deltaTime;
            float speed = DebugSpeed >= 0 ? DebugSpeed : pc ? pc.Speed01 * pc.runSpeed : 0;
            // CharacterController.isGrounded flickers on slopes and steps: also probe for ground just below the feet,
            // and only count as airborne after a short time off the ground
            bool grounded = DebugSpeed >= 0 || !cc || cc.isGrounded ||
                            Physics.Raycast(transform.position + Vector3.up * .3f, Vector3.down, .65f, ~(1 << 2), QueryTriggerInteraction.Ignore);
            offGround = grounded ? 0 : offGround + dt;
            bool airborne = offGround > .18f;
            air = Mathf.MoveTowards(air, airborne ? 1 : 0, dt * (airborne ? 4 : 8));
            float run = Mathf.Clamp01((speed - pc.walkSpeed) / Mathf.Max(.1f, pc.runSpeed - pc.walkSpeed));
            float moving = Mathf.Clamp01(speed / Mathf.Max(.1f, pc.walkSpeed));
            // phase advances with distance travelled: one gait cycle (two steps) covers ~1.25 m walking, ~2.4 m running,
            // shorter at a slow shuffle — cadence ~105 steps/min walking, ~165 running
            float cycleLen = Mathf.Lerp(.75f, 1.25f, moving) * Mathf.Lerp(1f, 1.9f, run);
            phase += dt * speed / cycleLen * (1 - air);
            breath += dt * Mathf.Lerp(.28f, .7f, run);
            float u = Mathf.Repeat(phase, 1f);
            float b = Mathf.Sin(breath * Mathf.PI * 2);

            // joint angles from human gait curves (heel strike at 0 %), blended walk → run and scaled toward the
            // standing pose at low speed
            float Hip(float x) => Mathf.Lerp(Cyc(x, WalkHip), Cyc(x, RunHip), run);
            float Knee(float x) => Mathf.Lerp(Cyc(x, WalkKnee), Cyc(x, RunKnee), run);
            float Ankle(float x) => Mathf.Lerp(Cyc(x, WalkAnkle), Cyc(x, RunAnkle), run);
            float[] hipA = new float[2], kneeA = new float[2], ankA = new float[2];
            for (int i = 0; i < 2; i++)
            {
                float x = Mathf.Repeat(u + i * .5f, 1f);                       // right leg half a cycle later
                hipA[i] = Hip(x) * moving; kneeA[i] = Mathf.Lerp(3f, Knee(x), moving); ankA[i] = Ankle(x) * moving;
            }

            // pelvis: lowest at heel strike (double support), highest mid-stance; shifts over the stance leg,
            // rotates forward with the swinging leg and drops a little on the swing side
            hips.localPosition = hipsRest;
            float vert = run < .5f ? -Mathf.Cos(u * Mathf.PI * 4) : -Mathf.Cos((u - .15f) * Mathf.PI * 4);
            float bob = vert * Mathf.Lerp(.022f, .04f, run) * moving - run * .05f;
            float shift = -Mathf.Sin(u * Mathf.PI * 2) * .022f * moving * (1 - run * .6f);
            hips.position += transform.up * bob + transform.right * shift;
            float pelvisYaw = (hipA[0] - hipA[1]) * .12f;
            float pelvisRoll = Mathf.Sin(u * Mathf.PI * 4) * 2.5f * moving * (1 - run * .5f);
            Pose(hips, run * 6f, pelvisYaw, pelvisRoll);
            Pose(spine, -run * 2f + b * .6f, -pelvisYaw * .6f, -pelvisRoll * .5f);
            Pose(chest, -run * 3f - b * 1.4f, -pelvisYaw * .9f, -pelvisRoll * .3f);
            look += dt * .3f;
            float headSteady = -bob * 40f;                                      // the head stays level while the body bobs
            Pose(neck, run * 3f + b * .5f + headSteady * .5f, Mathf.Sin(look) * 6f * (1 - moving) + pelvisYaw * .5f, 0);
            Pose(head, run * 2f + headSteady * .5f, Mathf.Sin(look * .7f + 1) * 8f * (1 - moving) + pelvisYaw * .3f, 0);

            for (int i = 0; i < 2; i++)
            {
                // legs: hip flexion swings the thigh forward (negative pitch), knee folds, ankle keeps the sole level
                // in stance and points the toes after push-off
                float thighP = -hipA[i] * (1 - air) - air * (i == 0 ? 30f : 8f);
                float knee = kneeA[i] * (1 - air) + air * (i == 0 ? 60f : 25f);
                Pose(thigh[i], thighP);
                Pose(shin[i], knee);
                Pose(foot[i], (-(thighP + knee) - ankA[i]) * (1 - air) - air * 12f);
                // arms: counter-swing to the leg on the same side, elbows bend more as the arm comes forward
                int o = 1 - i;
                float armSwing = (hipA[i] - 8f * moving) * Mathf.Lerp(.55f, .9f, run);      // + = arm back when this leg is forward
                // the model's rest pose holds the arms ~19 deg out; bring them in close to the body (~7 deg walking,
                // ~9 running). Roll about forward: + moves an arm to the character's right, so outward = - on the left.
                float abduct = Mathf.Lerp(7f, 9f, run) + air * 14f - 19f;
                float roll = (i == 0 ? -1 : 1) * abduct;
                Pose(upper[i], armSwing * (1 - air) - air * 30f, (i == 0 ? -1 : 1) * (2f + run * 2f), roll);
                float fwdArm = Mathf.Max(0, -armSwing);
                // elbow bends forward; when running the forearms also angle in toward the body's midline
                Pose(fore[i], -(12f + Mathf.Lerp(8f, 70f, run) * moving + fwdArm * .7f + air * 35f + b * 1.5f), (i == 0 ? 1 : -1) * 14f * run * moving);
                Pose(hand[i], -6f - 6f * moving, 0, 0);
                _ = o;
            }
        }

        // gait curves sampled every 10 % of the cycle, starting at heel strike (degrees)
        static readonly float[] WalkHip = { 28f, 25f, 17f, 9f, 1f, -8f, -6f, 9f, 22f, 28f };
        static readonly float[] WalkKnee = { 4f, 16f, 13f, 7f, 5f, 12f, 36f, 58f, 40f, 10f };
        static readonly float[] WalkAnkle = { 0f, -6f, 2f, 8f, 10f, 4f, -16f, -8f, 2f, 2f };
        static readonly float[] RunHip = { 36f, 26f, 11f, -3f, -12f, -6f, 20f, 44f, 50f, 44f };
        static readonly float[] RunKnee = { 22f, 38f, 30f, 20f, 18f, 45f, 88f, 102f, 78f, 40f };
        static readonly float[] RunAnkle = { 6f, 16f, 12f, -4f, -24f, -14f, 0f, 4f, 6f, 6f };

        /// <summary>Periodic Catmull-Rom through evenly spaced samples (smooth, no stops at the keys).</summary>
        static float Cyc(float x, float[] k)
        {
            int n = k.Length; float f = x * n; int i = Mathf.FloorToInt(f); float t = f - i;
            float p0 = k[(i - 1 + n) % n], p1 = k[i % n], p2 = k[(i + 1) % n], p3 = k[(i + 2) % n];
            return .5f * (2 * p1 + (-p0 + p2) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t * t + (-p0 + 3 * p1 - 3 * p2 + p3) * t * t * t);
        }
    }
}
