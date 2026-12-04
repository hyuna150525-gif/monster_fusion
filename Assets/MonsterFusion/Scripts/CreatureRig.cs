using System.Collections.Generic;
using UnityEngine;

namespace MonsterFusion
{
    /// <summary>
    /// Procedural, biology-driven animation for creature models.
    /// Bone naming convention used by the Blender rigs:
    ///   spine_0..n (hips → chest), neck_0..n, head, jaw, tail_0..n,
    ///   leg_FL_0/1/2, leg_FR_*, leg_BL_*, leg_BR_*, leg_ML_*, leg_MR_* (upper, lower, foot).
    ///   Extra heads (hydra): neckL_i / headL / jawL, neckR_i / headR / jawR.
    /// All rotations are expressed in the creature's own axes (right / up / forward), so the bones'
    /// local orientation from the FBX does not matter.
    /// On top of the gait, <see cref="Act"/> plays keyframed attack motions (anticipation → strike → recovery)
    /// that move the whole body, spine, necks, jaws, tails and legs — each move has its own character.
    /// </summary>
    [DefaultExecutionOrder(-10)]
    public class CreatureRig : MonoBehaviour
    {
        public bool swimming, flying;   // set by the pilot / boss AI: blends to swim strokes or a flight pose
        public float climb;             // vertical speed (m/s) while flying: climbing beats vs gliding
        public bool running;            // sprinting: switches to the run gait (gallop / bound / tripod sprint)
        float runK;
        /// <summary>Speed (rig units) of a normal walk; callers scale their speed to it.</summary>
        public float WalkSpeed => walkSpeed;
        float swimK, flyK, swimPh, flapPh, flapAmpK;
        /// <summary>Wing elevation (deg, + = up) and sweep (deg, + = back), read by WingFlap for wing ornaments.</summary>
        public float WingAngle { get; private set; }
        public float WingSweep { get; private set; }
        public float FlyBlend => flyK;
        readonly List<(Transform t, float side)> wingBones = new List<(Transform, float)>(), finBones = new List<(Transform, float)>();
        public float speed;         // current ground speed (m/s), set by MonsterAgent
        public float turnRate;      // deg/s, positive = turning right
        public Vector3? lookTarget; // world point the head tracks
        public bool inTank;         // floating in liquid: slow, suspended motion

        Body body; float size = 2f, walkSpeed = 1f, halfLen = 1f; bool ready;
        float phase, breath, stride;
        readonly List<Transform> spine = new List<Transform>(), tail = new List<Transform>();
        readonly List<List<Transform>> extraTails = new List<List<Transform>>();
        class Neck { public List<Transform> bones = new List<Transform>(); public Transform head, jaw; public float offset; public int index; }
        readonly List<Neck> necks = new List<Neck>();
        class Leg
        {
            public Transform a, b, c; public float offset, side, walkOff, trotOff, runOff, swing, lift, ph; public bool sprawl, tentacle, front;
            public List<Transform> chain = new List<Transform>();
        }
        readonly List<Leg> legs = new List<Leg>();
        readonly Dictionary<Transform, Quaternion> rest = new Dictionary<Transform, Quaternion>();
        readonly Dictionary<Transform, Quaternion> restRel = new Dictionary<Transform, Quaternion>();
        Vector3 baseScale, basePos, lastScale;
        Quaternion baseRot;

        // ─────────────────────────── attack / emote motions ───────────────────────────
        enum Ch { Lunge, Rise, Pitch, Yaw, Roll, Squash, Neck, HeadYaw, Jaw, TailLift, TailSwing, TailWhip, Reach, Crouch, Tent, Arch, Twist, Shake, Spin, Peck }
        const int ChN = 20;

        class Motion
        {
            public float dur, hit;
            public readonly float[][] keys = new float[ChN][];
        }

        static Dictionary<string, Motion> motions;

        static void M(string name, float dur, float hit, params (Ch c, float[] k)[] ch)
        {
            var m = new Motion { dur = dur, hit = hit };
            foreach (var (c, k) in ch) m.keys[(int)c] = k;
            motions[name] = m;
        }
        static (Ch, float[]) C(Ch c, params float[] k) => (c, k);

