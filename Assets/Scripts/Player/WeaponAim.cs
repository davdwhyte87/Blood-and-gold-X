using UnityEngine;
using Unity.Cinemachine;
using BloodAndGold.CameraRig;
using BloodAndGold.Combat;
using BloodAndGold.Controls;

namespace BloodAndGold.Player
{
    /// <summary>
    /// Aiming down the sights (AIM button on touch screens, hold right mouse / gamepad LT):
    /// the camera moves in over the shoulder and zooms, look speed drops, bullet spread tightens,
    /// Jack faces where you aim and walks instead of running.
    ///
    /// Aim assist (touch and gamepad only, never the mouse):
    /// - slowdown: looking turns slower while the crosshair is over or next to a guard, so it is easier to stay on him;
    /// - pull: when you start aiming with a guard close to the crosshair, the view eases most of the way onto his chest.
    /// </summary>
    [RequireComponent(typeof(Inventory))]
    public class WeaponAim : MonoBehaviour
    {
        [Header("Camera while aiming")]
        [SerializeField] private CinemachineCamera playerCamera;
        [Tooltip("About 1.5x zoom from the normal 55.")]
        [SerializeField] private float aimFieldOfView = 38f;
        [SerializeField] private float playerCameraDistance = 2.0f;
        [SerializeField] private Vector3 aimShoulderOffset = new Vector3(0.55f, 0.05f, 0f);
        [Tooltip("Seconds to move in or out.")]
        [SerializeField] private float blendTime = 0.12f;

        [Header("Handling while aiming")]
        [Range(0.1f, 1f)] [SerializeField] private float spreadMultiplier = 0.45f;
        [Range(0.1f, 1f)] [SerializeField] private float lookSensitivity = 0.6f;

        [Header("Aim assist (touch and gamepad)")]
        [SerializeField] private bool aimAssist = true;
        [Tooltip("Within this many degrees of a guard, looking slows down.")]
        [SerializeField] private float slowdownAngle = 4f;
        [Range(0.1f, 1f)] [SerializeField] private float slowdownLook = 0.45f;
        [Tooltip("When you start aiming, a guard within this many degrees pulls the view onto him.")]
        [SerializeField] private float pullAngle = 9f;
        [Range(0f, 1f)] [SerializeField] private float pullStrength = 0.75f;
        [SerializeField] private float pullTime = 0.15f;
        [SerializeField] private float assistRange = 60f;
        [Tooltip("Height on the guard that aim assist goes for (chest).")]
        [SerializeField] private float targetHeight = 1.25f;

        public bool IsAiming { get; private set; }
        /// <summary>0 = hip, 1 = fully aimed in (blends over blendTime).</summary>
        public float AimAmount { get; private set; }
        public float SpreadMultiplier => Mathf.Lerp(1f, spreadMultiplier, AimAmount);
        /// <summary>True when the held gun can aim (rifles only).</summary>
        public bool CanAim => inventory != null && inventory.ActiveWeapon != null && inventory.ActiveWeapon.weapon.ammoType == Items.AmmoType.Rifle;

        private Inventory inventory;
        private PlayerInputReader input;
        private PlayerHealth health;
        private JackController controller;
        private CameraLookInput look;
        private CinemachineThirdPersonFollow follow;
        private float baseFov, baseDistance;
        private Vector3 baseShoulder;
        private Camera viewCamera;
        private int losMask;
        private readonly RaycastHit[] hits = new RaycastHit[8];

        private EnemyHealth pullTarget;
        private float pullLeft;

        private void Awake()
        {
            inventory = GetComponent<Inventory>();
            input = GetComponent<PlayerInputReader>();
            health = GetComponent<PlayerHealth>();
            controller = GetComponent<JackController>();
            look = GetComponent<CameraLookInput>();
            losMask = ~0;
            int pickup = LayerMask.NameToLayer("Pickup");
            if (pickup >= 0) losMask &= ~(1 << pickup);
        }

        private void Start()
        {
            if (playerCamera == null) playerCamera = FindAnyObjectByType<CinemachineCamera>();
            if (playerCamera != null)
            {
                follow = playerCamera.GetComponent<CinemachineThirdPersonFollow>();
                baseFov = playerCamera.Lens.FieldOfView;
            }
            if (follow != null) { baseDistance = follow.CameraDistance; baseShoulder = follow.ShoulderOffset; }
        }

