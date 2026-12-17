using System.Collections.Generic;
using UnityEngine;

namespace BloodAndGold.Vehicles
{
    /// <summary>
    /// Arcade car on four WheelColliders (rear-wheel drive). Driven by SetInput():
    /// throttle +1 = gas, -1 = brake, and once (nearly) stopped -1 reverses; steer -1..1; handbrake locks
    /// the rear wheels and loosens their grip so the back can slide. Steering narrows with speed.
    /// Anti-roll bars, downforce and a low centre of mass keep it on its wheels.
    /// VehicleHealth lowers PowerMultiplier, adds SteerPull and can stop the engine.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class VehicleController : MonoBehaviour
    {
        public static readonly List<VehicleController> All = new List<VehicleController>();

        [Header("Wheels: FL, FR, RL, RR")]
        [SerializeField] private WheelCollider[] wheels = new WheelCollider[4];
        [Tooltip("Where the driver sits (Jack is parented here while driving).")]
        [SerializeField] private Transform driverSeat;
        [Tooltip("Exit / enter points, driver side first.")]
        [SerializeField] private Transform[] doors = new Transform[0];

        [Header("Engine")]
        [SerializeField] private float topSpeedKmh = 110f;
        [SerializeField] private float reverseTopSpeedKmh = 28f;
        [Tooltip("Torque on each rear wheel at full throttle (Nm).")]
        [SerializeField] private float motorTorque = 1200f;
        [Tooltip("Speed (km/h) under which pressing brake starts reversing.")]
        [SerializeField] private float reverseBelowKmh = 3f;
        [Tooltip("Seconds after the driver gets in before the car can drive (the engine-start sound plays first).")]
        [SerializeField] private float engineStartSeconds = 1.4f;

        [Header("Brakes")]
        [SerializeField] private float brakeTorque = 2200f;
        [SerializeField] private float handbrakeTorque = 4000f;
        [Tooltip("Engine braking when no pedal is pressed.")]
        [SerializeField] private float coastBrakeTorque = 150f;
        [Tooltip("Brake that holds the car still when stopped with no input, or with nobody in it.")]
        [SerializeField] private float parkBrakeTorque = 1500f;
        [Tooltip("ABS: brakes ease off on a wheel whose forward slip passes this (locked wheels grip less).")]
        [SerializeField] private float absSlip = 0.3f;

        [Header("Steering")]
        [SerializeField] private float maxSteerAngle = 34f;
        [SerializeField] private float highSpeedSteerAngle = 9f;
        [Tooltip("Speed (km/h) at which steering reaches its narrowest angle.")]
        [SerializeField] private float steerNarrowAtKmh = 100f;
        [Tooltip("How fast the wheels turn toward the input (per second). Smooths digital touch buttons.")]
        [SerializeField] private float steerSpeed = 3.5f;
        [SerializeField] private float steerReturnSpeed = 6f;

        [Header("Stability")]
        [SerializeField] private Vector3 centerOfMass = new Vector3(0f, 0.35f, 0.05f);
        [SerializeField] private float antiRoll = 9000f;
        [Tooltip("Down force per (m/s)^2.")]
        [SerializeField] private float downforce = 3f;
        [Tooltip("Rear sideways grip while the handbrake is held (1 = normal).")]
        [Range(0.1f, 1f)] [SerializeField] private float handbrakeRearGrip = 0.45f;

        private Rigidbody rb;
        private Transform[] visualWheels = new Transform[0];
        private float throttle, steerInput, steer;
        private bool handbrake;
        private float rearSideStiffness;
        private GameObject driver;
        private float startedAt = -999f;

        // ---------------------------------------------------------------- public

        public Rigidbody Body => rb;
        public Transform DriverSeat => driverSeat;
        public Transform[] Doors => doors;
        /// <summary>Signed forward speed in m/s (negative when reversing).</summary>
        public float ForwardSpeed { get; private set; }
        public float SpeedKmh => Mathf.Abs(ForwardSpeed) * 3.6f;
        /// <summary>The object driving this car (null when empty). Getting in starts the engine.</summary>
        public GameObject Driver
        {
            get => driver;
            set
            {
                if (value != null && driver == null) startedAt = Time.time;
                driver = value;
            }
        }
        /// <summary>True for the first engineStartSeconds after a driver gets in: no drive power yet.</summary>
        public bool IsStarting => driver != null && Time.time - startedAt < engineStartSeconds;
        public float EngineStartSeconds => engineStartSeconds;
        /// <summary>Set by VehicleHealth: 1 = full power.</summary>
        public float PowerMultiplier { get; set; } = 1f;
        /// <summary>Set by VehicleHealth: constant steering offset in degrees (bent axle).</summary>
        public float SteerPull { get; set; }
        public bool EngineRunning { get; set; } = true;
        public bool IsGrounded { get; private set; }
        /// <summary>Driver's pedal input, -1 (brake/reverse) .. 1 (gas). 0 with nobody driving.</summary>
        public float ThrottleInput => Driver != null ? throttle : 0f;
        public bool HandbrakeInput => Driver != null && handbrake;
        /// <summary>0..1, how hard the tyres slide sideways (drifting). Wheelspin when accelerating does not count. For screech sounds.</summary>
        public float SkidAmount { get; private set; }

        public void SetInput(float throttleInput, float steerValue, bool handbrakeHeld)
        {
            throttle = Mathf.Clamp(throttleInput, -1f, 1f);
            steerInput = Mathf.Clamp(steerValue, -1f, 1f);
            handbrake = handbrakeHeld;
        }

        /// <summary>The wheel meshes of the visible model, in FL, FR, RL, RR order.</summary>
        public void SetVisualWheels(Transform[] four) => visualWheels = four ?? new Transform[0];

        // ---------------------------------------------------------------- unity

        private void Awake()
        {
            rb = GetComponent<Rigidbody>();
            rb.centerOfMass = centerOfMass;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            if (wheels.Length > 0 && wheels[0] != null) wheels[0].ConfigureVehicleSubsteps(5f, 12, 15);
            if (wheels.Length > 2 && wheels[2] != null) rearSideStiffness = wheels[2].sidewaysFriction.stiffness;
        }

        private void OnEnable() => All.Add(this);
        private void OnDisable() => All.Remove(this);

        private void FixedUpdate()
        {
            ForwardSpeed = Vector3.Dot(rb.linearVelocity, transform.forward);
            float kmh = SpeedKmh;
            bool driven = Driver != null;
            float t = driven ? throttle : 0f;

            // ---- pedals
            float drive = 0f, brake = 0f;
            if (t > 0.05f)
            {
                if (ForwardSpeed < -1f) brake = brakeTorque * t;   // rolling backwards: gas brakes first
                else drive = t;
            }
            else if (t < -0.05f)
            {
                if (kmh > reverseBelowKmh && ForwardSpeed > 0f) brake = brakeTorque * -t;
                else drive = t;                                     // stopped or already reversing: reverse
            }
            else
            {
                if (driven) brake = kmh < 2f ? parkBrakeTorque : coastBrakeTorque;
                else brake = kmh < 6f ? parkBrakeTorque : coastBrakeTorque * 3f; // empty car rolls to a stop
            }
            if (!EngineRunning || IsStarting) drive = 0f;

            float limit = drive >= 0f ? topSpeedKmh * PowerMultiplier : reverseTopSpeedKmh;
            float taper = Mathf.Clamp01((limit - kmh) / (limit * 0.25f)); // ease off over the last quarter
            if (Mathf.Sign(drive) != Mathf.Sign(ForwardSpeed) && kmh > 1f) taper = 1f; // never limit when pushing against motion
            float torque = drive * motorTorque * Mathf.Max(0.2f, PowerMultiplier) * taper;

            // ---- steering (smoothed, narrower at speed)
            float target = steerInput;
            float rate = Mathf.Abs(target) < Mathf.Abs(steer) || Mathf.Sign(target) != Mathf.Sign(steer) ? steerReturnSpeed : steerSpeed;
            steer = Mathf.MoveTowards(steer, target, rate * Time.fixedDeltaTime);
            float maxAngle = Mathf.Lerp(maxSteerAngle, highSpeedSteerAngle, kmh / steerNarrowAtKmh);
            float angle = steer * maxAngle + (kmh > 5f ? SteerPull : 0f);

            for (int i = 0; i < wheels.Length; i++)
            {
                var w = wheels[i];
                if (w == null) continue;
                bool front = i < 2;
                if (front) w.steerAngle = angle;
                w.motorTorque = front ? 0f : torque;
                float b = brake;
                if (b > coastBrakeTorque && kmh > 5f && w.GetGroundHit(out WheelHit hit) && Mathf.Abs(hit.forwardSlip) > absSlip)
                    b *= 0.35f; // ABS
                if (!front && handbrake && driven) b = Mathf.Max(b, handbrakeTorque);
                w.brakeTorque = b;
                if (!front)
                {
                    var f = w.sidewaysFriction;
                    f.stiffness = handbrake && driven ? rearSideStiffness * handbrakeRearGrip : rearSideStiffness;
                    w.sidewaysFriction = f;
                }
            }

            // ---- tyre slide (for sound)
            float skid = 0f;
            for (int i = 0; i < wheels.Length; i++)
            {
                if (wheels[i] == null || !wheels[i].GetGroundHit(out WheelHit wh)) continue;
                skid = Mathf.Max(skid, Mathf.Clamp01((Mathf.Abs(wh.sidewaysSlip) - 0.3f) / 0.4f));
            }
            SkidAmount = skid;

            // ---- stability
            IsGrounded = false;
            for (int i = 0; i < wheels.Length; i++) if (wheels[i] != null && wheels[i].isGrounded) { IsGrounded = true; break; }
            if (wheels.Length >= 4)
            {
                AntiRoll(wheels[0], wheels[1]);
                AntiRoll(wheels[2], wheels[3]);
            }
            if (IsGrounded) rb.AddForce(-transform.up * downforce * rb.linearVelocity.sqrMagnitude);
        }

        private void LateUpdate()
        {
            int n = Mathf.Min(visualWheels.Length, wheels.Length);
            for (int i = 0; i < n; i++)
            {
                if (visualWheels[i] == null || wheels[i] == null) continue;
                wheels[i].GetWorldPose(out Vector3 pos, out Quaternion rot);
                visualWheels[i].SetPositionAndRotation(pos, rot);
            }
        }

        private void AntiRoll(WheelCollider left, WheelCollider right)
        {
            if (left == null || right == null) return;
            float travelL = 1f, travelR = 1f;
            bool gl = left.GetGroundHit(out WheelHit hl), gr = right.GetGroundHit(out WheelHit hr);
            if (gl) travelL = (-left.transform.InverseTransformPoint(hl.point).y - left.radius) / left.suspensionDistance;
            if (gr) travelR = (-right.transform.InverseTransformPoint(hr.point).y - right.radius) / right.suspensionDistance;
            float force = (travelL - travelR) * antiRoll;
            if (gl) rb.AddForceAtPosition(left.transform.up * -force, left.transform.position);
            if (gr) rb.AddForceAtPosition(right.transform.up * force, right.transform.position);
        }
    }
}