        /// <summary>Signs: Lunge/Rise in body sizes; Pitch + = nose up; Neck + = head down; Jaw + = open;
        /// TailLift + = tail up; Reach + = front legs forward; Crouch + = legs fold; Arch + = back arched up.</summary>
        static void BuildMotions()
        {
            motions = new Dictionary<string, Motion>();
            // ── heads ──
            M("bite", .6f, .42f,                        // draw back with jaws wide, then a snapping lunge
                C(Ch.Lunge, 0, 0, .3f, -.06f, .45f, .17f, .7f, .05f, 1, 0),
                C(Ch.Neck, 0, 0, .3f, -14, .45f, 24, .75f, 6, 1, 0),
                C(Ch.Jaw, 0, 0, .3f, 34, .44f, 40, .5f, 0, 1, 0),
                C(Ch.Pitch, 0, 0, .3f, 4, .45f, -5, 1, 0),
                C(Ch.Crouch, 0, 0, .3f, 10, .45f, -6, 1, 0));
            M("snap", .42f, .28f,                       // quick side-to-side snaps (alternating side each call)
                C(Ch.Lunge, 0, 0, .2f, -.02f, .32f, .1f, 1, 0),
                C(Ch.Neck, 0, 0, .2f, -6, .32f, 16, 1, 0),
                C(Ch.HeadYaw, 0, 0, .2f, -14, .35f, 16, 1, 0),
                C(Ch.Jaw, 0, 0, .2f, 30, .32f, 0, .55f, 8, 1, 0),
                C(Ch.Twist, 0, 0, .2f, -5, .35f, 6, 1, 0));
            M("peck", .5f, .25f,                        // hooked beak hammering down
                C(Ch.Peck, 0, 0, .12f, 1, .85f, 1, 1, 0),
                C(Ch.Arch, 0, 0, .15f, 4, .8f, 4, 1, 0),
                C(Ch.Jaw, 0, 0, .15f, 12, .85f, 12, 1, 0),
                C(Ch.Lunge, 0, 0, .25f, .05f, 1, 0));
            M("headbutt", .8f, .55f,                    // head lowered, rear legs coil, then a ram
                C(Ch.Lunge, 0, 0, .4f, -.1f, .55f, .26f, .8f, .08f, 1, 0),
                C(Ch.Neck, 0, 0, .4f, 30, .55f, 36, 1, 0),
                C(Ch.Pitch, 0, 0, .4f, -8, .55f, -12, 1, 0),
                C(Ch.Crouch, 0, 0, .4f, 22, .55f, -8, 1, 0),
                C(Ch.Squash, 0, 0, .4f, -.05f, .55f, .04f, 1, 0));
            M("spit", .7f, .45f,                        // rear back, gullet swells, thrust the head forward
                C(Ch.Pitch, 0, 0, .35f, 12, .48f, -6, 1, 0),
                C(Ch.Neck, 0, 0, .35f, -28, .48f, 18, .75f, 4, 1, 0),
                C(Ch.Jaw, 0, 0, .3f, 10, .45f, 46, .7f, 20, 1, 0),
                C(Ch.Rise, 0, 0, .35f, .01f, .5f, 0, 1, 0),
                C(Ch.Squash, 0, 0, .35f, .06f, .48f, -.03f, 1, 0),
                C(Ch.Lunge, 0, 0, .35f, -.05f, .48f, .08f, 1, 0));
            M("flash", .8f, .5f,                        // angler: lure dipped, then a convulsive jerk upward
                C(Ch.Neck, 0, 0, .4f, 22, .5f, -24, 1, 0),
                C(Ch.Jaw, 0, 0, .4f, 6, .5f, 50, 1, 0),
                C(Ch.Pitch, 0, 0, .4f, -6, .5f, 10, 1, 0),
                C(Ch.Shake, 0, 0, .45f, 1, .7f, 0),
                C(Ch.Squash, 0, 0, .4f, -.05f, .52f, .07f, 1, 0));
            M("thrash", .8f, .38f,                      // bite and saw the head side to side
                C(Ch.Lunge, 0, 0, .25f, -.04f, .38f, .15f, .85f, .06f, 1, 0),
                C(Ch.Neck, 0, 0, .25f, -10, .38f, 22, .85f, 14, 1, 0),
                C(Ch.Jaw, 0, 0, .25f, 40, .38f, 4, .85f, 4, 1, 0),
                C(Ch.Shake, 0, 0, .4f, 1, .85f, 1, 1, 0));
            M("pincer", .65f, .42f,                     // mandibles splay, body rocks forward and clamps
                C(Ch.Jaw, 0, 0, .3f, 42, .42f, -4, 1, 0),
                C(Ch.Lunge, 0, 0, .3f, -.05f, .42f, .14f, 1, 0),
                C(Ch.Pitch, 0, 0, .3f, 6, .42f, -8, 1, 0),
                C(Ch.Crouch, 0, 0, .3f, 14, .42f, -4, 1, 0),
                C(Ch.Arch, 0, 0, .3f, 6, .45f, -4, 1, 0));
            // ── tails ──
            M("whip", .65f, .4f,                        // body winds one way, tail lashes the other
                C(Ch.Twist, 0, 0, .3f, -14, .45f, 20, 1, 0),
                C(Ch.Yaw, 0, 0, .3f, -18, .45f, 30, 1, 0),
                C(Ch.TailSwing, 0, 0, .3f, -40, .45f, 60, .7f, 20, 1, 0),
                C(Ch.TailLift, 0, 0, .3f, 14, .45f, 4, 1, 0),
                C(Ch.Crouch, 0, 0, .3f, 8, 1, 0));
            M("slash", .5f, .3f,                        // crescent tail cuts horizontally, fast
                C(Ch.Yaw, 0, 0, .18f, 20, .35f, -45, 1, 0),
                C(Ch.TailSwing, 0, 0, .18f, 35, .35f, -70, .6f, -10, 1, 0),
                C(Ch.Roll, 0, 0, .18f, -6, .35f, 8, 1, 0));
            M("spin", .9f, .5f,                         // full turn on the spot with the tail fanned out
                C(Ch.Spin, 0, 0, .15f, -.03f, .75f, 1, 1, 1),
                C(Ch.Crouch, 0, 0, .15f, 18, .75f, 12, 1, 0),
                C(Ch.TailLift, 0, 0, .15f, 18, .75f, 18, 1, 0),
                C(Ch.TailSwing, 0, 0, .15f, 15, .4f, 30, .75f, 30, 1, 0),
                C(Ch.Squash, 0, 0, .15f, -.05f, .75f, -.03f, 1, 0));
            M("slam", 1f, .6f,                          // rear up, raise the club overhead, smash down
                C(Ch.Pitch, 0, 0, .45f, 16, .6f, -7, .8f, -3, 1, 0),
                C(Ch.Rise, 0, 0, .45f, .015f, .6f, -.015f, 1, 0),
                C(Ch.TailLift, 0, 0, .45f, 70, .6f, -30, .8f, -10, 1, 0),
                C(Ch.Arch, 0, 0, .45f, -6, .6f, 10, 1, 0),
                C(Ch.Squash, 0, 0, .55f, .02f, .62f, -.09f, .8f, 0, 1, 0),
                C(Ch.Reach, 0, 0, .45f, 20, .6f, -6, 1, 0));
            M("breach", 1f, .62f,                       // fluke: heave up, tail sweeps down like a whale
                C(Ch.Rise, 0, 0, .45f, .14f, .62f, -.03f, 1, 0),
                C(Ch.Pitch, 0, 0, .45f, -10, .62f, 8, 1, 0),
                C(Ch.TailLift, 0, 0, .45f, 55, .62f, -40, .85f, -8, 1, 0),
                C(Ch.Arch, 0, 0, .45f, 12, .62f, -8, 1, 0),
                C(Ch.Squash, 0, 0, .58f, 0, .64f, -.08f, .85f, 0, 1, 0));
            M("flick", .7f, .45f,                       // turn side-on and fling the tail tip
                C(Ch.Yaw, 0, 0, .3f, 40, .5f, -10, 1, 0),
                C(Ch.TailSwing, 0, 0, .3f, 50, .45f, -55, .7f, -15, 1, 0),
                C(Ch.TailLift, 0, 0, .3f, 35, .45f, 10, 1, 0),
                C(Ch.TailWhip, 0, 0, .45f, 1, .8f, 0));
            M("shove", .55f, .35f,                      // shoulder check
                C(Ch.Lunge, 0, 0, .25f, -.05f, .38f, .14f, 1, 0),
                C(Ch.Roll, 0, 0, .25f, 8, .38f, -12, 1, 0),
                C(Ch.Crouch, 0, 0, .25f, 16, .38f, -4, 1, 0));
            // ── legs ──
            M("pounce", .95f, .85f,                     // coil, launch with forelegs reaching, land in a crouch
                C(Ch.Crouch, 0, 0, .22f, 34, .3f, -10, .78f, -6, .88f, 28, 1, 0),
                C(Ch.Squash, 0, 0, .22f, -.1f, .3f, .07f, .82f, 0, .88f, -.08f, 1, 0),
                C(Ch.Pitch, 0, 0, .22f, -4, .35f, 14, .7f, -10, .88f, 0, 1, 0),
                C(Ch.Reach, 0, 0, .22f, -10, .35f, 45, .75f, 30, .9f, 0, 1, 0),
                C(Ch.Jaw, 0, 0, .3f, 0, .7f, 36, .85f, 0, 1, 0),
                C(Ch.TailLift, 0, 0, .3f, 30, .8f, -10, 1, 0));
            M("hop", .95f, .85f,                        // insect legs: deep spring, long hang time
                C(Ch.Crouch, 0, 0, .25f, 45, .32f, -16, .8f, -10, .9f, 30, 1, 0),
                C(Ch.Squash, 0, 0, .25f, -.14f, .32f, .1f, .85f, 0, .9f, -.1f, 1, 0),
                C(Ch.Reach, 0, 0, .3f, 30, .8f, 30, 1, 0),
                C(Ch.Pitch, 0, 0, .3f, 10, .8f, -5, 1, 0));
            M("dash", .5f, .25f,                        // low sprint stance, head forward
                C(Ch.Pitch, 0, 0, .2f, -8, .8f, -8, 1, 0),
                C(Ch.Crouch, 0, 0, .2f, 18, .8f, 14, 1, 0),
                C(Ch.Neck, 0, 0, .2f, 10, .8f, 10, 1, 0),
                C(Ch.TailLift, 0, 0, .2f, 12, .8f, 12, 1, 0),
                C(Ch.Jaw, 0, 0, .3f, 20, .8f, 20, 1, 0));
            M("quake", 1f, .6f,                         // rear up on the hind legs, both fists come down
                C(Ch.Pitch, 0, 0, .45f, 24, .58f, -6, .8f, -2, 1, 0),
                C(Ch.Rise, 0, 0, .45f, .03f, .58f, -.02f, 1, 0),
                C(Ch.Reach, 0, 0, .45f, 55, .58f, -15, .8f, 0, 1, 0),
                C(Ch.Squash, 0, 0, .56f, .03f, .62f, -.1f, .8f, 0, 1, 0),
                C(Ch.Neck, 0, 0, .45f, -18, .6f, 20, 1, 0),
                C(Ch.Jaw, 0, 0, .45f, 30, .6f, 10, 1, 0));
            M("coil", .9f, .45f,                        // tentacles shoot forward, wrap, drag back
                C(Ch.Tent, 0, 0, .35f, 1, .5f, 1, .8f, -.6f, 1, 0),
                C(Ch.Lunge, 0, 0, .35f, .1f, .8f, -.08f, 1, 0),
                C(Ch.Pitch, 0, 0, .35f, -6, .8f, 6, 1, 0),
                C(Ch.Squash, 0, 0, .35f, -.04f, .8f, .05f, 1, 0));
            M("gore", .6f, .25f,                        // horns / tusks lowered for a charge
                C(Ch.Neck, 0, 0, .25f, 34, .85f, 34, 1, 0),
                C(Ch.Pitch, 0, 0, .25f, -10, .85f, -10, 1, 0),
                C(Ch.Crouch, 0, 0, .25f, 20, .85f, 16, 1, 0),
                C(Ch.Shake, 0, 0, .2f, .4f, .3f, 0),
                C(Ch.TailLift, 0, 0, .25f, 25, .85f, 25, 1, 0));
            M("dive", 1.6f, .94f,                       // wings: crouch, climb nose-up, stoop nose-down, land
                C(Ch.Crouch, 0, 0, .12f, 30, .2f, -10, .85f, -10, .95f, 26, 1, 0),
                C(Ch.Pitch, 0, 0, .12f, -4, .3f, 26, .55f, 10, .78f, -34, .92f, 0, 1, 0),
                C(Ch.Reach, 0, 0, .3f, -20, .7f, 40, .92f, 0, 1, 0),
                C(Ch.Neck, 0, 0, .3f, -16, .75f, 18, 1, 0),
                C(Ch.TailLift, 0, 0, .3f, -15, .78f, 30, 1, 0),
                C(Ch.Squash, 0, 0, .9f, 0, .94f, -.1f, 1, 0));
            M("glide", .7f, .35f,                       // manta: flat, banking glide
                C(Ch.Roll, 0, 0, .25f, -18, .55f, 18, .85f, 0, 1, 0),
                C(Ch.Crouch, 0, 0, .2f, 20, .85f, 20, 1, 0),
                C(Ch.Pitch, 0, 0, .2f, -6, .85f, -6, 1, 0),
                C(Ch.TailWhip, 0, 0, .2f, .6f, .85f, .6f, 1, 0));
            // ── ornaments / emotes ──
            M("roar", 1f, .45f,                         // head thrown up, jaws wide, whole body shudders
                C(Ch.Pitch, 0, 0, .3f, 10, .8f, 8, 1, 0),
                C(Ch.Neck, 0, 0, .3f, -32, .8f, -28, 1, 0),
                C(Ch.Jaw, 0, 0, .25f, 10, .35f, 50, .8f, 44, 1, 0),
                C(Ch.Arch, 0, 0, .3f, -6, .8f, -6, 1, 0),
                C(Ch.Shake, 0, 0, .3f, 0, .38f, 1, .8f, .6f, 1, 0),
                C(Ch.Squash, 0, 0, .3f, .05f, .8f, .03f, 1, 0),
                C(Ch.TailLift, 0, 0, .3f, 25, .8f, 20, 1, 0));
            M("puff", 1f, .5f,                          // frill threat display: rise tall, sway, gape
                C(Ch.Rise, 0, 0, .3f, .06f, .85f, .06f, 1, 0),
                C(Ch.Squash, 0, 0, .3f, .08f, .85f, .08f, 1, 0),
                C(Ch.Neck, 0, 0, .3f, -20, .85f, -16, 1, 0),
                C(Ch.Jaw, 0, 0, .3f, 40, .85f, 36, 1, 0),
                C(Ch.Yaw, 0, 0, .3f, -12, .5f, 12, .7f, -10, .85f, 6, 1, 0),
                C(Ch.Pitch, 0, 0, .3f, 8, .85f, 6, 1, 0));
            M("bristle", 1f, .5f,                       // spikes raised: arch the back, hiss and shiver
                C(Ch.Arch, 0, 0, .3f, 16, .85f, 14, 1, 0),
                C(Ch.Crouch, 0, 0, .3f, 14, .85f, 12, 1, 0),
                C(Ch.Shake, 0, 0, .3f, .8f, .85f, .8f, 1, 0),
                C(Ch.Jaw, 0, 0, .3f, 24, .85f, 24, 1, 0),
                C(Ch.TailLift, 0, 0, .3f, 40, .85f, 35, 1, 0));
            M("hunker", .9f, .45f,                      // plates up: drop low and curl the tail round
                C(Ch.Crouch, 0, 0, .3f, 30, .85f, 28, 1, 0),
                C(Ch.Squash, 0, 0, .3f, -.09f, .85f, -.08f, 1, 0),
                C(Ch.Neck, 0, 0, .3f, 22, .85f, 20, 1, 0),
                C(Ch.TailSwing, 0, 0, .3f, 45, .85f, 40, 1, 0),
                C(Ch.Arch, 0, 0, .3f, 10, .85f, 8, 1, 0));
            M("bask", 1.2f, .55f,                       // sail: rise and turn side-on to the light, slow deep breaths
                C(Ch.Rise, 0, 0, .3f, .05f, .9f, .05f, 1, 0),
                C(Ch.Yaw, 0, 0, .3f, 30, .9f, 30, 1, 0),
                C(Ch.Pitch, 0, 0, .3f, 6, .9f, 6, 1, 0),
                C(Ch.Squash, 0, 0, .3f, .07f, .5f, -.02f, .7f, .07f, .9f, 0, 1, 0),
                C(Ch.Neck, 0, 0, .3f, -18, .9f, -14, 1, 0));
            M("breathe", 1f, .5f,                       // gills: heaving gulps
                C(Ch.Squash, 0, 0, .2f, .07f, .35f, -.03f, .5f, .07f, .65f, -.03f, .8f, .06f, 1, 0),
                C(Ch.Jaw, 0, 0, .2f, 30, .35f, 6, .5f, 30, .65f, 6, .8f, 26, 1, 0),
                C(Ch.Neck, 0, 0, .2f, -10, .8f, -10, 1, 0));
            M("splash", .9f, .45f,                      // fins: shake water off like a dog
                C(Ch.Shake, 0, 0, .15f, 1.4f, .8f, 1.4f, 1, 0),
                C(Ch.Roll, 0, 0, .15f, 0, 1, 0),
                C(Ch.Squash, 0, 0, .15f, .04f, .8f, .04f, 1, 0),
                C(Ch.TailWhip, 0, 0, .15f, 1, .8f, 1, 1, 0));
            M("flinch", .35f, .1f,                      // hit reaction
                C(Ch.Lunge, 0, 0, .15f, -.05f, 1, 0),
                C(Ch.Pitch, 0, 0, .15f, 6, 1, 0),
                C(Ch.Neck, 0, 0, .15f, -10, 1, 0),
                C(Ch.Jaw, 0, 0, .15f, 18, 1, 0),
                C(Ch.Squash, 0, 0, .12f, -.05f, 1, 0));
            // ── boss moves ──
            M("claw", .7f, .45f,                        // foreleg raised high, raking swipe across
                C(Ch.Reach, 0, 0, .35f, 50, .48f, -20, 1, 0),
                C(Ch.Yaw, 0, 0, .35f, 22, .5f, -28, 1, 0),
                C(Ch.Roll, 0, 0, .35f, -8, .5f, 10, 1, 0),
                C(Ch.Pitch, 0, 0, .35f, 8, .5f, -6, 1, 0),
                C(Ch.Neck, 0, 0, .35f, -10, .5f, 14, 1, 0),
                C(Ch.Jaw, 0, 0, .35f, 30, .5f, 10, 1, 0));
            M("crouch", 1f, .9f,                        // wind-up hold: low, trembling, ready to spring
                C(Ch.Crouch, 0, 0, .4f, 30, 1, 34),
                C(Ch.Squash, 0, 0, .4f, -.08f, 1, -.1f),
                C(Ch.Shake, 0, 0, .3f, .3f, 1, .8f),
                C(Ch.Neck, 0, 0, .4f, 16, 1, 18),
                C(Ch.TailLift, 0, 0, .4f, 30, 1, 35));
            M("rear", 1f, .9f,                          // wind-up hold: rear up tall
                C(Ch.Pitch, 0, 0, .5f, 22, 1, 26),
                C(Ch.Rise, 0, 0, .5f, .02f, 1, .03f),
                C(Ch.Reach, 0, 0, .5f, 50, 1, 55),
                C(Ch.Neck, 0, 0, .5f, -20, 1, -24),
                C(Ch.Jaw, 0, 0, .5f, 30, 1, 40),
                C(Ch.Shake, 0, 0, .5f, 0, 1, .4f));
            M("spew", .9f, .5f,                         // gather, then retch a spread forward
                C(Ch.Squash, 0, 0, .4f, .08f, .52f, -.05f, 1, 0),
                C(Ch.Neck, 0, 0, .4f, -20, .52f, 20, .8f, 10, 1, 0),
                C(Ch.Jaw, 0, 0, .4f, 15, .5f, 55, .85f, 40, 1, 0),
                C(Ch.Lunge, 0, 0, .4f, -.05f, .52f, .06f, 1, 0),
                C(Ch.Pitch, 0, 0, .4f, 8, .52f, -6, 1, 0));
            M("screech", 1.2f, .5f,                     // heads sweep across, wings mantle
                C(Ch.Neck, 0, 0, .3f, -30, .9f, -26, 1, 0),
                C(Ch.Jaw, 0, 0, .3f, 50, .9f, 50, 1, 0),
                C(Ch.HeadYaw, 0, 0, .3f, -25, .6f, 25, .9f, -10, 1, 0),
                C(Ch.Shake, 0, 0, .3f, .7f, .9f, .7f, 1, 0),
                C(Ch.Rise, 0, 0, .3f, .05f, .9f, .05f, 1, 0));
            // legacy names
            motions["tail"] = motions["whip"];
            motions["stomp"] = motions["quake"];
        }

