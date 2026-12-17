using UnityEngine;
using BloodAndGold.CameraRig;
using BloodAndGold.Combat;
using Unity.Cinemachine;
using BloodAndGold.Controls;
using BloodAndGold.Effects;
using BloodAndGold.Items;

namespace BloodAndGold.Player
{
    /// <summary>
    /// Fires the equipped gun with hit detection.
    /// Each shot traces a ray from the camera through the crosshair (plus a little spread) to find what you
    /// aimed at, then a second ray from the muzzle to that point, so cover in front of the gun still blocks.
    /// Damage goes to anything with an IDamageable (enemies, target dummies). While firing, Jack turns to
    /// face where the camera aims. Shows the muzzle flash, a tracer and an impact spark.
    /// </summary>
    [RequireComponent(typeof(Inventory), typeof(WeaponHolder))]
    public class WeaponFire : MonoBehaviour
    {
        [Tooltip("BloodAndGold/MuzzleFlash material (also used for tracers and impact sparks).")]
        [SerializeField] private Material flashMaterial;
        [SerializeField] private float rifleFlashSize = 1.35f;
        [SerializeField] private float pistolFlashSize = 0.8f;
        [Tooltip("Layers bullets can hit. The Pickup layer is always ignored.")]
        [SerializeField] private LayerMask hitMask = ~0;
        [Tooltip("Seconds Jack keeps facing the aim direction after the last shot.")]
        [SerializeField] private float aimHoldSeconds = 0.8f;
        [SerializeField] private float spreadRecovery = 6f;

        private Inventory inventory;
        private WeaponHolder holder;
        private PlayerInputReader input;
        private PlayerHealth health;
        private JackController controller;
        private MuzzleFlash flash;
        private WeaponAim aim;
        private AudioSource reloadAudio;
        [Header("Recoil while aiming (share of normal)")]
        [Range(0f, 1f)] [SerializeField] private float aimKickScale = 0.25f;
        [Range(0f, 1f)] [SerializeField] private float aimShakeScale = 0.3f;
        [Range(0f, 1f)] [SerializeField] private float aimClimbScale = 0.6f;
        private Animator animator;
        private bool hasReloadParams;
        private static readonly int ReloadingHash = Animator.StringToHash("Reloading");
        private static readonly int ReloadSpeedHash = Animator.StringToHash("ReloadSpeed");
        [Header("Reload animation (rifle)")]
        [Tooltip("Length of the reload animation clip, seconds; it is sped up or slowed to match the gun's reload time.")]
        [SerializeField] private float reloadClipLength = 3.03f;
        private GunAudio shotAudio;
        private HitEffects effects;
        private Camera cam;
        private readonly RaycastHit[] hits = new RaycastHit[16];
        private float nextShot;
        private float reloadDoneAt = -1f;
        private int reloadSlot = -1;
        private float bloom;
        private float lastShotTime = -10f;
        private IDamageable aimedAt;
        private CameraLookInput look;
        private CinemachineImpulseSource impulse;
        [Tooltip("Overall strength of camera shake from firing (0 = off).")]
        [Range(0f, 2f)] [SerializeField] private float shakeScale = 1f;

        public bool IsReloading => reloadDoneAt > 0f;
        /// <summary>Current spread cone (degrees from the centre), for the crosshair.</summary>
        public float CurrentSpread { get; private set; }
        /// <summary>True while the crosshair is over something that can be damaged.</summary>
        public bool AimingAtTarget => aimedAt != null && aimedAt.IsAlive;
        public bool IsArmed => inventory != null && inventory.ActiveWeapon != null;
        /// <summary>Raised on every shot.</summary>
        public event System.Action<ItemDefinition> Fired;
        /// <summary>Raised when a shot hits something damageable: (target, killed).</summary>
        public event System.Action<IDamageable, bool> HitConfirmed;
        /// <summary>True if the last confirmed hit was a headshot (read inside HitConfirmed).</summary>
        public bool LastHitHeadshot { get; private set; }