        private void Update()
        {
            bool armed = CanAim;
            bool alive = health == null || health.IsAlive;
            if ((!armed || !alive) && input != null) input.CancelAimToggle();
            bool want = armed && alive && input != null && input.Aim;

            if (want && !IsAiming) StartPull();
            IsAiming = want;
            AimAmount = Mathf.MoveTowards(AimAmount, want ? 1f : 0f, Time.deltaTime / Mathf.Max(0.01f, blendTime));
            float k = Mathf.SmoothStep(0f, 1f, AimAmount);

            if (playerCamera != null)
            {
                var lens = playerCamera.Lens;
                lens.FieldOfView = Mathf.Lerp(baseFov, aimFieldOfView, k);
                playerCamera.Lens = lens;
            }
            if (follow != null)
            {
                follow.CameraDistance = Mathf.Lerp(baseDistance, playerCameraDistance, k);
                follow.ShoulderOffset = Vector3.Lerp(baseShoulder, aimShoulderOffset, k);
            }
            if (controller != null) controller.ForceWalk = want;

            float sens = Mathf.Lerp(1f, lookSensitivity, k);
            if (AssistAllowed() && armed && alive)
            {
                if (Nearest(slowdownAngle * Mathf.Lerp(1f, 1.5f, k), out _, out _)) sens *= slowdownLook;
                Pull();
            }
            else pullLeft = 0f;
            if (look != null) look.SensitivityScale = sens;
        }

        /// <summary>The player camera's view direction is what the crosshair points along.</summary>
        private Camera View()
        {
            if (viewCamera == null || !viewCamera.isActiveAndEnabled) viewCamera = Camera.main;
            return viewCamera;
        }

        private bool AssistAllowed() => aimAssist && look != null && !look.LastLookFromMouse;

        private void StartPull()
        {
            pullTarget = null;
            pullLeft = 0f;
            if (!AssistAllowed()) return;
            if (Nearest(pullAngle, out var target, out _)) { pullTarget = target; pullLeft = pullTime; }
        }

        private void Pull()
        {
            if (pullLeft <= 0f || pullTarget == null || !pullTarget.IsAlive) { pullLeft = 0f; return; }
            var cam = View();
            if (cam == null) return;
            Vector3 dir = (pullTarget.transform.position + Vector3.up * targetHeight - cam.transform.position).normalized;
            Vector3 fwd = cam.transform.forward;
            float dYaw = Vector3.SignedAngle(Flat(fwd), Flat(dir), Vector3.up);
            float dPitch = Elevation(fwd) - Elevation(dir); // + pitch looks down
            // spread the pull over pullTime, reaching pullStrength of the way
            float step = Mathf.Min(1f, Time.deltaTime / Mathf.Max(0.01f, pullLeft));
            float share = pullStrength * step;
            look.AddLookOffset(dYaw * share, dPitch * share);
            pullLeft -= Time.deltaTime;
        }

        /// <summary>The live, visible guard closest to the crosshair within maxAngle degrees.</summary>
        private bool Nearest(float maxAngle, out EnemyHealth best, out float bestAngle)
        {
            best = null; bestAngle = maxAngle;
            var cam = View();
            if (cam == null) return false;
            Vector3 origin = cam.transform.position, fwd = cam.transform.forward;
            foreach (var e in EnemyHealth.All)
            {
                if (e == null || !e.IsAlive) continue;
                Vector3 to = e.transform.position + Vector3.up * targetHeight - origin;
                float dist = to.magnitude;
                if (dist > assistRange || dist < 0.5f) continue;
                // aim at the edge of his body counts as close too
                float angle = Vector3.Angle(fwd, to) - Mathf.Atan2(0.3f, dist) * Mathf.Rad2Deg;
                if (angle >= bestAngle) continue;
                if (!Visible(origin, to, dist, e.transform)) continue;
                best = e; bestAngle = angle;
            }
            return best != null;
        }

        private bool Visible(Vector3 origin, Vector3 to, float dist, Transform target)
        {
            int n = Physics.RaycastNonAlloc(origin, to / dist, hits, dist + 0.3f, losMask, QueryTriggerInteraction.Ignore);
            float nearest = float.MaxValue; Transform first = null;
            for (int i = 0; i < n; i++)
            {
                if (hits[i].collider.transform.IsChildOf(transform)) continue; // Jack himself
                if (hits[i].distance < nearest) { nearest = hits[i].distance; first = hits[i].collider.transform; }
            }
            return first != null && first.IsChildOf(target);
        }

        private static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }
        private static float Elevation(Vector3 v) => Mathf.Atan2(v.y, new Vector2(v.x, v.z).magnitude) * Mathf.Rad2Deg;

        private void OnDisable()
        {
            if (look != null) look.SensitivityScale = 1f;
            if (controller != null) controller.ForceWalk = false;
        }
    }
}
