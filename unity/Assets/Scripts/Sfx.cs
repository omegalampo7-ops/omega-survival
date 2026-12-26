// Whole file is behind a define: to drop it from a build without touching any other file,
// add OMEGA_NO_SFX to the scripting define symbols. Nothing else references Sfx.
#if !OMEGA_NO_SFX
using UnityEngine;

// OMEGA SURVIVAL - Sfx
// Every sound is generated from a waveform at start-up, so the game ships no audio files,
// needs no packages, and cannot fail on a missing asset. It boots itself, so the game makes
// sound even before anything calls it.
//
// Call from anywhere:  Sfx.Play(Sfx.Kind.Dig);
public class Sfx : MonoBehaviour
{
    public enum Kind { Dig, Chop, Pickup, Craft, Swing, EnemyHit, EnemyDie, Hurt, Die, Click, Place }

    public const int SampleRate = 22050;

    [Header("Levels (0..1)")]
    public float musicVolume = 0.16f;
    public float sfxVolume = 0.55f;

    static Sfx instance;
    AudioSource musicSrc;
    AudioSource[] pool;
    int next;
    AudioClip[] clips;

    // ------------------------------------------------------------------
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Boot()
    {
        if (instance != null) return;
        var go = new GameObject("Sfx");
        instance = go.AddComponent<Sfx>();
        Object.DontDestroyOnLoad(go);
    }

    public static void Play(Kind k)
    {
        if (instance == null) return;
        instance.PlayOne((int)k);
    }

    void Awake()
    {
        if (instance != null && instance != this) { Destroy(gameObject); return; }
        instance = this;

        pool = new AudioSource[6];
        for (int i = 0; i < pool.Length; i++)
        {
            pool[i] = gameObject.AddComponent<AudioSource>();
            pool[i].playOnAwake = false;
            pool[i].spatialBlend = 0f;      // 2D: the camera moves, the mix must not
        }

        clips = new AudioClip[(int)Kind.Click + 1];
        clips[(int)Kind.Dig]       = Sweep("dig",       180f, 90f,  0.10f, 0.35f, 0.55f);
        clips[(int)Kind.Chop]      = Sweep("chop",      260f, 120f, 0.12f, 0.40f, 0.50f);
        clips[(int)Kind.Pickup]    = Tone ("pickup",    880f,      0.09f, 0.35f, 0.45f);
        clips[(int)Kind.Craft]     = Chord("craft",     523f, 784f, 0.22f, 0.40f);
        clips[(int)Kind.Swing]     = Sweep("swing",     520f, 180f, 0.09f, 0.30f, 0.30f);
        clips[(int)Kind.EnemyHit]  = Noise("ehit",      0.08f, 0.55f);
        clips[(int)Kind.EnemyDie]  = Sweep("edie",      420f, 70f,  0.30f, 0.45f, 0.55f);
        clips[(int)Kind.Hurt]      = Noise("hurt",      0.12f, 0.70f);
        clips[(int)Kind.Die]       = Sweep("die",       330f, 55f,  0.70f, 0.50f, 0.60f);
        clips[(int)Kind.Click]     = Tone ("click",     1200f,     0.04f, 0.25f, 0.25f);
        clips[(int)Kind.Place]     = Tone ("place",     300f,      0.10f, 0.35f, 0.40f);

        musicSrc = gameObject.AddComponent<AudioSource>();
        musicSrc.playOnAwake = false;
        musicSrc.loop = true;
        musicSrc.spatialBlend = 0f;
        musicSrc.volume = musicVolume;
        musicSrc.clip = BuildMusic();
        musicSrc.Play();
    }

    void PlayOne(int i)
    {
        if (clips == null || i < 0 || i >= clips.Length || clips[i] == null) return;
        if (pool == null || pool.Length == 0) return;
        var src = pool[next];
        next = (next + 1) % pool.Length;
        src.pitch = 1f;
        src.PlayOneShot(clips[i], sfxVolume);
    }

