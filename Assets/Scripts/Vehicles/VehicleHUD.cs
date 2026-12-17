using UnityEngine;
using UnityEngine.UI;
using BloodAndGold.UI;

namespace BloodAndGold.Vehicles
{
    /// <summary>
    /// Driving HUD, built at start under this canvas (GTA mobile layout):
    /// - On foot: a DRIVE button when a car is in reach.
    /// - Driving: steer left / right buttons (bottom left), GAS and BRAKE / REVERSE pedals and a handbrake
    ///   (bottom right), EXIT (top right), speed (bottom centre) and the car's health bar under Jack's.
    ///   The on-foot controls (joystick, jump, strafe, fire, aim, pick up) are hidden while driving.
    /// </summary>
    public class VehicleHUD : MonoBehaviour
    {
        [SerializeField] private Font font;
        [SerializeField] private Sprite buttonSprite;
        [Tooltip("On-foot controls under this canvas to hide while driving.")]
        [SerializeField] private string[] hideWhileDriving = { "JoystickZone", "JumpButton", "StrafeButton", "AttackButton", "SwordButton" };
        [SerializeField] private Color panelColor = new Color(0f, 0f, 0f, 0.45f);
        [SerializeField] private Color pedalColor = new Color(1f, 1f, 1f, 0.4f);

        private PlayerVehicleUser user;
        private PickupHUD pickupHUD;
        private GameObject driveButton, drivingPanel;
        private Text speedText;
        private RectTransform carFill;
        private Image carFillImage;
        private VehicleHealth carHealth;
        private bool[] wasActive;
        private Transform[] hidden;

        private void Start()
        {
            user = FindAnyObjectByType<PlayerVehicleUser>();
            if (user == null) { enabled = false; return; }
            pickupHUD = GetComponent<PickupHUD>();
            if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            hidden = new Transform[hideWhileDriving.Length];
            wasActive = new bool[hideWhileDriving.Length];
            for (int i = 0; i < hideWhileDriving.Length; i++) hidden[i] = transform.Find(hideWhileDriving[i]);

            Build();
            user.Changed += OnChanged;
            OnChanged();
        }

        private void OnDestroy()
        {
            if (user != null) user.Changed -= OnChanged;
            if (carHealth != null) carHealth.Changed -= RefreshCar;
        }

        private void Update()
        {
            if (user.IsDriving) speedText.text = Mathf.RoundToInt(user.Current.SpeedKmh) + " km/h";
        }

        private void OnChanged()
        {
            bool driving = user.IsDriving;
            driveButton.SetActive(!driving && user.Nearby != null);
            if (drivingPanel.activeSelf != driving)
            {
                drivingPanel.SetActive(driving);
                for (int i = 0; i < hidden.Length; i++)
                {
                    if (hidden[i] == null) continue;
                    if (driving) { wasActive[i] = hidden[i].gameObject.activeSelf; hidden[i].gameObject.SetActive(false); }
                    else hidden[i].gameObject.SetActive(wasActive[i]);
                }
                if (pickupHUD != null) pickupHUD.SetDriving(driving);
            }

            var vh = driving ? user.Current.GetComponent<VehicleHealth>() : null;
            if (vh != carHealth)
            {
                if (carHealth != null) carHealth.Changed -= RefreshCar;
                carHealth = vh;
                if (carHealth != null) carHealth.Changed += RefreshCar;
            }
            RefreshCar();
        }

        private void RefreshCar()
        {
            if (carHealth == null) return;
            float pct = carHealth.Max > 0f ? carHealth.Current / carHealth.Max : 0f;
            carFill.anchorMax = new Vector2(pct, 1f);
            carFillImage.color = Color.Lerp(new Color(0.85f, 0.2f, 0.2f), new Color(0.95f, 0.75f, 0.25f), pct);
        }

        // ---------------------------------------------------------------- building

