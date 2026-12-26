# API-REVIEW — every Unity API this project touches (v3, 26 Dec 2026)

Written for one purpose: **the first build on 1 Jan must not fail on a missing API.**
Every call below is from the actual source, extracted mechanically (not from memory of
what the code probably does). Columns: the call, how many times it is used, and the
state of my confidence.

Nothing here has been compiled. There is no local Unity and no build until 1 Jan.
That is the whole reason this file exists.

---

## 1. Verified mechanically in the source

| Check | Result |
|---|---|
| `using UnityEditor*` reachable in a player build | **No.** Lines 3–8 of `OmegaSurvival.cs` sit inside `#if UNITY_EDITOR`. |
| `File.` `Path.` `Directory.` `AssetDatabase.` `EditorSceneManager.` `BuildPipeline.` `MenuItem.` `EditorApplication.` used outside that guard | **0** |
| `Input.*` used outside `#if ENABLE_LEGACY_INPUT_MANAGER` | **0** (two guard ranges: 1150–1154, 1156–1186) |
| Method-call arity mismatches (154 local definitions, every call site) | **0** |
| `#if` / `#else` / `#endif` balance | **17 pairs, all well formed** |
| `{}` and `()` balance, per file | balanced in all 8 files |
| Missing `using` for `List<>` / `File` / `Path` / `StringBuilder` | **0** |
| Cross-file member references (`DayNight.I`, `Enemy.Setup`, `Inventory.Item`, …) | all resolve |
| Delegate signatures vs their targets (`Action<float>`, `Func<int,int,bool>`, …) | all match |

## 2. Every Unity API used, by namespace

### UnityEngine core
`MonoBehaviour`, `GameObject`, `Transform`, `Object.Destroy`, `Object.DontDestroyOnLoad`,
`Debug.Log` / `LogWarning` / `LogError`, `Application.persistentDataPath`,
`Application.targetFrameRate`, `Time.deltaTime`, `Screen.width` / `Screen.height`,
`Random.value` / `Random.Range`, `RuntimeInitializeOnLoadMethod`,
`RuntimeInitializeLoadType.BeforeSceneLoad`, `SystemInfo` (absent — not used).

All of these are stable since Unity 5 and present in Unity 6.

### Math
`Mathf.Floor`, `FloorToInt`, `CeilToInt`, `Round`, `RoundToInt`, `Abs`, `Min`, `Max`,
`Clamp`, `Clamp01`, `Lerp`, `Sqrt`, `Pow`, `Exp`, `Sin`, `PI`, `Sign`, `Repeat`.
All stable. No `Vector2.Distance` misuse, no integer division that loses the fraction.

### Colour and geometry
`Color`, `Color.white`, `Color.Lerp`, `new Color(r,g,b,a)`, `Vector2`, `Vector3.Lerp`,
`Rect`. Stable.

### Textures and sprites
`Texture2D`, `Texture2D.whiteTexture`, `FilterMode.Point` / `Bilinear`,
`TextureWrapMode.Clamp`, `Texture2D.filterMode` / `wrapMode` / `anisoLevel`,
`Sprite.Create(texture, rect, pivot, ppu, extrude, SpriteMeshType.FullRect)`,
`Sprite.textureRect`, `SpriteRenderer` (`sprite`, `flipX`, `sortingOrder`),
`Resources.Load<Texture2D>` and `Resources.Load<Sprite>`.
Stable. `SpriteMeshType.FullRect` exists since 5.6.

### IMGUI (this game draws its whole HUD in `OnGUI`)
`GUI.Label`, `GUI.color`, `GUI.skin`, `GUI.DrawTexture`, `GUI.DrawTextureWithTexCoords`,
`GUIStyle`, `Font`, `Font.textureRebuilt`, `Event.current`, `Event.Use()`,
`EventType.Repaint` / `MouseDown` / `MouseUp` / `MouseDrag`.
All present in Unity 6. IMGUI is not going away, and it is the one UI system that needs
no scene, no canvas and no prefab — which is why the HUD is built on it.

### Input (guarded)
`Input.GetKey`, `Input.GetKeyDown`, `Input.mousePosition`, `Input.GetMouseButton`,
`Input.GetMouseButtonDown`, `Input.touchCount`, `Input.GetTouch`, `KeyCode.*`.
Every one is inside `#if ENABLE_LEGACY_INPUT_MANAGER`, so a project set to the new Input
System only still compiles — it just loses the keyboard. The game says which state it is
in with one log line at startup: `legacy input ON` / `legacy input OFF - pads only`.

### Audio
`AudioClip.Create(name, lengthSamples, channels, frequency, stream=false)`,
`AudioClip.SetData(float[], offset)`, `AudioSource` playback.
Audio is wrapped in `try/catch` in `Sfx.Build`: if WebGL refuses, the game still runs and
the log says why.

### Editor only (excluded from every player build)
`UnityEditor`, `UnityEditor.Build`, `UnityEditor.SceneManagement`, `AssetDatabase`,
`EditorSceneManager`, `BuildPipeline`, `[InitializeOnLoad]`. Used to set the scene up and
to force the texture import settings, and only compiled inside the editor.

## 3. Still uncertain — written down, not hidden

1. **`Sprite.Create` with `extrude = 0` and `SpriteMeshType.FullRect`.**
   I am confident the overload is correct for Unity 6. I am **not** certain it produces no
   warning. Fallback if the build objects: `SpriteMeshType.Tight`, one line.
2. **Import settings for `hero-poses-16.png`.** The rects are now *derived* from the
   texture's real width and height, and a wrong size logs
   `hero sheet is WxH - need width % 16 == 0 and at least 3 rows of 16` and stops. So a
   bad import is loud, not silent — but it is still unverified until a build runs.
3. **`AudioClip.Create` + `SetData` on WebGL.** WebGL has no audio threads in the usual
   sense. The `try/catch` means the failure mode is "no sound", never "no game".
4. **`ENABLE_LEGACY_INPUT_MANAGER` in this project.** Unknown until the first build log
   line says which state we are in. Both states compile.
5. **Arabic shaping.** HUD words are pre-shaped PNGs from one atlas, so no font, no
   `TextMeshPro`, no RTL engine is involved at runtime. The only risk is the atlas itself
   being imported at a different size than `HudAtlasRects.cs` assumes.

## 4. Things this project deliberately does NOT use

No `TextMeshPro`, no `Canvas`/`UI`, no `Animator`, no `Rigidbody`/`Collider` physics, no
`NavMesh`, no `Addressables`, no `Input System` package, no `UnityEngine.UI`, no
`System.Linq` anywhere, no coroutines on the hot path, no `FindObjectOfType`, no
`GameObject.Find`, no `SendMessage`, no reflection.
Every one of those was a candidate way to make the build fail on a package that is not
installed. The game is plain C# plus IMGUI plus `Sprite.Create`, which needs nothing but
the engine itself.