    // ==================================================================
    //  waveform recipes
    // ==================================================================
    static float Env(float t, float dur, float decay)
    {
        if (t >= dur) return 0f;
        float a = Mathf.Clamp01(t / 0.006f);           // 6 ms attack: no click
        float d = Mathf.Pow(1f - t / dur, decay);
        return a * d;
    }

    static AudioClip Tone(string name, float freq, float dur, float decay, float vol)
    {
        int n = Mathf.Max(8, Mathf.RoundToInt(SampleRate * dur));
        var data = new float[n];
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float s = Mathf.Sin(2f * Mathf.PI * freq * t);
            s += 0.35f * Mathf.Sin(2f * Mathf.PI * freq * 2f * t);   // a little body
            data[i] = s * Env(t, dur, decay) * vol;
        }
        return Build(name, data);
    }

    static AudioClip Sweep(string name, float f0, float f1, float dur, float decay, float vol)
    {
        int n = Mathf.Max(8, Mathf.RoundToInt(SampleRate * dur));
        var data = new float[n];
        float phase = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float k = t / dur;
            float f = Mathf.Lerp(f0, f1, k);
            phase += 2f * Mathf.PI * f / SampleRate;
            float s = Mathf.Sin(phase) * 0.7f + Mathf.Sign(Mathf.Sin(phase)) * 0.3f;
            data[i] = s * Env(t, dur, decay) * vol;
        }
        return Build(name, data);
    }

    static AudioClip Chord(string name, float a, float b, float dur, float vol)
    {
        int n = Mathf.Max(8, Mathf.RoundToInt(SampleRate * dur));
        var data = new float[n];
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float s = 0.5f * Mathf.Sin(2f * Mathf.PI * a * t) + 0.5f * Mathf.Sin(2f * Mathf.PI * b * t);
            data[i] = s * Env(t, dur, 1.4f) * vol;
        }
        return Build(name, data);
    }

    static AudioClip Noise(string name, float dur, float vol)
    {
        int n = Mathf.Max(8, Mathf.RoundToInt(SampleRate * dur));
        var data = new float[n];
        var rnd = new System.Random(12345);
        float last = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float white = (float)(rnd.NextDouble() * 2.0 - 1.0);
            last = last * 0.6f + white * 0.4f;        // simple low-pass: a thud, not a hiss
            data[i] = last * Env(t, dur, 2.2f) * vol;
        }
        return Build(name, data);
    }

    static AudioClip Build(string name, float[] data)
    {
        // Audio is the one thing that may simply not work on WebGL. If it throws, the game still runs.
        try
        {
            var c = AudioClip.Create(name, data.Length, 1, SampleRate, false);
            if (c == null) { Debug.LogWarning("sfx: AudioClip.Create returned null for " + name); return null; }
            c.SetData(data, 0);
            return c;
        }
        catch (System.Exception ex)
        {
            Debug.LogWarning("sfx: could not build " + name + " - " + ex.GetType().Name + ": " + ex.Message);
            return null;
        }
    }

    // ------------------------------------------------------------------
    //  a short loop: four notes over a soft pad, no files
    static AudioClip BuildMusic()
    {
        float[] notes = { 220f, 277.18f, 329.63f, 277.18f };   // A, C#, E, C#: minor-ish, calm
        float step = 0.55f;
        int per = Mathf.RoundToInt(SampleRate * step);
        int n = per * notes.Length;
        var data = new float[n];
        for (int k = 0; k < notes.Length; k++)
        {
            for (int i = 0; i < per; i++)
            {
                float t = i / (float)SampleRate;
                float env = Mathf.Min(1f, t / 0.05f) * Mathf.Pow(1f - t / step, 1.1f);
                float s = 0.55f * Mathf.Sin(2f * Mathf.PI * notes[k] * t)
                        + 0.25f * Mathf.Sin(2f * Mathf.PI * notes[k] * 0.5f * t)
                        + 0.12f * Mathf.Sin(2f * Mathf.PI * notes[k] * 2f * t);
                data[k * per + i] += s * env * 0.5f;
            }
        }
        return Build("music", data);
    }
}
#endif