        private void Awake()
        {
            aim = GetComponent<WeaponAim>();
            animator = GetComponentInChildren<Animator>();
            if (animator != null) foreach (var p in animator.parameters) if (p.nameHash == ReloadingHash) hasReloadParams = true;
            inventory = GetComponent<Inventory>();
            holder = GetComponent<WeaponHolder>();
            input = GetComponent<PlayerInputReader>();
            health = GetComponent<PlayerHealth>();
            controller = GetComponent<JackController>();
            look = GetComponent<CameraLookInput>();
            impulse = GetComponent<CinemachineImpulseSource>();
            if (impulse == null) impulse = gameObject.AddComponent<CinemachineImpulseSource>();
            var def = impulse.ImpulseDefinition;
            def.ImpulseChannel = 1;
            def.ImpulseType = CinemachineImpulseDefinition.ImpulseTypes.Uniform; // same strength wherever the camera is
            def.ImpulseShape = CinemachineImpulseDefinition.ImpulseShapes.Recoil;
            def.ImpulseDuration = 0.12f;
            int pickup = LayerMask.NameToLayer("Pickup");
            if (pickup >= 0) hitMask &= ~(1 << pickup);
            if (flashMaterial != null)
            {
                flash = MuzzleFlash.Create(flashMaterial);
                effects = HitEffects.Get(flashMaterial);
            }
        }

        private void Update()
        {
            if (cam == null) cam = Camera.main;
            var slot = inventory.ActiveWeapon;
            float dt = Time.deltaTime;

            // Reload finishes, or is cancelled by switching weapons.
            if (IsReloading)
            {
                if (slot == null || inventory.ActiveSlot != reloadSlot) CancelReload();
                else if (Time.time >= reloadDoneAt) { reloadDoneAt = -1f; inventory.ReloadActive(); }
            }

            bloom = Mathf.MoveTowards(bloom, 0f, spreadRecovery * dt);
            UpdateSpread(slot);
            UpdateAimedAt(slot);

            bool dead = health != null && health.IsDead;
            bool aiming = slot != null && !dead && input != null && (input.FireHeld || Time.time - lastShotTime < aimHoldSeconds);
            if (aim != null && aim.IsAiming) aiming = true;
            UpdateReloadAnimation(slot);
            if (controller != null) controller.AimOverride = aiming;

            if (slot == null || input == null || dead) return;
            if (input.ReloadPressed) StartReload(true);

            var gun = slot.weapon;
            bool wantsFire = gun.automatic ? input.FireHeld : input.FirePressed;
            if (!wantsFire || IsReloading || Time.time < nextShot) return;

            if (slot.loaded <= 0)
            {
                if (!StartReload(false) && input.FirePressed) inventory.RaiseMessage("No " + gun.displayName.ToLower() + " ammo");
                return;
            }

            Shoot(gun);
            if (inventory.ActiveWeapon != null && inventory.ActiveWeapon.loaded <= 0) StartReload(false);
        }

        private void UpdateSpread(Inventory.WeaponSlot slot)
        {
            if (slot == null) { CurrentSpread = 0f; return; }
            var gun = slot.weapon;
            float moving = controller != null ? Mathf.Clamp01(controller.CurrentSpeed / 3f) : 0f;
            CurrentSpread = Mathf.Min(gun.spreadBase + gun.spreadMoving * moving + bloom, gun.spreadMax);
            if (aim != null) CurrentSpread *= aim.SpreadMultiplier;
        }

