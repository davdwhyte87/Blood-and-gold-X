using UnityEngine;
using UnityEngine.EventSystems;

namespace BloodAndGold.UI
{
    /// <summary>
    /// Simple on-screen action button. Reacts on finger down (not release) so
    /// actions like jump feel instant. Read it with ConsumePress() or IsHeld.
    /// </summary>
    public class TouchButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        [SerializeField] private float pressedScale = 0.9f;

        public bool IsHeld { get; private set; }
        private bool pressLatched;

        /// <summary>Returns true once per tap.</summary>
        public bool ConsumePress()
        {
            bool pressed = pressLatched;
            pressLatched = false;
            return pressed;
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            IsHeld = true;
            pressLatched = true;
            transform.localScale = Vector3.one * pressedScale;
        }

        public void OnPointerUp(PointerEventData eventData) => Release();
        public void OnPointerExit(PointerEventData eventData) { if (IsHeld) Release(); }
        private void OnDisable() { Release(); pressLatched = false; }

        private void Release()
        {
            IsHeld = false;
            transform.localScale = Vector3.one;
        }
    }
}
