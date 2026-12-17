using UnityEngine;

namespace BloodAndGold.Items
{
    /// <summary>
    /// One loop that bobs and spins every pickup (no per-item Update), skips far-away ones,
    /// and flies magnet pickups (gold) to the player. Created automatically.
    /// </summary>
    public class PickupAnimator : MonoBehaviour
    {
        [SerializeField] private float bobHeight = 0.12f;
        [SerializeField] private float bobSpeed = 2.2f;
        [SerializeField] private float spinSpeed = 90f;
        [SerializeField] private float cullDistance = 25f;
        [SerializeField] private float magnetSpeed = 9f;
        [SerializeField] private float collectDistance = 0.6f;

        private static PickupAnimator instance;

        public static void Ensure()
        {
            if (instance != null) return;
            instance = new GameObject("PickupAnimator").AddComponent<PickupAnimator>();
        }

        private void OnDestroy() { if (instance == this) instance = null; }

        private void Update()
        {
            float t = Time.time, dt = Time.deltaTime;
            var cam = Camera.main;
            Vector3 camPos = cam != null ? cam.transform.position : Vector3.zero;
            float cull2 = cullDistance * cullDistance;
            var list = PickupPool.Active;

            for (int i = list.Count - 1; i >= 0; i--)
            {
                var p = list[i];
                if (p == null) { list.RemoveAt(i); continue; }

                var collector = p.MagnetCollector;
                if (collector != null)
                {
                    Vector3 target = collector.transform.position;
                    Vector3 pos = Vector3.MoveTowards(p.transform.position, target, magnetSpeed * dt);
                    p.transform.position = pos;
                    if ((pos - target).sqrMagnitude <= collectDistance * collectDistance)
                    {
                        if (!collector.TryCollect(p, false)) p.MagnetCollector = null;
                    }
                    continue;
                }

                if (cam != null && (p.transform.position - camPos).sqrMagnitude > cull2) continue;
                if (p.Visual == null) continue;
                p.Visual.localPosition = Vector3.up * (WorldPickup.HoverHeight + Mathf.Sin(t * bobSpeed + p.Phase) * bobHeight);
                p.Visual.Rotate(0f, spinSpeed * dt, 0f, Space.World);
            }
        }
    }
}