        private void UpdateAimedAt(Inventory.WeaponSlot slot)
        {
            aimedAt = null;
            if (slot == null || cam == null) return;
            var ray = cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            if (Cast(ray.origin, ray.direction, slot.weapon.range, out var hit))
            {
                aimedAt = hit.collider.GetComponentInParent<IDamageable>();
                AimPoint = hit.point;
            }
            else AimPoint = ray.origin + ray.direction * slot.weapon.range;

            // is something right in front of the barrel (cover edge, wall) between the gun and the crosshair point?
            MuzzleBlocked = false;
            var muzzle = holder != null ? holder.Muzzle : null;
            if (muzzle != null)
            {
                Vector3 to = AimPoint - muzzle.position;
                float d = to.magnitude;
                if (d > 0.3f && Cast(muzzle.position, to / d, d - 0.2f, out var block))
                    MuzzleBlocked = block.collider.GetComponentInParent<IDamageable>() == null || block.distance < d * 0.5f;
            }
        }

        /// <summary>The world point under the centre of the screen (where shots go).</summary>
        public Vector3 AimPoint { get; private set; }
        /// <summary>True when something in front of the barrel would stop the shot before the crosshair point.</summary>
        public bool MuzzleBlocked { get; private set; }

        private void Shoot(ItemDefinition gun)
        {
            inventory.UseRound();
            nextShot = Time.time + Mathf.Max(0.02f, gun.fireInterval);
            lastShotTime = Time.time;

            Transform muzzle = holder.Muzzle;
            Vector3 muzzlePos = muzzle != null ? muzzle.position : transform.position + Vector3.up * 1.4f + transform.forward * 0.5f;
            if (flash != null && muzzle != null) flash.Play(muzzle, gun.ammoType == AmmoType.Pistol ? pistolFlashSize : rifleFlashSize);

            // 1) where does the crosshair (plus spread) point?
            Vector3 aimPoint;
            if (cam != null)
            {
                var ray = cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
                Vector3 dir = Spread(ray.direction, CurrentSpread);
                aimPoint = Cast(ray.origin, dir, gun.range, out var camHit) ? camHit.point : ray.origin + dir * gun.range;
            }
            else aimPoint = muzzlePos + transform.forward * gun.range;

            // 2) from the gun to that point: the real hit (cover between gun and target blocks)
            Vector3 toAim = aimPoint - muzzlePos;
            float dist = toAim.magnitude;
            Vector3 end = aimPoint;
            if (dist > 0.01f && Cast(muzzlePos, toAim / dist, dist + 0.05f, out var hit))
            {
                end = hit.point;
                var target = hit.collider.GetComponentInParent<IDamageable>();
                if (target != null && target.IsAlive)
                {
                    var box = hit.collider.GetComponent<Hitbox>();
                    bool head = box != null && box.zone == Hitbox.Zone.Head;
                    LastHitHeadshot = head;
                    float dmg = head ? gun.damage * gun.headshotMultiplier : gun.damage;
                    bool killed = target.TakeDamage(new DamageInfo { amount = dmg, point = hit.point, normal = hit.normal, direction = toAim / dist, source = gameObject, isHeadshot = head });
                    HitConfirmed?.Invoke(target, killed);
                }
                if (effects != null)
                {
                    Color c = target == null ? HitEffects.SurfaceColor
                        : target is IHitFeedback fb ? fb.LastHitColor : HitEffects.HealthColor;
                    effects.Impact(hit.point, hit.normal, c);
                }
            }
            if (effects != null) effects.Tracer(muzzlePos, end);
            NoiseSystem.Emit(muzzlePos, gun.ammoType == AmmoType.Pistol ? 25f : 35f, gameObject);

            bloom = Mathf.Min(bloom + gun.spreadPerShot, gun.spreadMax);
            Recoil(gun);
            if (shotAudio == null) shotAudio = GunAudio.Create(gameObject, 0f, 80f);
            shotAudio.Shot(gun);
            Fired?.Invoke(gun);
        }

