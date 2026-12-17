using UnityEngine;
using BloodAndGold.Controls;

namespace BloodAndGold.Player
{
    /// <summary>
    /// Moves Jack with a CharacterController and drives his Animator.
    ///
    /// Two movement modes:
    ///   Free   - Jack turns to face where he moves (camera-relative). When he is standing and the
    ///            stick points well away from where he faces, he turns on the spot first (turn-in-place).
    ///   Strafe - Jack keeps facing the camera's forward direction and side-steps / backs up.
    ///            Hold Left Ctrl / right mouse / left trigger, or tap the on-screen STRAFE button.
    ///
    /// Animator parameters: Speed (0 idle, 1 walk, 2 run), Turn (-1..1), MoveX / MoveZ (strafe blend,
    /// same 0-2 scale), Strafing, MoveAnimSpeed, Grounded, Jump, Armed, Attack.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class JackController : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private PlayerInputReader input;
        [SerializeField] private Animator animator;
        [Tooltip("Movement is relative to this camera. Defaults to Camera.main.")]
        [SerializeField] private Transform cameraTransform;

        [Header("Movement")]
        [SerializeField] private float walkSpeed = 1.6f;
        [SerializeField] private float runSpeed = 3.7f;
        [SerializeField] private float acceleration = 12f;
        [SerializeField] private float turnSpeed = 720f;

        [Header("Turn in place")]
        [Tooltip("If Jack is (almost) standing still and the stick points more than this many degrees away, he turns on the spot before walking off.")]
        [SerializeField] private float turnInPlaceAngle = 60f;
        [Tooltip("Degrees per second while turning on the spot.")]
        [SerializeField] private float turnInPlaceSpeed = 450f;
        [Tooltip("Degrees per second the turn animation was made for (90 degrees in about 0.9 s).")]
        [SerializeField] private float turnClipRate = 100f;

        [Header("Strafe")]
        [Tooltip("Strafing is a bit slower than free running so the side-step animation keeps up.")]
        [SerializeField] private float strafeSpeedMultiplier = 0.85f;
        [Tooltip("How fast Jack turns to face the camera direction while strafing (degrees per second).")]
        [SerializeField] private float strafeTurnSpeed = 540f;

        [Header("Animation ground speeds (m/s the clips were made for)")]
        [SerializeField] private float walkClipSpeed = 1.55f;
        [SerializeField] private float runClipSpeed = 3.44f;
        [SerializeField] private float speedDampTime = 0.1f;

        [Header("Jump & gravity")]
        [SerializeField] private float jumpHeight = 1.1f;
        [SerializeField] private float gravity = -20f;
        [Tooltip("Seconds Jack still counts as grounded after leaving the floor (stops the fall animation flickering on slopes and steps).")]
        [SerializeField] private float groundedGraceTime = 0.15f;
        [Tooltip("If Jack falls below this height he is put back at his start point.")]
        [SerializeField] private float fallResetHeight = -25f;

        [Header("Combat (off until there are combat animations)")]
        [SerializeField] private bool combatEnabled = false;
        [SerializeField] private float attackDuration = 1.0f;

        private static readonly int SpeedHash = Animator.StringToHash("Speed");
        private static readonly int TurnHash = Animator.StringToHash("Turn");
        private static readonly int MoveXHash = Animator.StringToHash("MoveX");
        private static readonly int MoveZHash = Animator.StringToHash("MoveZ");
        private static readonly int StrafingHash = Animator.StringToHash("Strafing");
        private static readonly int MoveAnimSpeedHash = Animator.StringToHash("MoveAnimSpeed");
        private static readonly int GroundedHash = Animator.StringToHash("Grounded");
        private static readonly int ArmedHash = Animator.StringToHash("Armed");
        private static readonly int JumpHash = Animator.StringToHash("Jump");
        private static readonly int AttackHash = Animator.StringToHash("Attack");

        private CharacterController controller;
        private Vector3 planarVelocity;
        private float currentSpeed;
        private float verticalVelocity;
        private float attackEndTime;
        private float lastGroundedTime;
        private float turnRate;          // signed degrees per second this frame
        private bool turningInPlace;
        private bool strafing;
        private bool armed;
        private Vector3 spawnPosition;
        private float baseWalkSpeed, baseRunSpeed, baseWalkClipSpeed, baseRunClipSpeed;
        private Quaternion spawnRotation;

        public bool IsArmed => armed;
        public bool IsStrafing => strafing;
        /// <summary>Set by WeaponFire while shooting: Jack faces where the camera aims (moves like strafing).</summary>
        public bool AimOverride { get; set; }
        /// <summary>When on, Jack walks instead of running (e.g. while aiming down the sights).</summary>
        public bool ForceWalk { get; set; }
        public float CurrentSpeed => currentSpeed;

