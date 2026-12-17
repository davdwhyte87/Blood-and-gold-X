using UnityEngine;

namespace BloodAndGold.Audio
{
    /// <summary>
    /// Receives OnFootstep animation events (int: 0 left, 1 right, 2 landing) and plays a random step sound.
    /// Put it on the same object as the Animator. With no clips assigned it stays silent (used on guards).
    /// </summary>
    public class Footsteps : MonoBehaviour
    {
        public AudioClip[] clips;
        [Range(0f, 1f)] public float walkVolume = 0.45f;
        [Range(0f, 1f)] public float runVolume = 0.85f;
        [Range(0f, 1f)] public float landVolume = 1f;
        [Tooltip("Speed (m/s) at which steps reach run volume.")]
        public float runSpeed = 3.1f;
        [Tooltip("Random pitch range.")]
        public Vector2 pitch = new Vector2(0.94f, 1.06f);
        [Tooltip("Ignore events from clips weighted below this in a blend tree.")]
        [Range(0f, 1f)] public float minClipWeight = 0.25f;
        [Tooltip("Shortest time between two steps, seconds (stops double steps from blended clips).")]
        public float minInterval = 0.16f;
        [Tooltip("No foot steps below this speed (m/s).")]
        public float minSpeed = 0.3f;

        private AudioSource source;
        private Transform body;
        private Vector3 lastPos;
        private float speed, lastStep = -1f;
        private int lastClip = -1;

        /// <summary>Raised on every played step: (foot, volume).</summary>
        public event System.Action<int, float> Stepped;

        private void Awake()
        {
            body = transform.root;
            lastPos = body.position;
            if (clips != null && clips.Length > 0)
            {
                source = gameObject.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.spatialBlend = 0f;
                AudioRouting.Route(source, SoundChannel.Footsteps);
            }
        }

        private void Update()
        {
            Vector3 d = body.position - lastPos; d.y = 0f;
            if (Time.deltaTime > 0f) speed = Mathf.Lerp(speed, d.magnitude / Time.deltaTime, 0.3f);
            lastPos = body.position;
        }

        public void OnFootstep(AnimationEvent e)
        {
            if (source == null) return;
            bool land = e.intParameter == 2;
            if (!land && (e.animatorClipInfo.weight < minClipWeight || speed < minSpeed)) return;
            if (Time.time - lastStep < minInterval) return;
            lastStep = Time.time;

            int i = Random.Range(0, clips.Length);
            if (clips.Length > 1 && i == lastClip) i = (i + 1) % clips.Length;
            lastClip = i;
            float vol = land ? landVolume : Mathf.Lerp(walkVolume, runVolume, Mathf.InverseLerp(1.6f, runSpeed, speed));
            source.pitch = Random.Range(pitch.x, pitch.y);
            source.PlayOneShot(clips[i], vol);
            Stepped?.Invoke(e.intParameter, vol);
        }
    }
}
