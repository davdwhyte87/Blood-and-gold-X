using UnityEngine;
using UnityEngine.InputSystem;
using BloodAndGold.UI;

namespace BloodAndGold.Controls
{
    /// <summary>
    /// Collects player input from every source (on-screen joystick/buttons on mobile,
    /// keyboard and gamepad in the editor/desktop) and exposes it as simple values.
    /// Runs before the character controller so input is fresh each frame.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public class PlayerInputReader : MonoBehaviour
    {
        [Header("On-screen controls (mobile)")]
        [SerializeField] private VirtualJoystick joystick;
        [SerializeField] private TouchButton jumpButton;
        [SerializeField] private TouchButton attackButton;
        [SerializeField] private TouchButton swordButton;
        [Tooltip("Tap to toggle strafe mode on touch screens.")]
        [SerializeField] private TouchButton strafeButton;
        [Tooltip("PICK UP / OPEN button (set by PickupHUD).")]
        [SerializeField] private TouchButton interactButton;
        [SerializeField] private TouchButton healButton;
        [SerializeField] private TouchButton[] fireButtons = new TouchButton[0];
        [SerializeField] private Color strafeOnColor = new Color(1f, 0.78f, 0.25f, 0.9f);

        [Header("Analog sticks")]
        [Tooltip("Stick tilt (0-1) above which the character runs instead of walks.")]
        [Range(0.3f, 1f)] [SerializeField] private float runThreshold = 0.75f;
        [Range(0f, 0.5f)] [SerializeField] private float deadZone = 0.12f;

        /// <summary>Movement direction, x = right, y = forward. Magnitude 0..1.</summary>
        public Vector2 Move { get; private set; }
        /// <summary>True when the player wants to run (stick pushed far, or Shift held).</summary>
        public bool Run { get; private set; }
        public bool JumpPressed { get; private set; }
        public bool AttackPressed { get; private set; }
        public bool ToggleSwordPressed { get; private set; }
        /// <summary>True while strafing: Left Ctrl / right mouse / left trigger held, or the STRAFE button toggled on.</summary>
        public bool Strafe { get; private set; }
        /// <summary>Aim down the sights: hold right mouse / gamepad LT, or tap the AIM button to toggle.</summary>
        public bool Aim { get; private set; }
        /// <summary>PICK UP / OPEN: on-screen button, F, gamepad B.</summary>
        public bool InteractPressed { get; private set; }
        /// <summary>Use a health kit: HEAL button, H, gamepad d-pad up.</summary>
        public bool HealPressed { get; private set; }
        /// <summary>Swap between the two weapons: X, gamepad right shoulder.</summary>
        public bool SwitchWeaponPressed { get; private set; }
        /// <summary>Weapon slot chosen this frame with keys 1 / 2 (0 or 1), else -1.</summary>
        public int SelectSlot { get; private set; } = -1;
        /// <summary>Fire held: FIRE buttons, left mouse (not over the HUD), gamepad right trigger.</summary>
        public bool FireHeld { get; private set; }
        /// <summary>Fire pressed this frame (for one-shot-per-press guns).</summary>
        public bool FirePressed { get; private set; }
        /// <summary>Reload: R, gamepad left shoulder (or tap the active weapon slot).</summary>
        public bool ReloadPressed { get; private set; }
        private bool fireWasHeld;
        private bool reloadRequested;

        private InputAction keyboardMove;
        private InputAction gamepadMove;
        private InputAction sprint;
        private InputAction jump;
        private InputAction attack;
        private InputAction toggleSword;
        private InputAction strafeHold, aimHold;
        private TouchButton aimButton;
        private bool aimToggled;
        private InputAction interact, heal, switchWeapon, slot1, slot2, fireAction, reloadAction;
        private bool strafeToggled;
        private UnityEngine.UI.Image strafeImage;
        private Color strafeOffColor;

        public void SetOnScreenControls(VirtualJoystick stick, TouchButton jumpBtn, TouchButton attackBtn, TouchButton swordBtn)
        {
            joystick = stick;
            jumpButton = jumpBtn;
            attackButton = attackBtn;
            swordButton = swordBtn;
        }

        private void Awake()
        {
            keyboardMove = new InputAction("KeyboardMove", InputActionType.Value);
            keyboardMove.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/w").With("Down", "<Keyboard>/s")
                .With("Left", "<Keyboard>/a").With("Right", "<Keyboard>/d");
            keyboardMove.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/upArrow").With("Down", "<Keyboard>/downArrow")
                .With("Left", "<Keyboard>/leftArrow").With("Right", "<Keyboard>/rightArrow");

            gamepadMove = new InputAction("GamepadMove", InputActionType.Value, "<Gamepad>/leftStick");

            sprint = new InputAction("Sprint", InputActionType.Button);
            sprint.AddBinding("<Keyboard>/leftShift");
            sprint.AddBinding("<Gamepad>/leftStickPress");

            jump = new InputAction("Jump", InputActionType.Button);
            jump.AddBinding("<Keyboard>/space");
            jump.AddBinding("<Gamepad>/buttonSouth");

            attack = new InputAction("Attack", InputActionType.Button);
            attack.AddBinding("<Gamepad>/buttonWest");

            toggleSword = new InputAction("ToggleSword", InputActionType.Button);
            toggleSword.AddBinding("<Keyboard>/q");
            toggleSword.AddBinding("<Gamepad>/buttonNorth");

            strafeHold = new InputAction("Strafe", InputActionType.Button);
            strafeHold.AddBinding("<Keyboard>/leftCtrl");
            aimHold = new InputAction("Aim", InputActionType.Button);
            aimHold.AddBinding("<Mouse>/rightButton");
            aimHold.AddBinding("<Gamepad>/leftTrigger");
            CacheStrafeButton();

            interact = new InputAction("Interact", InputActionType.Button);
            interact.AddBinding("<Keyboard>/e");
            interact.AddBinding("<Gamepad>/buttonEast");
            heal = new InputAction("Heal", InputActionType.Button);
            heal.AddBinding("<Keyboard>/h");
            heal.AddBinding("<Gamepad>/dpad/up");
            switchWeapon = new InputAction("SwitchWeapon", InputActionType.Button);
            switchWeapon.AddBinding("<Keyboard>/x");
            switchWeapon.AddBinding("<Gamepad>/rightShoulder");
            slot1 = new InputAction("Slot1", InputActionType.Button, "<Keyboard>/1");
            slot2 = new InputAction("Slot2", InputActionType.Button, "<Keyboard>/2");
            fireAction = new InputAction("Fire", InputActionType.Button, "<Gamepad>/rightTrigger");
            fireAction.AddBinding("<Keyboard>/f");
            reloadAction = new InputAction("Reload", InputActionType.Button);
            reloadAction.AddBinding("<Keyboard>/r");
            reloadAction.AddBinding("<Gamepad>/leftShoulder");
        }

        public void SetFireButtons(params TouchButton[] buttons) => fireButtons = buttons ?? new TouchButton[0];

        public void SetAimButton(TouchButton button) => aimButton = button;

        /// <summary>Turns a tapped-on aim off (e.g. when the gun is put away or Jack dies).</summary>
        public void CancelAimToggle() => aimToggled = false;

        /// <summary>Marks this frame's interact press as used (e.g. by getting into a car) so nothing else acts on it.</summary>
        public void ConsumeInteract() => InteractPressed = false;

        /// <summary>Ask for a reload from UI (e.g. tapping the active weapon slot).</summary>
        public void RequestReload() => reloadRequested = true;

        public void SetPickupButtons(TouchButton interactBtn, TouchButton healBtn)
        {
            interactButton = interactBtn;
            healButton = healBtn;
        }

        public void SetStrafeButton(TouchButton button)
        {
            strafeButton = button;
            CacheStrafeButton();
        }

        private void CacheStrafeButton()
        {
            strafeImage = strafeButton != null ? strafeButton.GetComponent<UnityEngine.UI.Image>() : null;
            if (strafeImage != null) strafeOffColor = strafeImage.color;
        }

        private void OnEnable()
        {
            keyboardMove.Enable(); gamepadMove.Enable(); sprint.Enable();
            jump.Enable(); attack.Enable(); toggleSword.Enable(); strafeHold.Enable(); aimHold.Enable(); interact.Enable(); heal.Enable(); switchWeapon.Enable(); slot1.Enable(); slot2.Enable(); fireAction.Enable(); reloadAction.Enable();
        }

        private void OnDisable()
        {
            keyboardMove.Disable(); gamepadMove.Disable(); sprint.Disable();
            jump.Disable(); attack.Disable(); toggleSword.Disable(); strafeHold.Disable(); aimHold.Disable(); interact.Disable(); heal.Disable(); switchWeapon.Disable(); slot1.Disable(); slot2.Disable(); fireAction.Disable(); reloadAction.Disable();
            Move = Vector2.zero;
            Run = false;
            Strafe = false;
        }

        private void OnDestroy()
        {
            keyboardMove?.Dispose(); gamepadMove?.Dispose(); sprint?.Dispose();
            jump?.Dispose(); attack?.Dispose(); toggleSword?.Dispose(); strafeHold?.Dispose(); aimHold?.Dispose(); interact?.Dispose(); heal?.Dispose(); switchWeapon?.Dispose(); slot1?.Dispose(); slot2?.Dispose(); fireAction?.Dispose(); reloadAction?.Dispose();
        }

        private void Update()
        {
            bool sprintHeld = sprint.IsPressed();

            // Priority: on-screen joystick > gamepad stick > keyboard.
            Vector2 stick = joystick != null ? joystick.Value : Vector2.zero;
            Vector2 pad = gamepadMove.ReadValue<Vector2>();
            Vector2 keys = keyboardMove.ReadValue<Vector2>();

            if (stick.magnitude > deadZone)
            {
                Move = Vector2.ClampMagnitude(stick, 1f);
                Run = Move.magnitude >= runThreshold || sprintHeld;
            }
            else if (pad.magnitude > deadZone)
            {
                Move = Vector2.ClampMagnitude(pad, 1f);
                Run = Move.magnitude >= runThreshold || sprintHeld;
            }
            else if (keys.sqrMagnitude > 0.01f)
            {
                Move = Vector2.ClampMagnitude(keys, 1f);
                Run = sprintHeld; // keyboard walks by default, Shift to run
            }
            else
            {
                Move = Vector2.zero;
                Run = false;
            }

            JumpPressed = jump.WasPressedThisFrame() | Consume(jumpButton);
            AttackPressed = attack.WasPressedThisFrame() | Consume(attackButton);
            ToggleSwordPressed = toggleSword.WasPressedThisFrame() | Consume(swordButton);

            if (Consume(strafeButton))
            {
                strafeToggled = !strafeToggled;
                if (strafeImage != null) strafeImage.color = strafeToggled ? strafeOnColor : strafeOffColor;
            }
            Strafe = strafeToggled || strafeHold.IsPressed();

            if (Consume(aimButton)) aimToggled = !aimToggled;
            Aim = aimToggled || aimHold.IsPressed();

            InteractPressed = interact.WasPressedThisFrame() | Consume(interactButton);
            HealPressed = heal.WasPressedThisFrame() | Consume(healButton);
            SwitchWeaponPressed = switchWeapon.WasPressedThisFrame();
            SelectSlot = slot1.WasPressedThisFrame() ? 0 : slot2.WasPressedThisFrame() ? 1 : -1;

            bool fire = fireAction.IsPressed();
            foreach (var b in fireButtons) if (b != null && b.isActiveAndEnabled && b.IsHeld) { fire = true; b.ConsumePress(); }
            var mouse = Mouse.current;
            if (mouse != null && !Application.isMobilePlatform && mouse.leftButton.isPressed)
            {
                var es = UnityEngine.EventSystems.EventSystem.current;
                if (es == null || !es.IsPointerOverGameObject() || Cursor.lockState == CursorLockMode.Locked) fire = true;
            }
            FirePressed = fire && !fireWasHeld;
            FireHeld = fire;
            fireWasHeld = fire;
            ReloadPressed = reloadAction.WasPressedThisFrame() || reloadRequested;
            reloadRequested = false;
        }

        private static bool Consume(TouchButton button) => button != null && button.ConsumePress();

    }
}
