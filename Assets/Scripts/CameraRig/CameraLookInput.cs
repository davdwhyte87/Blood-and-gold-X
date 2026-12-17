using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using BloodAndGold.UI;

namespace BloodAndGold.CameraRig
{
    /// <summary>
    /// Turns the camera target that the Cinemachine third-person camera follows.
    /// Look input: the on-screen drag zone (touch, or mouse drag in the Editor), the mouse
    /// (hold right button, or always when the cursor is locked) and the gamepad right stick.
    ///
    /// The target is a child of the player at shoulder height. Its world rotation is set here every
    /// frame, so it does not spin when the player turns: the camera only turns when you look around.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public class CameraLookInput : MonoBehaviour
    {
        [Tooltip("The transform the Cinemachine camera follows (a child of the player at shoulder height).")]
        [SerializeField] private Transform cameraTarget;
        [Tooltip("On-screen drag area for looking around on touch screens.")]
        [SerializeField] private TouchLookZone lookZone;

        [Header("Look")]
        [SerializeField] private float startPitch = 12f;
        [SerializeField] private float minPitch = -35f;
        [SerializeField] private float maxPitch = 65f;
        [Tooltip("Degrees per pixel of drag (pixels measured on a 1080-pixel-tall screen).")]
        [SerializeField] private float touchSensitivity = 0.2f;
        [Tooltip("Degrees per pixel of mouse movement.")]
        [SerializeField] private float mouseSensitivity = 0.15f;
        [Tooltip("Degrees per second at full right-stick tilt.")]
        [SerializeField] private float stickSpeed = 180f;
        [SerializeField] private bool invertY = false;
        [Tooltip("Desktop: when on, the mouse always looks around and the cursor is hidden (Esc frees it). When off, hold the right mouse button to look.")]
        [SerializeField] private bool lockCursorOnDesktop = false;

        private float yaw;
        private float pitch;

        [Header("Recoil")]
        [Tooltip("How fast the recoil climb settles back once you stop firing (per second).")]
        [SerializeField] private float recoilRecovery = 7f;
        [Tooltip("Most the recoil can lift the aim, degrees.")]
        [SerializeField] private float recoilMax = 8f;
        private float recoilPitch, recoilYaw, lastRecoil;

        /// <summary>Multiplies all look input (lowered while aiming and by aim-assist slowdown).</summary>
        public float SensitivityScale { get; set; } = 1f;
        /// <summary>True when the last look input came from a mouse (aim assist stays off for the mouse).</summary>
        public bool LastLookFromMouse { get; private set; }

        /// <summary>Turns the view by an amount (aim assist pull).</summary>
        public void AddLookOffset(float dYaw, float dPitch)
        {
            yaw = Mathf.Repeat(yaw + dYaw, 360f);
            pitch = Mathf.Clamp(pitch + dPitch, minPitch, maxPitch);
        }

        public float Yaw => yaw;
        public float Pitch => pitch;
        public Transform CameraTarget => cameraTarget;

        public void SetLookZone(TouchLookZone zone) => lookZone = zone;

        /// <summary>Kicks the aim up (and a little sideways) for one shot. Settles back when firing stops.</summary>
        public void AddRecoil(float up, float side)
        {
            recoilPitch = Mathf.Min(recoilPitch + up, recoilMax);
            recoilYaw += Random.Range(-side, side);
            lastRecoil = Time.time;
        }

        private void Start()
        {
            yaw = transform.eulerAngles.y;
            pitch = startPitch;
            Apply();
            if (lockCursorOnDesktop && !Application.isMobilePlatform) Cursor.lockState = CursorLockMode.Locked;
        }

        private void LateUpdate()
        {
            ReadLook(Time.unscaledDeltaTime);
            // recoil holds while shooting, then eases back to where you were aiming
            if (Time.time - lastRecoil > 0.12f)
            {
                float k = 1f - Mathf.Exp(-recoilRecovery * Time.deltaTime);
                recoilPitch = Mathf.Lerp(recoilPitch, 0f, k);
                recoilYaw = Mathf.Lerp(recoilYaw, 0f, k);
            }
            Apply();
        }

        /// <summary>Point the camera in a direction instantly (e.g. after a respawn).</summary>
        public void SnapTo(float newYaw, float newPitch)
        {
            yaw = newYaw;
            pitch = Mathf.Clamp(newPitch, minPitch, maxPitch);
            Apply();
        }

        private void Apply()
        {
            if (cameraTarget != null) cameraTarget.rotation = Quaternion.Euler(Mathf.Clamp(pitch - recoilPitch, minPitch, maxPitch), yaw + recoilYaw, 0f);
        }

        private void ReadLook(float dt)
        {
            Vector2 delta = Vector2.zero;

            // Touch drag zone (also takes a left-mouse drag in the Editor)
            if (lookZone != null && lookZone.isActiveAndEnabled)
            {
                Vector2 t = lookZone.ConsumeDelta();
                if (t.sqrMagnitude > 0f) LastLookFromMouse = false; // drag zone counts as touch (also a mouse drag over it in the Editor)
                delta += t * touchSensitivity;
            }

            // Mouse
            var mouse = Mouse.current;
            if (mouse != null && !Application.isMobilePlatform)
            {
                if (lockCursorOnDesktop)
                {
                    var kb = Keyboard.current;
                    if (kb != null && kb.escapeKey.wasPressedThisFrame) Cursor.lockState = CursorLockMode.None;
                    if (mouse.leftButton.wasPressedThisFrame && !PointerOverUI()) Cursor.lockState = CursorLockMode.Locked;
                    if (Cursor.lockState == CursorLockMode.Locked) { Vector2 m = mouse.delta.ReadValue(); if (m.sqrMagnitude > 0f) LastLookFromMouse = true; delta += m * mouseSensitivity; }
                }
                else if (mouse.rightButton.isPressed && (lookZone == null || !lookZone.IsDragging))
                {
                    Vector2 m = mouse.delta.ReadValue();
                    if (m.sqrMagnitude > 0f) LastLookFromMouse = true;
                    delta += m * mouseSensitivity;
                }
            }

            // Gamepad right stick
            var pad = Gamepad.current;
            if (pad != null)
            {
                Vector2 s = pad.rightStick.ReadValue();
                if (s.magnitude > 0.15f) { LastLookFromMouse = false; delta += s * stickSpeed * dt; }
            }

            delta *= SensitivityScale;
            yaw = Mathf.Repeat(yaw + delta.x, 360f);
            pitch = Mathf.Clamp(pitch + (invertY ? delta.y : -delta.y), minPitch, maxPitch);
        }

        private static bool PointerOverUI()
        {
            var es = EventSystem.current;
            return es != null && es.IsPointerOverGameObject();
        }
    }
}