        /// <summary>Shot reaction: aim climb, camera jolt and the gun kicking in the hands.</summary>
        private void Recoil(ItemDefinition gun)
        {
            // steadier while aiming: less gun kick, camera shake and climb
            float a = aim != null ? aim.AimAmount : 0f;
            float kickScale = Mathf.Lerp(1f, aimKickScale, a);
            float shake = Mathf.Lerp(1f, aimShakeScale, a);
            float climb = Mathf.Lerp(1f, aimClimbScale, a);
            if (look != null) look.AddRecoil(gun.recoilUp * climb, gun.recoilSide * climb);
            holder.AddKick(gun.gunKick * kickScale);
            if (impulse != null && shakeScale > 0f && gun.cameraShake > 0f)
            {
                Vector3 back = cam != null ? -cam.transform.forward : -transform.forward;
                Vector3 jitter = Random.insideUnitSphere * 0.35f;
                impulse.GenerateImpulseWithVelocity((back + Vector3.up * 0.3f + jitter) * gun.cameraShake * shakeScale * shake);
            }
        }

        /// <summary>Nearest hit that isn't Jack himself (or a trigger).</summary>
        private bool Cast(Vector3 origin, Vector3 dir, float range, out RaycastHit best)
        {
            best = default;
            int n = Physics.RaycastNonAlloc(origin, dir, hits, range, hitMask, QueryTriggerInteraction.Ignore);
            float bestDist = float.MaxValue;
            bool found = false;
            for (int i = 0; i < n; i++)
            {
                var h = hits[i];
                if (h.collider.transform.IsChildOf(transform)) continue;
                if (h.distance < bestDist) { bestDist = h.distance; best = h; found = true; }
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

        /// <summary>Plays the upper-body reload animation (rifles) timed to the gun's reload time.</summary>
        private void UpdateReloadAnimation(Inventory.WeaponSlot slot)
        {
            bool rifleReload = IsReloading && slot != null && slot.weapon.ammoType == AmmoType.Rifle;
            if (holder != null) holder.FollowRightHand = rifleReload;
            if (!hasReloadParams) return;
            animator.SetBool(ReloadingHash, rifleReload);
            if (rifleReload) animator.SetFloat(ReloadSpeedHash, reloadClipLength / Mathf.Max(0.1f, slot.weapon.reloadSeconds));
        }

        /// <summary>Starts a reload if the magazine isn't full and there's spare ammo.</summary>
        public bool StartReload(bool manual)
        {
            var slot = inventory.ActiveWeapon;
            if (slot == null || IsReloading) return false;
            if (slot.loaded >= slot.weapon.magazineSize) { if (manual) inventory.RaiseMessage("Magazine full"); return false; }
            if (inventory.Ammo(slot.weapon.ammoType) <= 0) { if (manual) inventory.RaiseMessage("No spare ammo"); return false; }
            reloadSlot = inventory.ActiveSlot;
            reloadDoneAt = Time.time + Mathf.Max(0.1f, slot.weapon.reloadSeconds);
            PlayReloadSound(slot.weapon);
            inventory.RaiseMessage("Reloading");
            return true;
        }

        private void PlayReloadSound(ItemDefinition gun)
        {
            if (gun.reloadSound == null) return;
            if (reloadAudio == null)
            {
                reloadAudio = gameObject.AddComponent<AudioSource>();
                reloadAudio.playOnAwake = false;
                reloadAudio.spatialBlend = 0f;
                reloadAudio.priority = 48;
                BloodAndGold.Audio.AudioRouting.Route(reloadAudio, BloodAndGold.Audio.SoundChannel.Weapons);
            }
            reloadAudio.clip = gun.reloadSound;
            reloadAudio.volume = gun.reloadVolume;
            reloadAudio.time = Mathf.Clamp(gun.reloadSoundStart, 0f, gun.reloadSound.length - 0.01f);
            reloadAudio.Play();
        }

        private void CancelReload()
        {
            if (reloadAudio != null) reloadAudio.Stop();
            reloadDoneAt = -1f;
            reloadSlot = -1;
        }
    }
}
