using UnityEngine;

namespace ShortDrive
{
    /// <summary>
    /// The sound of the car and the desert, made up in code (there are no sound files): a low engine hum that rises and
    /// falls with the speed in four gears, tyre noise on the road and a soft wind. The engine stops when the tank is
    /// empty and when nobody's driving, and the wind carries on.
    /// </summary>
    [RequireComponent(typeof(CarController))]
    public class CarSound : MonoBehaviour
    {
        const int Rate = 22050;
        const float Base = 55f;             // Hz of the engine clip at pitch 1

        public float masterVolume = 0.8f;

        CarController car;
        AudioSource engine, tyres, wind;
        float rpm, volume, speedSmooth, throttleSmooth;

        public float EnginePitch => engine == null ? 0f : engine.pitch;
        public float EngineVolume => engine == null ? 0f : engine.volume;

        void Awake()
        {
            car = GetComponent<CarController>();
            engine = Source("Engine", EngineClip(), 0f);
            tyres = Source("Tyres", NoiseClip(1), 0f);
            wind = Source("Wind", NoiseClip(2), 0f);
            tyres.gameObject.AddComponent<AudioLowPassFilter>().cutoffFrequency = 900f;
            wind.gameObject.AddComponent<AudioLowPassFilter>().cutoffFrequency = 450f;
        }

        AudioSource Source(string name, AudioClip clip, float volume)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var source = go.AddComponent<AudioSource>();
            source.clip = clip;
            source.loop = true;
            source.spatialBlend = 0f;
            source.volume = volume;
            source.playOnAwake = false;
            source.Play();
            return source;
        }

        // One second of an engine's hum at 55 Hz: a few harmonics and a little roughness, ending where it began so it
        // loops without a click.
        static AudioClip EngineClip()
        {
            var data = new float[Rate];
            var random = new System.Random(5);
            float[] roughness = new float[(int)Base];
            for (int i = 0; i < roughness.Length; i++) roughness[i] = (float)random.NextDouble() * 2f - 1f;
            for (int i = 0; i < data.Length; i++)
            {
                float t = (float)i / Rate, sample = 0f;
                for (int h = 1; h <= 9; h++)
                    sample += Mathf.Sin(2f * Mathf.PI * Base * h * t + h) / (h * (h < 4 ? 1f : 1.6f));
                // A different small nudge on each firing, so it burbles instead of buzzing.
                sample *= 1f + 0.18f * roughness[(int)(t * Base) % roughness.Length];
                data[i] = sample * 0.3f;
            }
            var clip = AudioClip.Create("Engine", data.Length, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        static AudioClip NoiseClip(int seed)
        {
            var data = new float[Rate * 2];
            var random = new System.Random(seed);
            for (int i = 0; i < data.Length; i++) data[i] = (float)random.NextDouble() * 2f - 1f;
            // Fade the ends together so the loop doesn't tick.
            int fade = 800;
            for (int i = 0; i < fade; i++)
            {
                float k = (float)i / fade;
                data[i] = data[i] * k + data[data.Length - fade + i] * (1f - k);
            }
            var clip = AudioClip.Create("Noise", data.Length, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            float speed = Mathf.Abs(car.SpeedKmh);
            speedSmooth = Mathf.MoveTowards(speedSmooth, speed, 60f * dt);
            float ratio = Mathf.Clamp01(speedSmooth / car.topSpeedKmh);

            // Four gears: the revs climb through each one, then drop back as the next takes over.
            float gears = Mathf.Clamp(ratio * 4f, 0f, 3.999f);
            float inGear = gears - Mathf.Floor(gears);
            float target = Mathf.Lerp(0.9f, 2.4f, inGear * 0.85f + 0.15f * ratio * 4f / 4f);
            rpm = Mathf.Lerp(rpm, target, 6f * dt);

            bool running = !car.Parked && !car.OutOfFuel && !car.Frozen;
            float throttle = running ? Mathf.Abs(car.input != null ? car.input.Throttle : 0f) : 0f;
            throttleSmooth = Mathf.MoveTowards(throttleSmooth, throttle, 4f * dt);
            volume = Mathf.MoveTowards(volume, running ? 0.22f + 0.28f * throttleSmooth : 0f, 1.5f * dt);

            engine.pitch = rpm;
            engine.volume = volume * masterVolume;
            tyres.volume = Mathf.Clamp01(ratio * 1.6f) * 0.35f * masterVolume * (car.Frozen ? 0f : 1f);
            tyres.pitch = 0.8f + ratio * 0.5f;
            wind.volume = (0.05f + ratio * 0.3f) * masterVolume;
        }
    }
}
