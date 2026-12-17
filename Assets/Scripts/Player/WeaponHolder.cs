using UnityEngine;
using BloodAndGold.Controls;
using BloodAndGold.Items;

namespace BloodAndGold.Player
{
    /// <summary>
    /// Shows the equipped gun in Jack's hands and switches weapons (keys 1 / 2, X, gamepad right shoulder,
    /// or tapping a HUD slot). A model's pivot is its right-hand grip: it is placed in the right palm and
    /// turned so its Grip_L point lines up with the left hand (rifle), or so it points away from the chest
    /// along the arms (pistol, where both hands share the grip). Also picks the movement animations and
    /// speeds for the held weapon.
    /// </summary>
    [RequireComponent(typeof(Inventory))]
    public class WeaponHolder : MonoBehaviour
    {
        [System.Serializable]
        public struct MovementProfile
        {
            [Tooltip("Share of Jack's normal walk and run speed.")] public float speedMultiplier;
            [Tooltip("Ground speed (m/s) of this weapon's walk clip.")] public float walkClipSpeed;
            [Tooltip("Ground speed (m/s) of this weapon's run clip.")] public float runClipSpeed;
        }

        [Header("Movement while holding a weapon")]
        [SerializeField] private MovementProfile rifle = new MovementProfile { speedMultiplier = 0.85f, walkClipSpeed = 0.94f, runClipSpeed = 2.79f };
        [SerializeField] private MovementProfile pistol = new MovementProfile { speedMultiplier = 1f, walkClipSpeed = 2.47f, runClipSpeed = 4.48f };

        [Header("Fit in the hands")]
        [Tooltip("Where the palm is, from the wrist (0) to the first finger joint (1).")]
        [Range(0f, 1f)] [SerializeField] private float palmPoint = 0.55f;
        [Tooltip("Small nudge in the gun's own space (x right, y up, z forward), metres.")]
        [SerializeField] private Vector3 gripOffset = new Vector3(0f, -0.01f, 0f);

        private Inventory inventory;
        private PlayerInputReader input;
        private JackController controller;
        private Animator animator;
        private bool hasWeaponParam;
        private int profileType = -1;
        private static readonly int WeaponTypeHash = Animator.StringToHash("WeaponType");

        private Transform rightHand, rightFingers, leftHand, leftFingers, chest;
        private Transform shown, shownGripL, shownMuzzle;
        private ItemDefinition shownItem;
        private Vector3 gripLLocal;
        private float kick;          // current backward jolt, metres
        [Tooltip("How fast the gun springs back after a shot (per second).")]
        [SerializeField] private float kickRecovery = 18f;
        [Tooltip("Degrees the muzzle tips up per metre of kick.")]
        [SerializeField] private float kickTilt = 220f;

        /// <summary>
        /// While on (e.g. during a reload animation, when the left hand leaves the gun), the gun follows the
        /// right hand alone, held the way it was held just before, instead of pointing at the left hand.
        /// </summary>
        public bool FollowRightHand { get; set; }
        [Tooltip("Seconds to blend into and out of following the right hand.")]
        [SerializeField] private float followBlendTime = 0.15f;
        private Quaternion handHold = Quaternion.identity;
        private float followWeight;

        private Vector3 muzzleLocalPos, muzzleLocalDir = Vector3.forward;


        /// <summary>True when a two-handed gun is held and placed by both hands (not mid-reload).</summary>
        public bool HoldsLongGun => shown != null && shownGripL != null && leftHand != null && gripLLocal.magnitude > 0.1f;

        /// <summary>
        /// Where the muzzle will be and which way it will point this frame, worked out from the hands the same
        /// way the gun is placed below. Used to turn the upper body so the barrel points at the crosshair.
        /// </summary>
        public bool PredictMuzzle(out Vector3 position, out Vector3 direction)
        {
            position = direction = Vector3.zero;
            if (!HoldsLongGun || rightHand == null || FollowRightHand) return false;
            Vector3 rp = Palm(rightHand, rightFingers);
            Vector3 toLeft = Palm(leftHand, leftFingers) - rp;
            if (toLeft.sqrMagnitude < 1e-6f) return false;
            Quaternion rot = Quaternion.LookRotation(toLeft.normalized, transform.up) * Quaternion.Inverse(Quaternion.FromToRotation(Vector3.forward, gripLLocal.normalized));
            position = rp + rot * gripOffset + rot * muzzleLocalPos;
            direction = rot * muzzleLocalDir;
            return true;
        }

        /// <summary>Hides the held gun (shadow kept), e.g. while looking through a scope.</summary>
        public void SetGunHidden(bool hidden)
        {
            gunHidden = hidden;
            if (shown == null) return;
            foreach (var r in shown.GetComponentsInChildren<Renderer>())
                r.shadowCastingMode = hidden ? UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly : UnityEngine.Rendering.ShadowCastingMode.On;
        }
        private bool gunHidden;

        /// <summary>Jolts the held gun back and tips the muzzle up for one shot.</summary>
        public void AddKick(float metres) => kick = Mathf.Min(kick + metres, metres * 2.5f);

        /// <summary>The held gun's muzzle (flash position), or null when unarmed.</summary>
        public Transform Muzzle => shownMuzzle;

