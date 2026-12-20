using System.Collections.Generic;
using UnityEngine;

namespace OtherwiseLabs.IsoPuzzle
{
    /// <summary>
    /// Every sound in the Iso Puzzle, synthesized in code when first needed
    /// (no audio files to import, and AudioClip.Create with plain sample data
    /// works in WebGL builds). One persistent object plays them, so the menu
    /// and the game share it. Everything goes through the AudioListener, so
    /// the Settings volume slider covers it.
    ///
    /// The pencil "scratch" while tracing is a looping noise clip whose
    /// volume follows how fast the pointer moves (SetScribble).
    /// </summary>
    public class IsoSfx : MonoBehaviour
    {
        public enum Sound
        {
            Click,        // any UI button
            LockIn,       // the view clicks onto a letter
            Correct,      // a letter traced or said correctly
            Wrong,        // a missed trace or a wrong spoken letter
            HeartLost,
            Pop,          // a shape popping in or tidying itself away
            Whoosh,       // a letter starts cleaning itself up
            RoomCleared,
            PotionLand,   // the loot potion hits the floor
            PotionPickUp,
            Glug,         // a heart comes back
            Listen,       // the microphone starts listening
            GameOver,
            Boss,         // a boss appears
        }

        const int Rate = 22050;
        static IsoSfx _instance;

        readonly Dictionary<Sound, AudioClip> _clips = new Dictionary<Sound, AudioClip>();
        AudioSource _oneShots;
        AudioSource _scribble;
        float _scribbleTarget;
        float _lastPopAt = -1f;

        static IsoSfx Instance
        {
            get
            {
                if (_instance != null) return _instance;
                var go = new GameObject("Iso Sfx");
                DontDestroyOnLoad(go);
                _instance = go.AddComponent<IsoSfx>();
                return _instance;
            }
        }

        void Awake()
        {
            _oneShots = gameObject.AddComponent<AudioSource>();
            _oneShots.playOnAwake = false;
            _oneShots.spatialBlend = 0f;

            _scribble = gameObject.AddComponent<AudioSource>();
            _scribble.playOnAwake = false;
            _scribble.loop = true;
            _scribble.spatialBlend = 0f;
            _scribble.volume = 0f;
            _scribble.clip = MakeScribble();
        }

        /// <summary>Play a sound. Pitch varies a touch so repeats don't sound robotic.</summary>
        public static void Play(Sound sound, float volume = 1f)
        {
            IsoSfx sfx = Instance;
            if (sound == Sound.Pop)
            {
                // Many shapes pop at once: keep it a patter, not a roar.
                if (Time.unscaledTime - sfx._lastPopAt < 0.045f) return;
                sfx._lastPopAt = Time.unscaledTime;
            }
            sfx._oneShots.pitch = sound == Sound.Pop ? Random.Range(0.85f, 1.25f) : Random.Range(0.97f, 1.03f);
            sfx._oneShots.PlayOneShot(sfx.Clip(sound), volume);
        }

        /// <summary>Pencil scratch while tracing: 0 = silent, 1 = a fast stroke.</summary>
        public static void SetScribble(float amount)
        {
            if (_instance == null && amount <= 0f) return;
            Instance._scribbleTarget = Mathf.Clamp01(amount);
        }

        void Update()
        {
            float target = _scribbleTarget * 0.55f;
            _scribble.volume = Mathf.MoveTowards(_scribble.volume, target, Time.unscaledDeltaTime * (target > _scribble.volume ? 8f : 4f));
            _scribble.pitch = 0.9f + _scribbleTarget * 0.25f;
            if (_scribble.volume > 0.001f && !_scribble.isPlaying) _scribble.Play();
            else if (_scribble.volume <= 0.001f && _scribble.isPlaying) _scribble.Pause();
        }

        AudioClip Clip(Sound sound)
        {
            if (_clips.TryGetValue(sound, out AudioClip clip)) return clip;
            clip = Make(sound);
            _clips[sound] = clip;
            return clip;
        }

        // ------------------------------------------------------------------
        // Synthesis
        // ------------------------------------------------------------------

