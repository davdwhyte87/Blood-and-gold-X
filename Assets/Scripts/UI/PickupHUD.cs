using UnityEngine;
using UnityEngine.UI;
using BloodAndGold.Controls;
using BloodAndGold.Items;
using BloodAndGold.Player;

namespace BloodAndGold.UI
{
    /// <summary>
    /// Pickup HUD, built at start under this canvas: health bar and HEAL button (top left), gold counter
    /// (top right), toasts (top centre), weapon slots (bottom centre, tap to switch) and the contextual
    /// PICK UP button above JUMP. Updates only when the inventory, health or target changes.
    /// </summary>
    public class PickupHUD : MonoBehaviour
    {
        [SerializeField] private Font font;
        [Tooltip("Round sprite for the PICK UP and HEAL buttons (same as JUMP).")]
        [SerializeField] private Sprite buttonSprite;
        [SerializeField] private Color panelColor = new Color(0f, 0f, 0f, 0.45f);
        [SerializeField] private Color accent = new Color(1f, 0.78f, 0.25f, 1f);
        [SerializeField] private float toastSeconds = 2f;

        private Inventory inventory;
        private PlayerHealth health;
        private PickupCollector collector;

        private RectTransform healthFill;
        private Image healthFillImage;
        private Text healthText;
        private Text goldText;
        private RectTransform goldIcon;
        private float goldPulse;
        private readonly Text[] toasts = new Text[3];
        private readonly float[] toastTime = new float[3];
        private readonly Image[] slotImages = new Image[Inventory.SlotCount];
        private readonly Text[] slotTexts = new Text[Inventory.SlotCount];
        private GameObject pickupButton;
        private Text pickupLabel;
        private Text healLabel;
        private GameObject fireRight, fireLeft, aimButton;
        private Image aimImage;
        private WeaponAim aim;
        private Image damageFlash;
        private float damageAlpha;
        private float lastHealth = -1f;
        private PlayerInputReader reader;
        private bool driving;
        private IInteractable lastTarget;

        /// <summary>While driving, hide FIRE, AIM and PICK UP (VehicleHUD shows the car controls).</summary>
        public void SetDriving(bool value)
        {
            driving = value;
            OnTargetChanged(lastTarget);
            Refresh();
        }

        private void Start()
        {
            var jack = FindAnyObjectByType<JackController>();
            if (jack == null) { enabled = false; return; }
            inventory = jack.GetComponent<Inventory>();
            health = jack.GetComponent<PlayerHealth>();
            collector = jack.GetComponent<PickupCollector>();
            aim = jack.GetComponent<WeaponAim>();
            if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            Build();

            reader = jack.GetComponent<PlayerInputReader>();
            if (reader != null)
            {
                reader.SetPickupButtons(pickupButton.GetComponent<TouchButton>(), healLabel.transform.parent.GetComponent<TouchButton>());
                reader.SetFireButtons(fireRight.GetComponent<TouchButton>(), fireLeft.GetComponent<TouchButton>());
                reader.SetAimButton(aimButton.GetComponent<TouchButton>());
            }

            if (inventory != null)
            {
                inventory.Changed += Refresh;
                inventory.PickedUp += OnPickedUp;
                inventory.Message += ShowToast;
            }
            if (health != null) health.Changed += Refresh;
            if (collector != null) collector.TargetChanged += OnTargetChanged;
            OnTargetChanged(null);
            Refresh();
        }

        private void OnDestroy()
        {
            if (inventory != null) { inventory.Changed -= Refresh; inventory.PickedUp -= OnPickedUp; inventory.Message -= ShowToast; }
            if (health != null) health.Changed -= Refresh;
            if (collector != null) collector.TargetChanged -= OnTargetChanged;
        }

        private void Update()
        {
            for (int i = 0; i < toasts.Length; i++)
            {
                if (toasts[i] == null || !toasts[i].enabled) continue;
                float age = Time.unscaledTime - toastTime[i];
                if (age > toastSeconds) { toasts[i].enabled = false; continue; }
                var c = toasts[i].color;
                c.a = Mathf.Clamp01((toastSeconds - age) / 0.4f);
                toasts[i].color = c;
            }
            if (aimImage != null && aim != null)
                aimImage.color = aim.IsAiming ? new Color(1f, 0.78f, 0.25f, 0.85f) : new Color(0.15f, 0.15f, 0.18f, 0.55f);
            if (damageFlash != null)
            {
                damageAlpha = Mathf.Max(0f, damageAlpha - Time.unscaledDeltaTime * 1.6f);
                damageFlash.color = new Color(0.9f, 0.05f, 0.05f, damageAlpha);
                damageFlash.enabled = damageAlpha > 0.001f;
            }
            if (goldPulse > 0f)
            {
                goldPulse = Mathf.Max(0f, goldPulse - Time.unscaledDeltaTime * 3f);
                goldIcon.localScale = Vector3.one * (1f + goldPulse * 0.35f);
            }
        }

