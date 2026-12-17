using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace BloodAndGold.UI
{
    /// <summary>
    /// Floating on-screen joystick. Put this on a (transparent) touch zone Image.
    /// The stick appears where the thumb lands, follows the drag and snaps back on release.
    /// Supports multi-touch: only the finger that started the drag controls it.
    /// </summary>
    public class VirtualJoystick : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
    {
        [SerializeField] private RectTransform background;
        [SerializeField] private RectTransform handle;
        [Tooltip("How far (canvas units) the handle can travel from the centre.")]
        [SerializeField] private float radius = 110f;
        [Tooltip("Move the stick to wherever the finger touches inside the zone.")]
        [SerializeField] private bool floating = true;

        [Header("Feedback")]
        [Tooltip("Tilt at which the handle changes colour to show running.")]
        [Range(0.3f, 1f)] [SerializeField] private float runThreshold = 0.75f;
        [SerializeField] private Color idleColor = new Color(1f, 1f, 1f, 0.35f);
        [SerializeField] private Color activeColor = new Color(1f, 1f, 1f, 0.6f);
        [SerializeField] private Color handleWalkColor = new Color(1f, 1f, 1f, 0.9f);
        [SerializeField] private Color handleRunColor = new Color(1f, 0.78f, 0.25f, 0.95f);

        public Vector2 Value { get; private set; }
        public bool IsActive => activePointer != NoPointer;

        private const int NoPointer = int.MinValue;
        private int activePointer = NoPointer;
        private Vector3 restLocalPosition;
        private Image backgroundImage;
        private Image handleImage;

        public void Setup(RectTransform bg, RectTransform knob, float range)
        {
            background = bg;
            handle = knob;
            radius = range;
        }

        private void Awake()
        {
            if (background != null)
            {
                restLocalPosition = background.localPosition;
                backgroundImage = background.GetComponent<Image>();
            }
            if (handle != null) handleImage = handle.GetComponent<Image>();
            ApplyVisuals();
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (IsActive || background == null) return;
            activePointer = eventData.pointerId;

            if (floating && background.parent is RectTransform parent &&
                RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, eventData.position, eventData.pressEventCamera, out Vector2 local))
            {
                background.localPosition = local;
            }
            OnDrag(eventData);
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (eventData.pointerId != activePointer || background == null) return;

            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(background, eventData.position, eventData.pressEventCamera, out Vector2 local))
            {
                Vector2 offset = Vector2.ClampMagnitude(local, radius);
                if (handle != null) handle.anchoredPosition = offset;
                Value = radius > 0f ? offset / radius : Vector2.zero;
            }
            ApplyVisuals();
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (eventData.pointerId != activePointer) return;
            Release();
        }

        private void OnDisable() => Release();

        private void Release()
        {
            activePointer = NoPointer;
            Value = Vector2.zero;
            if (handle != null) handle.anchoredPosition = Vector2.zero;
            if (background != null && floating) background.localPosition = restLocalPosition;
            ApplyVisuals();
        }

        private void ApplyVisuals()
        {
            if (backgroundImage != null) backgroundImage.color = IsActive ? activeColor : idleColor;
            if (handleImage != null) handleImage.color = Value.magnitude >= runThreshold ? handleRunColor : handleWalkColor;
        }
    }
}
