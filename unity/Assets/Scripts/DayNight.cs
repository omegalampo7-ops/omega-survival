// Whole file is behind a define: add OMEGA_NO_DAYNIGHT to drop it from a build.
#if !OMEGA_NO_DAYNIGHT
using UnityEngine;

// OMEGA SURVIVAL - DayNight
// A clock and a tint. Nothing else. It boots itself, so the game gets a day/night cycle even
// if nothing wires it in, and the whole file can be dropped with OMEGA_NO_DAYNIGHT.
//
// The tint is a single full-screen overlay drawn before the HUD, so the HUD stays readable
// at midnight and the world does not need a second material.
public class DayNight : MonoBehaviour
{
    [Header("Clock")]
    public float dayLengthSeconds = 240f;   // one full 24 h cycle in real seconds
    public float startHour = 8f;
    public bool paused;

    [Header("Night")]
    public Color nightColor = new Color(0.06f, 0.08f, 0.22f, 1f);
    public float nightAlpha = 0.78f;   // deep enough to read as night, still leaves the light circle readable
    public Color duskColor = new Color(0.85f, 0.45f, 0.20f, 1f);

    static DayNight instance;
    float hour;

    public static DayNight I { get { return instance; } }
    public float Hour { get { return hour; } }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Boot()
    {
        if (instance != null) return;
        var go = new GameObject("DayNight");
        instance = go.AddComponent<DayNight>();
        Object.DontDestroyOnLoad(go);
    }

    void Awake()
    {
        if (instance != null && instance != this) { Destroy(gameObject); return; }
        instance = this;
        hour = Mathf.Repeat(startHour, 24f);
    }

    void Update()
    {
        if (paused || dayLengthSeconds <= 1f) return;
        hour += 24f * Time.deltaTime / dayLengthSeconds;
        if (hour >= 24f) hour -= 24f;
    }

    // 0 = full day, nightAlpha = deep night. Warm at dusk and dawn, blue at night.
    public Color Tint
    {
        get
        {
            if (hour >= 7f && hour < 17f) return new Color(1f, 1f, 1f, 0f);          // day: no overlay
            if (hour >= 17f && hour < 21f)                                            // dusk
            {
                float k = (hour - 17f) / 4f;
                Color c = Color.Lerp(duskColor, nightColor, k);
                return new Color(c.r, c.g, c.b, Mathf.Lerp(0f, nightAlpha, k));
            }
            if (hour >= 5f && hour < 7f)                                              // dawn
            {
                float k = (hour - 5f) / 2f;
                Color c = Color.Lerp(nightColor, duskColor, k);
                return new Color(c.r, c.g, c.b, Mathf.Lerp(nightAlpha, 0f, k));
            }
            return new Color(nightColor.r, nightColor.g, nightColor.b, nightAlpha);   // night
        }
    }

    // "08:30" for logs and the HUD
    public string Clock()
    {
        int h = Mathf.FloorToInt(hour);
        int m = Mathf.FloorToInt((hour - h) * 60f);
        return (h < 10 ? "0" : "") + h + ":" + (m < 10 ? "0" : "") + m;
    }
}
#endif
