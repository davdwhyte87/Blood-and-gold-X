using UnityEngine;
using BloodAndGold.Audio;

namespace BloodAndGold.Vehicles
{
    /// <summary>
    /// Car sounds, all 3D on the car. Files are played exactly as they are; only volume and pitch change at playback.
    /// - Engine start: plays when the driver gets in; the engine loops fade in as it settles (the car can't drive until then).
    /// - Engine: a low idle rumble, plus the acceleration sound pitched by an automatic 5-speed gearbox (sound only):
    ///   pitch climbs through each gear and drops at every shift. Below 25% health the acceleration layer switches to
    ///   the broken-engine clip. Silent when nobody drives or the engine is dead.
    /// - Tyres: screech only while drifting (sliding sideways), braking hard or using the handbrake at speed. Never for plain
    ///   acceleration (one of two clips, picked at random).
    /// - Crash: one hit per impact, louder for harder hits, random pitch.
    /// - Doors: when the driver gets in and out.
    /// Loops overlap two players half a clip apart (see LoopVoice), so the files need no seamless loop points.
    /// </summary>
    [RequireComponent(typeof(VehicleController))]
    public class VehicleAudio : MonoBehaviour
    {
        [Header("Engine start")]
        [SerializeField] private AudioClip engineStart;
        [Range(0f, 1f)] [SerializeField] private float startVolume = 1f;

        [Header("Engine")]
        [Tooltip("Steady low rumble: stopped and coasting.")]
        [SerializeField] private AudioClip engineIdle;
        [Tooltip("Acceleration sound, pitched by the gears.")]
        [SerializeField] private AudioClip engineRev;
        [Tooltip("Replaces the acceleration layer when the car is wrecked (below 25% health).")]
        [SerializeField] private AudioClip engineBroken;
        [Range(0f, 1f)] [SerializeField] private float idleVolume = 0.25f;
        [Range(0f, 1f)] [SerializeField] private float revVolume = 1f;
        [Range(0f, 1f)] [SerializeField] private float brokenVolume = 0.5f;

        [Header("Automatic gears (sound only)")]
        [Tooltip("Upshift speeds (km/h). The last gear has no upshift.")]
        [SerializeField] private float[] shiftUpKmh = { 22f, 45f, 70f, 92f };
        [Tooltip("Downshift this many km/h below the upshift speed of the gear below.")]
        [SerializeField] private float downshiftGap = 6f;
        [Tooltip("Speed (km/h) at which top gear reaches full pitch.")]
        [SerializeField] private float topGearFullKmh = 120f;
        [Tooltip("Acceleration pitch at the bottom and top of each gear.")]
        [SerializeField] private float gearLowPitch = 0.8f, gearHighPitch = 1.5f;
        [SerializeField] private float idlePitchLow = 0.95f, idlePitchHigh = 1.2f;
        [Tooltip("Seconds the acceleration sound dips at each shift.")]
        [SerializeField] private float shiftDipSeconds = 0.18f;

        [Header("Tyres")]
        [SerializeField] private AudioClip[] screechClips = new AudioClip[0];
        [Range(0f, 1f)] [SerializeField] private float screechVolume = 0.5f;

        [Header("Crash")]
        [SerializeField] private AudioClip crashClip;
        [Range(0f, 1f)] [SerializeField] private float crashVolume = 1f;
        [SerializeField] private Vector2 crashPitch = new Vector2(0.85f, 1.15f);
        [Tooltip("Impact speed change (m/s) for the quietest hit, and for full volume.")]
        [SerializeField] private float minImpact = 1.5f, fullImpact = 12f;

        [Header("Doors")]
        [SerializeField] private AudioClip doorEnter;
        [SerializeField] private AudioClip doorExit;
        [Range(0f, 1f)] [SerializeField] private float doorVolume = 0.8f;

        [Header("3D")]
        [SerializeField] private float minDistance = 6f;
        [SerializeField] private float maxDistance = 80f;

        private VehicleController car;
        private VehicleHealth health;
        private LoopVoice idle, rev, screech;
        private AudioSource[] hits;
        private AudioSource door;
        private int nextHit;
        private float lastHitTime = -1f;
        private float engineOn, rpm, screechLevel, accel, shiftDip;
        private int gear;
        private AudioSource startSource;

        /// <summary>Current gear for debugging / a future HUD (0 = first).</summary>
        public int Gear => gear;
        private GameObject lastDriver;