        // ---------------------------------------------------------------- events

        private void Refresh()
        {
            if (health != null)
            {
                float pct = health.Max > 0f ? health.Current / health.Max : 0f;
                healthFill.anchorMax = new Vector2(pct, 1f);
                healthFillImage.color = Color.Lerp(new Color(0.85f, 0.2f, 0.2f), new Color(0.35f, 0.8f, 0.35f), pct);
                healthText.text = Mathf.CeilToInt(health.Current).ToString();
                if (lastHealth >= 0f && health.Current < lastHealth - 0.01f)
                    damageAlpha = Mathf.Min(0.45f, damageAlpha + 0.12f + (lastHealth - health.Current) * 0.01f);
                lastHealth = health.Current;
            }
            if (inventory == null) return;

            goldText.text = inventory.Gold.ToString("N0");
            bool armed = inventory.ActiveWeapon != null && !driving;
            if (fireRight.activeSelf != armed) { fireRight.SetActive(armed); fireLeft.SetActive(armed); }
            bool canAim = aim != null && aim.CanAim && !driving;
            if (aimButton.activeSelf != canAim) aimButton.SetActive(canAim);
            healLabel.text = "HEAL\n" + inventory.HealthKits + "/" + inventory.HealthKitMax;

            for (int i = 0; i < Inventory.SlotCount; i++)
            {
                var s = inventory.Slots[i];
                bool active = i == inventory.ActiveSlot && !s.IsEmpty;
                slotImages[i].color = active ? new Color(accent.r, accent.g, accent.b, 0.55f) : panelColor;
                slotTexts[i].text = s.IsEmpty
                    ? (i + 1) + "  Empty"
                    : (i + 1) + "  " + s.weapon.displayName + "\n" + s.loaded + " | " + inventory.Ammo(s.weapon.ammoType);
            }
        }

        private void OnPickedUp(ItemDefinition item, int amount)
        {
            switch (item.type)
            {
                case ItemType.Gold: ShowToast("+" + amount + " gold"); goldPulse = 1f; break;
                case ItemType.Weapon: ShowToast("Picked up " + item.displayName); break;
                default: ShowToast("+" + amount + " " + item.displayName); break;
            }
        }

        private void OnTargetChanged(IInteractable target)
        {
            lastTarget = target;
            bool show = target != null && !driving;
            pickupButton.SetActive(show);
            if (show)
                pickupLabel.text = target is WorldPickup ? "PICK UP\n" + target.InteractLabel : "OPEN\n" + target.InteractLabel.Replace("Open ", "");
        }

        private void ShowToast(string text)
        {
            // Newest on top: shift older ones down.
            for (int i = toasts.Length - 1; i > 0; i--)
            {
                toasts[i].text = toasts[i - 1].text;
                toasts[i].enabled = toasts[i - 1].enabled;
                toasts[i].color = toasts[i - 1].color;
                toastTime[i] = toastTime[i - 1];
            }
            toasts[0].text = text;
            toasts[0].enabled = true;
            toasts[0].color = Color.white;
            toastTime[0] = Time.unscaledTime;
        }

        // ---------------------------------------------------------------- building