        public static float Duration(string kind) { if (motions == null) BuildMotions(); return motions.TryGetValue(kind ?? "", out var m) ? m.dur : .6f; }
        /// <summary>Seconds from the start of the motion until the blow lands.</summary>
        public static float HitTime(string kind) { if (motions == null) BuildMotions(); return motions.TryGetValue(kind ?? "", out var m) ? m.dur * m.hit : .2f; }

        Motion act, flinch; float actT = 99, actDur = 1, flinchT = 99, side = 1;
        readonly float[] chv = new float[ChN], fromV = new float[ChN];
        float blendT = 99;

        /// <summary>Plays an attack/emote motion on top of the gait. dur ≤ 0 uses the motion's natural length.</summary>
        public void Act(string kind, float dur = 0)
        {
            if (motions == null) BuildMotions();
            System.Array.Copy(chv, fromV, ChN);          // cross-fade from the current pose (e.g. a wind-up hold)
            blendT = 0;
            if (!motions.TryGetValue(kind ?? "", out act)) act = motions["bite"];
            actT = 0; actDur = dur > 0 ? dur : act.dur; side = -side;
        }
        /// <summary>Short recoil when hit; layers over whatever else is playing.</summary>
        public void Flinch() { if (motions == null) BuildMotions(); flinch = motions["flinch"]; flinchT = 0; }
        public bool Acting => act != null && actT < actDur;

