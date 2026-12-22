using UnityEngine;
using TiffinRush.Core;

namespace TiffinRush.Vehicle
{
    /// <summary>
    /// Placeholder engine and horn sounds generated in code, so the prototype has
    /// audio feedback before real sound assets are bought or recorded.
    /// </summary>
    [RequireComponent(typeof(ScooterController))]
    public class ScooterAudio : MonoBehaviour
    {
        public float idlePitch = 0.7f;
        public float maxPitch = 2.0f;
        [Range(0f, 1f)] public float engineVolume = 0.25f;
        [Range(0f, 1f)] public float hornVolume = 0.5f;

        ScooterController scooter;
        AudioSource engine;
        AudioSource horn;
        AudioSource boom;
        float dyingFrom = -1f, dyingUntil = -1f;

        /// <summary>True while the engine is dying: a rough, stuttering, pitch-jumping last gasp.</summary>
        public bool Dying => Time.time < dyingUntil;

        /// <summary>Electric scooter: a quiet high whine instead of the engine.</summary>
        [HideInInspector] public bool electric;

        void Awake()
        {
            scooter = GetComponent<ScooterController>();

            engine = gameObject.AddComponent<AudioSource>();
            engine.clip = MakeEngineClip();
            engine.loop = true;
            engine.playOnAwake = false;
            engine.spatialBlend = 0f;
            engine.volume = engineVolume;

            horn = gameObject.AddComponent<AudioSource>();
            horn.clip = MakeHornClip();
            horn.playOnAwake = false;
            horn.spatialBlend = 0f;
            horn.volume = hornVolume;

            boom = gameObject.AddComponent<AudioSource>();
            boom.clip = MakeBoomClip();
            boom.playOnAwake = false;
            boom.spatialBlend = 0f;
            boom.volume = 0.9f;
        }

        /// <summary>The engine coughs and screams for a moment before it dies.</summary>
        public void PlayDying(float seconds)
        {
            dyingFrom = Time.time;
            dyingUntil = Time.time + seconds;
        }

        /// <summary>The bang when the engine gives out.</summary>
        public void PlayBoom()
        {
            dyingUntil = -1f;
            boom.Play();
        }

        void Start() => engine.Play();

        void Update()
        {
            float t = Mathf.Clamp01(scooter.SpeedKmh / scooter.maxSpeedKmh);
            float targetPitch = idlePitch + (maxPitch - idlePitch) * t + scooter.ThrottleInput * 0.15f;
            if (electric) targetPitch = 1.3f + targetPitch * 0.6f;
            engine.pitch = Mathf.Lerp(engine.pitch, targetPitch, Time.deltaTime * 5f);
            float targetVolume = scooter.Powered ? engineVolume * (0.6f + 0.4f * Mathf.Max(t, scooter.ThrottleInput)) * Mathf.Lerp(0.25f, 1f, scooter.PowerFactor) : 0f;
            if (electric) targetVolume *= 0.3f;
            engine.volume = Mathf.MoveTowards(engine.volume, targetVolume, Time.deltaTime * (scooter.PowerFactor < 0.99f ? 6f : 1f)); // a sputter cuts out fast

            if (Dying)
            {
                // Pitch lurches up and down, the sound chokes in and out, faster as the end nears.
                float k = Mathf.InverseLerp(dyingFrom, dyingUntil, Time.time);
                float lurch = Mathf.PerlinNoise(Time.time * (6f + 14f * k), 1.3f);
                engine.pitch = Mathf.Lerp(0.45f, 2.6f, lurch) * (1f + 0.25f * Mathf.Sin(Time.time * 70f));
                bool choke = Mathf.PerlinNoise(Time.time * 18f, 7.1f) < 0.3f + 0.25f * k;
                engine.volume = choke ? engineVolume * 0.1f : engineVolume * 1.3f;
            }

            if (scooter.InputEnabled && GameInput.HornPressed) horn.Play();
        }

        // One-second loop. All frequencies are whole numbers of Hz, so the loop is seamless.
        static AudioClip MakeEngineClip()
        {
            const int rate = 44100;
            var data = new float[rate];
            for (int i = 0; i < rate; i++)
            {
                float t = i / (float)rate;
                float s = 0.45f * Saw(t * 55f)
                          + 0.30f * Mathf.Sin(2f * Mathf.PI * 110f * t)
                          + 0.15f * Mathf.Sin(2f * Mathf.PI * 165f * t)
                          + 0.10f * Square(t * 27f);
                data[i] = s * 0.5f;
            }
            var clip = AudioClip.Create("ScooterEngine", rate, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        static AudioClip MakeHornClip()
        {
            const int rate = 44100;
            int length = (int)(rate * 0.35f);
            var data = new float[length];
            for (int i = 0; i < length; i++)
            {
                float t = i / (float)rate;
                float envelope = Mathf.Clamp01(t / 0.02f) * Mathf.Clamp01((0.35f - t) / 0.05f);
                float s = 0.5f * Square(t * 420f) + 0.5f * Square(t * 525f);
                data[i] = s * envelope * 0.35f;
            }
            var clip = AudioClip.Create("ScooterHorn", length, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        // A short, low bang: a falling thump plus a burst of crackling noise.
        static AudioClip MakeBoomClip()
        {
            const int rate = 44100;
            int length = (int)(rate * 1.1f);
            var data = new float[length];
            var rng = new System.Random(7);
            float phase = 0f, noise = 0f;
            for (int i = 0; i < length; i++)
            {
                float t = i / (float)rate;
                float freq = Mathf.Lerp(95f, 32f, Mathf.Clamp01(t / 0.5f));
                phase += 2f * Mathf.PI * freq / rate;
                float thump = Mathf.Sin(phase) * Mathf.Exp(-t * 4.5f);
                noise = Mathf.Lerp(noise, (float)(rng.NextDouble() * 2.0 - 1.0), 0.35f); // softened white noise
                float crack = noise * Mathf.Exp(-t * 9f);
                float attack = Mathf.Clamp01(t / 0.004f);
                data[i] = Mathf.Clamp((0.9f * thump + 0.7f * crack) * attack, -1f, 1f);
            }
            var clip = AudioClip.Create("ScooterBoom", length, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        static float Saw(float x) => 2f * (x - Mathf.Floor(x + 0.5f));
        static float Square(float x) => (x - Mathf.Floor(x)) < 0.5f ? 1f : -1f;
    }
}
