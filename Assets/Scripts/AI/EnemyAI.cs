using UnityEngine;
using UnityEngine.AI;
using BloodAndGold.Combat;
using BloodAndGold.Player;

namespace BloodAndGold.AI
{
    /// <summary>
    /// Guard behaviour (NavMeshAgent):
    /// - Patrol: wanders between random points near its post.
    /// - Combat: once it sees the player (view cone + line of sight), it faces him, keeps a fighting
    ///   distance (closes in, backs off, side-steps) and fires short bursts after a reaction delay.
    /// - Search: when it loses sight, hears a gunshot or gets shot from out of view, it goes to the last
    ///   known position and looks around, then returns to patrol.
    /// Drives the animator: Speed (m/s), MoveX / MoveZ (local m/s) and Combat.
    /// </summary>
    [RequireComponent(typeof(NavMeshAgent))]
    public class EnemyAI : MonoBehaviour
    {
        private enum State { Patrol, Combat, Search }

        [Header("Senses")]
        [SerializeField] private float viewDistance = 28f;
        [SerializeField] private float viewAngle = 120f;
        [Tooltip("Within this distance the guard notices the player even from behind.")]
        [SerializeField] private float closeNotice = 3f;
        [SerializeField] private float eyeHeight = 1.6f;
        [Tooltip("Delay before the first shot after spotting the player.")]
        [SerializeField] private float reactionTime = 0.8f;
        [Tooltip("Seconds to search the last known position before going back to patrol.")]
        [SerializeField] private float searchSeconds = 5f;

        [Header("Movement")]
        [SerializeField] private float patrolRadius = 8f;
        [SerializeField] private float patrolSpeed = 1.2f;
        [SerializeField] private float combatSpeed = 2.2f;
        [SerializeField] private float preferredMin = 7f;
        [SerializeField] private float preferredMax = 15f;
        [SerializeField] private float turnSpeed = 360f;

        [Header("Shooting")]
        [SerializeField] private int burstMin = 3;
        [SerializeField] private int burstMax = 5;
        [SerializeField] private float burstPauseMin = 0.9f;
        [SerializeField] private float burstPauseMax = 1.8f;
        [Tooltip("Extra aim error when the player runs at full speed, degrees.")]
        [SerializeField] private float movingTargetSpread = 2.5f;

        private NavMeshAgent agent;
        private EnemyWeapon weapon;
        private EnemyHealth health;
        private Animator animator;
        private PlayerHealth target;
        private JackController targetMover;
        private State state = State.Patrol;
        private Vector3 home, lastKnown;
        private float lastSeen = -99f, reactAt, nextPatrolMove, nextStrafe, nextBurst;
        private int burstLeft;
        private Vector3 strafeSide;
        private readonly RaycastHit[] hits = new RaycastHit[12];
        private int sightMask;

        private static readonly int SpeedId = Animator.StringToHash("Speed");
        private static readonly int MoveXId = Animator.StringToHash("MoveX");
        private static readonly int MoveZId = Animator.StringToHash("MoveZ");
        private static readonly int CombatId = Animator.StringToHash("Combat");

        public bool InCombat => state == State.Combat;

        private void Awake()
        {
            agent = GetComponent<NavMeshAgent>();
            weapon = GetComponent<EnemyWeapon>();
            health = GetComponent<EnemyHealth>();
            animator = GetComponentInChildren<Animator>();
            agent.updateRotation = false;
            agent.autoBraking = true;
            sightMask = ~0;
            int pickup = LayerMask.NameToLayer("Pickup");
            if (pickup >= 0) sightMask &= ~(1 << pickup);
            home = transform.position;
        }

        private void OnEnable()
        {
            NoiseSystem.Noise += OnNoise;
            if (health != null) health.Damaged += OnDamaged;
        }

        private void OnDisable()
        {
            NoiseSystem.Noise -= OnNoise;
            if (health != null) health.Damaged -= OnDamaged;
            if (animator != null) { animator.SetFloat(SpeedId, 0f); animator.SetFloat(MoveXId, 0f); animator.SetFloat(MoveZId, 0f); }
        }

        private void Update()
        {
            if (target == null)
            {
                target = FindAnyObjectByType<PlayerHealth>();
                if (target != null) targetMover = target.GetComponent<JackController>();
            }
            if (!agent.isOnNavMesh) return;

            bool alive = target != null && target.IsAlive;
            bool sees = alive && CanSee();
            if (sees)
            {
                if (state != State.Combat) { state = State.Combat; reactAt = Time.time + reactionTime; burstLeft = 0; nextBurst = reactAt; }
                lastKnown = target.transform.position;
                lastSeen = Time.time;
            }

            switch (state)
            {
                case State.Patrol: Patrol(); break;
                case State.Combat: Combat(alive, sees); break;
                case State.Search: Search(); break;
            }
            Animate();
        }

        // ------------------------------------------------------------ states

        private void Patrol()
        {
            agent.speed = patrolSpeed;
            if (!agent.pathPending && agent.remainingDistance < 0.4f && Time.time >= nextPatrolMove)
            {
                Vector3 p = home + new Vector3(Random.Range(-1f, 1f), 0f, Random.Range(-1f, 1f)) * patrolRadius;
                if (NavMesh.SamplePosition(p, out var navHit, 2f, NavMesh.AllAreas)) agent.SetDestination(navHit.position);
                nextPatrolMove = Time.time + Random.Range(1.5f, 3.5f); // pause at each point
            }
            FaceMovement();
        }

