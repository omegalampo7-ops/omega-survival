# API review before the 1 January build

Every external Unity API the game calls, with the version it appeared in and what Unity 6
(6000.3.31f1) does with it. Built by grepping `Assets/Scripts/*.cs` on 26 Dec 2026.
`System.*` APIs (File, BinaryWriter, Random) are out of scope: they are .NET, not Unity.

Legend: **OK** = safe in Unity 6 · **RISK** = may fail and needs a guard · **EDITOR** = runs in
the editor only, never in the player.

| # | API | Where | Since | Unity 6 status |
|---|---|---|---|---|
| 1 | `Input.GetKey` / `GetKeyDown` / `touchCount` / `GetTouch` / `GetMouseButton` / `mousePosition` | OmegaSurvival.ReadInput (10 calls) | 1.0 | **RISK** |
| 2 | `GUI.DrawTextureWithTexCoords`, `GUI.Label`, `GUIStyle`, `GUI.skin`, `GUI.color`, `GUI.DrawTexture` | HUD, toasts, pads, death card | 1.0 (IMGUI) | OK |
| 3 | `Sprite.Create(tex, rect, pivot, ppu, extrude, meshType)` | tiles, hero, enemies, chunks, mountains | 4.3 | OK |
| 4 | `SpriteMeshType.FullRect` | same | 5.6 | OK |
| 5 | `Texture2D.filterMode` / `wrapMode` / `anisoLevel` | LoadSprites, SpawnEnemies | 1.0 | OK |
| 6 | `Resources.Load<T>("Art/...")` | tiles, hero, enemies, mountains, font, HUD atlas | 1.0 | OK |
| 7 | `Application.targetFrameRate` / `persistentDataPath` | Awake, GameSave | 1.0 | OK |
| 8 | `QualitySettings.vSyncCount` | Awake | 1.0 | OK |
| 9 | `Screen.width` / `Screen.height` | everywhere in the HUD | 1.0 | OK |
| 10 | `Camera.orthographicSize`, `Camera.transform` | camera fit and follow | 1.0 | OK |
| 11 | `AudioClip.Create(name, samples, ch, freq, stream)` + `SetData(float[], 0)` | Sfx.cs | 3.5 / 4.0 | OK (works on WebGL) |
| 12 | `AudioSource.PlayOneShot`, `.clip`, `.loop`, `.volume`, `.spatialBlend` | Sfx.cs | 1.0 | OK |
| 13 | `Mesh`, `MeshFilter`, `MeshRenderer`, `GL.*` | terrain chunks | 1.0 / 4.x | OK |
| 14 | `Font`, `FontStyle`, `TextAnchor`, `TextClipping` | HUD styles | 1.0 | OK |
| 15 | `Object.DontDestroyOnLoad`, `Destroy` | boot, enemies | 1.0 | OK |
| 16 | `FindAnyObjectByType<T>()` | Boot() | 2022.2 | OK (replaces `FindObjectOfType`, which is obsolete in Unity 6) |
| 17 | `RuntimeInitializeOnLoadMethod` / `RuntimeInitializeLoadType.BeforeSceneLoad` | OmegaSurvival.Boot, Sfx.Boot | 5.0 / 5.3 | OK |
| 18 | `PlayerSettings.companyName` / `productName` / `bundleVersion` / `SetApplicationIdentifier` / `defaultInterfaceOrientation` / `allowedAutorotate*` / `runInBackground` | OmegaSetup | 1.0 (bundle id: 2021.2) | **EDITOR** |
| 19 | `PlayerSettings.WebGL.compressionFormat` / `decompressionFallback` / `dataCaching` | OmegaSetup | 5.4 / 2019 | **EDITOR** |
| 20 | `PlayerSettings.Android.bundleVersionCode` | OmegaSetup | 1.0 | **EDITOR** |
| 21 | `NamedBuildTarget.Android` | OmegaSetup | 2021.2 | **EDITOR** |
| 22 | `EditorSceneManager.NewScene` / `SaveScene`, `EditorBuildSettings.scenes`, `AssetDatabase.Refresh` / `SaveAssets` | OmegaSetup | 5.0 | **EDITOR** |
| 23 | `IPreprocessBuildWithReport` + `OnPreprocessBuild` | OmegaPreBuild | 5.0 | **EDITOR** |
| 24 | `FontTextureCase`, `FontRenderingMode`, `TextureImporter` | OmegaFontImport / texture importer | 1.0 | **EDITOR** |

## The one that matters: #1, the legacy Input class

`Input.GetKey` and friends only exist when the project's **Active Input Handling** is
*Input Manager (Old)* or *Both*. If a Unity 6 build has it set to *Input System Package (New)*,
the legacy `Input` class throws `InvalidOperationException` the first time `ReadInput()` runs,
which is on the first frame — the game would die immediately.

This project has **no `Packages/manifest.json` in the repo**, so Unity generates a default one at
build time and the default handling is *Old*. That is probably fine, but "probably" is exactly
what we cannot afford on the first build.

**Fix to apply before 1 Jan (not applied yet):** put the keyboard and touch reads behind
`#if ENABLE_LEGACY_INPUT_MANAGER ... #endif`. Unity defines that symbol automatically when the
legacy input manager is active, so the code compiles both ways and the on-screen pads (pure
IMGUI, no Input class) keep the game playable either way. This is the single highest-risk item
in the whole project and the cheapest to fix.

## Notes

- Nothing calls `FindObjectOfType` any more (it is obsolete in Unity 6 and would only warn).
- No `Shader`, `Material`, `Graphics.*`, `CommandBuffer`, `Physics2D` or `Camera.main` anywhere,
  so none of the render-pipeline changes in Unity 6 can touch the game.
- All editor-only code sits inside `#if UNITY_EDITOR` blocks at the bottom of OmegaSurvival.cs,
  so the player build never compiles it.

## Added 26 Dec, second pass (after the input + audio + day/night work)

| # | API | Where | Since | Unity 6 status |
|---|---|---|---|---|
| 25 | `Event.current`, `EventType.MouseDown` / `MouseDrag` / `MouseUp`, `Event.mousePosition`, `Event.Use()` | HandlePadEvents in OmegaSurvival | 1.0 (IMGUI) | OK |
| 26 | `Color.Lerp`, `Mathf.Repeat`, `Mathf.Sign`, `Mathf.Clamp01` | DayNight, Sfx, Enemy | 1.0 | OK |
| 27 | `AudioClip.Create` + `SetData`, `AudioSource.PlayOneShot` | Sfx.cs | 3.5 / 4.0 | OK |
| 28 | `File.WriteAllBytes` / `ReadAllBytes`, `MemoryStream`, `BinaryWriter`, `BinaryReader` | GameSave.cs | .NET, not Unity | OK |
| 29 | `Application.persistentDataPath` | GameSave.cs | 1.0 | OK |

### Update on risk #1

The pads no longer depend on the legacy `Input` class: `HandlePadEvents()` reads IMGUI mouse
events in `OnGUI`, so with the new Input System only the game still moves and acts. The legacy
block is still there behind `ENABLE_LEGACY_INPUT_MANAGER` for keyboard and multi-touch.

**Known limit:** IMGUI gives one pointer, so in that fallback you cannot hold a direction and
press the action pad at the same moment. With the legacy manager active (the expected case)
multi-touch works as before.
