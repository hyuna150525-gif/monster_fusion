using UnityEngine;
using UnityEngine.InputSystem;

namespace MonsterFusion
{
    /// <summary>Third-person movement relative to the camera (WASD + Shift run + Space jump).</summary>
    [RequireComponent(typeof(CharacterController))]
    public class PlayerController : MonoBehaviour
    {
        public float walkSpeed = 2.2f, runSpeed = 4.6f, turnSpeed = 720f, gravity = -18f, jumpHeight = .9f;
        public Transform cam;
        public Animator anim;   // optional; params "Speed" (float), "Grounded" (bool)

        CharacterController cc;
        Vector3 vel;
        float speedSmoothed;

        public float Speed01 => speedSmoothed / runSpeed;

        void Awake()
        {
            cc = GetComponent<CharacterController>();
            if (!cam && Camera.main) cam = Camera.main.transform;
            if (!anim) anim = GetComponentInChildren<Animator>();
            if (!GetComponent<PlayerAvatar>()) gameObject.AddComponent<PlayerAvatar>();
        }

        void Update()
        {
            var kb = Keyboard.current;
            bool blocked = GameManager.I && GameManager.I.UIBlocking;
            Vector2 input = Vector2.zero;
            bool run = false, jump = false;
            if (kb != null && !blocked)
            {
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) input.y += 1;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) input.y -= 1;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) input.x += 1;
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) input.x -= 1;
                run = kb.leftShiftKey.isPressed;
                jump = kb.spaceKey.wasPressedThisFrame;
            }
            if (MobileControls.Active && !blocked)
            {
                input += MobileControls.Move;
                run |= MobileControls.Run;
                jump |= MobileControls.TakeJump();
            }
            input = Vector2.ClampMagnitude(input, 1);

            Vector3 fwd = cam ? Vector3.ProjectOnPlane(cam.forward, Vector3.up).normalized : Vector3.forward;
            Vector3 right = Vector3.Cross(Vector3.up, fwd);
            Vector3 move = fwd * input.y + right * input.x;

            float target = input.magnitude * (run ? runSpeed : walkSpeed);
            speedSmoothed = Mathf.MoveTowards(speedSmoothed, target, (target > speedSmoothed ? 9f : 12f) * Time.deltaTime);

            if (move.sqrMagnitude > .001f)
            {
                var q = Quaternion.LookRotation(move);
                transform.rotation = Quaternion.RotateTowards(transform.rotation, q, turnSpeed * Time.deltaTime);
            }

            if (cc.isGrounded)
            {
                if (vel.y < 0) vel.y = -2f;
                if (jump) vel.y = Mathf.Sqrt(jumpHeight * -2f * gravity);
            }
            vel.y += gravity * Time.deltaTime;

            Vector3 planar = (move.sqrMagnitude > .001f ? move.normalized : transform.forward * 0) * speedSmoothed;
            cc.Move((planar + Vector3.up * vel.y) * Time.deltaTime);

            if (anim)
            {
                anim.SetFloat("Speed", speedSmoothed);
                anim.SetBool("Grounded", cc.isGrounded);
            }
        }

        public void Teleport(Vector3 p, Quaternion r)
        {
            cc.enabled = false; transform.SetPositionAndRotation(p, r); cc.enabled = true;
        }
    }
}