        private void Combat(bool alive, bool sees)
        {
            if (!alive) { state = State.Patrol; agent.ResetPath(); return; }
            if (!sees && Time.time - lastSeen > 0.6f)
            {
                state = State.Search;
                agent.SetDestination(lastKnown);
                return;
            }

            agent.speed = combatSpeed;
            Vector3 me = transform.position, them = target.transform.position;
            Vector3 flat = them - me; flat.y = 0f;
            float dist = flat.magnitude;
            Vector3 toThem = dist > 0.01f ? flat / dist : transform.forward;

            if (dist > preferredMax) MoveTo(them);
            else if (dist < preferredMin) MoveTo(me - toThem * 3f);
            else if (Time.time >= nextStrafe)
            {
                strafeSide = Vector3.Cross(Vector3.up, toThem) * (Random.value < 0.5f ? -1f : 1f);
                MoveTo(me + strafeSide * Random.Range(2f, 4f));
                nextStrafe = Time.time + Random.Range(1.5f, 3f);
            }
            Face(toThem);

            // bursts, once the reaction delay has passed and the gun is roughly on target
            if (weapon == null || Time.time < reactAt || !sees) return;
            if (Vector3.Angle(transform.forward, toThem) > 20f) return;
            if (burstLeft <= 0)
            {
                if (Time.time >= nextBurst) burstLeft = Random.Range(burstMin, burstMax + 1);
                return;
            }
            float moving = targetMover != null ? Mathf.Clamp01(targetMover.CurrentSpeed / 3.5f) : 0f;
            if (weapon.FireAt(AimPoint(), moving * movingTargetSpread))
            {
                burstLeft--;
                if (burstLeft <= 0) nextBurst = Time.time + Random.Range(burstPauseMin, burstPauseMax);
            }
        }

        private void Search()
        {
            agent.speed = combatSpeed * 0.8f;
            if (!agent.pathPending && agent.remainingDistance < 0.6f)
            {
                // look around at the spot
                transform.Rotate(0f, 90f * Time.deltaTime, 0f);
                if (Time.time - lastSeen > searchSeconds) { state = State.Patrol; nextPatrolMove = Time.time + 1f; agent.ResetPath(); }
            }
            else FaceMovement();
        }

        // ------------------------------------------------------------ senses

        // While Jack drives, he sits inside the car: aim at the car body and count a hit on it as seeing him.
        private Vehicles.PlayerVehicleUser targetDriver;
        private Transform TargetCar()
        {
            if (targetDriver == null) targetDriver = target.GetComponent<Vehicles.PlayerVehicleUser>();
            return targetDriver != null && targetDriver.Current != null ? targetDriver.Current.transform : null;
        }

        private Vector3 AimPoint()
        {
            var car = TargetCar();
            return car != null ? car.TransformPoint(0f, 0.9f, 0f) : target.transform.position + Vector3.up * 1.15f;
        }

        private bool CanSee()
        {
            Vector3 eyes = transform.position + Vector3.up * eyeHeight;
            Vector3 to = AimPoint() - eyes;
            float dist = to.magnitude;
            if (dist > viewDistance) return false;
            Vector3 flat = to; flat.y = 0f;
            if (dist > closeNotice && Vector3.Angle(transform.forward, flat) > viewAngle * 0.5f) return false;

            int n = Physics.RaycastNonAlloc(eyes, to / dist, hits, dist + 0.5f, sightMask, QueryTriggerInteraction.Ignore);
            float nearest = float.MaxValue; Transform first = null;
            for (int i = 0; i < n; i++)
            {
                if (hits[i].collider.transform.IsChildOf(transform)) continue;
                if (hits[i].distance < nearest) { nearest = hits[i].distance; first = hits[i].collider.transform; }
            }
            var targetCar = TargetCar();
            return first != null && (first.IsChildOf(target.transform) || (targetCar != null && first.IsChildOf(targetCar)));
        }

        private void OnNoise(Vector3 position, float radius, GameObject source)
        {
            if (state == State.Combat || !enabled) return;
            if ((position - transform.position).sqrMagnitude > radius * radius) return;
            lastKnown = position;
            lastSeen = Time.time;
            state = State.Search;
            if (agent.isOnNavMesh) agent.SetDestination(position);
        }

        private void OnDamaged(DamageInfo info)
        {
            if (state == State.Combat) return;
            Vector3 from = info.source != null ? info.source.transform.position : transform.position - info.direction * 10f;
            lastKnown = from;
            lastSeen = Time.time;
            state = State.Search;
            reactAt = Time.time + reactionTime * 0.5f; // shot at: react faster
            Face((from - transform.position).normalized);
            if (agent.isOnNavMesh) agent.SetDestination(from);
        }

        // ------------------------------------------------------------ movement helpers

        private void MoveTo(Vector3 p)
        {
            if (NavMesh.SamplePosition(p, out var navHit, 2f, NavMesh.AllAreas)) agent.SetDestination(navHit.position);
        }

        private void FaceMovement()
        {
            Vector3 v = agent.velocity; v.y = 0f;
            if (v.sqrMagnitude > 0.05f) Face(v.normalized);
        }

        private void Face(Vector3 dir)
        {
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.0001f) return;
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(dir), turnSpeed * Time.deltaTime);
        }

        private void Animate()
        {
            if (animator == null) return;
            Vector3 local = transform.InverseTransformDirection(agent.velocity);
            float dt = Time.deltaTime;
            animator.SetFloat(SpeedId, new Vector2(local.x, local.z).magnitude, 0.1f, dt);
            animator.SetFloat(MoveXId, local.x, 0.1f, dt);
            animator.SetFloat(MoveZId, local.z, 0.1f, dt);
            animator.SetBool(CombatId, state != State.Patrol);
        }
    }
}
