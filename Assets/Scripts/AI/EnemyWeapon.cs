using UnityEngine;
using BloodAndGold.Combat;
using BloodAndGold.Effects;
using BloodAndGold.Items;

namespace BloodAndGold.AI
{
    /// <summary>
    /// An enemy's rifle: holds the weapon model in the hands (grip in the right palm, Grip_L toward the left
    /// hand), and fires hitscan shots from the muzzle with spread, muzzle flash, tracer and impact sparks.
    /// Uses the same damage system as the player (IDamageable). Infinite spare ammo, but reloads.
    /// </summary>
    public class EnemyWeapon : MonoBehaviour
    {
        [Tooltip("Weapon item: its model, magazine and fire rate are used.")]
        [SerializeField] private ItemDefinition weapon;
        [SerializeField] private float damage = 6f;
        [SerializeField] private float range = 60f;
        [Tooltip("Aim error, degrees. Enemies are deliberately less accurate than the player.")]
        [SerializeField] private float spread = 3.4f;
        [SerializeField] private float reloadSeconds = 2.4f;
        [Tooltip("BloodAndGold/MuzzleFlash material.")]
        [SerializeField] private Material glowMaterial;
        [SerializeField] private float flashSize = 1.2f;
        [Range(0f, 1f)] [SerializeField] private float palmPoint = 0.55f;

        private Transform model, muzzle, gripL;
        private Vector3 gripLLocal;
        private Transform rightHand, rightFingers, leftHand, leftFingers, chest;
        private MuzzleFlash flash;
        private GunAudio shotAudio;
        private HitEffects fx;
        private readonly RaycastHit[] hits = new RaycastHit[16];
        private int hitMask;
        private int loaded;
        private float nextShot;
        private float reloadDone = -1f;
        private float kick;

        public bool IsReloading => reloadDone > 0f;
        public bool Ready => !IsReloading && Time.time >= nextShot;
        public Vector3 MuzzlePosition => muzzle != null ? muzzle.position : transform.position + Vector3.up * 1.4f;

        private void Awake()
        {
            hitMask = ~0;
            int pickup = LayerMask.NameToLayer("Pickup");
            if (pickup >= 0) hitMask &= ~(1 << pickup);
            loaded = weapon != null ? weapon.magazineSize : 30;

            var animator = GetComponentInChildren<Animator>();
            if (animator != null && animator.isHuman)
            {
                rightHand = animator.GetBoneTransform(HumanBodyBones.RightHand);
                leftHand = animator.GetBoneTransform(HumanBodyBones.LeftHand);
                chest = animator.GetBoneTransform(HumanBodyBones.UpperChest) ?? animator.GetBoneTransform(HumanBodyBones.Chest);
                rightFingers = Finger(rightHand);
                leftFingers = Finger(leftHand);
            }
            if (weapon != null)
            {
                model = PickupPool.CreateVisual(weapon, transform).transform;
                model.name = weapon.displayName + " (guard)";
                foreach (var t in model.GetComponentsInChildren<Transform>(true))
                {
                    if (t.name == "Muzzle") muzzle = t;
                    if (t.name == "Grip_L") gripL = t;
                }
                gripLLocal = gripL != null ? model.InverseTransformPoint(gripL.position) : Vector3.forward;
                if (muzzle == null)
                {
                    muzzle = new GameObject("Muzzle").transform;
                    muzzle.SetParent(model, false);
                    muzzle.localPosition = new Vector3(0f, 0f, 0.6f);
                }
            }
            if (glowMaterial != null)
            {
                flash = MuzzleFlash.Create(glowMaterial, "MuzzleFlash (guard)");
                fx = HitEffects.Get(glowMaterial);
            }
        }

        private static Transform Finger(Transform hand)
        {
            if (hand == null) return null;
            foreach (Transform c in hand) if (c.name.Contains("finger")) return c;
            return hand.childCount > 0 ? hand.GetChild(0) : null;
        }

        private void Update()
        {
            if (IsReloading && Time.time >= reloadDone)
            {
                reloadDone = -1f;
                loaded = weapon != null ? weapon.magazineSize : 30;
            }
        }

