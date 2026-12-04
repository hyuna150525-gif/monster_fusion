using UnityEngine;

namespace MonsterFusion
{
    /// <summary>
    /// Wandering behaviour for a creature in the biodome: picks destinations, avoids rocks and trees
    /// with whisker casts, follows the terrain, pauses to rest or sniff, and watches the player.
    /// </summary>
    public class MonsterAgent : MonoBehaviour
    {
        public MonsterInst M { get; private set; }
        Habitat home;
        CreatureRig rig;
        Transform visual;
        Vector3 target;
        float speed, wait, yawVel, lastYaw;
        enum State { Walk, Rest }
        State state;

        public void Init(Habitat h, MonsterInst m, bool walkIn)
        {
            home = h; M = m;
            var vis = MonsterFactory.Build(m, transform);
            visual = vis.transform;
            rig = vis.GetComponentInChildren<CreatureRig>();
            if (walkIn) { target = transform.position + transform.forward * (4f + m.S.size); state = State.Walk; }
            else { state = State.Rest; wait = Random.Range(.5f, 4f); }
            lastYaw = transform.eulerAngles.y;
        }

        void Update()
        {
            if (M == null) return;
            var s = M.S;
            float dt = Time.deltaTime;
            float wantSpeed = 0;

            if (state == State.Rest)
            {
                wait -= dt;
                if (wait <= 0) { target = PickTarget(); state = State.Walk; }
            }
            else
            {
                Vector3 to = target - transform.position; to.y = 0;
                float dist = to.magnitude;
                if (dist < Mathf.Max(.6f, s.size * .3f)) { state = State.Rest; wait = Random.Range(2f, 7f); }
                else
                {
                    Vector3 dir = to / dist;
                    dir = Avoid(dir, s);
                    float yaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
                    // big animals turn slowly
                    float turn = Mathf.Lerp(140f, 35f, Mathf.Clamp01(s.size / 8f));
                    float cur = transform.eulerAngles.y;
                    float ny = Mathf.MoveTowardsAngle(cur, yaw, turn * dt);
                    transform.rotation = Quaternion.Euler(0, ny, 0);
                    float align = Mathf.Clamp01(Vector3.Dot(transform.forward, dir));
                    wantSpeed = s.speed * Mathf.Lerp(.15f, 1f, align) * Mathf.Clamp01(dist / 1.5f);
                }
            }

            speed = Mathf.MoveTowards(speed, wantSpeed, (wantSpeed > speed ? 1.2f : 2.5f) * dt);
            Vector3 next = transform.position + transform.forward * speed * dt;
            next = home.ClampInside(next, s.size * .5f);
            if (home.Ground(next, out var g, out var n))
            {
                transform.position = new Vector3(next.x, Mathf.Lerp(transform.position.y, g.y, 1 - Mathf.Exp(-10 * dt)), next.z);
                // pitch the visual to the slope (smoothed), limited for long bodies
                var slope = Quaternion.FromToRotation(Vector3.up, Vector3.Slerp(Vector3.up, n, .6f));
                visual.rotation = Quaternion.Slerp(visual.rotation, slope * transform.rotation, 1 - Mathf.Exp(-5 * dt));
            }

            float y = transform.eulerAngles.y;
            float yawRate = Mathf.DeltaAngle(lastYaw, y) / Mathf.Max(dt, 1e-4f); lastYaw = y;
            yawVel = Mathf.Lerp(yawVel, yawRate, 1 - Mathf.Exp(-6 * dt));
            if (rig)
            {
                rig.speed = speed; rig.turnRate = yawVel;
                var cam = Camera.main;
                rig.lookTarget = cam && (cam.transform.position - transform.position).sqrMagnitude < 100f ? cam.transform.position : (Vector3?)null;
            }
        }

        Vector3 PickTarget()
        {
            for (int i = 0; i < 12; i++)
            {
                var p = home.RandomPoint();
                if (!Physics.SphereCast(transform.position + Vector3.up * (M.S.size * .3f + .3f), M.S.size * .25f, (p - transform.position).normalized,
                        out _, Vector3.Distance(p, transform.position), home.obstacles, QueryTriggerInteraction.Ignore))
                    return p;
            }
            return home.RandomPoint();
        }

        Vector3 Avoid(Vector3 dir, Traits s)
        {
            float look = 1.5f + s.size * .6f;
            Vector3 o = transform.position + Vector3.up * (s.size * .25f + .3f);
            float r = Mathf.Max(.2f, s.size * .2f);
            if (!Physics.SphereCast(o, r, dir, out _, look, home.obstacles, QueryTriggerInteraction.Ignore)) return dir;
            foreach (float a in new[] { 35f, -35f, 70f, -70f, 110f, -110f })
            {
                var d = Quaternion.Euler(0, a, 0) * dir;
                if (!Physics.SphereCast(o, r, d, out _, look, home.obstacles, QueryTriggerInteraction.Ignore)) return d;
            }
            target = PickTarget();
            return -transform.forward;
        }
    }
}
