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
        enum State { Walk, Rest, Fly, Perch }
        State state;
        // flight to and from a perch (winged monsters): start/end points of the arc and its progress
        Vector3 flyFrom, flyTo; float flyK, flyDur, flyArc, perchCool, flickT, height;
        bool landing;
        Transform head;

        public void Init(Habitat h, MonsterInst m, bool walkIn)
        {
            home = h; M = m;
            var vis = MonsterFactory.Build(m, transform);
            visual = vis.transform;
            rig = vis.GetComponentInChildren<CreatureRig>();
            if (walkIn) { target = transform.position + transform.forward * (4f + m.S.size); state = State.Walk; }
            else { state = State.Rest; wait = Random.Range(.5f, 4f); }
            lastYaw = transform.eulerAngles.y;
            height = Mathf.Max(.5f, MonsterFactory.BoneBounds(visual).size.y);
            head = Tongue.FindHead(visual);
            perchCool = Random.Range(6f, 20f); flickT = Random.Range(2f, 6f);
        }

        Vector3 TongueRoot => head ? head.position + visual.forward * height * .15f : transform.position + Vector3.up * height * .6f + visual.forward * M.S.size * .45f;

        void Update()
        {
            if (M == null) return;
            var s = M.S;
            float dt = Time.deltaTime;
            float wantSpeed = 0;

            perchCool -= dt;
            // a tongue gene: flick it out now and then while idling or ambling
            if (!string.IsNullOrEmpty(M.g.tongue) && speed < .6f && state != State.Fly && (flickT -= dt) <= 0)
            {
                flickT = Random.Range(3f, 9f);
                Tongue.Flick(visual, () => TongueRoot, height, new Color(.92f, .42f, .52f));
                if (Random.value < .35f) Invoke(nameof(Flick2), .45f);      // sometimes a double lick
            }
            if (state == State.Fly) { FlyUpdate(dt); return; }
            if (state == State.Perch)
            {
                wait -= dt;
                if (rig) { rig.speed = 0; rig.turnRate = 0; rig.flying = false; }
                if (wait <= 0) TakeOff(LandingSpot(), true);
                return;
            }
            if (state == State.Rest)
            {
                wait -= dt;
                if (wait <= 0)
                {
                    // winged monsters sometimes fly up to a branch (big ones settle on a stump or fallen trunk)
                    if (!string.IsNullOrEmpty(M.g.wing) && perchCool <= 0 && Random.value < .45f && home.FindPerch(s.size > 2.6f, transform.position, out var perch))
                        TakeOff(perch, false);
                    else { target = PickTarget(); state = State.Walk; }
                }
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

        void Flick2() { if (this && state != State.Fly) Tongue.Flick(visual, () => TongueRoot, height, new Color(.92f, .42f, .52f)); }

        Vector3 LandingSpot()
        {
            var p = transform.position + Quaternion.Euler(0, Random.Range(-60f, 60f), 0) * transform.forward * Random.Range(3f, 6f);
            p = home.ClampInside(p, M.S.size * .5f + .5f);
            home.Ground(p, out var g, out _);
            return g;
        }

        void TakeOff(Vector3 to, bool down)
        {
            flyFrom = transform.position; flyTo = to; flyK = 0; landing = down;
            float dist = Vector3.Distance(flyFrom, flyTo);
            flyDur = Mathf.Clamp(dist / Mathf.Clamp(M.S.speed * 1.4f, 2.5f, 6f), 1.4f, 6f);
            flyArc = Mathf.Max(1.2f, dist * .25f) + (down ? .5f : 1.5f);
            state = State.Fly;
        }

        void FlyUpdate(float dt)
        {
            float prevY = transform.position.y;
            flyK = Mathf.Min(1f, flyK + dt / flyDur);
            float e = Mathf.SmoothStep(0, 1, flyK);
            var p = Vector3.Lerp(flyFrom, flyTo, e) + Vector3.up * flyArc * Mathf.Sin(flyK * Mathf.PI);
            Vector3 dir = flyTo - flyFrom; dir.y = 0;
            if (dir.sqrMagnitude > .01f)
            {
                float yaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
                transform.rotation = Quaternion.Euler(0, Mathf.MoveTowardsAngle(transform.eulerAngles.y, yaw, 240f * dt), 0);
            }
            transform.position = p;
            visual.rotation = Quaternion.Slerp(visual.rotation, transform.rotation, 1 - Mathf.Exp(-6 * dt));
            float y = transform.eulerAngles.y;
            float yawRate = Mathf.DeltaAngle(lastYaw, y) / Mathf.Max(dt, 1e-4f); lastYaw = y;
            if (rig)
            {
                bool air = flyK > .06f && flyK < .97f;
                rig.flying = air; rig.climb = (p.y - prevY) / Mathf.Max(dt, 1e-4f);
                rig.speed = air ? 0 : 1f; rig.turnRate = yawRate;
            }
            speed = 0;
            if (flyK >= 1f)
            {
                if (rig) rig.flying = false;
                if (landing) { state = State.Rest; wait = Random.Range(1f, 3f); perchCool = Random.Range(15f, 35f); }
                else { state = State.Perch; wait = Random.Range(7f, 16f); transform.rotation = Quaternion.Euler(0, Random.Range(0, 360f), 0); }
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
