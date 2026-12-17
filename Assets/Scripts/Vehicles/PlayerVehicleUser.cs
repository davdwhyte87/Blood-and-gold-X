using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using BloodAndGold.Controls;
using BloodAndGold.Player;
using BloodAndGold.UI;

namespace BloodAndGold.Vehicles
{
    /// <summary>
    /// Lets Jack get into and drive cars.
    /// - On foot: when a car door is within reach, the DRIVE button shows; DRIVE / E / gamepad B gets in
    ///   (the car wins over a pickup in reach).
    /// - Driving: gas / brake-reverse / steer / handbrake from the touch pedals, W S A D + Space, or
    ///   gamepad RT / LT / left stick / A. EXIT / E / B gets out on the driver side (passenger side or roof if blocked).
    /// Jack is hidden and parented to the driver seat while driving; his on-foot scripts are switched off.
    /// </summary>
    [DefaultExecutionOrder(-60)] // after PlayerInputReader (-100), before PickupCollector (0)
    public class PlayerVehicleUser : MonoBehaviour
    {
        [Tooltip("How close Jack must be to a door (or the car's side) to get in.")]
        [SerializeField] private float enterRange = 2.2f;
        [SerializeField] private LayerMask exitBlockMask = ~0;

        private PlayerInputReader reader;
        private CharacterController cc;
        private JackController jack;
        private PlayerHealth health;
        private CameraRig.CameraLookInput look;
        private Behaviour[] onFootScripts;
        private readonly List<Renderer> hiddenRenderers = new List<Renderer>();
        private VehicleCamera vehicleCamera;
        private InputAction gas, brake, handbrakeAction;
        private TouchButton touchGas, touchBrake, touchLeft, touchRight, touchHandbrake;
        private bool toggleRequested;

        public VehicleController Current { get; private set; }
        public VehicleController Nearby { get; private set; }
        public bool IsDriving => Current != null;
        /// <summary>Nearby car or driving state changed.</summary>
        public event System.Action Changed;

        public void SetTouchControls(TouchButton gasBtn, TouchButton brakeBtn, TouchButton leftBtn, TouchButton rightBtn, TouchButton handbrakeBtn)
        {
            touchGas = gasBtn; touchBrake = brakeBtn; touchLeft = leftBtn; touchRight = rightBtn; touchHandbrake = handbrakeBtn;
        }

        /// <summary>DRIVE / EXIT pressed on screen.</summary>
        public void RequestEnterOrExit() => toggleRequested = true;

        private void Awake()
        {
            reader = GetComponent<PlayerInputReader>();
            cc = GetComponent<CharacterController>();
            jack = GetComponent<JackController>();
            health = GetComponent<PlayerHealth>();
            look = GetComponent<CameraRig.CameraLookInput>();
            onFootScripts = new Behaviour[]
            {
                jack, GetComponent<WeaponFire>(), GetComponent<WeaponAim>(), GetComponent<AimAtCrosshair>(), GetComponent<WeaponHolder>()
            };
            gas = new InputAction("Gas", InputActionType.Value, "<Gamepad>/rightTrigger");
            brake = new InputAction("Brake", InputActionType.Value, "<Gamepad>/leftTrigger");
            handbrakeAction = new InputAction("Handbrake", InputActionType.Button, "<Keyboard>/space");
            handbrakeAction.AddBinding("<Gamepad>/buttonSouth");
        }

        private void OnEnable()
        {
            gas.Enable(); brake.Enable(); handbrakeAction.Enable();
            if (health != null) health.Died += OnDied;
        }

        private void OnDisable()
        {
            gas.Disable(); brake.Disable(); handbrakeAction.Disable();
            if (health != null) health.Died -= OnDied;
        }

        private void OnDestroy() { gas?.Dispose(); brake?.Dispose(); handbrakeAction?.Dispose(); }

        private void Update()
        {
            bool toggle = toggleRequested;
            toggleRequested = false;

            if (Current == null)
            {
                var near = (health == null || health.IsAlive) ? FindNearby() : null;
                if (near != Nearby) { Nearby = near; Changed?.Invoke(); }
                if (Nearby != null && (toggle || reader.InteractPressed))
                {
                    reader.ConsumeInteract();
                    Enter(Nearby);
                }
                return;
            }

            if (toggle || reader.InteractPressed)
            {
                reader.ConsumeInteract();
                Exit();
                return;
            }
            reader.ConsumeInteract(); // E never picks things up while driving

            Vector2 move = reader.Move;
            float throttle = move.y + gas.ReadValue<float>() - brake.ReadValue<float>();
            if (Held(touchGas)) throttle += 1f;
            if (Held(touchBrake)) throttle -= 1f;
            float steer = move.x;
            if (Held(touchLeft)) steer -= 1f;
            if (Held(touchRight)) steer += 1f;
            bool hb = handbrakeAction.IsPressed() || Held(touchHandbrake);
            Current.SetInput(throttle, steer, hb);
        }