        private void Build()
        {
            var root = NewRect("PickupHUD", transform, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            root.SetAsLastSibling();

            // red screen flash when Jack takes damage (behind the rest of the HUD, ignores touches)
            var df = NewRect("DamageFlash", root, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            damageFlash = df.gameObject.AddComponent<Image>();
            damageFlash.raycastTarget = false;
            damageFlash.color = new Color(0.9f, 0.05f, 0.05f, 0f);
            damageFlash.enabled = false;

            // Health bar, top left
            var hb = NewRect("HealthBar", root, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(40f, -36f), new Vector2(360f, 28f));
            AddImage(hb, panelColor, false);
            healthFill = NewRect("Fill", hb, Vector2.zero, Vector2.one, new Vector2(0f, 0.5f), Vector2.zero, Vector2.zero);
            healthFill.offsetMin = new Vector2(3f, 3f); healthFill.offsetMax = new Vector2(-3f, -3f);
            healthFillImage = AddImage(healthFill, Color.green, false);
            healthText = AddText(NewRect("Value", hb, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero), 20, TextAnchor.MiddleCenter);

            // HEAL button under the health bar
            var heal = NewRect("HealButton", root, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0.5f, 0.5f), new Vector2(110f, -150f), new Vector2(130f, 130f));
            var healImg = AddImage(heal, new Color(1f, 1f, 1f, 0.45f), true); healImg.sprite = buttonSprite;
            heal.gameObject.AddComponent<TouchButton>();
            healLabel = AddText(NewRect("Label", heal, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero), 22, TextAnchor.MiddleCenter);

            // Gold counter, top right
            var gold = NewRect("Gold", root, Vector2.one, Vector2.one, Vector2.one, new Vector2(-40f, -36f), new Vector2(220f, 44f));
            AddImage(gold, panelColor, false);
            goldIcon = NewRect("Coin", gold, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(26f, 0f), new Vector2(24f, 24f));
            AddImage(goldIcon, accent, false);
            goldText = AddText(NewRect("Value", gold, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero), 26, TextAnchor.MiddleRight);
            goldText.rectTransform.offsetMax = new Vector2(-14f, 0f);

            // Toasts, top centre
            for (int i = 0; i < toasts.Length; i++)
            {
                var t = NewRect("Toast" + i, root, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -40f - i * 40f), new Vector2(700f, 38f));
                toasts[i] = AddText(t, 26, TextAnchor.MiddleCenter);
                toasts[i].gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.6f);
                toasts[i].enabled = false;
            }

            // Weapon slots, bottom centre
            for (int i = 0; i < Inventory.SlotCount; i++)
            {
                int index = i;
                var s = NewRect("WeaponSlot" + (i + 1), root, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(i == 0 ? -125f : 125f, 24f), new Vector2(230f, 72f));
                slotImages[i] = AddImage(s, panelColor, true);
                var b = s.gameObject.AddComponent<Button>();
                b.transition = Selectable.Transition.None;
                b.onClick.AddListener(() =>
                {
                    if (index == inventory.ActiveSlot && reader != null) reader.RequestReload(); // tap the active gun to reload
                    else inventory.SelectSlot(index);
                });
                slotTexts[i] = AddText(NewRect("Label", s, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero), 22, TextAnchor.MiddleCenter);
            }

            // PICK UP button, above JUMP (bottom right)
            var pick = NewRect("PickUpButton", root, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0.5f), new Vector2(-110f, 330f), new Vector2(170f, 170f));
            var pickImg = AddImage(pick, new Color(accent.r, accent.g, accent.b, 0.6f), true); pickImg.sprite = buttonSprite;
            pick.gameObject.AddComponent<TouchButton>();
            pickupLabel = AddText(NewRect("Label", pick, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero), 22, TextAnchor.MiddleCenter);
            pickupButton = pick.gameObject;

            // FIRE buttons: big one on the right (left of JUMP), small one top left for a second finger (PUBG style)
            fireRight = MakeFire(root, "FireButton", new Vector2(1f, 0f), new Vector2(-330f, 300f), 170f);
            fireLeft = MakeFire(root, "FireButtonLeft", new Vector2(0f, 1f), new Vector2(300f, -300f), 130f);

            // AIM (scope) button: tap to aim down the sights, tap again to stop. Above-right of FIRE.
            var aimRt = NewRect("AimButton", root, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0.5f), new Vector2(-130f, 345f), new Vector2(125f, 125f));
            aimImage = AddImage(aimRt, new Color(0.15f, 0.15f, 0.18f, 0.55f), true); aimImage.sprite = buttonSprite;
            aimRt.gameObject.AddComponent<TouchButton>();
            AddText(NewRect("Label", aimRt, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero), 22, TextAnchor.MiddleCenter).text = "AIM";
            aimButton = aimRt.gameObject;
            aimButton.SetActive(false);
        }

        private GameObject MakeFire(RectTransform root, string name, Vector2 anchor, Vector2 pos, float size)
        {
            var rt = NewRect(name, root, anchor, anchor, new Vector2(0.5f, 0.5f), pos, new Vector2(size, size));
            var img = AddImage(rt, new Color(0.95f, 0.35f, 0.25f, 0.6f), true); img.sprite = buttonSprite;
            rt.gameObject.AddComponent<TouchButton>();
            AddText(NewRect("Label", rt, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero), size > 150f ? 26 : 22, TextAnchor.MiddleCenter).text = "FIRE";
            rt.gameObject.SetActive(false);
            return rt.gameObject;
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