        private void Awake()
        {
            car = GetComponent<VehicleController>();
            health = GetComponent<VehicleHealth>();
            idle = new LoopVoice(NewSource("EngineIdleA", SoundChannel.Engine), NewSource("EngineIdleB", SoundChannel.Engine));
            rev = new LoopVoice(NewSource("EngineRevA", SoundChannel.Engine), NewSource("EngineRevB", SoundChannel.Engine));
            screech = new LoopVoice(NewSource("ScreechA", SoundChannel.Tyres), NewSource("ScreechB", SoundChannel.Tyres));
            idle.SetClip(engineIdle);
            rev.SetClip(engineRev);
            hits = new[] { NewSource("Hit1", SoundChannel.VehicleBody), NewSource("Hit2", SoundChannel.VehicleBody), NewSource("Hit3", SoundChannel.VehicleBody) };
            door = NewSource("Door", SoundChannel.VehicleBody);
            startSource = NewSource("EngineStart", SoundChannel.Engine);
        }

        private void OnEnable() { if (health != null) health.Impact += OnImpact; }
        private void OnDisable() { if (health != null) health.Impact -= OnImpact; }

        private void Update()
        {
            float dt = Time.deltaTime;
            float kmh = car.SpeedKmh;

            float speedN = Mathf.Clamp01(kmh / topGearFullKmh);

            // ---- doors and engine start
            if (car.Driver != lastDriver)
            {
                var clip = car.Driver != null ? doorEnter : doorExit;
                if (clip != null)
                {
                    if (car.Doors.Length > 0 && car.Doors[0] != null) door.transform.position = car.Doors[0].position;
                    door.PlayOneShot(clip, doorVolume);
                }
                if (car.Driver != null && car.EngineRunning && engineStart != null)
                {
                    startSource.Stop();
                    startSource.clip = engineStart;
                    startSource.volume = startVolume;
                    startSource.Play();
                    gear = 0; rpm = 0f;
                }
                else if (car.Driver == null) startSource.Stop();
                lastDriver = car.Driver;
            }
            // Once the engine has caught, fade the start sound out under the loops.
            if (startSource.volume > 0f && !car.IsStarting)
                startSource.volume = Mathf.MoveTowards(startSource.volume, 0f, dt / 0.6f * startVolume);

            // ---- engine (loops start once the start sound has settled)
            bool running = car.Driver != null && car.EngineRunning && !car.IsStarting;
            engineOn = Mathf.MoveTowards(engineOn, running ? 1f : 0f, dt * (running ? 1.6f : 1.5f));

            // automatic gearbox (sound only)
            while (gear < shiftUpKmh.Length && kmh > shiftUpKmh[gear]) { gear++; shiftDip = shiftDipSeconds; }
            while (gear > 0 && kmh < shiftUpKmh[gear - 1] - downshiftGap) gear--;
            float low = gear == 0 ? 0f : shiftUpKmh[gear - 1];
            float high = gear < shiftUpKmh.Length ? shiftUpKmh[gear] : Mathf.Max(low + 10f, topGearFullKmh);
            float inGear = Mathf.Clamp01((kmh - low) / (high - low));

            // how hard the engine is pulling: gas forwards, or brake held while reversing
            bool reversing = car.ThrottleInput < -0.05f && car.ForwardSpeed < 0.5f;
            float pull = car.ThrottleInput > 0f ? car.ThrottleInput : reversing ? -car.ThrottleInput : 0f;
            if (car.IsStarting) pull = 0f;
            accel = Mathf.MoveTowards(accel, pull, dt * 4f);

            float target = Mathf.Clamp01(inGear * 0.85f + accel * 0.15f);
            rpm = Mathf.MoveTowards(rpm, target, dt * (target > rpm ? 1.5f : 4f)); // falls fast at a shift
            shiftDip = Mathf.Max(0f, shiftDip - dt);

            bool broken = health != null && health.Status == VehicleHealth.State.Wrecked && engineBroken != null;
            rev.SetClip(broken ? engineBroken : engineRev);

            float revLevel = Mathf.Lerp(0.3f, 1f, accel) * Mathf.Clamp01(kmh / 8f + accel);
            if (shiftDip > 0f) revLevel *= 0.55f;
            rev.Volume = engineOn * (broken ? brokenVolume : revVolume) * Mathf.Clamp01(revLevel + (broken ? 0.4f : 0f));
            rev.Pitch = broken ? Mathf.Lerp(0.95f, 1.25f, rpm) : Mathf.Lerp(gearLowPitch, gearHighPitch, rpm);
            idle.Volume = engineOn * idleVolume * (1f - 0.7f * Mathf.Max(accel, speedN));
            idle.Pitch = Mathf.Lerp(idlePitchLow, idlePitchHigh, Mathf.Max(rpm * 0.5f, speedN));
            idle.Tick();
            rev.Tick();

            // ---- tyres
            float want = 0f;
            if (car.IsGrounded && car.Driver != null)
            {
                float slide = car.SkidAmount * Mathf.Clamp01((kmh - 15f) / 20f); // drifting only, not at parking speeds
                float braking = car.ThrottleInput < -0.1f && car.ForwardSpeed > 0f ? Mathf.Clamp01((kmh - 15f) / 45f) * -car.ThrottleInput * 0.8f : 0f;
                float hand = car.HandbrakeInput ? Mathf.Clamp01((kmh - 10f) / 40f) : 0f;
                want = Mathf.Max(slide, braking, hand);
            }
            screechLevel = Mathf.MoveTowards(screechLevel, want, dt * (want > screechLevel ? 8f : 4f));
            if (!screech.IsPlaying && screechLevel > 0.02f && screechClips.Length > 0)
            {
                screech.SetClip(screechClips[Random.Range(0, screechClips.Length)]);
            }
            screech.Volume = screechLevel * screechVolume;
            screech.Pitch = Mathf.Lerp(0.9f, 1.1f, speedN);
            screech.Tick();
        }

