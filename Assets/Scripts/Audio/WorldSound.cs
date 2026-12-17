using UnityEngine;

namespace BloodAndGold.Effects
{
    /// <summary>
    /// One-off 3D sounds in the world (e.g. an enemy being eliminated). Plays the clip as it is, from a
    /// position, and fades and muffles it with distance the same way as distant gunfire. Cleans itself up.
    /// </summary>
    public static class WorldSound
    {
        private static AnimationCurve rolloff;
        private static AudioListener listener;

        public static AudioSource Play(AudioClip clip, Vector3 position, float volume, float maxDistance = 120f, float startAt = 0f,
            BloodAndGold.Audio.SoundChannel channel = BloodAndGold.Audio.SoundChannel.World)
        {
            if (clip == null) return null;
            var go = new GameObject("Sound: " + clip.name);
            go.transform.position = position;
            var src = go.AddComponent<AudioSource>();
            src.clip = clip;
            src.volume = volume;
            src.spatialBlend = 1f;
            src.dopplerLevel = 0f;
            src.rolloffMode = AudioRolloffMode.Custom;
            src.maxDistance = maxDistance;
            src.SetCustomCurve(AudioSourceCurveType.CustomRolloff, Rolloff(maxDistance));
            src.priority = 64;
            BloodAndGold.Audio.AudioRouting.Route(src, channel);

            if (listener == null || !listener.isActiveAndEnabled) listener = Object.FindAnyObjectByType<AudioListener>();
            if (listener != null)
            {
                float d = Vector3.Distance(listener.transform.position, position);
                float t = Mathf.Clamp01((d - 5f) / 75f);
                if (t > 0.01f)
                {
                    var muffle = go.AddComponent<AudioLowPassFilter>();
                    muffle.cutoffFrequency = 22000f * Mathf.Pow(0.055f, t);
                }
            }
            src.time = Mathf.Clamp(startAt, 0f, clip.length - 0.01f);
            src.Play();
            Object.Destroy(go, clip.length - src.time + 0.1f);
            return src;
        }

        public static AudioClip Pick(AudioClip[] clips, ref int last)
        {
            if (clips == null || clips.Length == 0) return null;
            int i = Random.Range(0, clips.Length);
            if (clips.Length > 1 && i == last) i = (i + 1) % clips.Length; // no same clip twice in a row
            last = i;
            return clips[i];
        }

        private static AnimationCurve Rolloff(float maxDistance)
        {
            if (rolloff != null) return rolloff;
            float m = Mathf.Max(1f, maxDistance);
            rolloff = new AnimationCurve(
                new Keyframe(0f, 1f), new Keyframe(4f / m, 1f), new Keyframe(12f / m, 0.6f),
                new Keyframe(25f / m, 0.33f), new Keyframe(50f / m, 0.15f), new Keyframe(80f / m, 0.06f), new Keyframe(1f, 0f));
            for (int i = 0; i < rolloff.length; i++) rolloff.SmoothTangents(i, 0f);
            return rolloff;
        }
    }
}