        static float K(float u, float[] k)
        {
            if (k == null) return 0;
            if (u <= k[0]) return k[1];
            for (int i = 2; i < k.Length; i += 2)
                if (u <= k[i])
                {
                    float t = (u - k[i - 2]) / Mathf.Max(1e-4f, k[i] - k[i - 2]);
                    return Mathf.Lerp(k[i - 1], k[i + 1], t * t * (3 - 2 * t));
                }
            return k[k.Length - 1];
        }

        void EvalMotions(float dt)
        {
            System.Array.Clear(chv, 0, ChN);
            actT += dt; flinchT += dt; blendT += dt;
            if (act != null && actT < actDur) { float u = actT / actDur; for (int c = 0; c < ChN; c++) chv[c] += K(u, act.keys[c]); }
            if (blendT < .18f) { float w = blendT / .18f; w = w * w * (3 - 2 * w); for (int c = 0; c < ChN; c++) if (c != (int)Ch.Spin) chv[c] = Mathf.Lerp(fromV[c], chv[c], w); }
            if (flinch != null && flinchT < flinch.dur) { float u = flinchT / flinch.dur; for (int c = 0; c < ChN; c++) chv[c] += K(u, flinch.keys[c]); }
        }
        float V(Ch c) => chv[(int)c];

        public void Setup(Body plan, float bodySize, float speed)
        {
            if (motions == null) BuildMotions();
            body = plan; size = Mathf.Max(.3f, bodySize); walkSpeed = Mathf.Max(.2f, speed); ready = true;
            baseScale = lastScale = transform.localScale; basePos = transform.localPosition; baseRot = transform.localRotation;
            stride = Mathf.Max(.4f, size * .35f);
            phase = Random.value * 10f;
            // half body length along the facing axis: rearing pivots on the hind feet, nose-dives on the front feet
            halfLen = size * .4f;
            var rends = GetComponentsInChildren<Renderer>();
            if (rends.Length > 0 && transform.parent)
            {
                var fw = transform.parent.forward; float lo = float.MaxValue, hi = float.MinValue;
                foreach (var r in rends)
                {
                    var bb = r.bounds;
                    for (int c = 0; c < 8; c++)
                    {
                        var corner = bb.center + Vector3.Scale(bb.extents, new Vector3((c & 1) == 0 ? -1 : 1, (c & 2) == 0 ? -1 : 1, (c & 4) == 0 ? -1 : 1));
                        float d = Vector3.Dot(corner - transform.position, fw); lo = Mathf.Min(lo, d); hi = Mathf.Max(hi, d);
                    }
                }
                halfLen = Mathf.Clamp((hi - lo) * .3f, .2f, 20f) / Mathf.Max(.01f, transform.parent.lossyScale.z);
            }
            var map = new Dictionary<string, Transform>();
            foreach (var t in GetComponentsInChildren<Transform>(true)) map[t.name.ToLowerInvariant()] = t;

            for (int i = 0; i < 16; i++)
            {
                if (map.TryGetValue("spine_" + i, out var t)) spine.Add(t);
                if (map.TryGetValue("tail_" + i, out t)) tail.Add(t);
            }
            foreach (var sfx in new[] { "l", "r" })
            {
                var ch = new List<Transform>();
                for (int i = 0; i < 16; i++) if (map.TryGetValue($"tail{sfx}_{i}", out var t)) ch.Add(t);
                if (ch.Count > 0) extraTails.Add(ch);
            }
            float k = 0;
            foreach (var suffix in new[] { "", "l", "r" })
            {
                var n = new Neck { offset = k, index = necks.Count };
                for (int i = 0; i < 16; i++) if (map.TryGetValue($"neck{suffix}_{i}", out var t)) n.bones.Add(t);
                map.TryGetValue("head" + suffix, out n.head); map.TryGetValue("jaw" + suffix, out n.jaw);
                if (n.head || n.bones.Count > 0) { necks.Add(n); k += 2.1f; }
            }
            // gait phase offsets: quadrupeds trot (diagonal pairs), hexapods use an alternating tripod,
            // amphibians walk in a lateral sequence
            var offsets = new Dictionary<string, float> { { "fl", 0f }, { "br", 0f }, { "fr", .5f }, { "bl", .5f }, { "ml", .5f }, { "mr", 0f } };
            if (body == Body.Amphibian) { offsets["fl"] = 0; offsets["fr"] = .5f; offsets["bl"] = .75f; offsets["br"] = .25f; }
            foreach (var kv in offsets)
            {
                map.TryGetValue($"leg_{kv.Key}_0", out var a);
                if (!a) continue;
                map.TryGetValue($"leg_{kv.Key}_1", out var b); map.TryGetValue($"leg_{kv.Key}_2", out var c);
                var leg = new Leg { a = a, b = b, c = c, offset = kv.Value, side = kv.Key.EndsWith("l") ? -1f : 1f, front = kv.Key[0] == 'f' };
                // quadrupeds: four-beat walk (hind, fore, hind, fore) blending into a diagonal trot
                bool quad = body != Body.Amphibian && !map.ContainsKey("leg_ml_0") && !map.ContainsKey("leg_mr_0") && map.ContainsKey("leg_fl_0") && map.ContainsKey("leg_bl_0");
                var walk = new Dictionary<string, float> { { "fl", .25f }, { "fr", .75f }, { "bl", 0f }, { "br", .5f } };
                leg.trotOff = kv.Value; leg.walkOff = quad && walk.TryGetValue(kv.Key, out var wo) ? wo : kv.Value;
                // run: quadrupeds gallop (hind pair lands together-ish, then the fore pair); others keep their
                // own pattern (biped run, hexapod tripod) with a flight phase
                var gallop = new Dictionary<string, float> { { "bl", 0f }, { "br", .12f }, { "fl", .5f }, { "fr", .62f } };
                leg.runOff = quad && gallop.TryGetValue(kv.Key, out var ro) ? ro : kv.Value;
                for (int i = 0; i < 12; i++) if (map.TryGetValue($"leg_{kv.Key}_{i}", out var seg)) leg.chain.Add(seg);
                leg.tentacle = leg.chain.Count > 3;      // octopus arm: many segments, no foot
                // upper limb mostly horizontal → sprawling posture
                if (b)
                {
                    Vector3 d = transform.InverseTransformDirection(b.position - a.position);
                    leg.sprawl = Mathf.Abs(d.normalized.y) < .55f;
                }
                legs.Add(leg);
            }
            // side sign: rolling about the forward axis lifts +X (right) and lowers -X (left), so the left side is -1
            foreach (var (nm, sd) in new[] { ("wingl_0", -1f), ("wingr_0", 1f) }) if (map.TryGetValue(nm, out var wb)) wingBones.Add((wb, sd));
            foreach (var (nm, sd) in new[] { ("finl_0", -1f), ("finr_0", 1f) }) if (map.TryGetValue(nm, out var fb)) finBones.Add((fb, sd));
            foreach (var t in GetComponentsInChildren<Transform>(true))
            {
                rest[t] = t.localRotation;
                restRel[t] = Quaternion.Inverse(transform.rotation) * t.rotation;
            }
        }