        private void Awake()
        {
            controller = GetComponent<CharacterController>();
            if (input == null) input = GetComponent<PlayerInputReader>();
            if (animator == null) animator = GetComponentInChildren<Animator>();
            if (animator != null) animator.applyRootMotion = false;
            spawnPosition = transform.position;
            spawnRotation = transform.rotation;
            baseWalkSpeed = walkSpeed; baseRunSpeed = runSpeed;
            baseWalkClipSpeed = walkClipSpeed; baseRunClipSpeed = runClipSpeed;
        }

        /// <summary>
        /// Movement for a held weapon: speeds scaled by speedMultiplier, and the ground speeds (m/s) of that
        /// weapon's walk and run clips so the legs keep matching the ground.
        /// </summary>
        public void SetMovementProfile(float speedMultiplier, float walkClip, float runClip)
        {
            walkSpeed = baseWalkSpeed * speedMultiplier;
            runSpeed = baseRunSpeed * speedMultiplier;
            walkClipSpeed = walkClip;
            runClipSpeed = runClip;
        }

        /// <summary>Back to unarmed movement.</summary>
        public void ResetMovementProfile()
        {
            walkSpeed = baseWalkSpeed; runSpeed = baseRunSpeed;
            walkClipSpeed = baseWalkClipSpeed; runClipSpeed = baseRunClipSpeed;
        }

        private void Start()
        {
            if (cameraTransform == null && Camera.main != null) cameraTransform = Camera.main.transform;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            if (transform.position.y < fallResetHeight) Respawn();
            bool grounded = controller.isGrounded;
            if (grounded) lastGroundedTime = Time.time;
            bool attacking = Time.time < attackEndTime;
            float yawBefore = transform.eulerAngles.y;

            Vector2 moveInput = input != null ? input.Move : Vector2.zero;
            bool wantsRun = input != null && input.Run;
            strafing = ((input != null && input.Strafe) || AimOverride) && !attacking;

            // ----- Direction (relative to the camera) -----
            Vector3 camForward = Vector3.forward, camRight = Vector3.right;
            if (cameraTransform != null)
            {
                camForward = Vector3.ProjectOnPlane(cameraTransform.forward, Vector3.up).normalized;
                camRight = Vector3.ProjectOnPlane(cameraTransform.right, Vector3.up).normalized;
                if (camForward.sqrMagnitude < 0.001f) camForward = transform.forward;
            }
            Vector3 wishDir = camForward * moveInput.y + camRight * moveInput.x;
            if (wishDir.sqrMagnitude > 1f) wishDir.Normalize();
            bool hasInput = wishDir.sqrMagnitude > 0.0001f && !attacking;

            float maxSpeed = wantsRun && !ForceWalk ? runSpeed : walkSpeed;

            if (strafing)
            {
                // Face the camera direction, move in any direction without turning.
                turningInPlace = false;
                Quaternion look = Quaternion.LookRotation(camForward, Vector3.up);
                transform.rotation = Quaternion.RotateTowards(transform.rotation, look, strafeTurnSpeed * dt);

                Vector3 target = hasInput ? wishDir.normalized * maxSpeed * strafeSpeedMultiplier : Vector3.zero;
                planarVelocity = Vector3.MoveTowards(planarVelocity, target, acceleration * dt);
                currentSpeed = planarVelocity.magnitude;
            }
            else
            {
                float targetSpeed = hasInput ? maxSpeed : 0f;

                if (hasInput)
                {
                    float angle = Vector3.Angle(transform.forward, wishDir);
                    // Start a turn on the spot only from (nearly) standing; keep it going until roughly facing the stick.
                    if (!turningInPlace && currentSpeed < walkSpeed * 0.5f && angle > turnInPlaceAngle && grounded)
                        turningInPlace = true;
                    if (turningInPlace && angle < 15f)
                        turningInPlace = false;

                    Quaternion look = Quaternion.LookRotation(wishDir.normalized, Vector3.up);
                    float rate = turningInPlace ? turnInPlaceSpeed : turnSpeed;
                    transform.rotation = Quaternion.RotateTowards(transform.rotation, look, rate * dt);
                    if (turningInPlace) targetSpeed = 0f;
                }
                else
                {
                    turningInPlace = false;
                }

                currentSpeed = Mathf.MoveTowards(currentSpeed, targetSpeed, acceleration * dt);
                planarVelocity = transform.forward * currentSpeed;
            }

            turnRate = Mathf.DeltaAngle(yawBefore, transform.eulerAngles.y) / dt;

            // ----- Combat (disabled by default) -----
            if (combatEnabled && input != null)
            {
                if (input.ToggleSwordPressed && !attacking) SetArmed(!armed);
                if (input.AttackPressed && grounded && !attacking)
                {
                    SetArmed(true);
                    attackEndTime = Time.time + attackDuration;
                    currentSpeed = 0f;
                    planarVelocity = Vector3.zero;
                    if (animator != null) animator.SetTrigger(AttackHash);
                }
            }

            // ----- Jump, then gravity (averaged over the frame so jump height is the same at any frame rate) -----
            if (grounded && verticalVelocity < 0f) verticalVelocity = -2f; // keep snapped to floor

            bool canJump = Time.time - lastGroundedTime <= groundedGraceTime && verticalVelocity <= 0f;
            if (input != null && input.JumpPressed && canJump && !attacking)
            {
                verticalVelocity = Mathf.Sqrt(jumpHeight * -2f * gravity);
                lastGroundedTime = -1f;
                turningInPlace = false;
                if (animator != null) animator.SetTrigger(JumpHash);
            }

            float startVelocity = verticalVelocity;
            bool snapped = grounded && verticalVelocity <= -2f;
            if (!snapped) verticalVelocity += gravity * dt;
            float verticalStep = 0.5f * (startVelocity + verticalVelocity);

            controller.Move((planarVelocity + Vector3.up * verticalStep) * dt);
            if (controller.isGrounded) lastGroundedTime = Time.time;

            UpdateAnimator(dt);
        }

