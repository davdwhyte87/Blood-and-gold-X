using UnityEngine;
using UnityEngine.EventSystems;

namespace BloodAndGold.UI
{
    /// <summary>
    /// Invisible drag area for looking around (right side of the screen on mobile).
    /// Put it on a transparent Image that sits behind the action buttons, so a tap on a button
    /// never turns the camera. Only the finger that started the drag is followed, so you can
    /// move with the joystick and look at the same time. Works with the mouse in the Editor too.
    /// </summary>
    public class TouchLookZone : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
    {
        private const int NoPointer = int.MinValue;
        private int activePointer = NoPointer;
        private Vector2 pendingDelta;

        /// <summary>True while a finger is dragging in the zone.</summary>
        public bool IsDragging => activePointer != NoPointer;

        /// <summary>
        /// Drag since the last call, scaled so the same swipe turns the camera the same amount on
        /// any screen: units are "pixels on a 1080-pixel-tall screen".
        /// </summary>
        public Vector2 ConsumeDelta()
        {
            Vector2 d = pendingDelta;
            pendingDelta = Vector2.zero;
            return d * (1080f / Mathf.Max(1, Screen.height));
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (IsDragging) return;
            activePointer = eventData.pointerId;
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (eventData.pointerId != activePointer) return;
            pendingDelta += eventData.delta;
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (eventData.pointerId != activePointer) return;
            activePointer = NoPointer;
        }

        private void OnDisable()
        {
            activePointer = NoPointer;
            pendingDelta = Vector2.zero;
        }
    }
}
