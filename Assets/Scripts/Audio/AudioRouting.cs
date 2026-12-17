using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;

namespace BloodAndGold.Audio
{
    /// <summary>Mixer channel for a sound. See Assets/Audio/Resources/MainMixer.mixer.</summary>
    public enum SoundChannel { Music, UI, Weapons, Engine, Tyres, VehicleBody, Footsteps, Pickups, World }

    /// <summary>
    /// Sends AudioSources to their MainMixer group, from one place:
    /// Master (limiter) > Music | UI | SFX > Weapons, Vehicles (Engine, Tyres, Body), Footsteps, Pickups, World.
    /// Every group's volume is exposed as "&lt;Group&gt;Volume" (dB) for settings sliders, e.g. SetVolume("Engine", 0.5f).
    /// </summary>
    public static class AudioRouting
    {
        private static AudioMixer mixer;
        private static readonly Dictionary<SoundChannel, AudioMixerGroup> groups = new Dictionary<SoundChannel, AudioMixerGroup>();

        public static AudioMixer Mixer
        {
            get
            {
                if (mixer == null) mixer = Resources.Load<AudioMixer>("MainMixer");
                return mixer;
            }
        }

        public static AudioMixerGroup Group(SoundChannel channel)
        {
            if (groups.TryGetValue(channel, out var g) && g != null) return g;
            if (Mixer == null) return null;
            var found = Mixer.FindMatchingGroups(PathOf(channel));
            g = found.Length > 0 ? found[0] : null;
            groups[channel] = g;
            return g;
        }

        /// <summary>Route a source to a channel. Safe to call with null.</summary>
        public static void Route(AudioSource source, SoundChannel channel)
        {
            if (source != null) source.outputAudioMixerGroup = Group(channel);
        }

        /// <summary>Set a group's volume from a 0..1 slider value (e.g. "SFX", "Engine", "Music").</summary>
        public static void SetVolume(string group, float linear01)
        {
            if (Mixer != null) Mixer.SetFloat(group + "Volume", linear01 <= 0.0001f ? -80f : Mathf.Log10(linear01) * 20f);
        }

        private static string PathOf(SoundChannel c)
        {
            switch (c)
            {
                case SoundChannel.Music: return "Master/Music";
                case SoundChannel.UI: return "Master/UI";
                case SoundChannel.Weapons: return "Master/SFX/Weapons";
                case SoundChannel.Engine: return "Master/SFX/Vehicles/Engine";
                case SoundChannel.Tyres: return "Master/SFX/Vehicles/Tyres";
                case SoundChannel.VehicleBody: return "Master/SFX/Vehicles/Body";
                case SoundChannel.Footsteps: return "Master/SFX/Footsteps";
                case SoundChannel.Pickups: return "Master/SFX/Pickups";
                default: return "Master/SFX/World";
            }
        }
    }
}