        private void Awake()
        {
            inventory = GetComponent<Inventory>();
            input = GetComponent<PlayerInputReader>();
            controller = GetComponent<JackController>();
            animator = GetComponentInChildren<Animator>();
            if (animator != null && animator.isHuman)
            {
                rightHand = animator.GetBoneTransform(HumanBodyBones.RightHand);
                leftHand = animator.GetBoneTransform(HumanBodyBones.LeftHand);
                chest = animator.GetBoneTransform(HumanBodyBones.UpperChest) ?? animator.GetBoneTransform(HumanBodyBones.Chest);
                rightFingers = FirstChild(rightHand);
                leftFingers = FirstChild(leftHand);
            }
            if (animator != null) foreach (var p in animator.parameters) if (p.nameHash == WeaponTypeHash) hasWeaponParam = true;
        }

        private static Transform FirstChild(Transform hand)
        {
            if (hand == null) return null;
            foreach (Transform c in hand) if (c.name.Contains("finger")) return c;
            return hand.childCount > 0 ? hand.GetChild(0) : null;
        }

        private void Update()
        {
            var w = inventory.ActiveWeapon;
            int type = w == null ? 0 : (int)w.weapon.ammoType;
            if (hasWeaponParam) animator.SetInteger(WeaponTypeHash, type);
            if (type != profileType && controller != null)
            {
                profileType = type;
                if (type == (int)AmmoType.Rifle) controller.SetMovementProfile(rifle.speedMultiplier, rifle.walkClipSpeed, rifle.runClipSpeed);
                else if (type == (int)AmmoType.Pistol) controller.SetMovementProfile(pistol.speedMultiplier, pistol.walkClipSpeed, pistol.runClipSpeed);
                else controller.ResetMovementProfile();
            }

            if (input == null) return;
            if (input.SelectSlot >= 0) inventory.SelectSlot(input.SelectSlot);
            if (input.SwitchWeaponPressed) inventory.CycleWeapon();
        }

        private void LateUpdate()
        {
            var slot = inventory.ActiveWeapon;
            var item = slot != null ? slot.weapon : null;
            if (item != shownItem) Rebuild(item);
            if (shown == null || rightHand == null) return;

            Vector3 rightPalm = Palm(rightHand, rightFingers);
            Vector3 up = transform.up;
            Vector3 aim;
            if (shownGripL != null && gripLLocal.magnitude > 0.1f && leftHand != null)
            {
                // Long gun: the line from the grip to the support hand sets the barrel direction.
                Vector3 toLeft = Palm(leftHand, leftFingers) - rightPalm;
                Quaternion look = Quaternion.LookRotation(toLeft.normalized, up);
                Quaternion modelToGripL = Quaternion.FromToRotation(Vector3.forward, gripLLocal.normalized);
                Quaternion twoHand = look * Quaternion.Inverse(modelToGripL);
                followWeight = Mathf.MoveTowards(followWeight, FollowRightHand ? 1f : 0f, Time.deltaTime / Mathf.Max(0.01f, followBlendTime));
                // remember how the right hand holds the gun while both hands are on it
                if (!FollowRightHand && followWeight <= 0.001f) handHold = Quaternion.Inverse(rightHand.rotation) * twoHand;
                shown.rotation = followWeight > 0.001f ? Quaternion.Slerp(twoHand, rightHand.rotation * handHold, followWeight) : twoHand;
            }
            else
            {
                // Handgun: point along the arms, away from the chest.
                aim = chest != null ? rightPalm - chest.position : transform.forward;
                aim = Vector3.Lerp(transform.forward, aim.normalized, 0.6f);
                shown.rotation = Quaternion.LookRotation(aim.normalized, up);
            }
            shown.position = rightPalm + shown.rotation * gripOffset;

            if (kick > 0.0001f)
            {
                shown.position -= shown.forward * kick;
                shown.rotation = shown.rotation * Quaternion.Euler(-kick * kickTilt, 0f, 0f);
                kick = Mathf.Lerp(kick, 0f, 1f - Mathf.Exp(-kickRecovery * Time.deltaTime));
            }
        }

        private Vector3 Palm(Transform hand, Transform fingers)
        {
            return fingers != null ? Vector3.Lerp(hand.position, fingers.position, palmPoint) : hand.position;
        }

        private void Rebuild(ItemDefinition item)
        {
            if (shown != null) Destroy(shown.gameObject);
            shown = null; shownGripL = null; shownMuzzle = null; shownItem = item;
            if (item == null) return;

            shown = PickupPool.CreateVisual(item, null).transform;
            shown.name = item.displayName + " (held)";
            shownGripL = FindDeep(shown, "Grip_L");
            shownMuzzle = FindDeep(shown, "Muzzle");
            gripLLocal = shownGripL != null ? shown.InverseTransformPoint(shownGripL.position) : Vector3.zero;
            if (shownMuzzle != null)
            {
                muzzleLocalPos = Quaternion.Inverse(shown.rotation) * (shownMuzzle.position - shown.position);
                muzzleLocalDir = Quaternion.Inverse(shown.rotation) * shownMuzzle.forward;
            }
            if (shownMuzzle == null)
            {
                // Placeholder cube: muzzle at its front face.
                shownMuzzle = new GameObject("Muzzle").transform;
                shownMuzzle.SetParent(shown, false);
                shownMuzzle.localPosition = new Vector3(0f, 0f, 0.5f);
            }
            SetGunHidden(gunHidden);
        }


        private static Transform FindDeep(Transform root, string name)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (t.name == name) return t;
            return null;
        }

        private void OnDisable()
        {
            if (shown != null) shown.gameObject.SetActive(false);
        }

        private void OnEnable()
        {
            if (shown != null) shown.gameObject.SetActive(true);
        }
    }
}
