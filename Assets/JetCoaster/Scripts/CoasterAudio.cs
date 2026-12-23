using UnityEngine;

namespace JetCoaster
{
    /// <summary>転がる音、風の音、リフトのチェーンの音を合成し、追っている球の速さに合わせて鳴らす。</summary>
    public class CoasterAudio : MonoBehaviour
    {
        [SerializeField] CoasterSimulation simulation;
        [SerializeField, Range(0f, 1f)] float volume = 0.7f;

        const int Rate = 44100;
        const float TopSpeed = 22f;

        AudioSource roll, wind, chain;

        void Start()
        {
            roll = Loop("Roll", RollClip());
            wind = Loop("Wind", WindClip());
            chain = Loop("Chain", ChainClip());
        }

        void Update()
        {
            CoasterSimulation.Ball ball = simulation.Followed;
            if (ball == null) return;
            float t = Mathf.Clamp01(Mathf.Abs(ball.Speed) / TopSpeed);
            bool lifted = simulation.Path.IsLift(ball.Distance);
            float load = simulation.Path.ContactAcceleration(simulation.Path.Evaluate(ball.Distance), ball.Speed).magnitude / simulation.Path.Gravity;

            roll.pitch = Mathf.Lerp(0.45f, 1.7f, t);
            Fade(roll, Mathf.Lerp(0.12f, 0.6f, t) * Mathf.Clamp(Mathf.Sqrt(load), 0.6f, 1.6f));
            wind.pitch = Mathf.Lerp(0.7f, 1.3f, t);
            Fade(wind, 0.5f * t * t);
            Fade(chain, lifted ? 0.35f : 0f);
        }

        void Fade(AudioSource source, float target) =>
            source.volume = Mathf.MoveTowards(source.volume, target * volume, Time.deltaTime * 2.5f);

        AudioSource Loop(string label, AudioClip clip)
        {
            var source = gameObject.AddComponent<AudioSource>();
            clip.name = label;
            source.clip = clip;
            source.loop = true;
            source.spatialBlend = 0f;
            source.volume = 0f;
            source.Play();
            return source;
        }

        // 低くこもった雑音に、枕木を越えるたびの「コトン」を重ねる
        static AudioClip RollClip()
        {
            float[] data = Noise(2f, 0.035f, 1);
            const int knocks = 24;
            for (int k = 0; k < knocks; k++)
            {
                int start = k * data.Length / knocks;
                for (int i = 0; i < 2600; i++)
                {
                    float time = i / (float)Rate;
                    float knock = Mathf.Sin(time * Mathf.PI * 2f * (k % 2 == 0 ? 165f : 140f)) * Mathf.Exp(-time * 85f);
                    data[(start + i) % data.Length] += knock * 0.45f;
                }
            }
            return Clip(data);
        }

        static AudioClip WindClip() => Clip(Noise(3f, 0.16f, 2));

        static AudioClip ChainClip()
        {
            var data = new float[Rate];
            const int clicks = 5;
            for (int k = 0; k < clicks; k++)
            {
                int start = k * data.Length / clicks;
                for (int i = 0; i < 5000; i++)
                {
                    float time = i / (float)Rate;
                    float ring = Mathf.Sin(time * 2f * Mathf.PI * 1250f) + 0.6f * Mathf.Sin(time * 2f * Mathf.PI * 2110f);
                    float thud = Mathf.Sin(time * 2f * Mathf.PI * 190f);
                    data[(start + i) % data.Length] += ring * 0.16f * Mathf.Exp(-time * 95f) + thud * 0.4f * Mathf.Exp(-time * 55f);
                }
            }
            return Clip(data);
        }

        /// <summary>つなぎ目なく繰り返せる、低域を残した雑音。</summary>
        static float[] Noise(float seconds, float cutoff, int seed)
        {
            var random = new System.Random(seed);
            int length = (int)(Rate * seconds), blend = Rate / 4;
            var raw = new float[length + blend];
            float a = 0f, b = 0f, peak = 0f;
            for (int i = 0; i < raw.Length; i++)
            {
                a += ((float)random.NextDouble() * 2f - 1f - a) * cutoff;
                b += (a - b) * cutoff;
                raw[i] = b;
            }
            var data = new float[length];
            for (int i = 0; i < length; i++)
            {
                float t = i / (float)blend;
                data[i] = t < 1f ? raw[i] * Mathf.Sqrt(t) + raw[length + i] * Mathf.Sqrt(1f - t) : raw[i];
                peak = Mathf.Max(peak, Mathf.Abs(data[i]));
            }
            for (int i = 0; i < length; i++) data[i] *= 0.6f / peak;
            return data;
        }

        static AudioClip Clip(float[] data)
        {
            for (int i = 0; i < data.Length; i++) data[i] = Mathf.Clamp(data[i], -1f, 1f);
            AudioClip clip = AudioClip.Create("Synth", data.Length, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
