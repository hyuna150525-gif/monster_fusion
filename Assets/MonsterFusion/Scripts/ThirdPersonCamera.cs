using UnityEngine;
using UnityEngine.InputSystem;

namespace MonsterFusion
{
    /// <summary>
    /// Over-the-shoulder orbit camera. Mouse orbits, wheel zooms. Walls push the camera in only as far
    /// as needed so it never clips into the lab geometry, then it eases back out.
    /// </summary>
    public class ThirdPersonCamera : MonoBehaviour
    {
        public Transform target;
        public int player;                  // co-op: 1 = player 2's split-screen camera (gamepad stick / follows behind)
        public Vector3 pivotOffset = new Vector3(0, 1.55f, 0);
        public float shoulder = .45f;
        public float distance = 3.2f, minDistance = 1.4f, maxDistance = 6f;
        public float touchSensitivity = .22f;
        public float sensitivity = .12f, minPitch = -35f, maxPitch = 70f;
        public LayerMask collide = ~0;
        public float collisionRadius = .22f;

        float yaw, pitch = 12f, curDist;
        public static float Shake;          // camera shake amount (decays), set by hits and slams
        public static bool WheelZoom = true;  // false in battle: the wheel picks the attack instead
        Vector3 pivotVel;
        Vector3 pivot;

        void Start()
        {
            curDist = distance;
            if (target) { yaw = target.eulerAngles.y; pivot = target.position + pivotOffset; }
            if (player == 0) LockCursor(!MobileControls.Active);
        }

        public static void LockCursor(bool l)
        {
            if (MobileControls.Active) l = false;          // touch screens: never capture the pointer
            Cursor.lockState = l ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !l;
        }

        void LateUpdate()
        {
            if (!target) return;
            // a menu is open (lab panels, or the battle result screen): leave the cursor free for the buttons
            bool blocked = (GameManager.I && GameManager.I.UIBlocking) || (BattleManager.I && BattleManager.I.Over);
            var mouse = player == 0 ? Mouse.current : null;
            var pad = BattleManager.I ? MonsterPilot.PadFor(player) : null;
            Vector2 stick = pad != null && !blocked ? pad.rightStick.ReadValue() : Vector2.zero;
            if (stick.sqrMagnitude > .02f)
            {
                yaw += stick.x * 150f * Time.deltaTime;
                pitch = Mathf.Clamp(pitch - stick.y * 100f * Time.deltaTime, minPitch, maxPitch);
            }
            else if (player == 1 && !blocked)
            {
                // keyboard player 2: Num7/Num9 or [ ] turn the view; otherwise it swings round behind the monster
                var kb = Keyboard.current;
                float turn = 0;
                if (kb != null) { if (kb.numpad7Key.isPressed || kb.leftBracketKey.isPressed) turn -= 1; if (kb.numpad9Key.isPressed || kb.rightBracketKey.isPressed) turn += 1; }
                if (turn != 0) yaw += turn * 110f * Time.deltaTime;
                else if (Mathf.Abs(Mathf.DeltaAngle(yaw, target.eulerAngles.y)) < 110f)
                    yaw = Mathf.MoveTowardsAngle(yaw, target.eulerAngles.y, 55f * Time.deltaTime);
                pitch = Mathf.MoveTowards(pitch, 14f, 20f * Time.deltaTime);
            }
            if (player == 1) { }
            else if (MobileControls.Active && !blocked)
            {
                Vector2 d = MobileControls.TakeLook();
                yaw += d.x * touchSensitivity;
                pitch = Mathf.Clamp(pitch - d.y * touchSensitivity, minPitch, maxPitch);
            }
            else if (mouse != null && !blocked)
            {
                if (Cursor.lockState != CursorLockMode.Locked && mouse.leftButton.wasPressedThisFrame) LockCursor(true);
                if (Cursor.lockState == CursorLockMode.Locked)
                {
                    Vector2 d = mouse.delta.ReadValue();
                    yaw += d.x * sensitivity;
                    pitch = Mathf.Clamp(pitch - d.y * sensitivity, minPitch, maxPitch);
                }
                float wheel = mouse.scroll.ReadValue().y;
                if (WheelZoom && Mathf.Abs(wheel) > .01f) distance = Mathf.Clamp(distance - Mathf.Sign(wheel) * .4f, minDistance, maxDistance);
            }

            pivot = Vector3.SmoothDamp(pivot, target.position + pivotOffset, ref pivotVel, .06f);
            var rot = Quaternion.Euler(pitch, yaw, 0);
            Vector3 shoulderPos = pivot + rot * Vector3.right * shoulder;

            float want = distance;
            Vector3 back = rot * Vector3.back;
            if (Physics.SphereCast(shoulderPos, collisionRadius, back, out var hit, distance, collide, QueryTriggerInteraction.Ignore)
                && !hit.transform.IsChildOf(target))
                want = Mathf.Max(.3f, hit.distance - .05f);

            // snap in instantly (no clipping), ease out slowly
            curDist = want < curDist ? want : Mathf.Lerp(curDist, want, 1 - Mathf.Exp(-4f * Time.deltaTime));
            Vector3 shake = Shake > 0 ? Random.insideUnitSphere * Shake * .25f : Vector3.zero;
            Shake = Mathf.Max(0, Shake - Time.deltaTime * 2.5f);
            Vector3 camPos = shoulderPos + back * curDist + shake;
            // never sink below a water surface (the surface would vanish from view); look down onto it instead
            if (Water.SurfaceAt(camPos, out float wy) && camPos.y < wy + .6f)
            {
                camPos.y = wy + .6f;
                transform.SetPositionAndRotation(camPos, Quaternion.LookRotation(pivot - camPos));
                return;
            }
            transform.SetPositionAndRotation(camPos, rot);
        }
    }
}