        private static bool Held(TouchButton b) => b != null && b.isActiveAndEnabled && b.IsHeld;

        private VehicleController FindNearby()
        {
            VehicleController best = null;
            float bestDist = enterRange;
            Vector3 me = transform.position;
            foreach (var v in VehicleController.All)
            {
                if (v.Driver != null) continue;
                var vh = v.GetComponent<VehicleHealth>();
                if (vh != null && (vh.Status == VehicleHealth.State.Destroyed || vh.Status == VehicleHealth.State.Dead)) continue; // engine is gone
                if ((v.transform.position - me).sqrMagnitude > 64f) continue;
                foreach (var d in v.Doors)
                {
                    if (d == null) continue;
                    float dist = Vector3.Distance(me, d.position);
                    if (dist < bestDist) { bestDist = dist; best = v; }
                }
            }
            return best;
        }

        // ---------------------------------------------------------------- enter / exit

        private void Enter(VehicleController v)
        {
            reader.CancelAimToggle();
            foreach (var s in onFootScripts) if (s != null) s.enabled = false;
            cc.enabled = false;

            hiddenRenderers.Clear();
            foreach (var r in GetComponentsInChildren<Renderer>())
                if (r.enabled) { r.enabled = false; hiddenRenderers.Add(r); }

            transform.SetParent(v.DriverSeat != null ? v.DriverSeat : v.transform, false);
            transform.localPosition = Vector3.zero;
            transform.localRotation = Quaternion.identity;

            Current = v;
            Nearby = null;
            v.Driver = gameObject;
            var vh = v.GetComponent<VehicleHealth>();
            if (vh != null) vh.Exploding += OnCarExploding;

            if (vehicleCamera == null) vehicleCamera = FindAnyObjectByType<VehicleCamera>();
            if (vehicleCamera != null) vehicleCamera.Show(v.transform);
            Changed?.Invoke();
        }

        public void Exit()
        {
            var v = Current;
            if (v == null) return;
            v.SetInput(0f, 0f, false);
            v.Driver = null;
            var vh = v.GetComponent<VehicleHealth>();
            if (vh != null) vh.Exploding -= OnCarExploding;

            Vector3 pos = ExitPoint(v);
            float yaw = v.transform.eulerAngles.y;
            transform.SetParent(null, true);
            transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));

            foreach (var r in hiddenRenderers) if (r != null) r.enabled = true;
            hiddenRenderers.Clear();
            cc.enabled = true;
            bool alive = health == null || health.IsAlive;
            foreach (var s in onFootScripts) if (s != null && (alive || s != jack)) s.enabled = true;
            if (look != null) look.SnapTo(yaw, 10f);

            Current = null;
            if (vehicleCamera != null) vehicleCamera.Hide();
            Changed?.Invoke();
        }

        private Vector3 ExitPoint(VehicleController v)
        {
            float r = cc.radius, h = cc.height;
            foreach (var d in v.Doors)
            {
                if (d == null) continue;
                // Step out past the car's side: the door point is only ~0.3 m from the body.
                Vector3 side = Vector3.ProjectOnPlane(d.position - v.transform.position, v.transform.forward);
                side.y = 0f;
                Vector3 p = d.position + (side.sqrMagnitude > 0.0001f ? side.normalized : -v.transform.right) * (r + 0.15f);
                if (Physics.Raycast(p + Vector3.up * 1.5f, Vector3.down, out RaycastHit g, 4f, exitBlockMask, QueryTriggerInteraction.Ignore) && !g.collider.transform.IsChildOf(v.transform))
                    p.y = g.point.y;
                Vector3 a = p + Vector3.up * (r + 0.05f), b = p + Vector3.up * (h - r);
                if (!Physics.CheckCapsule(a, b, r, exitBlockMask, QueryTriggerInteraction.Ignore)) return p;
            }
            // Both sides blocked: climb out onto the roof.
            return v.transform.position + Vector3.up * 1.6f;
        }

        private void OnCarExploding()
        {
            Exit(); // thrown out next to the car, then the blast hits Jack too
        }

        private void OnDied()
        {
            if (Current != null) Exit();
        }
    }
}
