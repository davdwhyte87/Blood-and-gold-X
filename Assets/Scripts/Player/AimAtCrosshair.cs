using UnityEngine;
using BloodAndGold.Items;

namespace BloodAndGold.Player
{
    /// <summary>
    /// Makes the rifle visibly point where the crosshair points. Shots already go to the centre of the screen;
    /// this turns Jack's spine and chest a little after the animation (an "aim offset") so the barrel lines up
    /// with that point, so the muzzle flash and the bullet trail run from the barrel to the crosshair at any
    /// distance. On while aiming or firing the rifle; it blends in and out.
    /// Runs before WeaponHolder places the gun in the hands, so the gun follows the turned arms.
    /// </summary>
    [DefaultExecutionOrder(-20)]
    public class AimAtCrosshair : MonoBehaviour
    {
        [Tooltip("Seconds to blend in and out.")]
        [SerializeField] private float blendTime = 0.12f;
        [Tooltip("Most the upper body will turn to line the barrel up, degrees.")]
        [SerializeField] private float maxAngle = 50f;
        [Tooltip("How the turn is shared from the lower spine up to the upper chest.")]
        [SerializeField] private Vector3 shares = new Vector3(0.2f, 0.35f, 0.45f);

        private WeaponHolder holder;
        private WeaponFire fire;
        private JackController controller;
        private Inventory inventory;
        private PlayerHealth health;
        [Header("Looking up and down while just holding the rifle")]
        [Tooltip("When not aiming, Jack's upper body still tilts the rifle up and down with the camera.")]
        [SerializeField] private bool followLookWhileHolding = true;
        [Tooltip("Share of the camera's up/down angle the upper body follows.")]
        [Range(0f, 1f)] [SerializeField] private float lookPitchShare = 0.8f;
        [Tooltip("Camera angle (degrees, + = down) that counts as looking straight ahead.")]
        [SerializeField] private float neutralPitch = 10f;
        [SerializeField] private float maxLookPitch = 45f;

        private Transform[] bones = new Transform[3];
        private float weight, lookWeight;
        private BloodAndGold.CameraRig.CameraLookInput look;

        /// <summary>0..1 how much the aim correction is applied.</summary>
        public float Weight => weight;

        private void Awake()
        {
            holder = GetComponent<WeaponHolder>();
            fire = GetComponent<WeaponFire>();
            controller = GetComponent<JackController>();
            inventory = GetComponent<Inventory>();
            health = GetComponent<PlayerHealth>();
            look = GetComponent<BloodAndGold.CameraRig.CameraLookInput>();
            var an = GetComponentInChildren<Animator>();
            if (an != null && an.isHuman)
            {
                bones[0] = an.GetBoneTransform(HumanBodyBones.Spine);
                bones[1] = an.GetBoneTransform(HumanBodyBones.Chest);
                bones[2] = an.GetBoneTransform(HumanBodyBones.UpperChest);
                if (bones[2] == null) { bones[2] = bones[1]; bones[1] = bones[0]; }
            }
        }

        private void LateUpdate()
        {
            var slot = inventory != null ? inventory.ActiveWeapon : null;
            bool rifle = slot != null && slot.weapon.ammoType == AmmoType.Rifle;
            bool held = rifle && fire != null && !fire.IsReloading && (health == null || health.IsAlive) && holder != null && holder.HoldsLongGun;
            bool want = held && controller != null && controller.AimOverride;
            weight = Mathf.MoveTowards(weight, want ? 1f : 0f, Time.deltaTime / Mathf.Max(0.01f, blendTime));
            lookWeight = Mathf.MoveTowards(lookWeight, held && !want && followLookWhileHolding ? 1f : 0f, Time.deltaTime / Mathf.Max(0.01f, blendTime * 2f));
            if (bones[0] == null) return;
            if (weight <= 0.001f)
            {
                if (lookWeight > 0.001f) FollowLookPitch();
                return;
            }

            Vector3 target = fire.AimPoint;
            for (int pass = 0; pass < 2; pass++) // second pass removes what's left after the muzzle moved
            {
                if (!holder.PredictMuzzle(out var muzzle, out var dir)) return;
                Vector3 to = target - muzzle;
                if (to.sqrMagnitude < 1f) return; // too close to mean anything
                Quaternion delta = Quaternion.FromToRotation(dir, to.normalized);
                delta.ToAngleAxis(out float angle, out Vector3 axis);
                if (angle > 180f) angle -= 360f;
                if (Mathf.Abs(angle) < 0.05f || float.IsNaN(axis.x)) return;
                angle = Mathf.Clamp(angle, -maxAngle, maxAngle) * weight;
                float total = shares.x + shares.y + shares.z;
                for (int i = 0; i < 3; i++)
                {
                    if (bones[i] == null) continue;
                    float share = (i == 0 ? shares.x : i == 1 ? shares.y : shares.z) / total;
                    bones[i].rotation = Quaternion.AngleAxis(angle * share, axis) * bones[i].rotation;
                }
            }
        }

        /// <summary>
        /// Not aiming: tilt the upper body (and so the rifle) up and down with the camera, around Jack's own
        /// sideways axis. Fades out when Jack faces away from the camera (e.g. running towards it).
        /// </summary>
        private void FollowLookPitch()
        {
            if (look == null) return;
            Vector3 camFwd = look.CameraTarget != null ? look.CameraTarget.forward : transform.forward;
            Vector3 flatCam = Vector3.ProjectOnPlane(camFwd, Vector3.up).normalized;
            float facing = Mathf.Clamp01((Vector3.Dot(transform.forward, flatCam) - 0.2f) / 0.6f);
            float w = lookWeight * facing;
            if (w <= 0.001f) return;
            // camera pitch: + looks down; tilt the chest the same way, a share of it
            float pitch = Mathf.Clamp((look.Pitch - neutralPitch) * lookPitchShare, -maxLookPitch, maxLookPitch) * w;
            float total = shares.x + shares.y + shares.z;
            for (int i = 0; i < 3; i++)
            {
                if (bones[i] == null) continue;
                float share = (i == 0 ? shares.x : i == 1 ? shares.y : shares.z) / total;
                bones[i].rotation = Quaternion.AngleAxis(pitch * share, transform.right) * bones[i].rotation;
            }
        }
    }
}