        private void Build()
        {
            var root = NewRect("VehicleHUD", transform, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            root.SetAsLastSibling();

            // DRIVE, above the PICK UP button (bottom right)
            var drive = Button(root, "DriveButton", new Vector2(1f, 0f), new Vector2(-110f, 530f), 150f, new Color(0.3f, 0.6f, 1f, 0.65f), "DRIVE", 24);
            drive.gameObject.AddComponent<Button>().onClick.AddListener(user.RequestEnterOrExit);
            driveButton = drive.gameObject;

            var panel = NewRect("Driving", root, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            drivingPanel = panel.gameObject;

            var left = Button(panel, "SteerLeft", Vector2.zero, new Vector2(150f, 160f), 190f, pedalColor, "\u25C4", 64);
            var right = Button(panel, "SteerRight", Vector2.zero, new Vector2(380f, 160f), 190f, pedalColor, "\u25BA", 64);
            var gas = Button(panel, "Gas", new Vector2(1f, 0f), new Vector2(-140f, 190f), 210f, new Color(0.35f, 0.8f, 0.35f, 0.55f), "GAS", 30);
            var brake = Button(panel, "Brake", new Vector2(1f, 0f), new Vector2(-385f, 150f), 180f, new Color(0.95f, 0.35f, 0.25f, 0.55f), "BRAKE\nREVERSE", 22);
            var hb = Button(panel, "Handbrake", new Vector2(1f, 0f), new Vector2(-150f, 450f), 140f, pedalColor, "HAND\nBRAKE", 20);
            var exit = Button(panel, "Exit", new Vector2(1f, 1f), new Vector2(-110f, -160f), 130f, new Color(0.3f, 0.6f, 1f, 0.65f), "EXIT", 24);
            exit.gameObject.AddComponent<Button>().onClick.AddListener(user.RequestEnterOrExit);
            user.SetTouchControls(gas.GetComponent<TouchButton>(), brake.GetComponent<TouchButton>(),
                                  left.GetComponent<TouchButton>(), right.GetComponent<TouchButton>(), hb.GetComponent<TouchButton>());

            var speed = NewRect("Speed", panel, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 110f), new Vector2(240f, 50f));
            speedText = AddText(speed, 34, TextAnchor.MiddleCenter);
            speedText.gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.6f);

            // Car health, under Jack's health bar
            var bar = NewRect("CarHealth", panel, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(40f, -70f), new Vector2(360f, 14f));
            AddImage(bar, panelColor, false);
            carFill = NewRect("Fill", bar, Vector2.zero, Vector2.one, new Vector2(0f, 0.5f), Vector2.zero, Vector2.zero);
            carFill.offsetMin = new Vector2(2f, 2f); carFill.offsetMax = new Vector2(-2f, -2f);
            carFillImage = AddImage(carFill, Color.yellow, false);
            var label = AddText(NewRect("Label", bar, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(0f, 0.5f), new Vector2(8f, 0f), new Vector2(60f, 20f)), 16, TextAnchor.MiddleLeft);
            label.text = "CAR";

            drivingPanel.SetActive(false);
        }

        private RectTransform Button(RectTransform parent, string name, Vector2 anchor, Vector2 pos, float size, Color color, string text, int fontSize)
        {
            var rt = NewRect(name, parent, anchor, anchor, new Vector2(0.5f, 0.5f), pos, new Vector2(size, size));
            var img = AddImage(rt, color, true);
            img.sprite = buttonSprite;
            rt.gameObject.AddComponent<TouchButton>();
            AddText(NewRect("Label", rt, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero), fontSize, TextAnchor.MiddleCenter).text = text;
            return rt;
        }

        private static RectTransform NewRect(string name, Transform parent, Vector2 aMin, Vector2 aMax, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = parent.gameObject.layer;
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = aMin; rt.anchorMax = aMax; rt.pivot = pivot;
            rt.anchoredPosition = pos; rt.sizeDelta = size;
            return rt;
        }

        private static Image AddImage(RectTransform rt, Color color, bool raycast)
        {
            var img = rt.gameObject.AddComponent<Image>();
            img.color = color;
            img.raycastTarget = raycast;
            return img;
        }

        private Text AddText(RectTransform rt, int size, TextAnchor align)
        {
            var t = rt.gameObject.AddComponent<Text>();
            t.font = font; t.fontSize = size; t.alignment = align;
            t.color = Color.white; t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Overflow; t.verticalOverflow = VerticalWrapMode.Overflow;
            t.fontStyle = FontStyle.Bold;
            return t;
        }
    }
}