        static AudioClip Make(Sound sound)
        {
            switch (sound)
            {
                case Sound.Click:
                    return Build("Click", 0.06f, (t, d) => Sine(1400f, t) * Decay(t, 0.012f) * 0.5f);
                case Sound.LockIn:
                    return Notes("LockIn", 0.09f, 0.6f, 0.35f, 1318.5f, 1975.5f);          // E6, B6
                case Sound.Correct:
                    return Notes("Correct", 0.08f, 0.55f, 0.32f, 523.3f, 659.3f, 784f, 1046.5f); // C E G C
                case Sound.Wrong:
                    return Build("Wrong", 0.5f, (t, d) =>
                    {
                        float f = t < 0.18f ? 392f : 293.7f;                                     // G4 then D4
                        float local = t < 0.18f ? t : t - 0.18f;
                        return Triangle(f, t) * Decay(local, 0.12f) * Attack(local, 0.01f) * 0.35f;
                    });
                case Sound.HeartLost:
                    return Build("HeartLost", 0.4f, (t, d) =>
                    {
                        float f = Mathf.Lerp(150f, 55f, t / d);
                        return (Sine(f, t) * 0.8f + Noise() * 0.15f) * Decay(t, 0.12f) * 0.6f;
                    });
                case Sound.Pop:
                    return Build("Pop", 0.09f, (t, d) => Sine(Mathf.Lerp(500f, 1100f, t / d), t) * Decay(t, 0.025f) * Attack(t, 0.003f) * 0.4f);
                case Sound.Whoosh:
                {
                    var lp = new OnePole();
                    return Build("Whoosh", 0.55f, (t, d) =>
                    {
                        float k = t / d;
                        lp.Cutoff = Mathf.Lerp(0.03f, 0.35f, k);
                        return lp.Next(Noise()) * Mathf.Sin(k * Mathf.PI) * 0.5f;
                    });
                }
                case Sound.RoomCleared:
                    return Notes("RoomCleared", 0.11f, 0.9f, 0.3f, 523.3f, 784f, 1046.5f, 1318.5f); // C G C E
                case Sound.PotionLand:
                    return Build("PotionLand", 0.35f, (t, d) =>
                        (Sine(2093f, t) * 0.5f + Sine(3136f, t) * 0.3f + Sine(4186f, t) * 0.2f) * Decay(t, 0.08f) * 0.35f);
                case Sound.PotionPickUp:
                    return Build("PotionPickUp", 0.3f, (t, d) => Sine(Mathf.Lerp(700f, 1800f, t / d), t) * Decay(t, 0.15f) * Attack(t, 0.01f) * 0.3f);
                case Sound.Glug:
                    return Build("Glug", 0.6f, (t, d) =>
                    {
                        // Three bubbles, each a quick upward blip.
                        float local = t % 0.2f;
                        return Sine(Mathf.Lerp(180f, 420f, local / 0.2f), t) * Decay(local, 0.05f) * Attack(local, 0.005f) * 0.5f;
                    });
                case Sound.Listen:
                    return Notes("Listen", 0.07f, 0.25f, 0.25f, 880f, 1174.7f);             // A5, D6
                case Sound.GameOver:
                    return Notes("GameOver", 0.22f, 1.0f, 0.3f, 659.3f, 523.3f, 440f, 349.2f);  // E C A F
                case Sound.Boss:
                    return Build("Boss", 1.1f, (t, d) =>
                    {
                        // Two low, growly notes (D3 then A2) with a little wobble.
                        float f = t < 0.35f ? 146.8f : 110f;
                        float local = t < 0.35f ? t : t - 0.35f;
                        float wobble = 1f + 0.015f * Mathf.Sin(2f * Mathf.PI * 6f * t);
                        float tone = Triangle(f * wobble, t) * 0.7f + Sine(f * 0.5f, t) * 0.5f;
                        return tone * Decay(local, t < 0.35f ? 0.2f : 0.35f) * Attack(local, 0.02f) * 0.45f;
                    });
                default:
                    return Build("Silence", 0.05f, (t, d) => 0f);
            }
        }

        /// <summary>A short arpeggio of soft bell notes.</summary>
        static AudioClip Notes(string name, float step, float ring, float volume, params float[] freqs)
        {
            float length = step * (freqs.Length - 1) + ring;
            return Build(name, length, (t, d) =>
            {
                float sum = 0f;
                for (int i = 0; i < freqs.Length; i++)
                {
                    float local = t - i * step;
                    if (local < 0f) break;
                    sum += (Sine(freqs[i], local) + Sine(freqs[i] * 2f, local) * 0.25f)
                           * Decay(local, ring * 0.35f) * Attack(local, 0.006f);
                }
                return sum * volume;
            });
        }

        /// <summary>Pencil on paper: band-limited noise with a rough, grainy flutter. Loops seamlessly enough.</summary>
        static AudioClip MakeScribble()
        {
            var lp = new OnePole { Cutoff = 0.45f };
            var hp = new OnePole { Cutoff = 0.08f };
            float grain = 0f;
            return Build("Scribble", 1.2f, (t, d) =>
            {
                if (Random.value < 0.004f) grain = Random.Range(0.4f, 1f);
                grain = Mathf.MoveTowards(grain, 0.55f, 0.0015f);
                float n = Noise();
                float band = lp.Next(n) - hp.Next(n);
                float edge = Mathf.Min(1f, Mathf.Min(t, d - t) / 0.03f); // soften the loop seam
                return band * grain * edge * 0.9f;
            });
        }

        delegate float Wave(float t, float duration);

        static AudioClip Build(string name, float duration, Wave wave)
        {
            int count = Mathf.CeilToInt(duration * Rate);
            var data = new float[count];
            for (int i = 0; i < count; i++)
                data[i] = Mathf.Clamp(wave(i / (float)Rate, duration), -1f, 1f);
            AudioClip clip = AudioClip.Create("Iso " + name, count, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        static float Sine(float freq, float t) => Mathf.Sin(2f * Mathf.PI * freq * t);
        static float Triangle(float freq, float t) => 1f - 4f * Mathf.Abs(Mathf.Repeat(freq * t + 0.25f, 1f) - 0.5f);
        static float Noise() => Random.value * 2f - 1f;
        static float Decay(float t, float tau) => Mathf.Exp(-t / tau);
        static float Attack(float t, float time) => Mathf.Clamp01(t / time);

        class OnePole
        {
            public float Cutoff = 0.2f;   // 0..1 smoothing amount
            float _y;
            public float Next(float x) { _y += Cutoff * (x - _y); return _y; }
        }
    }
}