        /// <summary>Wing beat: powerful asymmetric strokes while climbing or hovering, wings held out with a slight
        /// flutter while gliding, raised and folded back on the ground.</summary>
        void UpdateWings(float dt, float moving)
        {
            float sizeK = Mathf.Lerp(1.15f, .5f, Mathf.Clamp01(size / 8f));
            bool power = flying && climb > -.8f, glide = flying && !power;
            float targetAmp = power ? 1f : glide ? .1f : moving > .6f ? .14f : .05f;
            flapAmpK = Mathf.MoveTowards(flapAmpK, targetAmp, dt * 2.5f);
            float freq = (power ? 2.1f : glide ? 1.4f : .45f) * sizeK;
            flapPh += dt * freq * Mathf.PI * 2;
            float beat = Mathf.Sin(flapPh) + .3f * Mathf.Sin(2 * flapPh);     // quick downstroke, slower recovery
            float hold = flyK * (glide ? 7f : 3f) + (1 - flyK) * -26f;      // on the ground: half folded, low along the flanks
            WingAngle = hold + beat * 40f * flapAmpK;
            WingSweep = (1 - flyK) * 30f + Mathf.Cos(flapPh) * 9f * flapAmpK;
        }

        /// <summary>Local rotation for bone t: its rest pose rotated by pitch/yaw/roll about the creature's own axes.</summary>
        Quaternion Pose(Transform t, float pitch, float yaw, float roll = 0)
        {
            var rr = restRel[t];
            var q = Quaternion.AngleAxis(yaw, Vector3.up) * Quaternion.AngleAxis(pitch, Vector3.right) * Quaternion.AngleAxis(roll, Vector3.forward);
            return rest[t] * (Quaternion.Inverse(rr) * q * rr);
        }

