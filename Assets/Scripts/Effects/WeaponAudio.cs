using UnityEngine;
using BloodAndGold.Items;

namespace BloodAndGold.Effects
{
    /// <summary>
    /// Plays a weapon's gunfire recording (ItemDefinition.fireSound) exactly as the file is: no cutting,
    /// no seeking, no pitch or level changes. Firing starts the recording from the beginning and it keeps
    /// playing (looping if you hold longer than the file) for as long as the gun keeps firing. When firing
    /// stops, it fades out over a few hundredths of a second so it doesn't click.
    /// </summary>
    public class GunAudio : MonoBehaviour
    {
        [Tooltip("How long the sound fades out after the last shot, in seconds.")]
        [SerializeField] private float releaseFade = 0.06f;

        private AudioSource src;
        private float lastShot = -10f;
        private float holdFor = 0.15f;
        private float baseVolume = 1f;
        private bool fading;

        public static GunAudio Create(GameObject owner, float spatial, float maxDistance)
        {
            var a = owner.AddComponent<GunAudio>();
            var s = owner.AddComponent<AudioSource>();
            s.playOnAwake = false;
            s.loop = true;
            s.spatialBlend = spatial;
            s.rolloffMode = AudioRolloffMode.Linear;
            s.minDistance = 4f;
            s.maxDistance = maxDistance;
            s.dopplerLevel = 0f;
            s.pitch = 1f;
            s.priority = spatial < 0.5f ? 32 : 96;
            BloodAndGold.Audio.AudioRouting.Route(s, BloodAndGold.Audio.SoundChannel.Weapons);
            a.src = s;
            if (spatial >= 0.5f) a.SetUpDistance(maxDistance);
            return a;
        }

        // ---------------------------------------------------------------- distance (other people's guns)

        private AudioLowPassFilter muffle;
        private AudioEchoFilter echo;
        private static AudioListener listener;

        /// <summary>
        /// Makes a 3D gun sound far away the further it is: a natural fade (loud close up, falling quickly over
        /// the first 20-30 m, then trailing off), the sharp crack muffled into a dull thump, and a faint echo
        /// on distant shots.
        /// </summary>
        private void SetUpDistance(float maxDistance)
        {
            src.rolloffMode = AudioRolloffMode.Custom;
            src.maxDistance = maxDistance;
            float m = Mathf.Max(1f, maxDistance);
            var curve = new AnimationCurve(
                new Keyframe(0f, 1f),
                new Keyframe(4f / m, 1f),
                new Keyframe(12f / m, 0.6f),
                new Keyframe(25f / m, 0.33f),
                new Keyframe(50f / m, 0.15f),
                new Keyframe(80f / m, 0.06f),
                new Keyframe(1f, 0f));
            for (int i = 0; i < curve.length; i++) curve.SmoothTangents(i, 0f);
            src.SetCustomCurve(AudioSourceCurveType.CustomRolloff, curve);

            muffle = gameObject.AddComponent<AudioLowPassFilter>();
            muffle.cutoffFrequency = 22000f;
            muffle.lowpassResonanceQ = 1f;

            echo = gameObject.AddComponent<AudioEchoFilter>();
            echo.delay = 260f;
            echo.decayRatio = 0.3f;
            echo.dryMix = 1f;
            echo.wetMix = 0f;
        }

        private void UpdateDistance()
        {
            if (muffle == null) return;
            if (listener == null || !listener.isActiveAndEnabled) listener = FindAnyObjectByType<AudioListener>();
            if (listener == null) return;
            float d = Vector3.Distance(listener.transform.position, transform.position);
            float t = Mathf.Clamp01((d - 5f) / 75f);                     // 5 m: crisp ... 80 m: very distant
            muffle.cutoffFrequency = 22000f * Mathf.Pow(0.055f, t);      // 22 kHz down to about 1.2 kHz
            echo.wetMix = Mathf.Lerp(0f, 0.35f, Mathf.Clamp01((d - 15f) / 60f));
        }

        /// <summary>Call once per bullet fired. volumeScale lets enemies sit under the player's own gun.</summary>
        public void Shot(ItemDefinition gun, float volumeScale = 1f)
        {
            if (gun == null || gun.fireSound == null || src == null) return;
            lastShot = Time.time;
            // keep the sound going until a little after the next shot would have come
            holdFor = Mathf.Max(0.12f, gun.fireInterval * 1.6f);
            baseVolume = gun.fireVolume * volumeScale;

            if (src.isPlaying && src.clip == gun.fireSound && !fading) return; // still going: leave it alone

            src.Stop();
            src.clip = gun.fireSound;
            src.time = 0f;
            src.volume = baseVolume;
            fading = false;
            UpdateDistance();
            src.Play();
        }

        private void Update()
        {
            if (src == null || !src.isPlaying) return;
            UpdateDistance();
            if (!fading && Time.time - lastShot > holdFor) fading = true;
            if (fading)
            {
                src.volume = Mathf.MoveTowards(src.volume, 0f, baseVolume * Time.deltaTime / Mathf.Max(0.01f, releaseFade));
                if (src.volume <= 0.0001f) { src.Stop(); fading = false; }
            }
        }
    }
}
