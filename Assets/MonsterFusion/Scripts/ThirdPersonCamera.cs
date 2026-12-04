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
        public Vector3 pivotOffset = new Vector3(0, 1.55f, 0);
        public float shoulder = .45f;
        public float distance = 3.2f, minDistance = 1.4f, maxDistance = 6f;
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
            LockCursor(true);
        }

        public static void LockCursor(bool l)
        {
            Cursor.lockState = l ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !l;
        }

        void LateUpdate()
        {
            if (!target) return;
            // a menu is open (lab panels, or the battle result screen): leave the cursor free for the buttons
            bool blocked = (GameManager.I && GameManager.I.UIBlocking) || (BattleManager.I && BattleManager.I.Over);
            var mouse = Mouse.current;
            if (mouse != null && !blocked)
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