        void LateUpdate()
        {
            if (!ready) return;
            float dt = Time.deltaTime;
            float tankMul = inTank ? .25f : 1f;
            swimK = Mathf.MoveTowards(swimK, swimming ? 1 : 0, dt * 2.5f);
            flyK = Mathf.MoveTowards(flyK, flying ? 1 : 0, dt * 2.5f);
            float ground = (1 - swimK) * (1 - flyK);
            // cadence from speed over stride (big animals step slower); the run gait takes much longer bounds,
            // so its cadence rises only a little while the stride (and the flight phase) does the rest
            float speedRatio = speed / Mathf.Max(.2f, walkSpeed);
            runK = Mathf.MoveTowards(runK, running && speedRatio > .5f ? 1 : 0, dt * 3f);
            float cadence = speed > .05f ? speed / (stride * 1.15f) * (1 + .12f * runK) : 0f;
            phase += cadence * dt * ground;
            swimPh += dt * (.45f + cadence * .7f) * Mathf.Lerp(1.2f, .6f, Mathf.Clamp01(size / 8f));
            breath += dt * (inTank ? .25f : Mathf.Lerp(.35f, .9f, Mathf.Clamp01(speed / 2f))) * Mathf.Lerp(1.3f, .55f, Mathf.Clamp01(size / 8f));
            float moving = Mathf.Clamp01(speedRatio);
            float b = Mathf.Sin(breath * Mathf.PI * 2);
            EvalMotions(dt);
            UpdateWings(dt, moving);
            if (transform.localScale != lastScale) baseScale = transform.localScale;       // rescaled from outside (battle scale, tank fit)

            // ── gait: each foot is planted for the stance part of its cycle (duty factor, longer when walking)
            // and swings forward quickly; quadrupeds walk in a four-beat sequence and break into a trot when faster ──
            float duty = Mathf.Lerp(Mathf.Lerp(.68f, .5f, Mathf.Clamp01(speedRatio - .4f)), .3f, runK);
            float trot = Mathf.Clamp01((speedRatio - 1.1f) / .4f) * (1 - runK);
            float liftSum = 0, frontLift = 0, rearLift = 0, sideLift = 0;
            foreach (var l in legs)
            {
                float u = Mathf.Repeat(phase + Mathf.Lerp(Mathf.Lerp(l.walkOff, l.trotOff, trot), l.runOff, runK), 1f);
                if (u < duty) { l.swing = Mathf.Lerp(-1f, 1f, u / duty); l.lift = 0; }
                else { float w = (u - duty) / (1 - duty); float e = w * w * (3 - 2 * w); l.swing = Mathf.Lerp(1f, -1f, e); l.lift = Mathf.Sin(Mathf.PI * w); }
                l.swing *= moving * tankMul * ground; l.lift *= moving * tankMul * ground;
                l.ph = (phase + l.walkOff) * Mathf.PI * 2;
                liftSum += l.lift; sideLift += l.side * l.lift;
                if (l.front) frontLift += l.lift; else rearLift += l.lift;
            }
            float avgLift = legs.Count > 0 ? liftSum / legs.Count : 0;

            // ── whole body: lunges, rearing, spins, squash & stretch, shudders; flight pitch/bank; swimming roll ──
            float shake = V(Ch.Shake);
            float tremble = shake > 0 ? Mathf.Sin(Time.time * 47f) * shake : 0;
            float flyPitch = Mathf.Clamp(climb * 2.2f, -22f, 14f) * flyK, bank = -Mathf.Clamp(turnRate * .07f, -24f, 24f) * flyK;
            float swimRoll = Mathf.Sin(swimPh * Mathf.PI * 2) * 4f * swimK, swimPitch = Mathf.Sin(swimPh * Mathf.PI * 4) * 1.5f * swimK;
            // run: the body rocks nose-up on the hind push-off and nose-down onto the forelegs
            float gaitPitch = (frontLift - rearLift) * 2f * moving * (1 - runK) + Mathf.Sin((phase + .1f) * Mathf.PI * 2) * 4f * runK * ground;
            float gaitRoll = sideLift * 1.6f * moving * (1 - runK * .7f);
            float pitch = V(Ch.Pitch) + flyPitch + swimPitch + gaitPitch;
            float yaw = V(Ch.Yaw) * side + V(Ch.Spin) * 360f;
            float roll = V(Ch.Roll) * side + tremble * 3f + bank + swimRoll + gaitRoll;
            float flapBob = -Mathf.Cos(flapPh) * .025f * flapAmpK * flyK;      // body lifts on each downstroke
            Vector3 offs = (Vector3.forward * V(Ch.Lunge) + Vector3.up * (V(Ch.Rise) + flapBob) + Vector3.right * tremble * .01f) * size;
            float sq = V(Ch.Squash);
            var actRot = Quaternion.Euler(-pitch, yaw, roll);
            // rotate about the hind feet when rearing (front feet when pitching down) so the planted end stays put
            float pivotPitch = V(Ch.Pitch) * ground;
            var pivot = Vector3.forward * (pivotPitch > 0 ? -halfLen : halfLen);
            offs += pivot - Quaternion.Euler(-pivotPitch, 0, 0) * pivot;

            if (legs.Count == 0 && spine.Count == 0 && tail.Count == 0)
            {
                // unrigged mesh: breathing, step bob and banking into turns on the whole body
                float bob = Mathf.Abs(Mathf.Sin(phase * Mathf.PI * 2)) * .025f * size * moving;
                float sway = Mathf.Sin(phase * Mathf.PI * 2) * 2.2f * moving;
                transform.localScale = lastScale = new Vector3(baseScale.x * (1 + b * .012f - sq * .5f), baseScale.y * (1 + b * .018f + sq), baseScale.z * (1 - sq * .5f));
                transform.localPosition = basePos + offs + Vector3.up * (bob + (inTank ? Mathf.Sin(Time.time * .7f) * .05f : 0));
                transform.localRotation = actRot * baseRot * Quaternion.Euler(Mathf.Sin(phase * Mathf.PI * 4) * .8f * moving, sway * .4f, -sway - Mathf.Clamp(turnRate * .04f, -6, 6));
                return;
            }

            // body: drops slightly while most feet are planted and rides up as legs swing; drift in a tank
            float bodyBob = ((avgLift - .25f) * .03f * moving * (1 - runK) + (avgLift - .5f) * .06f * runK) * size * ground;
            transform.localPosition = basePos + offs + Vector3.up * (bodyBob + (inTank ? Mathf.Sin(Time.time * .7f) * .04f : 0));
            transform.localRotation = actRot * baseRot * Quaternion.Euler(0, 0, -Mathf.Clamp(turnRate * .03f, -5, 5) * ground);
            transform.localScale = lastScale = new Vector3(baseScale.x * (1 - sq * .5f), baseScale.y * (1 + sq), baseScale.z * (1 - sq * .5f));

            // legs
            float reach = V(Ch.Reach), crouch = V(Ch.Crouch), tent = V(Ch.Tent);
            float sw = Mathf.Sin(swimPh * Mathf.PI * 2);
            foreach (var l in legs)
            {
                float p = l.ph;
                float swing = l.swing, lift = l.lift;
                if (inTank) { swing += Mathf.Sin(Time.time * .6f + l.offset * 4) * .15f; lift += .2f; }
                float r = l.front ? reach : -reach * .25f;               // front legs reach, hind legs brace
                // swimming: forelegs row in slow strokes, hind legs kick and trail; flying: forelegs fold, hind legs trail back
                float stroke = Mathf.Sin(swimPh * Mathf.PI * 2 + (l.side > 0 ? Mathf.PI : 0) + (l.front ? 0 : 1.6f));
                float swimA = l.front ? 25f + stroke * 30f : 45f + stroke * 14f, swimB = l.front ? 25f + Mathf.Max(0, -stroke) * 35f : 12f;
                float flyA = l.front ? 50f : 68f, flyB = l.front ? 75f : 18f, flyC = l.front ? -20f : 35f;
                float addA = swimA * swimK + flyA * flyK, addB = swimB * swimK + flyB * flyK, addC = (l.front ? 0 : 20f) * swimK + flyC * flyK;
                if (l.tentacle)
                {
                    // a travelling curl wave runs down the arm; it reaches forward and drags back while walking;
                    // attacks throw the arms forward (Tent > 0) or curl them in (Tent < 0); in water the arms stream behind
                    float idle = .35f + moving;
                    for (int k = 0; k < l.chain.Count; k++)
                    {
                        float w = Mathf.Sin(p - k * .9f + Time.time * .8f);
                        float grab = k == 0 ? -tent * 35f - r * .5f : tent * (tent > 0 ? -6f : 14f) * (k / (float)l.chain.Count + .3f);
                        float stream = (k == 0 ? 55f : Mathf.Sin(swimPh * Mathf.PI * 2 - k * .8f) * 12f) * Mathf.Max(swimK, flyK);
                        l.chain[k].localRotation = Pose(l.chain[k], (w * 9f - lift * 14f * (k == 0 ? 1 : 0)) * idle * ground + grab + crouch * (k == 0 ? .6f : 0) + stream,
                                                        l.side * (swing * (k == 0 ? 22f : 4f) + Mathf.Cos(p - k * .7f) * 5f * idle));
                    }
                }
                else if (l.sprawl)
                {
                    // humerus/femur sweeps horizontally; the whole limb lifts sideways during the swing
                    // (yaw + on the right / - on the left sweeps the limb back; roll the same way raises it)
                    l.a.localRotation = Pose(l.a, -r * .4f, l.side * (swing * (30f + 14f * runK) - r * .6f + addA * .8f), l.side * (lift * 22f + r * .3f - crouch * .5f + addA * .3f));
                    if (l.b) l.b.localRotation = Pose(l.b, lift * 18f + crouch * .8f + addB * .6f, 0);
                    if (l.c) l.c.localRotation = Pose(l.c, -swing * 18f + lift * 10f - crouch * .4f + addC, 0);
                }
                else
                {
                    // thigh swings; the knee folds hardest mid-swing; the foot rolls off the toes at push-off
                    float push = Mathf.Max(0, swing) * (1 - lift);
                    // run: much bigger sweep, the knee tucks high in the swing and the limb drives hard at push-off
                    float amp = 26f + 18f * runK;
                    l.a.localRotation = Pose(l.a, swing * amp - r - crouch * .5f + addA, 0);
                    if (l.b) l.b.localRotation = Pose(l.b, lift * (42f + 34f * runK) + push * (8f + 6f * runK) + crouch + Mathf.Max(0, r) * .5f + addB, 0);
                    if (l.c) l.c.localRotation = Pose(l.c, -lift * (22f + 14f * runK) - swing * 12f + push * (18f + 10f * runK) - crouch * .5f + addC, 0);
                }
            }
            // wings and fins on their own bones (DLC bosses): flap / paddle
            foreach (var (t, sd) in wingBones) t.localRotation = Pose(t, 0, sd * WingSweep, sd * WingAngle);
            foreach (var (t, sd) in finBones)
                t.localRotation = Pose(t, 0, sd * (10f + sw * 12f * (.4f + swimK)), sd * (sw * 22f * (.3f + swimK) + 8f));

            // spine: lateral undulation (reptile/amphibian/serpent) + breathing in the chest + arch / twist from attacks;
            // swimming drives a strong travelling wave through body and tail
            bool lateral = body == Body.Quadruped || body == Body.Amphibian || body == Body.Serpent;
            float waveAmp = body == Body.Serpent ? 7f : lateral ? 5f : 1.5f;
            float swimAmp = (body == Body.Serpent ? 9f : 6f) * (.5f + .5f * Mathf.Clamp01(speedRatio + .3f)) * swimK;
            float arch = V(Ch.Arch), twist = V(Ch.Twist) * side;
            for (int i = 0; i < spine.Count; i++)
            {
                float k = i / Mathf.Max(1f, spine.Count - 1f);
                float wave = Mathf.Sin(phase * Mathf.PI * 2 - k * 1.5f) * waveAmp * moving * ground * (1 - .8f * runK)
                             + Mathf.Sin(swimPh * Mathf.PI * 2 + (1 - k) * 1.2f) * swimAmp * (1.2f - k);
                float archK = Mathf.Sin(Mathf.PI * (i + .5f) / Mathf.Max(1, spine.Count)) * 2f - 1f;    // up in the middle
                // run: the back gathers (arches) as the hind legs swing under and stretches out in the reach
                float flex = Mathf.Sin(phase * Mathf.PI * 2 + 1.2f) * 7f * runK * ground;
                spine[i].localRotation = Pose(spine[i], -b * 1.2f * k - (arch + flex) * archK / Mathf.Max(1, spine.Count) * 2f - flapBob * 40f * (1 - k),
                                              wave + turnRate * .015f + twist / Mathf.Max(1, spine.Count) + tremble * 2f);
            }
            // tail follows the spine wave with lag, plus a slow idle sway; attacks lift, swing and lash it.
            // Swimming: big sculling strokes growing to the tip. Flying: held out as a rudder, steering into turns.
            float tLift = V(Ch.TailLift), tSwing = V(Ch.TailSwing) * side, tWhip = V(Ch.TailWhip);
            for (int i = 0; i < tail.Count; i++)
            {
                float k = (i + 1f) / tail.Count;
                // walking: a gentle sway; running: held out stiff as a counterbalance, barely swinging
                float wave = Mathf.Sin(phase * Mathf.PI * 2 - 1.5f - k * 2.2f) * Mathf.Lerp(4.5f, 1.2f, runK) * moving * ground
                             + Mathf.Sin(Time.time * .8f + i * .6f) * 3.5f * (inTank ? .5f : 1f) * (1 - flyK * .7f) * (1 - runK * .7f);
                wave += Mathf.Sin(swimPh * Mathf.PI * 2 - .6f - k * 2.4f) * (10f + 14f * k) * swimK;
                wave += turnRate * .03f * k * flyK;
                wave += tSwing / tail.Count * (1.6f - k) + tWhip * 25f * k * Mathf.Sin(Time.time * 22f - i * .9f);
                float runLift = (10f / tail.Count * (1.5f - k) + Mathf.Sin(phase * Mathf.PI * 2 - .8f - k * 1.2f) * 2.5f) * runK * ground;
                tail[i].localRotation = Pose(tail[i], Mathf.Sin(Time.time * .5f + i) * 1.5f + tLift / tail.Count * (1.5f - k) + (4f - flyPitch * .3f) * flyK / tail.Count * 2f + runLift,
                                             wave - turnRate * .02f * k * ground);
            }
            for (int e = 0; e < extraTails.Count; e++)
            {
                var ch = extraTails[e];
                for (int i = 0; i < ch.Count; i++)
                {
                    float k = (i + 1f) / ch.Count;
                    float wave = Mathf.Sin(phase * Mathf.PI * 2 - 1.5f - k * 2.2f + (e + 1) * 1.9f) * Mathf.Lerp(4.5f, 1.2f, runK) * moving * ground + Mathf.Sin(Time.time * .9f + i * .6f + e * 2f) * 4f * (1 - runK * .7f)
                                 + Mathf.Sin(swimPh * Mathf.PI * 2 - .6f - k * 2.4f + (e + 1) * 1.3f) * (10f + 14f * k) * swimK
                                 + (tSwing * (e == 0 ? 1.2f : .8f) + (e == 0 ? -12 : 12) * Mathf.Abs(tSwing) / 60f) / ch.Count * (1.6f - k)
                                 + tWhip * 25f * k * Mathf.Sin(Time.time * 22f - i * .9f + e * 2f);
                    ch[i].localRotation = Pose(ch[i], Mathf.Sin(Time.time * .6f + i + e) * 2f + tLift / ch.Count * (1.5f - k), wave);
                }
            }
            // necks & heads: counter the spine sway, idle glances, look at a target; attacks drive head and jaw.
            // Extra heads strike a beat later than the main one.
            float peckU = act != null && actT < actDur ? actT / actDur : 0;
            foreach (var n in necks)
            {
                float lag = n.index * .07f;
                float neckA = V(Ch.Neck), jawA = V(Ch.Jaw), hYaw = V(Ch.HeadYaw) * side;
                if (lag > 0 && act != null && actT < actDur)
                {
                    float u = Mathf.Clamp01(actT / actDur - lag);
                    neckA = neckA - K(actT / actDur, act.keys[(int)Ch.Neck]) + K(u, act.keys[(int)Ch.Neck]);
                    jawA = jawA - K(actT / actDur, act.keys[(int)Ch.Jaw]) + K(u, act.keys[(int)Ch.Jaw]);
                    hYaw *= n.index == 1 ? -1 : 1;
                }
                float peck = V(Ch.Peck) * Mathf.Max(0, Mathf.Sin(peckU * Mathf.PI * 6 - n.index)) * 28f;
                float thrash = (act == motions["thrash"] ? Mathf.Sin(Time.time * 26f + n.index) * 14f : 0) * V(Ch.Shake);
                neckA += peck;
                float idle = Mathf.Sin(Time.time * .37f + n.offset) * 6f;
                int nb = Mathf.Max(1, n.bones.Count);
                for (int i = 0; i < n.bones.Count; i++)
                    n.bones[i].localRotation = Pose(n.bones[i], b * .8f + Mathf.Sin(Time.time * .23f + n.offset) * 2f + neckA / nb * 1.4f
                                                    + (gaitPitch * 1.1f + 3f * runK) / nb,         // run: neck stretched out, nodding against the body
                        -Mathf.Sin(phase * Mathf.PI * 2) * 3f * moving * (1 - runK * .7f) + idle / nb + (hYaw + thrash) / nb);
                if (n.head)
                {
                    var pose = Pose(n.head, neckA * .3f, idle * .5f + (hYaw + thrash) * .5f);
                    bool striking = Mathf.Abs(neckA) > 4f;
                    if (lookTarget.HasValue && n.head.parent && !striking)
                    {
                        // the creature's forward, as seen from the head's rest frame
                        var headWorld = n.head.parent.rotation * pose;
                        Vector3 fwd = headWorld * (Quaternion.Inverse(restRel[n.head]) * Vector3.forward);
                        Vector3 to = (lookTarget.Value - n.head.position).normalized;
                        var delta = Quaternion.FromToRotation(fwd, Vector3.Slerp(fwd, to, .5f));
                        pose = Quaternion.Inverse(n.head.parent.rotation) * (delta * headWorld);
                    }
                    n.head.localRotation = striking ? pose : Quaternion.Slerp(n.head.localRotation, pose, 1 - Mathf.Exp(-4 * dt));
                }
                if (n.jaw)
                {
                    // slow breathing gape, wider when panting after running
                    float open = Mathf.Max(0, Mathf.Sin(breath * Mathf.PI + n.offset)) * (3f + 6f * moving) + Mathf.Max(-6f, jawA);
                    n.jaw.localRotation = Pose(n.jaw, open, 0);
                }
            }
        }
    }
}