        public void Respawn()
        {
            controller.enabled = false; // CharacterController blocks direct teleports while enabled
            transform.SetPositionAndRotation(spawnPosition, spawnRotation);
            controller.enabled = true;
            verticalVelocity = 0f;
            currentSpeed = 0f;
            planarVelocity = Vector3.zero;
            turningInPlace = false;
        }

        private void SetArmed(bool value)
        {
            armed = value;
            if (animator != null) animator.SetBool(ArmedHash, armed);
        }

        /// <summary>World speed -> blend value: 0 idle, 1 walk, 2 run.</summary>
        private float SpeedToBlend(float speed)
        {
            if (speed <= walkSpeed) return walkSpeed > 0f ? speed / walkSpeed : 0f;
            return 1f + (speed - walkSpeed) / Mathf.Max(0.01f, runSpeed - walkSpeed);
        }

        /// <summary>Playback speed that makes the legs match the ground speed (no foot sliding).</summary>
        private float LegPlayback(float blend)
        {
            if (blend <= 1f) return walkSpeed / Mathf.Max(0.01f, walkClipSpeed);
            float t = Mathf.Clamp01(blend - 1f);
            return Mathf.Lerp(walkSpeed, runSpeed, t) / Mathf.Max(0.01f, Mathf.Lerp(walkClipSpeed, runClipSpeed, t));
        }

        private void UpdateAnimator(float dt)
        {
            if (animator == null) return;

            float blend = SpeedToBlend(currentSpeed);
            animator.SetFloat(SpeedHash, blend, speedDampTime, dt);
            animator.SetBool(StrafingHash, strafing);

            // Strafe blend: direction of travel relative to where Jack faces, scaled 0-2 like Speed.
            Vector3 local = transform.InverseTransformDirection(planarVelocity);
            Vector2 dir = new Vector2(local.x, local.z);
            Vector2 move = dir.sqrMagnitude > 0.0001f ? dir.normalized * blend : Vector2.zero;
            animator.SetFloat(MoveXHash, move.x, speedDampTime, dt);
            animator.SetFloat(MoveZHash, move.y, speedDampTime, dt);

            // Turn-in-place: only shows while standing (fades out as Jack starts walking).
            float standing = 1f - Mathf.Clamp01(blend * 2f);
            float turn = strafing ? 0f : Mathf.Clamp(turnRate / 180f, -1f, 1f) * standing;
            animator.SetFloat(TurnHash, turn, 0.08f, dt);

            float playback = LegPlayback(animator.GetFloat(SpeedHash));
            if (turningInPlace) playback = Mathf.Max(playback, Mathf.Abs(turnRate) / Mathf.Max(1f, turnClipRate));
            animator.SetFloat(MoveAnimSpeedHash, Mathf.Clamp(playback, 0.5f, 2.5f));

            bool groundedForAnim = Time.time - lastGroundedTime <= groundedGraceTime;
            animator.SetBool(GroundedHash, groundedForAnim);
        }
    }
}