        private void OnImpact(float dv, Vector3 point)
        {
            if (crashClip == null || dv < minImpact || Time.time - lastHitTime < 0.12f) return;
            lastHitTime = Time.time;
            float k = Mathf.Clamp01((dv - minImpact) / (fullImpact - minImpact));
            var src = hits[nextHit];
            nextHit = (nextHit + 1) % hits.Length;
            src.transform.position = point;
            src.pitch = Random.Range(crashPitch.x, crashPitch.y);
            src.PlayOneShot(crashClip, crashVolume * Mathf.Lerp(0.25f, 1f, k));
        }

        private AudioSource NewSource(string name, SoundChannel channel)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var s = go.AddComponent<AudioSource>();
            s.playOnAwake = false;
            s.loop = false;
            s.spatialBlend = 1f;
            s.rolloffMode = AudioRolloffMode.Logarithmic;
            s.minDistance = minDistance;
            s.maxDistance = maxDistance;
            s.dopplerLevel = 0f;
            AudioRouting.Route(s, channel);
            return s;
        }

        /// <summary>
        /// Seamless loop without editing the file: two players loop the whole clip natively, half a clip apart.
        /// Each one's volume follows sin(pi * position), silent at the loop point and full in the middle, so the two
        /// always add up to the same loudness and the seam is never heard. Positions come from the players
        /// themselves, so pauses (app unfocused, phone call) and slow frames cannot break it.
        /// </summary>
        private class LoopVoice
        {
            private readonly AudioSource a, b;
            private AudioClip clip;
            private bool active;

            public float Volume, Pitch = 1f;
            public bool IsPlaying => active;

            public LoopVoice(AudioSource first, AudioSource second) { a = first; b = second; }

            public void SetClip(AudioClip c)
            {
                if (c == clip) return;
                bool was = active;
                Stop();
                clip = c;
                if (was && c != null) Begin();
            }

            public void Tick()
            {
                if (clip == null || Volume <= 0.001f) { Stop(); return; }
                if (!active) Begin();
                float pa = a.timeSamples / (float)clip.samples;
                float ga = Mathf.Sin(pa * Mathf.PI);        // b is half a clip later: its gain is |cos|, ga^2 + gb^2 = 1
                float gb = Mathf.Abs(Mathf.Cos(pa * Mathf.PI));
                a.volume = Volume * ga;
                b.volume = Volume * gb;
                a.pitch = b.pitch = Pitch;
            }

            private void Begin()
            {
                foreach (var s in new[] { a, b })
                {
                    s.Stop();
                    s.clip = clip;
                    s.loop = true;
                    s.volume = 0f;
                    s.pitch = Pitch;
                }
                a.Play();
                b.Play();
                a.timeSamples = 0;
                b.timeSamples = clip.samples / 2;
                active = true;
            }

            public void Stop()
            {
                if (!active) return;
                a.Stop(); b.Stop();
                active = false;
            }
        }
    }
}
