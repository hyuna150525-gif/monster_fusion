using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace MonsterFusion
{
    // ═══════════════════════════════ the monster the player controls ═══════════════════════════════
    [RequireComponent(typeof(CharacterController))]
    public class MonsterPilot : MonoBehaviour
    {
        public FighterStats S { get; private set; }
        public string Label { get; private set; }
        public float Hp { get; private set; }
        public float Height { get; private set; }
        public bool Dead => Hp <= 0;
        public readonly Dictionary<Ability, float> cool = new Dictionary<Ability, float>();
        CharacterController cc;
        CreatureRig rig;
        Transform cam;
        Vector3 vel;
        float speedNow, shieldT, shield, reflectT, reflect, regenT, regenBonus, speedBuffT, speedBuff = 1f, rootedT;
        bool busy;
        float radius;

        /// <summary>0 = player 1 (WASD + mouse, touch), 1 = player 2 (arrow keys + numpad, or a gamepad) in same-screen co-op.</summary>
        public int Player { get; private set; }
        public void SetCamera(Transform c) => cam = c;

        /// <summary>The gamepad driving this player: in co-op the second pad (or the only one) belongs to player 2;
        /// solo, any pad controls player 1.</summary>
        public static Gamepad PadFor(int player)
        {
            var all = Gamepad.all;
            bool coop = BattleManager.I && BattleManager.I.Coop;
            if (!coop) return player == 0 ? Gamepad.current : null;
            if (player == 1) return all.Count > 1 ? all[1] : all.Count == 1 ? all[0] : null;
            return all.Count > 1 ? all[0] : null;
        }

        // ── online: a proxy for another player's monster, moved by their network updates ──
        /// <summary>Online battle: this monster belongs to another player and only mirrors their updates.</summary>
        public bool Remote { get; private set; }
        public int NetSlot { get; private set; } = -1;
        public string Owner { get; private set; }
        Vector3 netPos; float netYaw, netSpeed; int netFlags; bool downReported;

        public void MakeRemote(int slot, string owner)
        {
            Remote = true; NetSlot = slot; Owner = owner;
            if (cc) cc.enabled = false;          // positioned directly from the network
            netPos = transform.position; netYaw = transform.eulerAngles.y;
        }

        /// <summary>Flags sent with the state: 1 running, 2 flying, 4 swimming.</summary>
        public int NetFlags => rig ? (rig.running ? 1 : 0) | (rig.flying ? 2 : 0) | (rig.swimming ? 4 : 0) : 0;
        public float NetSpeed => rig ? rig.speed : 0;

        public void NetState(Vector3 p, float yaw, float spd, int flags, float hp)
        {
            if (!Remote) return;
            if ((p - transform.position).sqrMagnitude > 400f) transform.position = p;      // too far behind: snap
            netPos = p; netYaw = yaw; netSpeed = spd; netFlags = flags;
            Hp = Mathf.Clamp(hp, 0, S != null ? S.maxHp : hp);
            if (Hp <= 0 && !downReported) { downReported = true; if (rig) rig.Act("roar", 1f); BattleManager.I.PilotDown(this); }
        }

        /// <summary>The player left or stopped answering: their monster drops out of the fight.</summary>
        public void NetLost()
        {
            if (!Remote || downReported) return;
            Hp = 0; downReported = true;
            BattleManager.I.PilotDown(this);
            gameObject.SetActive(false);
        }

        /// <summary>Another player used a move: play its motion here (damage is reported by its owner).</summary>
        public void PlayRemote(int slot)
        {
            if (!Remote || Slots == null || slot < 0 || slot >= Slots.Count) return;
            var a = Slots[slot];
            if (rig) rig.Act(a.anim);
            StartCoroutine(RemoteFx(a));
        }

        IEnumerator RemoteFx(Ability a)
        {
            yield return new WaitForSeconds(CreatureRig.HitTime(a.anim));
            if (a.tongue) Tongue.Shoot(this, TongueRoot + transform.forward * a.range, a.color);
            if (a.kind == AbilityKind.Area) Fx.Burst(transform.position + Vector3.up * .3f, a.color, a.radius, 40);
            else if (a.kind == AbilityKind.Projectile)
            {
                var from = transform.position + Vector3.up * Height * .7f + transform.forward * radius * 1.5f;
                var boss = BattleManager.I.Boss;
                var to = boss ? boss.Center : from + transform.forward * a.range;
                for (int i = 0; i < a.hits; i++) { Projectile.Fire(from, to + (i == 0 ? Vector3.zero : UnityEngine.Random.insideUnitSphere * .8f), 26f, a.color, .35f, null, null); yield return new WaitForSeconds(.12f); }
            }
            else Fx.Burst(Mouth, a.color, .8f, 10);
        }

        void RemoteUpdate(float dt)
        {
            float k = 1 - Mathf.Exp(-12f * dt);
            transform.position = Vector3.Lerp(transform.position, netPos, k);
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.Euler(0, netYaw, 0), k);
            if (rig)
            {
                rig.speed = netSpeed; rig.running = (netFlags & 1) != 0; rig.flying = (netFlags & 2) != 0; rig.swimming = (netFlags & 4) != 0;
                var bm = BattleManager.I; if (bm && bm.Boss) rig.lookTarget = bm.Boss.Center;
            }
        }

        public void Init(MonsterInst m, float scale, int player = 0)
        {
            Player = player;
            Label = m.S.name;
            S = Combat.Stats(m.g, m.S);
            Hp = S.maxHp;
            foreach (var a in S.All) cool[a] = 0;
            rig = GetComponentInChildren<CreatureRig>();
            var b = MonsterFactory.BoneBounds(transform);
            Height = Mathf.Max(.8f, b.size.y * .8f);
            radius = Mathf.Clamp(Mathf.Min(b.size.x, b.size.z) * .3f, .3f, 1.5f);
            cc = GetComponent<CharacterController>();
            cc.height = Height; cc.radius = radius; cc.center = new Vector3(0, Height * .5f + .05f, 0);
            cc.stepOffset = Mathf.Min(.6f, Height * .3f); cc.slopeLimit = 55;
            cam = Camera.main ? Camera.main.transform : null;
            Slots = new List<Ability>(S.All);
            ThirdPersonCamera.WheelZoom = false;
        }

        void OnDestroy() => ThirdPersonCamera.WheelZoom = true;

        /// <summary>Key that fires a slot directly (left click fires whichever slot is selected).</summary>
        public string KeyOf(Ability a)
        {
            if (a == null) return "";
            if (Player == 1)
                return a == S.basic ? "Num1" : a == S.tail ? "Num2" : a == S.legs ? "Num3" : a == S.special ? "Num4" : a == S.tongue ? "Num5" : "";
            return a == S.basic ? "좌클릭" : a == S.tail ? "우클릭" : a == S.legs ? "Q" : a == S.special ? "E" : a == S.tongue ? "R" : "";
        }

        /// <summary>The moves in HUD order; the mouse wheel (or number keys) picks the one left click uses.</summary>
        public List<Ability> Slots { get; private set; }
        public int Sel { get; private set; }
        public Ability Selected => Slots != null && Slots.Count > 0 ? Slots[Sel] : null;
        void Select(int i)
        {
            if (Slots == null || Slots.Count == 0) return;
            int n = Slots.Count;
            Sel = ((i % n) + n) % n;
            BattleHUD.Selected(this, Sel);
        }
        public bool Airborne => cc && !cc.isGrounded && !Swimming;
        public Vector3 Center => transform.position + Vector3.up * Height * .5f;

        public float Radius => radius;
        public bool InWater { get; private set; }
        public bool Flying { get; private set; }
        public bool Swimming { get; private set; }
        public float VertVel => vel.y;
        float rippleT; bool wasWet;

        void Update()
        {
            if (S == null) return;
            float dt = Time.deltaTime;
            if (Remote) { RemoteUpdate(dt); return; }
            var bm = BattleManager.I;
            foreach (var k in new List<Ability>(cool.Keys)) cool[k] = Mathf.Max(0, cool[k] - dt);
            shieldT -= dt; reflectT -= dt; regenT -= dt; speedBuffT -= dt; rootedT -= dt;
            // no passive regeneration in battle: only a healing move (e.g. 아가미 호흡) restores HP
            if (!Dead && regenT > 0) Hp = Mathf.Min(S.maxHp, Hp + regenBonus * dt);

            Vector2 input = Vector2.zero; bool run = false, jump = false;
            var kb = Keyboard.current; var mouse = Mouse.current;
            var pad = PadFor(Player);
            bool padJumpHeld = false, p2JumpHeld = false;
            if (pad != null && !Dead && !bm.Over)
            {
                input += pad.leftStick.ReadValue();
                run |= pad.leftTrigger.isPressed || pad.leftStickButton.isPressed;
                jump |= pad.buttonSouth.wasPressedThisFrame; padJumpHeld = pad.buttonSouth.isPressed;
                if (pad.dpad.left.wasPressedThisFrame) Select(Sel - 1); else if (pad.dpad.right.wasPressedThisFrame) Select(Sel + 1);
                if (!busy)
                {
                    if (pad.buttonWest.wasPressedThisFrame) Use(Selected);
                    else if (pad.buttonEast.wasPressedThisFrame) Use(S.tail);
                    else if (pad.rightShoulder.wasPressedThisFrame) Use(S.legs);
                    else if (pad.buttonNorth.wasPressedThisFrame) Use(S.special);
                    else if (pad.leftShoulder.wasPressedThisFrame) Use(S.tongue);
                }
            }
            if (Player == 1)
            {
                // player 2 on the right half of the keyboard: arrows move, right Shift runs, right Ctrl / Enter / Num0 jumps,
                // Num1-5 (or , . / ; ') fire head, tail, legs, special, tongue
                if (kb != null && !Dead && !bm.Over)
                {
                    if (kb.upArrowKey.isPressed) input.y += 1; if (kb.downArrowKey.isPressed) input.y -= 1;
                    if (kb.rightArrowKey.isPressed) input.x += 1; if (kb.leftArrowKey.isPressed) input.x -= 1;
                    run |= kb.rightShiftKey.isPressed;
                    jump |= kb.rightCtrlKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame || kb.numpad0Key.wasPressedThisFrame;
                    p2JumpHeld = kb.rightCtrlKey.isPressed || kb.enterKey.isPressed || kb.numpad0Key.isPressed;
                    if (!busy)
                    {
                        if (kb.numpad1Key.wasPressedThisFrame || kb.commaKey.wasPressedThisFrame) { Select(0); Use(S.basic); }
                        else if (kb.numpad2Key.wasPressedThisFrame || kb.periodKey.wasPressedThisFrame) Use(S.tail);
                        else if (kb.numpad3Key.wasPressedThisFrame || kb.slashKey.wasPressedThisFrame) Use(S.legs);
                        else if (kb.numpad4Key.wasPressedThisFrame || kb.semicolonKey.wasPressedThisFrame) Use(S.special);
                        else if (kb.numpad5Key.wasPressedThisFrame || kb.quoteKey.wasPressedThisFrame) Use(S.tongue);
                    }
                }
                kb = null; mouse = null;          // the WASD / mouse / touch controls below belong to player 1
            }
            if (kb != null && !Dead && !bm.Over)
            {
                if (kb.wKey.isPressed) input.y += 1; if (kb.sKey.isPressed) input.y -= 1;
                if (kb.dKey.isPressed) input.x += 1; if (kb.aKey.isPressed) input.x -= 1;
                run = kb.leftShiftKey.isPressed; jump = kb.spaceKey.wasPressedThisFrame;
                // left click = the selected move (head by default; the mouse wheel changes it),
                // right click = tail, Q = legs, E = special, R = tongue; number keys select directly
                float wheel = mouse != null ? mouse.scroll.ReadValue().y : 0;
                if (wheel > .01f) Select(Sel - 1); else if (wheel < -.01f) Select(Sel + 1);
                for (int i = 0; i < Slots.Count && i < 5; i++)
                    if (kb[(Key)((int)Key.Digit1 + i)].wasPressedThisFrame) Select(i);
                bool locked = Cursor.lockState == CursorLockMode.Locked;
                if (!busy && mouse != null && locked)
                {
                    if (mouse.leftButton.wasPressedThisFrame) Use(Selected);
                    else if (mouse.rightButton.wasPressedThisFrame) Use(S.tail);
                }
                if (!busy)
                {
                    if (kb.qKey.wasPressedThisFrame) Use(S.legs);
                    else if (kb.eKey.wasPressedThisFrame) Use(S.special);
                    else if (kb.rKey.wasPressedThisFrame) Use(S.tongue);
                }
            }
            if (MobileControls.Active && Player == 0 && !Dead && !bm.Over)
            {
                input += MobileControls.Move; run |= MobileControls.Run; jump |= MobileControls.TakeJump();
                int tap = MobileControls.TakeAttack();
                if (tap >= 0 && tap < Slots.Count && !busy) { Select(tap); Use(Slots[tap]); }
            }
            input = Vector2.ClampMagnitude(input, 1);
            if (rootedT > 0) input = Vector2.zero;
            Vector3 fwd = cam ? Vector3.ProjectOnPlane(cam.forward, Vector3.up).normalized : Vector3.forward;
            Vector3 move = fwd * input.y + Vector3.Cross(Vector3.up, fwd) * input.x;
            float target = input.magnitude * S.speed * (run ? 1.45f : 1f) * (speedBuffT > 0 ? speedBuff : 1f);
            if (busy) target *= .3f;
            // water: sea parts swim fast and heal, others wade slowly; wings are faster in the air
            InWater = Water.At(transform.position);
            bool hasSurf = Water.SurfaceAt(transform.position, out float surf);
            // sea monsters float at the surface and swim; everything else wades along the bottom
            Swimming = S.swim && hasSurf && transform.position.y < surf + .25f && !Dead;
            if (InWater) target *= S.swim ? 1.5f : .6f;
            if (S.fly && !cc.isGrounded) target *= 1.25f;
            speedNow = Mathf.MoveTowards(speedNow, target, 14f * dt);
            float turn = 0;
            if (move.sqrMagnitude > .01f)
            {
                var q = Quaternion.LookRotation(move);
                float before = transform.eulerAngles.y;
                transform.rotation = Quaternion.RotateTowards(transform.rotation, q, 420f * dt);
                turn = Mathf.DeltaAngle(before, transform.eulerAngles.y) / Mathf.Max(dt, 1e-4f);
            }
            // flight: wings let the monster beat upwards with Space while airborne and glide down slowly
            bool holdJump = ((kb != null && kb.spaceKey.isPressed) || (MobileControls.Active && Player == 0 && MobileControls.JumpHeld) || padJumpHeld || p2JumpHeld) && !Dead && !bm.Over;
            float gravity = 20f;
            if (Swimming)
            {
                // buoyancy: settle with the back just above the surface, gentle bob; Space leaps out of the water
                float want = surf - Height * .55f + Mathf.Sin(Time.time * 1.6f) * .06f;
                vel.y = Mathf.Lerp(vel.y, Mathf.Clamp((want - transform.position.y) * 4f, -6f, 6f), 1 - Mathf.Exp(-6f * dt));
                gravity = 0;
                if (jump && !busy) vel.y = Mathf.Sqrt(2f * 20f * Mathf.Max(1.2f, Height * .6f));
                Flying = false;
            }
            else if (cc.isGrounded) { if (vel.y < 0) vel.y = -2f; if (jump && !busy) vel.y = Mathf.Sqrt(2f * 20f * Mathf.Max(1f, Height * .5f)); }
            else if (S.fly)
            {
                // flight: hold Space to beat the wings and climb, release to glide down in a long shallow descent
                Flying = true;
                float alt = transform.position.y - BattleManager.Ground(transform.position).y;
                float ceiling = bm.SkyArena ? 28f : 14f;
                if (holdJump && alt < ceiling) { vel.y = Mathf.MoveTowards(vel.y, 5.5f, 22f * dt); gravity = 0; }
                else if (holdJump) { vel.y = Mathf.MoveTowards(vel.y, 0, 20f * dt); gravity = 0; }      // hover at the ceiling
                else { gravity = 6f; vel.y = Mathf.Max(vel.y, -3.2f); }                                 // glide
            }
            if (cc.isGrounded && !Swimming) Flying = false;
            vel.y -= gravity * dt;
            // wakes and splashes on the water surface
            if (hasSurf && Mathf.Abs(transform.position.y + Height * .3f - surf) < Height * .6f + .5f)
            {
                rippleT -= dt;
                if (rippleT <= 0 && (speedNow > .5f || Swimming))
                {
                    var rp = transform.position - transform.forward * radius * .5f; rp.y = surf;
                    Ripple.At(rp, radius * (2.2f + speedNow * .25f), 1.6f);
                    rippleT = Mathf.Lerp(.55f, .18f, Mathf.Clamp01(speedNow / 6f));
                }
                if (!wasWet) { var sp = transform.position; sp.y = surf; Fx.Burst(sp, new Color(.8f, .9f, 1f), radius * 2f, 40); Ripple.At(sp, radius * 4f, 1.8f); }
                wasWet = true;
            }
            else wasWet = false;
            if (cc.enabled) cc.Move((move.normalized * speedNow + Vector3.up * vel.y) * dt);
            if (rig)
            {
                // normal pace = the rig's walk; Shift switches to the separate run gait
                rig.speed = rig.WalkSpeed * speedNow / Mathf.Max(.5f, S.speed); rig.turnRate = turn;
                rig.running = run && speedNow > S.speed * 1.1f;
                rig.swimming = Swimming; rig.flying = Flying && !Swimming; rig.climb = vel.y;
                if (bm.Boss) rig.lookTarget = bm.Boss.Center;
            }
            // monsters with a tongue gene flick it now and then while standing about
            if (S.tongue != null && !Dead && !busy && speedNow < .5f && (flickT -= dt) <= 0)
            {
                flickT = UnityEngine.Random.Range(3.5f, 8f);
                Tongue.Flick(transform, () => TongueRoot, Height, S.tongue.color);
            }
        }
        float flickT = 3f;

        bool Ready(Ability a) => a != null && cool.TryGetValue(a, out var c) && c <= 0;

        void Use(Ability a)
        {
            if (!Ready(a)) return;
            cool[a] = a.cooldown;
            StartCoroutine(Do(a));
            NetBattle.PilotUsed(this, a);
        }

        BossAI TargetBoss => BattleManager.I.Boss;

        IEnumerator Do(Ability a)
        {
            busy = true;
            var boss = TargetBoss;
            float t0 = Time.time;
            float animDur = CreatureRig.Duration(a.anim), hitAt = CreatureRig.HitTime(a.anim);
            bool moving = a.kind == AbilityKind.Leap || a.kind == AbilityKind.Fly || a.kind == AbilityKind.Dash || a.kind == AbilityKind.Charge;
            if (rig && !moving) rig.Act(a.anim);
            if (boss && a.kind != AbilityKind.Dash) transform.rotation = Quaternion.LookRotation(Flat(boss.transform.position - transform.position).normalized + transform.forward * .001f);
            float dmg = S.atk * a.power;
            switch (a.kind)
            {
                case AbilityKind.Melee:
                    yield return new WaitForSeconds(hitAt);
                    if (a.tongue)
                    {
                        // the tongue lashes out to the target (or its full length), sticks, and snaps back
                        bool reach = boss && InReach(boss, a.range, 75f);
                        Tongue.Shoot(this, reach ? boss.Center : TongueRoot + transform.forward * a.range, a.color);
                        yield return new WaitForSeconds(Tongue.Out);
                    }
                    for (int i = 0; i < a.hits; i++)
                    {
                        Fx.Burst(Mouth, a.color, .8f, 10);
                        if (boss && InReach(boss, a.range, 75f)) boss.Hit(dmg, a, this);
                        if (i < a.hits - 1) { if (rig) rig.Act(a.anim, animDur * .6f); yield return new WaitForSeconds(hitAt * .6f); }
                    }
                    if (a.heal > 0 && boss && InReach(boss, a.range, 75f)) Heal(dmg * a.heal);
                    break;
                case AbilityKind.Area:
                    yield return new WaitForSeconds(hitAt);
                    Fx.Burst(transform.position + Vector3.up * .3f, a.color, a.radius, 40);
                    ThirdPersonCamera.Shake = Mathf.Max(ThirdPersonCamera.Shake, .25f);
                    if (boss && Dist(boss) < a.radius + boss.Radius && LevelWith(boss, a.radius * .5f)) boss.Hit(dmg, a, this);
                    break;
                case AbilityKind.Projectile:
                    yield return new WaitForSeconds(hitAt);
                    var from = transform.position + Vector3.up * Height * .7f + transform.forward * radius * 1.5f;
                    Vector3 to = boss && InReach(boss, a.range, 60f) ? boss.Center : from + transform.forward * a.range;
                    for (int i = 0; i < a.hits; i++)
                    {
                        Vector3 spread = i == 0 ? Vector3.zero : UnityEngine.Random.insideUnitSphere * .8f;
                        Projectile.Fire(from, to + spread, 26f, a.color, .35f, boss, () => { if (boss) boss.Hit(dmg, a, this); });
                        if (i < a.hits - 1) yield return new WaitForSeconds(.12f);
                    }
                    break;
                case AbilityKind.Leap:
                case AbilityKind.Fly:
                {
                    Vector3 start = transform.position;
                    Vector3 end = boss && Dist(boss) < a.range + boss.Radius ? boss.transform.position - (boss.transform.position - start).normalized * (boss.Radius + radius)
                                                                             : start + transform.forward * a.range * .6f;
                    bool airTarget = boss && boss.Airborne;
                    if (airTarget && Dist(boss) < a.range + boss.Radius) end = boss.Center - (boss.Center - start).normalized * (boss.Radius + radius) - Vector3.up * Height * .5f;
                    else end = BattleManager.Ground(end);
                    float apex = a.kind == AbilityKind.Fly ? 9f + Height : 2.5f + Height * .5f;
                    // crouch wind-up from the motion, then the flight lands exactly on the motion's impact
                    float wind = animDur * (a.kind == AbilityKind.Fly ? .15f : .25f), dur = Mathf.Max(.4f, hitAt - wind);
                    if (rig) rig.Act(a.anim);
                    yield return new WaitForSeconds(wind);
                    cc.enabled = false;
                    for (float t = 0; t < 1f; t += Time.deltaTime / dur)
                    {
                        float e = a.kind == AbilityKind.Fly ? (t < .55f ? t / .55f * .5f : .5f + (t - .55f) / .45f * .5f) : t;
                        var p = Vector3.Lerp(start, end, e) + Vector3.up * apex * 4 * e * (1 - e);
                        if (boss) transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(Flat(boss.transform.position - p)), .2f);
                        transform.position = p;
                        yield return null;
                    }
                    transform.position = end; cc.enabled = true;
                    if (airTarget) vel.y = 2f;
                    Fx.Burst(end + Vector3.up * .2f, airTarget ? a.color : new Color(.7f, .6f, .5f), a.radius, 60);
                    ThirdPersonCamera.Shake = Mathf.Max(ThirdPersonCamera.Shake, a.kind == AbilityKind.Fly ? .6f : .3f);
                    if (boss && Dist(boss) < a.radius + boss.Radius && LevelWith(boss, a.radius)) boss.Hit(dmg, a, this);
                    break;
                }
                case AbilityKind.Dash:
                case AbilityKind.Charge:
                {
                    if (a.speedBuff > 0) { speedBuff = a.speedBuff; speedBuffT = a.duration; }
                    Vector3 dir = boss && a.kind == AbilityKind.Charge ? Flat(boss.transform.position - transform.position).normalized : transform.forward;
                    if (dir.sqrMagnitude < .1f) dir = transform.forward;
                    transform.rotation = Quaternion.LookRotation(dir);
                    bool hit = false;
                    float dur = a.kind == AbilityKind.Charge ? .55f : .3f;
                    if (rig) rig.Act(a.anim, dur + .35f);
                    yield return new WaitForSeconds(.12f);
                    for (float t = 0; t < dur; t += Time.deltaTime)
                    {
                        cc.Move(dir * (a.range / dur) * Time.deltaTime + Vector3.down * 2f * Time.deltaTime);
                        if (!hit && a.power > 0 && boss && Dist(boss) < boss.Radius + radius + 1f && LevelWith(boss, 1f)) { hit = true; boss.Hit(dmg, a, this); ThirdPersonCamera.Shake = .3f; }
                        yield return null;
                    }
                    break;
                }
                case AbilityKind.Buff:
                    yield return new WaitForSeconds(hitAt);
                    if (a.shield > 0) { shield = a.shield; shieldT = a.duration; }
                    if (a.reflect > 0) { reflect = a.reflect; reflectT = a.duration; }
                    if (a.regen > 0) { regenBonus = a.regen; regenT = a.duration; }
                    if (a.slowBoss > 0 && boss) boss.Weaken(a.slowBoss, a.duration);
                    Fx.Burst(transform.position + Vector3.up * Height * .6f, new Color(.4f, .9f, 1f), radius * 2.5f, 25);
                    BattleHUD.Float(transform.position + Vector3.up * Height * 1.3f, a.name, new Color(.5f, .9f, 1f));
                    break;
                case AbilityKind.Heal:
                    yield return new WaitForSeconds(hitAt);
                    Heal(S.maxHp * a.heal);
                    if (a.speedBuff > 0) { speedBuff = a.speedBuff; speedBuffT = a.duration; }
                    Fx.Burst(transform.position + Vector3.up * Height * .5f, new Color(.4f, 1f, .5f), radius * 2.5f, 30);
                    break;
            }
            // recovery: most of the follow-through must play before the next move
            float left = (moving ? 0 : animDur * .8f) - (Time.time - t0);
            yield return new WaitForSeconds(Mathf.Max(.1f, left));
            busy = false;
        }

        Vector3 Mouth => transform.position + transform.forward * radius * 1.6f + Vector3.up * Height * .55f;
        Transform headBone; bool headSearched;
        /// <summary>Front of the jaws (head bone if found), where the tongue comes out.</summary>
        public Vector3 TongueRoot
        {
            get
            {
                if (!headSearched) { headSearched = true; foreach (var t in GetComponentsInChildren<Transform>()) if (t.name == "head") { headBone = t; break; } }
                return headBone ? headBone.position + transform.forward * Height * .18f : Mouth;
            }
        }

        void Heal(float v) { Hp = Mathf.Min(S.maxHp, Hp + v); BattleHUD.Float(transform.position + Vector3.up * Height * 1.2f, "+" + Mathf.RoundToInt(v), new Color(.4f, 1f, .5f)); }

        public float Dist(BossAI b) => Flat(b.transform.position - transform.position).magnitude;
        /// <summary>Vertical gap check, so a flying boss must be reached in the air.</summary>
        bool LevelWith(BossAI b, float extra)
        {
            float dy = Mathf.Abs(b.Center.y - (transform.position.y + Height * .5f));
            return dy < b.def.height * .55f + Height * .6f + extra;
        }

        bool InReach(BossAI b, float range, float cone)
        {
            if (!LevelWith(b, range * .3f)) return false;
            var d = Flat(b.transform.position - transform.position);
            float dist = d.magnitude - b.Radius - radius;
            return dist < range && (d.magnitude < b.Radius + radius + .5f || Vector3.Angle(transform.forward, d) < cone);
        }
        static Vector3 Flat(Vector3 v) { v.y = 0; return v; }

        public void TakeHit(float raw, BossAI from, float stun = 0, float knock = 0)
        {
            if (Remote) return;                  // online: every player takes damage on their own PC only
            if (Dead || BattleManager.I.Over || BattleManager.I.Training) return;
            float d = Combat.Mitigate(raw, S.def) * (shieldT > 0 ? 1 - shield : 1);
            Hp -= d;
            if (rig && !busy) rig.Flinch();
            BattleHUD.Float(transform.position + Vector3.up * Height, "-" + Mathf.RoundToInt(d), new Color(1f, .35f, .25f));
            ThirdPersonCamera.Shake = Mathf.Max(ThirdPersonCamera.Shake, .35f);
            if (reflectT > 0 && from) from.Hit(d * reflect, null, this);
            if (S.poisonTouch > 0 && from) from.Poison(S.poisonTouch, 3f);
            if (stun > 0) rootedT = Mathf.Max(rootedT, stun);
            if (knock > 0 && from) StartCoroutine(Knock(Flat(transform.position - from.transform.position).normalized * knock));
            if (Hp <= 0) { Hp = 0; if (rig) rig.Act("roar", 1f); BattleManager.I.PilotDown(this); }
        }

        /// <summary>Small external push (whirlpool current).</summary>
        public void Drag(Vector3 delta) { if (cc.enabled) cc.Move(delta); }

        /// <summary>Dragged toward a point (tentacle pull).</summary>
        public void Pull(Vector3 to, float dur) => StartCoroutine(PullCo(to, dur));
        IEnumerator PullCo(Vector3 to, float dur)
        {
            Vector3 from = transform.position;
            for (float t = 0; t < dur && !Dead; t += Time.deltaTime)
            {
                var want = Vector3.Lerp(from, to, t / dur); want.y = transform.position.y;
                if (cc.enabled) cc.Move(want - transform.position + Vector3.down * .5f * Time.deltaTime);
                yield return null;
            }
        }

        IEnumerator Knock(Vector3 v)
        {
            for (float t = 0; t < .25f; t += Time.deltaTime) { if (cc.enabled) cc.Move(v * 4f * Time.deltaTime); yield return null; }
        }
    }

    // ═══════════════════════════════ invader boss ═══════════════════════════════
    public class BossAI : MonoBehaviour
    {
        public BossDef def;
        public float Hp { get; private set; }
        public float Radius { get; private set; }
        public Vector3 Center => transform.position + Vector3.up * def.height * .35f;
        MonsterPilot target;
        CreatureRig rig;
        float nextAttack = 2.5f, stunT, poisonDps, poisonT, armorBreakT, armorBreak, weakT, weak, turnSpeed = 90f;
        bool acting, enraged;
        int combo;
        bool Sea => def.arena == "sea";
        bool Sky => def.arena == "sky";
        /// <summary>Leviathan under the surface: out of reach until it breaches.</summary>
        public bool Submerged { get; private set; }
        public bool Airborne => Sky && transform.position.y - BattleManager.Ground(transform.position).y > 2.5f;
        float orbit = 1f;

        public void Init(BossDef d, MonsterPilot t)
        {
            def = d; target = t; Hp = d.hp;
            rig = GetComponentInChildren<CreatureRig>();
            Radius = d.height * (d.arena == "sea" ? .45f : .28f);
            if (Sea || Sky) transform.position = Rest(transform.position);
        }

        /// <summary>Resting height for the arena: on the ground, swimming at the surface, or cruising in the air.</summary>
        Vector3 Rest(Vector3 p)
        {
            if (Sea) { p.y = BattleManager.SeaLevel - def.height * .42f; return p; }
            var g = BattleManager.Ground(p);
            if (Sky) g.y += 11f + Mathf.Sin(Time.time * .4f) * 2f;
            return g;
        }

        float retargetT;
        /// <summary>Co-op: hunt the nearest monster still standing; re-evaluated every few seconds, never mid-attack.</summary>
        void Retarget(float dt)
        {
            if (acting) return;
            retargetT -= dt;
            if (target && !target.Dead && retargetT > 0) return;
            retargetT = UnityEngine.Random.Range(4f, 7f);
            var bm = BattleManager.I; if (!bm) return;
            MonsterPilot best = null; float bd = float.MaxValue;
            foreach (var p in bm.Pilots)
            {
                if (!p || p.Dead) continue;
                float d = (p.transform.position - transform.position).sqrMagnitude;
                if (d < bd) { bd = d; best = p; }
            }
            if (best) target = best;
        }

        /// <summary>Training dummy (possession machine): stands its ground, never attacks, refills when beaten.</summary>
        public bool training;

        // ── online: the host runs this AI; everyone else gets a puppet that follows the host's updates,
        //    replays the host's attacks (so each player takes the hits on their own PC) and forwards damage ──
        public bool puppet;
        public MonsterPilot Target => target;
        public bool Acting => acting;
        Vector3 netPos; float netYaw, netSpeed; bool netInit, netDead;

        public void NetState(Vector3 p, float yaw, float hp, float spd)
        {
            if (!puppet) return;
            netPos = p; netYaw = yaw; netSpeed = spd;
            if (!netInit) { netInit = true; transform.position = p; }
            if (netDead) return;
            Hp = Mathf.Min(Hp, hp);
            if (Hp <= 0)
            {
                netDead = true; Hp = 0;
                if (rig) rig.Act("roar", 2f);
                StartCoroutine(Die());
                BattleManager.I.End(true);
            }
        }

        void PuppetUpdate(float dt)
        {
            if (!enraged && Hp < def.hp * .5f && Hp > 0)
            {
                enraged = true;
                BattleHUD.Banner("격노", $"{def.name}이(가) 분노했다! 공격이 빨라진다.", 2.5f);
                if (rig) rig.Act("roar", 1.4f);
            }
            if (rig) { rig.swimming = Sea; rig.flying = Sky && Airborne; rig.running = false; }
            if (Hp <= 0) { if (rig) rig.speed = 0; return; }
            if (netInit && !acting)
            {
                float k = 1 - Mathf.Exp(-8f * dt);
                transform.position = Vector3.Lerp(transform.position, netPos, k);
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.Euler(0, netYaw, 0), k);
                if (rig) rig.speed = netSpeed;
            }
            else if (rig && !acting) rig.speed = 0;
            var me = BattleManager.I ? BattleManager.I.Pilot : null;
            if (rig && me) rig.lookTarget = (target ? target : me).Center;
        }

        /// <summary>Puppet: the host's boss started a move against a player; play it here too.</summary>
        public void RemoteAttack(string id, MonsterPilot t)
        {
            if (!puppet || Hp <= 0 || def == null) return;
            StartCoroutine(AttackRemote(id, t));
        }

        IEnumerator AttackRemote(string id, MonsterPilot t)
        {
            for (float w = 0; acting && w < 1.5f; w += Time.deltaTime) yield return null;     // let the previous move finish
            if (acting || Hp <= 0) yield break;
            if (t) target = t;
            if (!target) yield break;
            acting = true;
            float dist = Flat(target.transform.position - transform.position).magnitude;
            Func<IEnumerator> f = null;
            foreach (var o in Options(dist, true)) if (o.id == id) { f = o.f; break; }
            if (f != null) yield return f();
            acting = false;
        }

        void Update()
        {
            if (def == null) return;
            float dt = Time.deltaTime;
            if (puppet) { PuppetUpdate(dt); return; }
            Retarget(dt);
            if (!target) return;
            stunT -= dt; armorBreakT -= dt; weakT -= dt;
            if (poisonT > 0) { poisonT -= dt; Damage(poisonDps * dt, false); }
            if (Hp <= 0 || BattleManager.I.Over) { if (rig) rig.speed = 0; return; }
            if (!enraged && Hp < def.hp * .5f)
            {
                enraged = true;
                BattleHUD.Banner("격노", $"{def.name}이(가) 분노했다! 공격이 빨라진다.", 2.5f);
                if (rig) rig.Act("roar", 1.4f);
                nextAttack = 1.5f;
            }
            if (rig) { rig.swimming = Sea; rig.flying = Sky && Airborne; rig.running = false; }
            if (training)
            {
                if (rig) { rig.speed = 0; rig.lookTarget = target.Center; }
                return;
            }
            if (stunT > 0 || acting) { if (rig) rig.speed = 0; return; }
            Vector3 to = target.transform.position - transform.position; to.y = 0;
            float dist = to.magnitude;
            float spd = def.speed * (enraged ? 1.25f : 1f);
            Vector3 dir = to.sqrMagnitude > .01f ? to.normalized : transform.forward;
            float v;
            if (Sky || Sea)
            {
                // circle the player at a distance (sky: high above, sea: prowling round at the surface)
                float want = Sky ? 15f : 13f;
                var tangent = Vector3.Cross(Vector3.up, dir) * orbit;
                dir = (tangent + dir * Mathf.Clamp((dist - want) / 6f, -1f, 1f)).normalized;
                if (UnityEngine.Random.value < dt * .1f) orbit = -orbit;
                v = spd * .8f;
            }
            else v = dist > Radius + target.Radius + 1.5f ? spd : 0;
            var look = Quaternion.LookRotation(dir);
            float before = transform.eulerAngles.y;
            transform.rotation = Quaternion.RotateTowards(transform.rotation, look, turnSpeed * (Sky || Sea ? 1.4f : 1f) * dt);
            if (v > 0) transform.position += transform.forward * v * dt;
            if (Sky || Sea)
            {
                var r = Rest(transform.position);
                float ny = Mathf.Lerp(transform.position.y, r.y, 1 - Mathf.Exp(-1.5f * dt));
                if (rig) rig.climb = (ny - transform.position.y) / Mathf.Max(dt, 1e-4f);
                transform.position = new Vector3(transform.position.x, ny, transform.position.z);
            }
            else if (v > 0) transform.position = BattleManager.Ground(transform.position);
            if (rig) { rig.speed = v / Mathf.Max(1f, def.height * .25f); rig.turnRate = Mathf.DeltaAngle(before, transform.eulerAngles.y) / Mathf.Max(dt, 1e-4f); rig.lookTarget = target.Center; }
            nextAttack -= dt;
            if (nextAttack <= 0) StartCoroutine(Attack(dist));
        }

        string last;

        /// <summary>Each boss has its own move set; moves are picked by weight from what suits the distance and
        /// position of the player, never the same one twice in a row, and enraged bosses unlock their worst moves.</summary>
        IEnumerator Attack(float dist)
        {
            acting = true;
            combo++;
            var opts = Options(dist, false);
            float sum = 0; foreach (var o in opts) sum += o.w;
            float r = UnityEngine.Random.value * sum;
            var pick = opts.Count > 0 ? opts[opts.Count - 1] : default;
            foreach (var o in opts) { if (r < o.w) { pick = o; break; } r -= o.w; }
            if (pick.f != null)
            {
                last = pick.id;
                NetBattle.BossAttack(pick.id, target);           // online host: the other players replay it
                yield return pick.f();
            }
            nextAttack = (enraged ? 1.2f : 2.0f) + UnityEngine.Random.value;
            acting = false;
        }

        /// <summary>The moves that suit this distance, weighted (all = every move of the boss, for replays).</summary>
        List<(string id, float w, Func<IEnumerator> f)> Options(float dist, bool all)
        {
            float atk = def.atk * (weakT > 0 ? 1 - weak : 1);
            float tele = enraged ? .75f : 1f;
            bool behind = Vector3.Angle(transform.forward, Flat(target.transform.position - transform.position)) > 110f;
            var opts = new List<(string id, float w, Func<IEnumerator> f)>();
            void O(string id, float w, Func<IEnumerator> f) { if (w > 0 || all) opts.Add((id, id == last ? w * .1f : w, f)); }
            float E(float w) => enraged ? w : 0;
            switch (def.id)
            {
                case "boss_ravager":       // fast hunter: claws, pounces, tail
                    O("swipe", dist < 9 ? 3f : 0, () => Swipe(atk, 7f, .65f * tele));
                    O("claws", dist < 11 ? 2.5f : 0, () => ClawCombo(atk * .75f, enraged ? 4 : 3, .7f * tele));
                    O("sweep", behind ? 5f : dist < 8 ? 1f : 0, () => TailSweep(atk * 1.1f, .7f * tele));
                    O("ring", dist < 8 ? 1.5f : 0, () => Ring(atk * 1.1f, 7f, .9f * tele, "crouch", "spin", knock: 2f));
                    O("leap", dist > 10 ? 3f : .8f, () => Leap(atk * 1.4f, 4.5f, 1.1f * tele));
                    O("pounces", E(dist > 6 ? 3f : 1.5f), () => PounceChain(atk * 1.0f, 3));
                    O("spines", dist > 12 ? 1.8f : .4f, () => Volley(atk * .45f, 7, 30f, new Color(1f, .55f, .2f), .8f * tele, size: .35f, speed: 28f));
                    break;
                case "boss_colossus":      // slow titan: quakes, shockwaves, thrown crystal
                    O("stomp", dist < 10 ? 3f : 0, () => Ring(atk * 1.3f, 10f, 1.3f * tele, "rear", "quake", stun: .8f));
                    O("shock", dist < 18 ? 2.2f : .6f, () => Shockwave(atk * 1.0f, 1.2f * tele));
                    O("charge", dist > 8 ? 2f : .5f, () => Charge(atk * 1.4f, 26f, 1.1f * tele));
                    O("volley", 1.5f, () => Volley(atk * .7f, 5, 40f, new Color(.3f, .9f, 1f), .9f * tele));
                    O("rock", dist > 9 ? 2.6f : .5f, () => RockThrow(atk * 1.5f, 1.0f * tele));
                    O("rain", enraged ? 2.6f : .8f, () => MeteorRain(atk * .9f, enraged ? 9 : 5, new Color(.3f, .9f, 1f), "roar"));
                    break;
                case "boss_abyss":         // tentacles, poison, pulls
                    O("spin", dist < 11 ? 2.5f : 0, () => Ring(atk * 1.1f, 11f, 1.0f * tele, "crouch", "spin", knock: 3f));
                    O("grab", 2f, () => Grab(atk * .8f, 1.0f * tele));
                    O("venom", 1.8f, () => Volley(atk * .6f, 3, 18f, new Color(.9f, .2f, 1f), .8f * tele, poison: 5f));
                    O("erupt", 2.5f, () => Eruptions(atk * .9f, enraged ? 6 : 4, .8f * tele));
                    O("pools", dist > 5 ? 2f : .6f, () => PoisonPools(atk * .35f, enraged ? 4 : 3, .8f * tele));
                    O("pull", dist > 7 && dist < 24 ? 2.2f : 0, () => PullBite(atk * 1.2f, .9f * tele));
                    break;
                case "boss_leviathan":     // sea: lunges at the surface, dives and breaches, whirlpools, tail waves
                    O("lunge", dist > 6 ? 2.5f : 1f, () => Charge(atk * 1.3f, 28f, .9f * tele));
                    O("breach", 3f, () => DiveBreach(atk * 1.7f, 1.0f * tele));
                    O("whirl", 1.8f, () => Whirlpool(atk * .4f, .9f * tele));
                    O("wave", dist < 20 ? 2f : .6f, () => Shockwave(atk * .9f, 1.1f * tele));
                    O("jets", 1.8f, () => Volley(atk * .55f, 7, 50f, new Color(.4f, .9f, 1f), .8f * tele, size: .5f, speed: 24f));
                    O("lure", dist < 18 ? 1.5f : 0, () => LureFlash(atk * .5f, .9f * tele));
                    O("bite", dist < 9 ? 2.5f : 0, () => Swipe(atk * 1.1f, 6f, .7f * tele, "thrash"));
                    break;
                case "boss_stormwing":     // sky: swoops, lightning, wind blades, gusts from above
                    O("swoop", 3f, () => Swoop(atk * 1.5f, 1.0f * tele));
                    O("bolts", 2.5f, () => MeteorRain(atk * .8f, enraged ? 10 : 6, new Color(.6f, .8f, 1f), "screech", fall: .55f));
                    O("blades", 2f, () => Volley(atk * .5f, 5, 36f, new Color(.7f, .85f, 1f), .8f * tele, size: .45f, speed: 30f));
                    O("gust", dist < 22 ? 1.6f : 0, () => WingGust(atk * .6f, .9f * tele));
                    O("storm", 1.6f, () => StormColumn(atk * 1.2f, 1.1f * tele));
                    O("spiral", E(2f), () => FireSpiral(atk * .45f, new Color(.6f, .8f, 1f), .9f * tele));
                    break;
                default:                   // queen: three heads, wings, fire
                    O("dive", 1.5f, () => Leap(atk * 1.6f, 8f, 1.6f * tele, fly: true));
                    O("roar", dist < 12 ? 2f : 0, () => Ring(atk * 1.0f, 12f, 1.2f * tele, null, "screech", knock: 5f));
                    O("volley", 1.4f, () => Volley(atk * .55f, 9, 50f, new Color(1f, .35f, .1f), .9f * tele));
                    O("breath", dist < 22 ? 3f : .8f, () => BreathSweep(atk * .4f, new Color(1f, .4f, .1f), 1.0f * tele));
                    O("gust", dist < 14 ? 2f : 0, () => WingGust(atk * .6f, .9f * tele));
                    O("spiral", 1.8f, () => FireSpiral(atk * .5f, new Color(1f, .3f, .1f), .9f * tele));
                    O("claws", dist < 10 ? 1.5f : 0, () => ClawCombo(atk * .8f, 3, .7f * tele));
                    O("rain", E(2.5f), () => MeteorRain(atk * 1.0f, 10, new Color(1f, .35f, .1f), "screech"));
                    break;
            }
            return opts;
        }

        // ── shared helpers ──
        static WaitForSeconds W(float t) => new WaitForSeconds(Mathf.Max(0, t));
        void Face() { var d = Flat(target.transform.position - transform.position); if (d.sqrMagnitude > .01f) transform.rotation = Quaternion.LookRotation(d); }
        bool InCone(Vector3 from, Vector3 dir, float r, float ang)
        {
            var d = Flat(target.transform.position - from);
            return d.magnitude < r + target.Radius && (d.magnitude < target.Radius + 1f || Vector3.Angle(dir, d) < ang * .5f);
        }

        /// <summary>Wind-up hold (if there is time) then the strike motion, timed so the blow lands when tele runs out.</summary>
        IEnumerator Strike(string wind, string anim, float tele)
        {
            float h = CreatureRig.HitTime(anim);
            float pre = tele - h;
            if (pre > .05f)
            {
                if (rig && wind != null) rig.Act(wind, pre + .2f);
                yield return W(pre);
                if (rig) rig.Act(anim);
                yield return W(h);
            }
            else
            {
                if (rig) rig.Act(anim, CreatureRig.Duration(anim) * tele / Mathf.Max(.05f, h));
                yield return W(tele);
            }
        }

        // ── melee ──
        IEnumerator Swipe(float dmg, float range, float tele, string anim = "claw")
        {
            Face();
            float r = Radius + range;
            Telegraph.Cone(transform.position, transform.forward, r, 110f, tele);
            yield return Strike("crouch", anim, tele);
            Fx.Burst(transform.position + transform.forward * r * .6f + Vector3.up, def.glow, 2.5f, 30);
            if (InCone(transform.position, transform.forward, r, 110f)) target.TakeHit(dmg, this, 0, 2f);
            yield return W(.4f);
        }

        IEnumerator ClawCombo(float dmg, int n, float tele)
        {
            for (int i = 0; i < n; i++)
            {
                Face();
                float t = i == 0 ? tele : .42f * tele + .1f;
                float r = Radius + 5.5f;
                Telegraph.Cone(transform.position, transform.forward, r, 100f, t);
                if (i == 0) yield return Strike("crouch", "claw", t);
                else
                {
                    if (rig) rig.Act("claw", CreatureRig.Duration("claw") * t / CreatureRig.HitTime("claw"));
                    var step = transform.forward * 1.6f;            // each rake steps forward
                    for (float k = 0; k < t; k += Time.deltaTime) { transform.position = BattleManager.Ground(transform.position + step * Time.deltaTime / t); yield return null; }
                }
                Fx.Burst(transform.position + transform.forward * r * .6f + Vector3.up, def.glow, 2f, 22);
                ThirdPersonCamera.Shake = Mathf.Max(ThirdPersonCamera.Shake, .3f);
                if (InCone(transform.position, transform.forward, r, 100f)) target.TakeHit(dmg, this, 0, 1.5f);
            }
            yield return W(.5f);
        }

        IEnumerator TailSweep(float dmg, float tele)
        {
            // punishes standing behind: a wide arc behind the boss
            float r = Radius + def.height * .9f;
            Telegraph.Cone(transform.position, -transform.forward, r, 170f, tele);
            yield return Strike(null, "whip", tele);
            Fx.Burst(transform.position - transform.forward * r * .6f + Vector3.up, new Color(.7f, .6f, .5f), 3f, 40);
            ThirdPersonCamera.Shake = .5f;
            if (InCone(transform.position, -transform.forward, r, 170f)) target.TakeHit(dmg, this, 0, 5f);
            yield return W(.5f);
        }

        IEnumerator Ring(float dmg, float r, float tele, string wind, string anim, float stun = 0, float knock = 0)
        {
            Telegraph.Show(transform.position, r, tele);
            yield return Strike(wind, anim, tele);
            Fx.Burst(transform.position + Vector3.up * .3f, def.glow, r, 70);
            ThirdPersonCamera.Shake = .7f;
            if (Flat(target.transform.position - transform.position).magnitude < r + target.Radius) target.TakeHit(dmg, this, stun, knock);
            yield return W(.5f);
        }

        // ── movement attacks ──
        IEnumerator Leap(float dmg, float r, float tele, bool fly = false, float travel = 0)
        {
            Vector3 start = transform.position, end = BattleManager.Ground(target.transform.position);
            if (Sea) end = Rest(end);
            float dur = travel > 0 ? travel : fly ? 1.4f : .8f, apex = fly ? def.height * 1.5f : def.height * .6f;
            string anim = fly ? "dive" : "hop";
            float D = fly ? dur / (.94f - .15f) : dur / (.85f - .25f), wind = D * (fly ? .15f : .25f);
            Telegraph.Show(end, r, tele + wind + dur);
            if (rig) rig.Act("crouch", tele + .2f);
            Face();
            yield return W(tele);
            if (rig) rig.Act(anim, D);
            yield return W(wind);
            for (float t = 0; t < 1; t += Time.deltaTime / dur)
            {
                transform.position = Vector3.Lerp(start, end, t) + Vector3.up * apex * 4 * t * (1 - t);
                yield return null;
            }
            transform.position = end;
            Fx.Burst(end + Vector3.up * .3f, new Color(.6f, .55f, .5f), r * 1.2f, 90);
            ThirdPersonCamera.Shake = 1f;
            if (Flat(target.transform.position - end).magnitude < r + target.Radius) target.TakeHit(dmg, this, .4f, 3f);
            yield return W(.6f);
        }

        IEnumerator PounceChain(float dmg, int n)
        {
            BattleHUD.Float(Center + Vector3.up * def.height * .5f, "연속 도약!", new Color(1f, .6f, .3f));
            for (int i = 0; i < n; i++) yield return Leap(dmg, 3.5f, .45f, travel: .55f);
        }

        IEnumerator Charge(float dmg, float len, float tele)
        {
            Vector3 dir = Flat(target.transform.position - transform.position).normalized;
            if (dir.sqrMagnitude < .1f) dir = transform.forward;
            transform.rotation = Quaternion.LookRotation(dir);
            Telegraph.Line(transform.position, dir, len, Radius * 1.4f, tele);
            if (rig) rig.Act("gore", tele + .2f);
            yield return W(tele);
            if (rig) rig.Act("dash", 1f);
            bool hit = false;
            for (float t = 0; t < .7f; t += Time.deltaTime)
            {
                var np = transform.position + dir * len / .7f * Time.deltaTime;
                transform.position = Sea || Sky ? new Vector3(np.x, transform.position.y, np.z) : BattleManager.Ground(np);
                if (Sea && UnityEngine.Random.value < .3f) { var rp = transform.position; rp.y = BattleManager.SeaLevel; Ripple.At(rp, Radius * 2f, 1.2f); }
                if (rig) { rig.speed = def.speed * 2; rig.running = true; }
                if (!hit && Flat(target.transform.position - transform.position).magnitude < Radius + target.Radius) { hit = true; target.TakeHit(dmg, this, .3f, 6f); }
                yield return null;
            }
            if (rig) rig.Act("flinch");
            ThirdPersonCamera.Shake = .5f;
            yield return W(.5f);
        }

        // ── ranged ──
        IEnumerator Volley(float dmg, int n, float spread, Color col, float tele, float poison = 0, float size = .6f, float speed = 20f)
        {
            Face();
            yield return Strike("crouch", "spew", tele);
            var from = transform.position + transform.forward * Radius + Vector3.up * def.height * .5f;
            for (int i = 0; i < n; i++)
            {
                float a = n > 1 ? -spread / 2 + spread * i / (n - 1) : 0;
                var dir = Quaternion.Euler(0, a, 0) * Flat(target.transform.position - transform.position).normalized;
                var to = from + dir * 30f; to.y = target.transform.position.y + target.Height * .5f;
                var tgt = target;
                Projectile.Fire(from, to, speed, col, size, null, null, tgt, () => { tgt.TakeHit(dmg, this); if (poison > 0) tgt.StartCoroutine(PoisonPilot(tgt, poison)); });
                yield return W(.05f);
            }
            yield return W(.4f);
        }

        IEnumerator Grab(float dmg, float tele)
        {
            var at = BattleManager.Ground(target.transform.position);
            Telegraph.Show(at, 3.5f, tele);
            yield return Strike(null, "coil", tele);
            Fx.Burst(at + Vector3.up * .3f, def.glow, 3.5f, 40);
            if (Flat(target.transform.position - at).magnitude < 3.5f + target.Radius) target.TakeHit(dmg, this, 1.6f);
            yield return W(.5f);
        }

        IEnumerator Shockwave(float dmg, float tele)
        {
            // three expanding rings after a slam — jump over them
            BattleHUD.Float(target.transform.position + Vector3.up * (target.Height + 1f), "점프로 피하세요!", new Color(1f, .9f, .4f));
            const float gap = .4f;
            for (int i = 0; i < 3; i++) { float rin = Radius + 1f + i * 4.5f; Telegraph.Donut(transform.position, rin, rin + 3.2f, tele + gap * i); }
            yield return Strike("rear", "quake", tele);
            ThirdPersonCamera.Shake = .9f;
            var c = transform.position;
            for (int i = 0; i < 3; i++)
            {
                float rin = Radius + 1f + i * 4.5f, rout = rin + 3.2f;
                for (int k = 0; k < 16; k++)
                {
                    float a = k / 16f * Mathf.PI * 2;
                    Fx.Burst(c + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * (rin + rout) * .5f + Vector3.up * .3f, def.glow, 1.2f, 6);
                }
                float d = Flat(target.transform.position - c).magnitude;
                if (d > rin - target.Radius && d < rout + target.Radius && !target.Airborne) target.TakeHit(dmg, this, .3f, 2f);
                yield return W(gap);
            }
            yield return W(.3f);
        }

        IEnumerator MeteorRain(float dmg, int n, Color col, string anim, float fall = 1.1f)
        {
            BattleHUD.Banner("", $"{def.name}이(가) 하늘에서 파편을 쏟아낸다!", 1.6f);
            if (rig) rig.Act(anim, 1.4f);
            yield return W(.4f);
            for (int i = 0; i < n; i++)
            {
                var off = UnityEngine.Random.insideUnitCircle * (i == 0 ? 0 : 7f);
                var at = BattleManager.Ground(target.transform.position + new Vector3(off.x, 0, off.y));
                Telegraph.Show(at, 2.8f, fall);
                var sky = at + Vector3.up * 28f + new Vector3(UnityEngine.Random.Range(-6f, 6f), 0, UnityEngine.Random.Range(-6f, 6f));
                var tgt = target;
                Shell.Lob(sky, at, fall, col, .9f, 0, () =>
                {
                    Fx.Burst(at + Vector3.up * .3f, col, 2.8f, 40);
                    ThirdPersonCamera.Shake = Mathf.Max(ThirdPersonCamera.Shake, .35f);
                    if (tgt && Flat(tgt.transform.position - at).magnitude < 2.8f + tgt.Radius) tgt.TakeHit(dmg, this, 0, 2f);
                });
                yield return W(.22f);
            }
            yield return W(1.2f);
        }

        IEnumerator RockThrow(float dmg, float tele)
        {
            Face();
            float fly = 1.2f;
            var at = BattleManager.Ground(target.transform.position);
            Telegraph.Show(at, 4f, tele + fly);
            yield return Strike("rear", "claw", tele);
            var from = transform.position + Vector3.up * def.height * .9f + transform.forward * Radius * .5f;
            var tgt = target;
            Shell.Lob(from, at, fly, def.glow, 1.6f, def.height * .9f, () =>
            {
                Fx.Burst(at + Vector3.up * .3f, new Color(.6f, .55f, .5f), 4f, 70);
                Fx.Burst(at + Vector3.up * .5f, def.glow, 3f, 30);
                ThirdPersonCamera.Shake = .8f;
                if (tgt && Flat(tgt.transform.position - at).magnitude < 4f + tgt.Radius) tgt.TakeHit(dmg, this, .6f, 4f);
            });
            yield return W(fly + .3f);
        }

        IEnumerator Eruptions(float dmg, int n, float tele)
        {
            // tentacles burst out of the ground under the player, one after another — keep moving
            if (rig) rig.Act("coil", 1.2f);
            for (int i = 0; i < n; i++)
            {
                var at = BattleManager.Ground(target.transform.position);
                Telegraph.Show(at, 2.6f, .65f * tele);
                StartCoroutine(Erupt(at, dmg, .65f * tele));
                yield return W(.42f);
            }
            yield return W(.8f);
        }

        IEnumerator Erupt(Vector3 at, float dmg, float delay)
        {
            yield return W(delay);
            Fx.Burst(at + Vector3.up * .2f, def.glow, 2.6f, 35);
            Fx.Burst(at + Vector3.up * 1.5f, new Color(.25f, .1f, .2f), 1.5f, 20);
            ThirdPersonCamera.Shake = Mathf.Max(ThirdPersonCamera.Shake, .3f);
            if (target && Flat(target.transform.position - at).magnitude < 2.6f + target.Radius) target.TakeHit(dmg, this, .35f, 0);
        }

        IEnumerator PoisonPools(float dps, int n, float tele)
        {
            Face();
            yield return Strike("crouch", "spew", tele);
            var from = transform.position + transform.forward * Radius + Vector3.up * def.height * .6f;
            for (int i = 0; i < n; i++)
            {
                var off = UnityEngine.Random.insideUnitCircle * (i == 0 ? 0 : 6f);
                var at = BattleManager.Ground(target.transform.position + new Vector3(off.x, 0, off.y));
                Shell.Lob(from, at, .9f, new Color(.7f, 1f, .2f), .7f, 6f, () => Hazard.Pool(at, 3.2f, dps, 7f, new Color(.55f, 1f, .2f)));
                yield return W(.15f);
            }
            yield return W(.6f);
        }

        IEnumerator PullBite(float dmg, float tele)
        {
            Face();
            var dir = transform.forward;
            float len = 26f;
            Telegraph.Line(transform.position, dir, len, 3f, tele);
            yield return Strike(null, "coil", tele);
            var d = target.transform.position - transform.position; d.y = 0;
            float side = Vector3.Cross(dir, d.normalized).magnitude * d.magnitude;
            if (Vector3.Dot(d, dir) > 0 && d.magnitude < len + target.Radius && side < 1.5f + target.Radius)
            {
                BattleHUD.Float(target.transform.position + Vector3.up * target.Height, "끌려간다!", new Color(1f, .4f, .9f));
                target.TakeHit(dmg * .3f, this, .7f);
                target.Pull(transform.position + dir * (Radius + target.Radius + 1.2f), .5f);
                yield return W(.5f);
                Face();
                if (rig) rig.Act("thrash");
                yield return W(CreatureRig.HitTime("thrash"));
                Fx.Burst(transform.position + transform.forward * (Radius + 1f) + Vector3.up * 1.5f, def.glow, 2f, 25);
                if (Flat(target.transform.position - transform.position).magnitude < Radius + target.Radius + 3f) target.TakeHit(dmg, this, 0, 3f);
            }
            yield return W(.6f);
        }

        IEnumerator BreathSweep(float dmg, Color col, float tele)
        {
            // the three heads pour fire across a wide arc
            Face();
            const float sweep = 1.3f, arc = 100f, range = 20f;
            Telegraph.Cone(transform.position, transform.forward, range, arc, tele + sweep);
            yield return Strike("rear", "spew", tele);
            if (rig) rig.Act("screech", sweep + .3f);
            var fwd = transform.forward;
            var from = transform.position + fwd * Radius + Vector3.up * def.height * .6f;
            var tgt = target;
            for (float t = 0; t < sweep; t += .06f)
            {
                float a = Mathf.Lerp(-arc * .5f, arc * .5f, t / sweep);
                var dir = Quaternion.Euler(0, a, 0) * fwd;
                var to = from + dir * range; to.y = tgt.transform.position.y + tgt.Height * .4f;
                Projectile.Fire(from, to, 26f, col, .5f, null, null, tgt, () => tgt.TakeHit(dmg, this));
                yield return W(.06f);
            }
            yield return W(.4f);
        }

        IEnumerator WingGust(float dmg, float tele)
        {
            Face();
            float r = 15f;
            Telegraph.Cone(transform.position, transform.forward, r, 120f, tele);
            yield return Strike("rear", "roar", tele);
            for (int k = 0; k < 10; k++)
            {
                var dir = Quaternion.Euler(0, UnityEngine.Random.Range(-60f, 60f), 0) * transform.forward;
                Fx.Burst(transform.position + dir * UnityEngine.Random.Range(3f, r) + Vector3.up * .5f, new Color(.8f, .75f, .7f), 2f, 10);
            }
            ThirdPersonCamera.Shake = .6f;
            if (InCone(transform.position, transform.forward, r, 120f)) target.TakeHit(dmg, this, 0, 10f);
            yield return W(.5f);
        }

        IEnumerator FireSpiral(float dmg, Color col, float tele)
        {
            yield return Strike("crouch", "screech", tele);
            var from = transform.position + Vector3.up * def.height * .45f;
            var tgt = target;
            float a0 = UnityEngine.Random.value * 360f;
            for (int s = 0; s < 18; s++)
            {
                for (int arm = 0; arm < 3; arm++)
                {
                    var dir = Quaternion.Euler(0, a0 + s * 14f + arm * 120f, 0) * Vector3.forward;
                    var to = from + dir * 32f; to.y = tgt.transform.position.y + tgt.Height * .4f;
                    Projectile.Fire(from + dir * Radius, to, 15f, col, .5f, null, null, tgt, () => tgt.TakeHit(dmg, this));
                }
                yield return W(.09f);
            }
            yield return W(.4f);
        }

        // ── sea (leviathan) ──
        IEnumerator DiveBreach(float dmg, float tele)
        {
            // sinks out of sight, hunts under the surface, then erupts beneath the player
            BattleHUD.Float(Center + Vector3.up * 2f, "잠수!", new Color(.5f, .9f, 1f));
            if (rig) rig.Act("dive", 1.2f);
            Submerged = true;
            Vector3 p0 = transform.position;
            for (float t = 0; t < .8f; t += Time.deltaTime) { transform.position = p0 + Vector3.down * def.height * 1.3f * (t / .8f); yield return null; }
            for (float t = 0; t < 1.4f; t += Time.deltaTime)
            {
                var goal = target.transform.position; goal.y = transform.position.y;
                transform.position = Vector3.MoveTowards(transform.position, goal, def.speed * 2.2f * Time.deltaTime);
                if (UnityEngine.Random.value < .15f) { var rp = transform.position; rp.y = BattleManager.SeaLevel; Ripple.At(rp, 3f, 1f); }
                yield return null;
            }
            var at = target.transform.position; at.y = BattleManager.SeaLevel;
            Telegraph.Show(at, Radius + 3f, tele);
            for (float t = 0; t < tele; t += Time.deltaTime)
            {
                var goal = at; goal.y = transform.position.y;
                transform.position = Vector3.MoveTowards(transform.position, goal, 20f * Time.deltaTime);
                if (UnityEngine.Random.value < .25f) Ripple.At(at + UnityEngine.Random.insideUnitSphere * 2f, 2.5f, .8f);
                yield return null;
            }
            Submerged = false;
            if (rig) rig.Act("breach", 1.2f);
            Vector3 s = transform.position, e = Rest(at);
            Fx.Burst(at, new Color(.8f, .95f, 1f), Radius * 2.5f, 120);
            Ripple.At(at, Radius * 6f, 2f);
            ThirdPersonCamera.Shake = 1f;
            if (Flat(target.transform.position - at).magnitude < Radius + 3f + target.Radius) target.TakeHit(dmg, this, .5f, 6f);
            for (float t = 0; t < 1f; t += Time.deltaTime / 1.1f)
            {
                transform.position = Vector3.Lerp(s, e, t) + Vector3.up * def.height * 2.2f * 4 * t * (1 - t);
                yield return null;
            }
            transform.position = e;
            Fx.Burst(e + Vector3.up, new Color(.8f, .95f, 1f), Radius * 2f, 80);
            Ripple.At(new Vector3(e.x, BattleManager.SeaLevel, e.z), Radius * 5f, 1.8f);
            yield return W(.6f);
        }

        IEnumerator Whirlpool(float dps, float tele)
        {
            var at = target.transform.position; at.y = BattleManager.SeaLevel;
            Telegraph.Donut(at, 1.5f, 9f, tele);
            yield return Strike("crouch", "spin", tele);
            Hazard.Pool(at, 9f, dps, 6f, new Color(.3f, .7f, 1f), pull: 3.5f);
            yield return W(.5f);
        }

        IEnumerator LureFlash(float dmg, float tele)
        {
            Face();
            float r = 18f;
            Telegraph.Cone(transform.position, transform.forward, r, 70f, tele);
            yield return Strike("crouch", "flash", tele);
            Fx.Burst(Center + transform.forward * Radius + Vector3.up * def.height * .4f, def.glow, 5f, 60);
            if (InCone(transform.position, transform.forward, r, 70f))
            {
                target.TakeHit(dmg, this, 1.4f);
                BattleHUD.Float(target.transform.position + Vector3.up * target.Height, "눈부심!", new Color(.5f, 1f, .9f));
            }
            yield return W(.4f);
        }

        // ── sky (stormwing) ──
        IEnumerator Swoop(float dmg, float tele)
        {
            // folds its wings and dives through the player, then climbs away
            Face();
            Vector3 s = transform.position, aim = target.transform.position + Vector3.up * target.Height * .4f;
            var dir = Flat(aim - s).normalized; if (dir.sqrMagnitude < .1f) dir = transform.forward;
            Vector3 e = aim + dir * 16f; e = BattleManager.Ground(e) + Vector3.up * 12f;
            Telegraph.Line(BattleManager.Ground(target.transform.position) - dir * 6f, dir, 14f, Radius * 1.6f, tele + .5f);
            if (rig) rig.Act("rear", tele + .2f);
            yield return W(tele);
            if (rig) rig.Act("dive", 1.3f);
            bool hit = false;
            for (float t = 0; t < 1f; t += Time.deltaTime / 1.2f)
            {
                // quadratic path: from the start down through the aim point and up to the exit
                float u = t;
                var p = (1 - u) * (1 - u) * s + 2 * (1 - u) * u * (aim * 2 - (s + e) * .5f) + u * u * e;
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(Flat(p - transform.position).sqrMagnitude > .001f ? Flat(p - transform.position) : dir), .3f);
                transform.position = p;
                if (!hit && (target.transform.position + Vector3.up * target.Height * .5f - Center).magnitude < Radius + target.Radius + 1.5f)
                { hit = true; target.TakeHit(dmg, this, .3f, 7f); ThirdPersonCamera.Shake = .8f; }
                yield return null;
            }
            yield return W(.4f);
        }

        IEnumerator StormColumn(float dmg, float tele)
        {
            // a lightning column on the player's position: hits at any altitude
            var at = BattleManager.Ground(target.transform.position);
            Telegraph.Show(at, 4.5f, tele);
            yield return Strike(null, "screech", tele);
            for (int k = 0; k < 8; k++) Fx.Burst(at + Vector3.up * k * 3f, new Color(.6f, .8f, 1f), 2.5f, 20);
            var l = new GameObject("Bolt", typeof(Light)).GetComponent<Light>(); l.transform.position = at + Vector3.up * 6f;
            l.type = LightType.Point; l.range = 40f; l.intensity = 30f; l.color = new Color(.6f, .8f, 1f); l.gameObject.AddComponent<FxFade>();
            ThirdPersonCamera.Shake = .7f;
            if (Flat(target.transform.position - at).magnitude < 4.5f + target.Radius) target.TakeHit(dmg, this, .6f, 0);
            yield return W(.5f);
        }

        static IEnumerator PoisonPilot(MonsterPilot p, float dps)
        {
            for (int i = 0; i < 4 && p && !p.Dead; i++) { yield return new WaitForSeconds(1f); p.TakeHit(dps, null); }
        }

        static Vector3 Flat(Vector3 v) { v.y = 0; return v; }

        // ── taking damage ──
        public void Hit(float dmg, Ability a, MonsterPilot from)
        {
            if (Submerged) { BattleHUD.Float(target ? target.transform.position + Vector3.up * 3f : Center, "물속이라 닿지 않는다", new Color(.6f, .8f, 1f)); return; }
            if (puppet)
            {
                // the host owns the boss's health: report the blow, show it here right away
                NetBattle.BossHit(dmg, a, from);
                BattleHUD.Float(Center + Vector3.up * def.height * .3f + UnityEngine.Random.insideUnitSphere, Mathf.RoundToInt(Combat.Mitigate(dmg, def.def)).ToString(), new Color(1f, .85f, .4f));
                if (rig && !acting && Hp > 0) rig.Flinch();
                Fx.Burst(Center + (from ? (from.transform.position - transform.position).normalized * Radius * .6f : Vector3.zero), a != null ? a.color : Color.white, 1.2f, 18);
                return;
            }
            float def2 = def.def * (armorBreakT > 0 ? 1 - armorBreak : 1);
            Damage(Combat.Mitigate(dmg, def2), true);
            if (rig && !acting && Hp > 0) rig.Flinch();
            Fx.Burst(Center + (from ? (from.transform.position - transform.position).normalized * Radius * .6f : Vector3.zero), a != null ? a.color : Color.white, 1.2f, 18);
            if (a == null) return;
            if (a.stun > 0) { stunT = Mathf.Max(stunT, a.stun); BattleHUD.Float(Center + Vector3.up * def.height * .4f, "기절!", new Color(1f, .9f, .3f)); }
            if (a.poison > 0) Poison(a.poison, 4f);
            if (a.armorBreak > 0) { armorBreak = a.armorBreak; armorBreakT = 5f; }
            if (a.knock > 0) StartCoroutine(Push(Flat(transform.position - from.transform.position).normalized * a.knock * .4f));
        }

        public void Poison(float dps, float dur) { if (puppet) { NetBattle.BossEffect("bp", dps, dur); return; } poisonDps = Mathf.Max(poisonDps, dps); poisonT = Mathf.Max(poisonT, dur); }
        public void Weaken(float k, float dur) { if (puppet) NetBattle.BossEffect("bw", k, dur); else { weak = k; weakT = dur; } BattleHUD.Float(Center + Vector3.up * def.height * .4f, "약화!", new Color(.6f, .8f, 1f)); }

        void Damage(float d, bool show)
        {
            if (Hp <= 0) return;
            Hp -= d;
            if (show) BattleHUD.Float(Center + Vector3.up * def.height * .3f + UnityEngine.Random.insideUnitSphere, Mathf.RoundToInt(d).ToString(), new Color(1f, .85f, .4f));
            if (Hp <= 0 && training)
            {
                Hp = def.hp;
                if (rig) rig.Act("roar", 1.2f);
                BattleHUD.Float(Center + Vector3.up * def.height * .5f, "체력 회복!", new Color(.5f, 1f, .8f));
                return;
            }
            if (Hp <= 0)
            {
                Hp = 0;
                if (rig) rig.Act("roar", 2f);
                StartCoroutine(Die());
                BattleManager.I.End(true);
            }
        }

        IEnumerator Push(Vector3 v)
        {
            for (float t = 0; t < .2f; t += Time.deltaTime) { transform.position = BattleManager.Ground(transform.position + v * 5f * Time.deltaTime); yield return null; }
        }

        IEnumerator Die()
        {
            yield return new WaitForSeconds(1.2f);
            var body = transform.Find("Body");
            Vector3 p0 = transform.position;
            for (float t = 0; t < 1.6f; t += Time.deltaTime)
            {
                if (body) body.localRotation = Quaternion.Euler(0, 0, Mathf.SmoothStep(0, 80, t / 1.6f));
                transform.position = p0 + Vector3.down * Mathf.SmoothStep(0, def.height * .15f, t / 1.6f);
                yield return null;
            }
            Fx.Burst(transform.position + Vector3.up, def.glow, def.height, 120);
            ThirdPersonCamera.Shake = 1.2f;
        }
    }

    // ═══════════════════════════════ effects ═══════════════════════════════
    /// <summary>A tongue shot: a tapered pink tube from a mouth to a point, out fast, a short hold, then back.
    /// Also used for the idle flick of monsters with a tongue gene (lab and battle).</summary>
    public class Tongue : MonoBehaviour
    {
        public const float Out = .13f, Hold = .1f, Back = .16f;
        Transform owner; Func<Vector3> root; Vector3 tip; bool local; float t, tOut = Out, tHold = Hold, tBack = Back; Transform tube, ball;
        static Material mat;

        public static void Shoot(MonsterPilot p, Vector3 target, Color c) =>
            Make(p.transform, () => p.TongueRoot, target, false, c, Mathf.Clamp(p.Height * .07f, .06f, .3f), 1f);

        /// <summary>A quick lick in front of the face: short, thin, follows the head as it moves.</summary>
        public static void Flick(Transform owner, Func<Vector3> root, float height, Color c)
        {
            if (!owner) return;
            float len = Mathf.Clamp(height * .45f, .25f, 1.6f);
            var world = root() + owner.forward * len + Vector3.down * len * .25f + owner.right * UnityEngine.Random.Range(-.15f, .15f) * len;
            var tg = Make(owner, root, owner.InverseTransformPoint(world), true, c, Mathf.Clamp(height * .045f, .03f, .18f), 1.4f);
            if (tg) tg.tHold = .05f;
        }

        static Tongue Make(Transform owner, Func<Vector3> root, Vector3 tip, bool local, Color c, float w, float speed)
        {
            if (!mat) { var sh = Fx.FindShader("Universal Render Pipeline/Unlit"); if (!sh) return null; mat = new Material(sh); }
            var go = new GameObject("Tongue");
            var tg = go.AddComponent<Tongue>(); tg.owner = owner; tg.root = root; tg.tip = tip; tg.local = local;
            tg.tOut = Out / speed; tg.tHold = Hold / speed; tg.tBack = Back / speed;
            tg.tube = Part(go.transform, PrimitiveType.Cylinder, c, new Vector3(w, .5f, w * .8f));
            tg.ball = Part(go.transform, PrimitiveType.Sphere, c * 1.1f, Vector3.one * w * 2.2f);
            tg.LateUpdate();
            return tg;
        }

        static Transform Part(Transform parent, PrimitiveType type, Color c, Vector3 scale)
        {
            var g = GameObject.CreatePrimitive(type);
            Destroy(g.GetComponent<Collider>());
            g.transform.SetParent(parent, false); g.transform.localScale = scale;
            var r = g.GetComponent<Renderer>(); r.sharedMaterial = mat;
            var b = new MaterialPropertyBlock(); b.SetColor("_BaseColor", c); r.SetPropertyBlock(b);
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return g.transform;
        }

        /// <summary>The "head" bone of a built monster (where the tongue comes out), if any.</summary>
        public static Transform FindHead(Transform root)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>()) if (t.name == "head") return t;
            return null;
        }

        void LateUpdate()
        {
            if (!owner) { Destroy(gameObject); return; }
            t += Time.deltaTime;
            float k = t < tOut ? t / tOut : t < tOut + tHold ? 1f : 1f - (t - tOut - tHold) / tBack;
            if (k <= 0 && t > tOut) { Destroy(gameObject); return; }
            k = Mathf.SmoothStep(0, 1, Mathf.Clamp01(k));
            Vector3 a = root(), b = Vector3.Lerp(a, local ? owner.TransformPoint(tip) : tip, k);
            Vector3 d = b - a; float len = Mathf.Max(.01f, d.magnitude);
            tube.position = (a + b) * .5f;
            tube.rotation = Quaternion.FromToRotation(Vector3.up, d / len);
            var sc = tube.localScale; sc.y = len * .5f; tube.localScale = sc;      // the unit cylinder is 2 tall
            ball.position = b;
            tube.gameObject.SetActive(len > .02f); ball.gameObject.SetActive(len > .02f);
        }
    }

    public class Projectile : MonoBehaviour
    {
        Vector3 vel; float life = 3f, hitR; BossAI boss; MonsterPilot pilot; Action onHit;
        static Material mat;

        public static void Fire(Vector3 from, Vector3 to, float speed, Color c, float size, BossAI boss, Action onHit, MonsterPilot pilot = null, Action onHitPilot = null)
        {
            var go = new GameObject("Projectile");
            go.transform.position = from;
            var p = go.AddComponent<Projectile>();
            p.vel = (to - from).normalized * speed; p.boss = boss; p.pilot = pilot; p.onHit = onHit ?? onHitPilot; p.hitR = size + .4f;
            var l = go.AddComponent<Light>(); l.type = LightType.Point; l.color = c; l.range = 4f + size * 6; l.intensity = 6f; l.shadows = LightShadows.None;
            var tr = go.AddComponent<TrailRenderer>(); tr.time = .25f; tr.startWidth = size; tr.endWidth = 0; tr.material = Fx.Additive;
            tr.startColor = c * 2.5f; tr.endColor = new Color(c.r, c.g, c.b, 0);
            var ps = Fx.Particles(go.transform, c, size, 30, true);
            ps.Play();
        }

        void Update()
        {
            float dt = Time.deltaTime;
            transform.position += vel * dt;
            life -= dt;
            if (boss && (boss.Center - transform.position).magnitude < boss.Radius + hitR) { onHit?.Invoke(); Done(); return; }
            if (pilot && (pilot.transform.position + Vector3.up * pilot.Height * .5f - transform.position).magnitude < pilot.Radius + hitR) { onHit?.Invoke(); Done(); return; }
            if (life <= 0 || Physics.Raycast(transform.position, vel.normalized, vel.magnitude * dt, ~(1 << 2), QueryTriggerInteraction.Ignore)) Done();
        }

        void Done()
        {
            Fx.Burst(transform.position, GetComponent<Light>().color, 1f, 16);
            Destroy(gameObject);
        }
    }

    /// <summary>Red warning area on the ground before a boss attack lands.</summary>
    public class Telegraph : MonoBehaviour
    {
        static Material mat;
        static Mesh disc;
        float t, dur; Material inst;
        public static Mesh DiscMesh { get { Ensure(); return disc; } }
        public static Material Mat { get { Ensure(); return mat; } }

        static void Ensure()
        {
            if (mat) return;
            mat = new Material(Fx.FindShader("Universal Render Pipeline/Unlit"));
            mat.SetFloat("_Surface", 1); mat.SetFloat("_Blend", 0);
            mat.SetOverrideTag("RenderType", "Transparent"); mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha); mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_ZWrite", 0); mat.renderQueue = 3000; mat.SetFloat("_Cull", 0);
            var tex = new Texture2D(256, 256, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < 256; y++)
                for (int x = 0; x < 256; x++)
                {
                    float r = new Vector2(x - 127.5f, y - 127.5f).magnitude / 127.5f;
                    float a = r > 1 ? 0 : Mathf.Lerp(.22f, .5f, r * r) + (r > .93f ? .45f : 0);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));          // white: tinted per use (red warnings, green pools)
                }
            tex.Apply();
            mat.SetTexture("_BaseMap", tex); mat.SetColor("_BaseColor", Color.white);
            disc = new Mesh();
            disc.vertices = new[] { new Vector3(-1, 0, -1), new Vector3(1, 0, -1), new Vector3(1, 0, 1), new Vector3(-1, 0, 1) };
            disc.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) };
            disc.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            disc.RecalculateNormals();
        }

        public static void Show(Vector3 at, float r, float dur) => Make(at + Vector3.up * .08f, Quaternion.identity, new Vector3(r, 1, r), dur);
        public static void Line(Vector3 from, Vector3 dir, float len, float w, float dur) =>
            Make(from + dir * len * .5f + Vector3.up * .08f, Quaternion.LookRotation(dir), new Vector3(w, 1, len * .5f), dur);

        /// <summary>Wedge-shaped warning: radius r, total opening angle ang (degrees) around dir.</summary>
        public static void Cone(Vector3 from, Vector3 dir, float r, float ang, float dur)
        {
            dir.y = 0; if (dir.sqrMagnitude < .01f) dir = Vector3.forward;
            int seg = Mathf.Max(8, Mathf.RoundToInt(ang / 6f));
            var v = new List<Vector3> { Vector3.zero }; var uv = new List<Vector2> { new Vector2(.5f, .5f) }; var tri = new List<int>();
            for (int i = 0; i <= seg; i++)
            {
                float a = (-ang * .5f + ang * i / seg) * Mathf.Deg2Rad;
                var p = new Vector3(Mathf.Sin(a), 0, Mathf.Cos(a));
                v.Add(p); uv.Add(new Vector2(.5f + p.x * .5f, .5f + p.z * .5f));
                if (i > 0) { tri.Add(0); tri.Add(i); tri.Add(i + 1); }
            }
            Make(from, Quaternion.LookRotation(dir.normalized), new Vector3(r, 1, r), dur, Build(v, uv, tri));
        }

        /// <summary>Ring-shaped warning between radii rin and rout.</summary>
        public static void Donut(Vector3 c, float rin, float rout, float dur)
        {
            const int seg = 64; float k = rin / rout;
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
            for (int i = 0; i <= seg; i++)
            {
                float a = i / (float)seg * Mathf.PI * 2;
                var p = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                v.Add(p * k); v.Add(p);
                uv.Add(new Vector2(.5f + p.x * .5f * k, .5f + p.z * .5f * k)); uv.Add(new Vector2(.5f + p.x * .5f, .5f + p.z * .5f));
                if (i > 0) { int b = i * 2; tri.AddRange(new[] { b - 2, b, b - 1, b - 1, b, b + 1 }); }
            }
            Make(c, Quaternion.identity, new Vector3(rout, 1, rout), dur, Build(v, uv, tri));
        }

        static Mesh Build(List<Vector3> v, List<Vector2> uv, List<int> tri)
        {
            var m = new Mesh(); m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(tri, 0); m.RecalculateNormals(); m.RecalculateBounds();
            // facing up regardless of winding
            var n = m.normals; if (n.Length > 0 && n[0].y < 0) { tri.Reverse(); m.SetTriangles(tri, 0); m.RecalculateNormals(); }
            return m;
        }

        Mesh own;
        void OnDestroy() { if (own) Destroy(own); }

        static void Make(Vector3 p, Quaternion q, Vector3 s, float dur, Mesh mesh = null)
        {
            Ensure();
            var go = new GameObject("Telegraph");
            var gp = BattleManager.Ground(p);
            if (Water.SurfaceAt(p, out float wy) && wy > gp.y) gp.y = wy;          // warnings float on water
            go.transform.SetPositionAndRotation(gp + Vector3.up * .08f, q);
            go.transform.localScale = s;
            go.AddComponent<MeshFilter>().sharedMesh = mesh ? mesh : disc;
            var mr = go.AddComponent<MeshRenderer>(); mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var tg = go.AddComponent<Telegraph>(); tg.dur = dur; tg.inst = new Material(mat); mr.sharedMaterial = tg.inst; tg.own = mesh;
        }

        void Update()
        {
            t += Time.deltaTime;
            float k = Mathf.Clamp01(t / dur);
            inst.SetColor("_BaseColor", new Color(1f, .15f, .08f, .4f + .6f * k * (0.75f + .25f * Mathf.Sin(t * 25))));
            if (t > dur + .1f) { Destroy(inst); Destroy(gameObject); }
        }
    }

    public static class Fx
    {
        /// <summary>Shader.Find with fallbacks: a shader stripped from the build must not throw (new Material(null) halts WebGL).</summary>
        public static Shader FindShader(string name)
        {
            var sh = Shader.Find(name);
            if (!sh) sh = Shader.Find("Universal Render Pipeline/Unlit");
            if (!sh) sh = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (!sh) sh = Shader.Find("Universal Render Pipeline/Lit");
            if (!sh) sh = Shader.Find("Sprites/Default");
            if (!sh) sh = Shader.Find("Hidden/Internal-Colored");
            if (!sh) Debug.LogWarning("[MonsterFusion] shader missing: " + name);
            return sh;
        }
        static Material add;
        public static Material Additive
        {
            get
            {
                if (add) return add;
                add = new Material(Fx.FindShader("Universal Render Pipeline/Particles/Unlit"));
                add.SetFloat("_Surface", 1); add.SetFloat("_Blend", 2);
                add.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); add.EnableKeyword("_BLENDMODE_ADD");
                add.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha); add.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One);
                add.SetFloat("_ZWrite", 0); add.renderQueue = 3100;
                add.SetTexture("_BaseMap", SoftDot());
                return add;
            }
        }

        static Texture2D dot;
        static Texture2D SoftDot()
        {
            if (dot) return dot;
            dot = new Texture2D(64, 64, TextureFormat.RGBA32, false);
            for (int y = 0; y < 64; y++) for (int x = 0; x < 64; x++)
                {
                    float r = new Vector2(x - 31.5f, y - 31.5f).magnitude / 31.5f;
                    dot.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01(1 - r) * Mathf.Clamp01(1 - r)));
                }
            dot.Apply();
            return dot;
        }

        public static ParticleSystem Particles(Transform parent, Color c, float size, int rate, bool loop)
        {
            var go = new GameObject("Fx");
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main; main.loop = loop; main.startLifetime = .5f; main.startSpeed = 1f; main.startSize = size; main.startColor = c * 2f;
            main.simulationSpace = ParticleSystemSimulationSpace.World; main.maxParticles = 400; main.duration = 1f;
            var em = ps.emission; em.rateOverTime = loop ? rate : 0;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = size * .3f;
            var col = ps.colorOverLifetime; col.enabled = true;
            var g = new Gradient(); g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) }, new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(0, 1) });
            col.color = g;
            go.GetComponent<ParticleSystemRenderer>().sharedMaterial = Additive;
            return ps;
        }

        /// <summary>One-shot burst of glowing sparks / dust.</summary>
        public static void Burst(Vector3 p, Color c, float radius, int count)
        {
            var go = new GameObject("Burst");
            go.transform.position = p;
            var ps = Particles(go.transform, c, Mathf.Clamp(radius * .18f, .15f, 1.2f), 0, false);
            var main = ps.main; main.startSpeed = new ParticleSystem.MinMaxCurve(radius * .8f, radius * 2.2f); main.startLifetime = new ParticleSystem.MinMaxCurve(.3f, .9f);
            main.gravityModifier = .6f;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Hemisphere; sh.radius = .2f;
            ps.Emit(count);
            var l = go.AddComponent<Light>(); l.type = LightType.Point; l.color = c; l.range = radius * 2.5f + 2; l.intensity = 8f; l.shadows = LightShadows.None;
            go.AddComponent<FxFade>();
        }
    }

    public class FxFade : MonoBehaviour
    {
        float t;
        void Update()
        {
            t += Time.deltaTime;
            var l = GetComponent<Light>(); if (l) l.intensity = Mathf.Max(0, 8f * (1 - t / .4f));
            if (t > 1.5f) Destroy(gameObject);
        }
    }

    /// <summary>A lobbed shot (boulder, crystal, venom glob, falling debris) that lands on a point after a set time.</summary>
    public class Shell : MonoBehaviour
    {
        Vector3 from, to; float dur, arc, t; Action onLand;

        public static void Lob(Vector3 from, Vector3 to, float dur, Color c, float size, float arc, Action onLand)
        {
            var go = new GameObject("Shell");
            go.transform.position = from;
            var s = go.AddComponent<Shell>(); s.from = from; s.to = to; s.dur = Mathf.Max(.1f, dur); s.arc = arc; s.onLand = onLand;
            var l = go.AddComponent<Light>(); l.type = LightType.Point; l.color = c; l.range = 5f + size * 5; l.intensity = 7f; l.shadows = LightShadows.None;
            var tr = go.AddComponent<TrailRenderer>(); tr.time = .35f; tr.startWidth = size; tr.endWidth = 0; tr.material = Fx.Additive;
            tr.startColor = c * 2.5f; tr.endColor = new Color(c.r, c.g, c.b, 0);
            Fx.Particles(go.transform, c, size, 40, true).Play();
        }

        void Update()
        {
            t += Time.deltaTime / dur;
            float k = Mathf.Min(1, t);
            transform.position = Vector3.Lerp(from, to, k) + Vector3.up * arc * 4 * k * (1 - k);
            if (t >= 1) { onLand?.Invoke(); Destroy(gameObject); }
        }
    }

    /// <summary>Lingering ground hazard (poison pool) that hurts the player's monster while it stands in it.</summary>
    public class Hazard : MonoBehaviour
    {
        float r, dps, life, t, tick, pull; Material inst; Color col;

        public static void Pool(Vector3 at, float r, float dps, float life, Color c, float pull = 0)
        {
            var go = new GameObject("Hazard");
            go.transform.SetPositionAndRotation(BattleManager.Ground(at) + Vector3.up * .1f, Quaternion.identity);
            go.transform.localScale = new Vector3(r, 1, r);
            var h = go.AddComponent<Hazard>(); h.r = r; h.dps = dps; h.life = life; h.col = c; h.pull = pull;
            if (pull > 0) go.transform.position = new Vector3(at.x, at.y + .05f, at.z);           // whirlpool sits on the water
            go.AddComponent<MeshFilter>().sharedMesh = Telegraph.DiscMesh;
            var mr = go.AddComponent<MeshRenderer>(); mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            h.inst = new Material(Telegraph.Mat); mr.sharedMaterial = h.inst;
            var ps = Fx.Particles(go.transform, c, .5f, 25, true);
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Circle; sh.radius = r * .8f; sh.rotation = new Vector3(90, 0, 0);
            var main = ps.main; main.startSpeed = .6f; main.startLifetime = 1.2f; main.gravityModifier = -.05f;
            ps.Play();
            Fx.Burst(at + Vector3.up * .3f, c, r, 30);
        }

        void Update()
        {
            t += Time.deltaTime; tick -= Time.deltaTime;
            float a = Mathf.Clamp01(t * 3) * Mathf.Clamp01((life - t) * 1.5f);
            inst.SetColor("_BaseColor", new Color(col.r * 1.6f, col.g * 1.6f, col.b * 1.6f, .55f * a * (.85f + .15f * Mathf.Sin(t * 4))));
            var bm = BattleManager.I;
            if (pull > 0) transform.Rotate(0, 120f * Time.deltaTime, 0);
            bool ticked = false;
            if (bm) foreach (var p in bm.Pilots) ticked |= Affect(p);
            if (ticked) tick = .5f;
            if (t > life) { Destroy(inst); Destroy(gameObject); }
        }

        bool Affect(MonsterPilot p)
        {
            if (pull > 0)
            {
                if (p && !p.Dead)
                {
                    var d0 = transform.position - p.transform.position; d0.y = 0;
                    if (d0.magnitude < r * 1.3f && d0.magnitude > .5f) p.Drag(d0.normalized * pull * Time.deltaTime);
                    if (UnityEngine.Random.value < Time.deltaTime * 4f) Ripple.At(transform.position + UnityEngine.Random.insideUnitSphere * r * .6f, r * .5f, 1f);
                }
            }
            if (p && !p.Dead && (!p.Airborne || pull > 0) && tick <= 0)
            {
                var d = p.transform.position - transform.position; d.y = 0;
                if (d.magnitude < r + p.Radius * .5f) { p.TakeHit(dps * .5f, null); return true; }
            }
            return false;
        }
    }
}
