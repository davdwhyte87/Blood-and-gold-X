using UnityEngine;
using UnityEngine.UI;
using BloodAndGold.Combat;
using BloodAndGold.Items;
using BloodAndGold.Player;

namespace BloodAndGold.UI
{
    /// <summary>
    /// Centre-screen crosshair, shown while Jack holds a gun: four ticks and a dot whose gap follows the
    /// weapon's spread, red over a target, a quick kick on each shot, and an X hit marker that flashes on
    /// hits (bigger and red on a kill). Built at start under this canvas.
    /// </summary>
    public class CrosshairHUD : MonoBehaviour
    {
        [SerializeField] private Color normalColor = new Color(1f, 1f, 1f, 0.9f);
        [SerializeField] private Color targetColor = new Color(1f, 0.3f, 0.25f, 1f);
        [SerializeField] private Color hitColor = Color.white;
        [SerializeField] private Color killColor = new Color(1f, 0.25f, 0.2f, 1f);
        [SerializeField] private Color headshotColor = new Color(1f, 0.78f, 0.15f, 1f);
        [SerializeField] private float tickLength = 16f;
        [SerializeField] private float tickWidth = 4f;
        [SerializeField] private float minGap = 8f;
        [SerializeField] private float markerSeconds = 0.25f;

        private WeaponFire weapon;
        private RectTransform root;
        private RectTransform[] ticks = new RectTransform[4];
        private Image[] tickImages = new Image[4];
        private Image dot;
        [SerializeField] private Color blockedColor = new Color(0.55f, 0.55f, 0.55f, 0.8f);
        private RectTransform marker;
        private Image[] markerImages = new Image[2];
        private float markerAt = -10f;
        private bool markerKill;
        private bool markerHead;
        private float kick;
        private CanvasScaler scaler;

        private void Start()
        {
            var jack = FindAnyObjectByType<JackController>();
            if (jack == null) { enabled = false; return; }
            weapon = jack.GetComponent<WeaponFire>();
            scaler = GetComponent<CanvasScaler>();
            Build();
            if (weapon != null)
            {
                weapon.Fired += OnFired;
                weapon.HitConfirmed += OnHit;
            }
        }

        private void OnDestroy()
        {
            if (weapon != null) { weapon.Fired -= OnFired; weapon.HitConfirmed -= OnHit; }
        }

        private void OnFired(ItemDefinition gun) => kick = Mathf.Min(kick + 6f, 14f);

        private void OnHit(IDamageable target, bool killed)
        {
            markerAt = Time.unscaledTime;
            markerKill = killed;
            markerHead = weapon.LastHitHeadshot;
        }

        private void LateUpdate()
        {
            bool armed = weapon != null && weapon.IsArmed;
            if (root.gameObject.activeSelf != armed) root.gameObject.SetActive(armed);
            if (!armed) return;

            kick = Mathf.MoveTowards(kick, 0f, Time.unscaledDeltaTime * 60f);
            var cam = Camera.main;
            float gap = minGap;
            if (cam != null)
            {
                // spread angle -> pixels on a 1080-tall reference screen
                float halfFov = cam.fieldOfView * 0.5f * Mathf.Deg2Rad;
                float refHeight = scaler != null ? scaler.referenceResolution.y : 1080f;
                gap += Mathf.Tan(weapon.CurrentSpread * Mathf.Deg2Rad) / Mathf.Tan(halfFov) * (refHeight * 0.5f);
            }
            gap += kick;

            Vector2[] dirs = { Vector2.up, Vector2.down, Vector2.left, Vector2.right };
            Color c = weapon.AimingAtTarget ? targetColor : normalColor;
            if (weapon.MuzzleBlocked) { c = blockedColor; gap = minGap * 0.6f; } // barrel blocked: ticks pinch in and grey out
            for (int i = 0; i < 4; i++)
            {
                ticks[i].anchoredPosition = dirs[i] * (gap + tickLength * 0.5f);
                tickImages[i].color = c;
            }
            dot.color = c;

            float age = Time.unscaledTime - markerAt;
            bool showMarker = age < markerSeconds;
            marker.gameObject.SetActive(showMarker);
            if (showMarker)
            {
                float t = age / markerSeconds;
                Color mc = markerHead ? headshotColor : markerKill ? killColor : hitColor;
                mc.a = 1f - t;
                foreach (var m in markerImages) m.color = mc;
                marker.localScale = Vector3.one * ((markerKill ? 1.5f : 1f) * (1f + 0.3f * (1f - t)));
            }
        }

        private void Build()
        {
            root = NewRect("Crosshair", transform, new Vector2(16f, 16f));
            root.SetAsLastSibling();
            for (int i = 0; i < 4; i++)
            {
                bool vertical = i < 2;
                ticks[i] = NewRect("Tick" + i, root, vertical ? new Vector2(tickWidth, tickLength) : new Vector2(tickLength, tickWidth));
                tickImages[i] = Add(ticks[i], normalColor);
                ticks[i].gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.5f);
            }
            var d = NewRect("Dot", root, new Vector2(5f, 5f));
            dot = Add(d, normalColor);
            d.gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.5f);

            marker = NewRect("HitMarker", root, new Vector2(34f, 34f));
            for (int i = 0; i < 2; i++)
            {
                var bar = NewRect("Bar" + i, marker, new Vector2(4f, 30f));
                bar.localRotation = Quaternion.Euler(0f, 0f, i == 0 ? 45f : -45f);
                markerImages[i] = Add(bar, hitColor);
            }
            marker.gameObject.SetActive(false);
            root.gameObject.SetActive(false);
        }

        private static RectTransform NewRect(string name, Transform parent, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = parent.gameObject.layer;
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = size;
            return rt;
        }

        private static Image Add(RectTransform rt, Color c)
        {
            var img = rt.gameObject.AddComponent<Image>();
            img.color = c;
            img.raycastTarget = false;
            return img;
        }
    }
}
