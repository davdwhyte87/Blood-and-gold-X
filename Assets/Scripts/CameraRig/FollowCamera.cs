using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.EnhancedTouch;
using Touch = UnityEngine.InputSystem.EnhancedTouch.Touch;

namespace BloodAndGold.CameraRig
{
    /// <summary>
    /// Third-person orbit camera over the shoulder.
    /// Look input: mouse (hold right button, or always when the cursor is locked),
    /// gamepad right stick, or a finger dragged on the right half of the screen (mobile).
    /// Pulls in when a wall is between the camera and the player.
    /// </summary>
    public class FollowCamera : MonoBehaviour
    {
        [SerializeField] private Transform target;
        [Tooltip("On-screen drag area for looking around on touch screens (right side). If empty, any finger that starts on the right half of the screen looks around.")]
        [SerializeField] private BloodAndGold.UI.TouchLookZone lookZone;
        [SerializeField] private float distance = 3.6f;
        [SerializeField] private float pitch = 15f;
        [SerializeField] private float yaw = 0f;
        [Tooltip("Point on the character the camera orbits around (shoulder height, slightly right for an over-the-shoulder view).")]
        [SerializeField] private Vector3 lookOffset = new Vector3(0.45f, 1.55f, 0f);
        [SerializeField] private float followSmoothTime = 0.05f;

        [Header("Look")]
        [SerializeField] private float minPitch = -35f;
        [SerializeField] private float maxPitch = 65f;
        [SerializeField] private float mouseSensitivity = 0.15f;   // degrees per pixel
        [SerializeField] private float touchSensitivity = 0.2f;    // degrees per pixel
        [SerializeField] private float stickSpeed = 180f;          // degrees per second
        [SerializeField] private bool invertY = false;
        [Tooltip("Desktop: when on, the mouse always looks around and the cursor is hidden (Esc frees it). When off, hold the right mouse button to look.")]
        [SerializeField] private bool lockCursorOnDesktop = false;

        [Header("Collision")]
        [SerializeField] private LayerMask collisionMask = ~0;
        [SerializeField] private float collisionRadius = 0.2f;

        private Vector3 pivotVelocity;
        private Vector3 smoothedPivot;
        private int lookFingerId = -1;

        public Transform Target { get => target; set => target = value; }
        public BloodAndGold.UI.TouchLookZone LookZone { get => lookZone; set => lookZone = value; }

        private void OnEnable() { EnhancedTouchSupport.Enable(); }

        private void Start()
        {
            if (target != null)
            {
                yaw = target.eulerAngles.y;
                smoothedPivot = Pivot();
                Apply(smoothedPivot);
            }
            if (lockCursorOnDesktop && !Application.isMobilePlatform) Cursor.lockState = CursorLockMode.Locked;
        }

        private void LateUpdate()
        {
            if (target == null) return;
            ReadLook(Time.unscaledDeltaTime);
            smoothedPivot = Vector3.SmoothDamp(smoothedPivot, Pivot(), ref pivotVelocity, followSmoothTime);
            Apply(smoothedPivot);
        }

        private Vector3 Pivot()
        {
            // Shoulder offset follows the camera yaw, not the character, so it stays over the same shoulder.
            Quaternion yawRot = Quaternion.Euler(0f, yaw, 0f);
            return target.position + Vector3.up * lookOffset.y + yawRot * new Vector3(lookOffset.x, 0f, lookOffset.z);
        }

        private void Apply(Vector3 pivot)
        {
            Quaternion rot = Quaternion.Euler(pitch, yaw, 0f);
            Vector3 back = rot * Vector3.back;
            float dist = distance;
            if (Physics.SphereCast(pivot, collisionRadius, back, out RaycastHit hit, distance, collisionMask, QueryTriggerInteraction.Ignore)
                && !hit.transform.IsChildOf(target))
                dist = Mathf.Max(0.3f, hit.distance);
            transform.SetPositionAndRotation(pivot + back * dist, rot);
        }

        private void ReadLook(float dt)
        {
            Vector2 delta = Vector2.zero;

            // Mouse
            var mouse = Mouse.current;
            if (mouse != null && !Application.isMobilePlatform)
            {
                if (lockCursorOnDesktop)
                {
                    var kb = Keyboard.current;
                    if (kb != null && kb.escapeKey.wasPressedThisFrame) Cursor.lockState = CursorLockMode.None;
                    if (mouse.leftButton.wasPressedThisFrame && !PointerOverUI(-1)) Cursor.lockState = CursorLockMode.Locked;
                    if (Cursor.lockState == CursorLockMode.Locked) delta += mouse.delta.ReadValue() * mouseSensitivity;
                }
                else if (mouse.rightButton.isPressed && (lookZone == null || !lookZone.IsDragging))
                {
                    delta += mouse.delta.ReadValue() * mouseSensitivity;
                }
            }

            // Gamepad right stick
            var pad = Gamepad.current;
            if (pad != null)
            {
                Vector2 s = pad.rightStick.ReadValue();
                if (s.magnitude > 0.15f) delta += s * stickSpeed * dt;
            }

            // Touch drag zone (also takes a mouse drag in the Editor)
            if (lookZone != null && lookZone.isActiveAndEnabled)
            {
                delta += lookZone.ConsumeDelta() * touchSensitivity;
            }
            // Fallback without a zone: a finger that starts on the right half of the screen, not on a UI control
            else foreach (var t in Touch.activeTouches)
            {
                if (t.phase == UnityEngine.InputSystem.TouchPhase.Began && lookFingerId < 0
                    && t.screenPosition.x > Screen.width * 0.5f && !PointerOverUI(t.touchId))
                    lookFingerId = t.touchId;
                if (t.touchId == lookFingerId)
                {
                    if (t.phase == UnityEngine.InputSystem.TouchPhase.Moved) delta += t.delta * touchSensitivity;
                    if (t.phase == UnityEngine.InputSystem.TouchPhase.Ended || t.phase == UnityEngine.InputSystem.TouchPhase.Canceled) lookFingerId = -1;
                }
            }

            yaw += delta.x;
            pitch = Mathf.Clamp(pitch + (invertY ? delta.y : -delta.y), minPitch, maxPitch);
        }

        private static bool PointerOverUI(int pointerId)
        {
            var es = EventSystem.current;
            if (es == null) return false;
            return pointerId < 0 ? es.IsPointerOverGameObject() : es.IsPointerOverGameObject(pointerId);
        }
    }
}
