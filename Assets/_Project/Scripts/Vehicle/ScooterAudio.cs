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

        static float Saw(float x) => 2f * (x - Mathf.Floor(x + 0.5f));
        static float Square(float x) => (x - Mathf.Floor(x)) < 0.5f ? 1f : -1f;
    }
}