        private void LateUpdate()
        {
            if (model == null || rightHand == null) return;
            Vector3 rp = Palm(rightHand, rightFingers);
            Vector3 up = transform.up;
            if (leftHand != null && gripLLocal.magnitude > 0.1f)
            {
                Vector3 toLeft = Palm(leftHand, leftFingers) - rp;
                model.rotation = Quaternion.LookRotation(toLeft.normalized, up) * Quaternion.Inverse(Quaternion.FromToRotation(Vector3.forward, gripLLocal.normalized));
            }
            else
            {
                Vector3 aim = chest != null ? (rp - chest.position).normalized : transform.forward;
                model.rotation = Quaternion.LookRotation(Vector3.Lerp(transform.forward, aim, 0.6f), up);
            }
            model.position = rp + model.rotation * new Vector3(0f, -0.01f, 0f);
            if (kick > 0.0001f)
            {
                model.position -= model.forward * kick;
                model.rotation *= Quaternion.Euler(-kick * 220f, 0f, 0f);
                kick = Mathf.Lerp(kick, 0f, 1f - Mathf.Exp(-18f * Time.deltaTime));
            }
        }

        private Vector3 Palm(Transform hand, Transform fingers) =>
            fingers != null ? Vector3.Lerp(hand.position, fingers.position, palmPoint) : hand.position;

        /// <summary>Fires one shot at a point. extraSpread adds aim error (e.g. for a moving target).</summary>
        public bool FireAt(Vector3 target, float extraSpread)
        {
            if (!Ready) return false;
            if (loaded <= 0) { StartReload(); return false; }

            loaded--;
            nextShot = Time.time + (weapon != null ? weapon.fireInterval * 1.15f : 0.12f);
            kick = Mathf.Min(kick + 0.03f, 0.07f);

            Vector3 origin = MuzzlePosition;
            Vector3 dir = Spread((target - origin).normalized, spread + extraSpread);
            Vector3 end = origin + dir * range;
            if (Cast(origin, dir, out var hit))
            {
                end = hit.point;
                var victim = hit.collider.GetComponentInParent<IDamageable>();
                Color c = HitEffects.SurfaceColor;
                if (victim != null && victim.IsAlive)
                {
                    victim.TakeDamage(new DamageInfo { amount = damage, point = hit.point, normal = hit.normal, direction = dir, source = gameObject });
                    c = victim is IHitFeedback f ? f.LastHitColor : new Color(1f, 0.35f, 0.25f);
                }
                if (fx != null) fx.Impact(hit.point, hit.normal, c);
            }
            if (fx != null) fx.Tracer(origin, end);
            if (flash != null && muzzle != null) flash.Play(muzzle, flashSize);
            if (shotAudio == null) shotAudio = GunAudio.Create(gameObject, 1f, 120f);
            shotAudio.Shot(weapon, 0.55f);
            if (loaded <= 0) StartReload();
            return true;
        }

        private void StartReload()
        {
            reloadDone = Time.time + reloadSeconds;
            if (weapon != null && weapon.reloadSound != null)
                WorldSound.Play(weapon.reloadSound, MuzzlePosition, weapon.reloadVolume * 0.6f, 60f, weapon.reloadSoundStart, BloodAndGold.Audio.SoundChannel.Weapons);
        }

        private bool Cast(Vector3 origin, Vector3 dir, out RaycastHit best)
        {
            best = default;
            int n = Physics.RaycastNonAlloc(origin, dir, hits, range, hitMask, QueryTriggerInteraction.Ignore);
            float bestDist = float.MaxValue; bool found = false;
            for (int i = 0; i < n; i++)
            {
                if (hits[i].collider.transform.IsChildOf(transform)) continue;
                if (hits[i].distance < bestDist) { bestDist = hits[i].distance; best = hits[i]; found = true; }
            }
            return found;
        }

        private static Vector3 Spread(Vector3 dir, float degrees)
        {
            if (degrees <= 0f) return dir;
            Vector2 r = Random.insideUnitCircle * Mathf.Tan(degrees * Mathf.Deg2Rad);
            Vector3 right = Vector3.Cross(Vector3.up, dir).normalized;
            if (right.sqrMagnitude < 0.01f) right = Vector3.right;
            Vector3 up = Vector3.Cross(dir, right);
            return (dir + right * r.x + up * r.y).normalized;
        }

        private void OnDisable()
        {
            if (flash != null) flash.gameObject.SetActive(false);
        }

        private void OnDestroy()
        {
            if (flash != null) Destroy(flash.gameObject);
        }
    }
}
