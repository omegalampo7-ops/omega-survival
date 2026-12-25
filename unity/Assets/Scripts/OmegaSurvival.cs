using System.Collections.Generic;
using UnityEngine;
#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
#endif

// OMEGA SURVIVAL - slice 1
// Player walks left/right, jumps, camera follows. Real 16x16 tiles from the art handoff.
// HUD with health. On-screen touch buttons (works on phone and in the editor with the mouse).
public class OmegaSurvival : MonoBehaviour
{
    // ---------------- world ----------------
    const int WorldW = 600;
    const int WorldH = 120;
    const int SurfaceRow = 78;          // average ground row, y counts up

    const byte Air = 0, Grass = 1, Dirt = 2, Stone = 3, DeepStone = 4, Trunk = 5, Sand = 6, Water = 7;

    static byte[] tiles;
    static readonly string[] TileNames = { null, "tile-grass", "tile-dirt", "tile-stone", "tile-deep-stone", "tile-wood-trunk", "tile-sand", "tile-water" };
    static Sprite[] tileSprites;

    // ---------------- player ----------------
    const float Ppu = 16f;
    const float PlayerW = 0.62f;
    const float PlayerH = 0.90f;
    const float MoveSpeed = 6.0f;
    const float JumpSpeed = 13.5f;
    const float Gravity = -38f;
    const float MaxFall = -28f;

    Vector2 pos;            // centre of the player box
    Vector2 vel;
    bool grounded;
    bool facingRight = true;
    float animT;
    float health = 100f;
    const float MaxHealth = 100f;

    SpriteRenderer playerSr;
    Sprite[][] anims;       // [row][frame]
    int curRow = -1, curFrame = -1;

    Camera cam;

    // ---------------- tile rendering pool ----------------
    const int PoolMax = 1400;
    SpriteRenderer[] pool;
    int usedPool;
    int lastMinX = int.MinValue, lastMaxX, lastMinY, lastMaxY;

    // ---------------- hud ----------------
    Texture2D white;
    float fpsSmooth = 60f;
    float fpsTimer;
    // GUIStyles are built once: creating one per OnGUI call is garbage every frame.
    GUIStyle stBig, stSmall, stRight, stPad;
    int styleH = -1;

    // ---------------- input ----------------
    struct Pad { public Rect r; public int touchId; public bool held; }
    Pad padLeft, padRight, padJump, padDig;

    // slice 2: resources
    int wood, stone, dirt;
    bool hasPickaxe;            // crafting arrives in slice 3
    string toast = "";
    float toastT;

    // =========================================================
    //  BOOT
    // =========================================================
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Boot()
    {
        if (FindAnyObjectByType<OmegaSurvival>() != null) return;
        var go = new GameObject("OMEGA SURVIVAL");
        go.AddComponent<OmegaSurvival>();
        Object.DontDestroyOnLoad(go);
    }

    void Awake()
    {
        Application.targetFrameRate = 60;
        QualitySettings.vSyncCount = 0;

        BuildWorld();
        LoadSprites();
        BuildCamera();
        BuildPool();
        SpawnPlayer();
        white = Texture2D.whiteTexture;
        Debug.Log("OMEGA SURVIVAL slice1: world " + WorldW + "x" + WorldH + " ready");
    }

    // =========================================================
    //  WORLD
    // =========================================================
    static int SurfaceAt(int x)
    {
        float h = 3.2f * Mathf.Sin(x * 0.043f) + 2.1f * Mathf.Sin(x * 0.0117f + 1.7f) + 0.8f * Mathf.Sin(x * 0.131f + 0.4f);
        return SurfaceRow + Mathf.RoundToInt(h);
    }

    void BuildWorld()
    {
        tiles = new byte[WorldW * WorldH];
        for (int x = 0; x < WorldW; x++)
        {
            int s = SurfaceAt(x);
            for (int y = 0; y <= s; y++)
            {
                byte t;
                if (y == s) t = Grass;
                else if (y > s - 4) t = Dirt;
                else if (y > s - 18) t = Stone;
                else t = DeepStone;
                tiles[y * WorldW + x] = t;
            }
        }

        // trees: a trunk sits ON the grass, never floating, never inside the ground
        for (int x = 3; x < WorldW - 3; x++)
        {
            int h = Hash(x);
            if ((h & 63) != 0) continue;
            int s = SurfaceAt(x);
            // keep a clear gap between trees
            bool tooClose = false;
            for (int d = -6; d <= 6; d++)
            {
                int xx = x + d;
                if (xx < 0 || xx >= WorldW) continue;
                if (d != 0 && (Hash(xx) & 63) == 0) tooClose = true;
            }
            if (tooClose) continue;
            int height = 2 + (int)((h >> 8) & 1);
            for (int i = 1; i <= height; i++)
            {
                int y = s + i;
                if (y < WorldH) tiles[y * WorldW + x] = Trunk;
            }
        }
    }

    static int Hash(int x)
    {
        unchecked
        {
            uint v = (uint)x * 2654435761u;
            v ^= v >> 13;
            v *= 2246822519u;
            v ^= v >> 16;
            return (int)(v & 0x7fffffff);
        }
    }

    // slice 2: a trunk stops the player, and you chop it to get through
    static bool IsSolid(byte t) { return t != Air && t != Water; }

    byte TileAt(int x, int y)
    {
        if (x < 0 || x >= WorldW || y < 0 || y >= WorldH) return Stone; // walls at the edges, floor at the bottom
        return tiles[y * WorldW + x];
    }

    // =========================================================
    //  SPRITES
    // =========================================================
    void LoadSprites()
    {
        tileSprites = new Sprite[TileNames.Length];
        for (int i = 1; i < TileNames.Length; i++)
        {
            var tex = Resources.Load<Texture2D>("Art/" + TileNames[i]);
            if (tex == null) { Debug.LogWarning("missing texture Art/" + TileNames[i]); continue; }
            tex.filterMode = FilterMode.Point;
            tileSprites[i] = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), Ppu, 0, SpriteMeshType.FullRect);
        }

        var sheet = Resources.Load<Texture2D>("Art/player-sheet");
        anims = new Sprite[7][];
        if (sheet == null) { Debug.LogError("missing Art/player-sheet"); return; }
        sheet.filterMode = FilterMode.Point;
        int cols = sheet.width / 16;
        int rows = sheet.height / 16;
        for (int r = 0; r < 7 && r < rows; r++)
        {
            anims[r] = new Sprite[cols];
            for (int c = 0; c < cols; c++)
            {
                // texture origin is bottom-left; row 0 of the sheet is the TOP row
                float y = sheet.height - (r + 1) * 16;
                anims[r][c] = Sprite.Create(sheet, new Rect(c * 16, y, 16, 16), new Vector2(0.5f, 0.0f), Ppu, 0, SpriteMeshType.FullRect);
            }
        }
    }

    void BuildCamera()
    {
        var camGo = new GameObject("Main Camera");
        camGo.tag = "MainCamera";
        cam = camGo.AddComponent<Camera>();
        cam.orthographic = true;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.36f, 0.60f, 0.83f);
        cam.nearClipPlane = -10f;
        cam.farClipPlane = 50f;
        cam.transform.position = new Vector3(0f, 0f, -10f);
        FitCamera();
        DontDestroyOnLoad(camGo);
    }

    void FitCamera()
    {
        int sh = Screen.height > 0 ? Screen.height : 720;
        int scale = Mathf.Max(1, Mathf.RoundToInt(sh / 240f));
        cam.orthographicSize = sh / (2f * Ppu * scale);
    }

    void BuildPool()
    {
        pool = new SpriteRenderer[PoolMax];
        var root = new GameObject("Tiles");
        DontDestroyOnLoad(root);
        for (int i = 0; i < PoolMax; i++)
        {
            var go = new GameObject("t");
            go.transform.SetParent(root.transform, false);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.enabled = false;
            sr.sortingOrder = -10;
            pool[i] = sr;
        }
    }

    void SpawnPlayer()
    {
        var go = new GameObject("Player");
        playerSr = go.AddComponent<SpriteRenderer>();
        playerSr.sortingOrder = 10;
        DontDestroyOnLoad(go);

        int x = WorldW / 2;
        for (int d = 0; d < 40; d++)
        {
            int cx = WorldW / 2 + d;
            if (cx < WorldW - 2 && tiles[(SurfaceAt(cx) + 1) * WorldW + cx] != Trunk) { x = cx; break; }
        }
        int s = SurfaceAt(x);
        pos = new Vector2(x + 0.5f, s + 1f + PlayerH * 0.5f);
        vel = Vector2.zero;
    }

    // =========================================================
    //  UPDATE
    // =========================================================
    void Update()
    {
        float dt = Time.deltaTime;
        if (dt > 0.1f) dt = 0.1f;

        ReadInput(out float move, out bool jumpPressed);
        Step(dt, move, jumpPressed);

        animT += dt;
        UpdateSprite();
        UpdateCamera(dt);
        DrawTiles();

        if (toastT > 0f) toastT -= dt;

        fpsSmooth = Mathf.Lerp(fpsSmooth, 1f / Mathf.Max(0.0001f, dt), 0.05f);
        fpsTimer += dt;
        if (fpsTimer > 5f) { fpsTimer = 0f; Debug.Log("FPS " + fpsSmooth.ToString("0.0") + "  tiles drawn " + usedPool); }
    }

    // =========================================================
    //  INPUT (touch buttons + keyboard)
    // =========================================================
    void LayoutPads()
    {
        float s = Mathf.Min(Screen.width, Screen.height) * 0.18f;
        s = Mathf.Clamp(s, 90f, 220f);
        float m = s * 0.22f;
        float y = Screen.height - s - m;
        padLeft.r = new Rect(m, y, s, s);
        padRight.r = new Rect(m + s + m * 0.5f, y, s, s);
        padJump.r = new Rect(Screen.width - s - m, y, s, s);
        padDig.r = new Rect(Screen.width - s * 2 - m * 2.2f, y, s, s);
    }

    void ReadInput(out float move, out bool jumpPressed)
    {
        move = 0f;
        jumpPressed = false;

        if (Input.GetKey(KeyCode.LeftArrow) || Input.GetKey(KeyCode.A)) move -= 1f;
        if (Input.GetKey(KeyCode.RightArrow) || Input.GetKey(KeyCode.D)) move += 1f;
        if (Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.W) || Input.GetKeyDown(KeyCode.UpArrow)) jumpPressed = true;
        if (Input.GetKeyDown(KeyCode.E) || Input.GetKeyDown(KeyCode.F)) TryDig();

        LayoutPads();
        int tc = Input.touchCount;
        for (int i = 0; i < tc; i++)
        {
            var t = Input.GetTouch(i);
            if (t.phase == TouchPhase.Began || t.phase == TouchPhase.Moved || t.phase == TouchPhase.Stationary)
            {
                Vector2 p = new Vector2(t.position.x, Screen.height - t.position.y);
                if (padLeft.r.Contains(p)) { move -= 1f; }
                else if (padRight.r.Contains(p)) { move += 1f; }
                else if (padJump.r.Contains(p)) { jumpPressed = true; }
                else if (padDig.r.Contains(p) && t.phase == TouchPhase.Began) { TryDig(); }
            }
        }

        // mouse fallback for the editor
        if (tc == 0 && Input.GetMouseButton(0))
        {
            Vector2 p = new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y);
            if (padLeft.r.Contains(p)) move -= 1f;
            else if (padRight.r.Contains(p)) move += 1f;
            if (padJump.r.Contains(p) && Input.GetMouseButtonDown(0)) jumpPressed = true;
            if (padDig.r.Contains(p) && Input.GetMouseButtonDown(0)) TryDig();
        }
    }

    // =========================================================
    //  PHYSICS
    // =========================================================
    void Step(float dt, float move, bool jumpPressed)
    {
        vel.x = move * MoveSpeed;
        if (move > 0.01f) facingRight = true;
        else if (move < -0.01f) facingRight = false;

        if (jumpPressed && grounded) { vel.y = JumpSpeed; grounded = false; }

        vel.y += Gravity * dt;
        if (vel.y < MaxFall) vel.y = MaxFall;

        // X
        pos.x += vel.x * dt;
        ResolveX();
        // Y
        pos.y += vel.y * dt;
        ResolveY();

        // keep the player inside the world
        float minX = PlayerW * 0.5f + 0.01f;
        float maxX = WorldW - PlayerW * 0.5f - 0.01f;
        if (pos.x < minX) { pos.x = minX; vel.x = 0f; }
        if (pos.x > maxX) { pos.x = maxX; vel.x = 0f; }
    }

    void ResolveX()
    {
        float halfW = PlayerW * 0.5f, halfH = PlayerH * 0.5f;
        int x0 = Mathf.FloorToInt(pos.x - halfW + 0.001f);
        int x1 = Mathf.FloorToInt(pos.x + halfW - 0.001f);
        int y0 = Mathf.FloorToInt(pos.y - halfH + 0.001f);
        int y1 = Mathf.FloorToInt(pos.y + halfH - 0.001f);
        for (int y = y0; y <= y1; y++)
        {
            for (int x = x0; x <= x1; x++)
            {
                if (!IsSolid(TileAt(x, y))) continue;
                if (vel.x > 0f) { pos.x = x - halfW - 0.001f; vel.x = 0f; return; }
                if (vel.x < 0f) { pos.x = x + 1 + halfW + 0.001f; vel.x = 0f; return; }
            }
        }
    }

    void ResolveY()
    {
        float halfW = PlayerW * 0.5f, halfH = PlayerH * 0.5f;
        int x0 = Mathf.FloorToInt(pos.x - halfW + 0.001f);
        int x1 = Mathf.FloorToInt(pos.x + halfW - 0.001f);
        int y0 = Mathf.FloorToInt(pos.y - halfH + 0.001f);
        int y1 = Mathf.FloorToInt(pos.y + halfH - 0.001f);
        grounded = false;
        for (int y = y0; y <= y1; y++)
        {
            for (int x = x0; x <= x1; x++)
            {
                if (!IsSolid(TileAt(x, y))) continue;
                if (vel.y <= 0f) { pos.y = y + 1 + halfH + 0.001f; vel.y = 0f; grounded = true; return; }
                if (vel.y > 0f) { pos.y = y - halfH - 0.001f; vel.y = 0f; return; }
            }
        }
        // grounded if a solid tile is right under the feet
        if (!grounded)
        {
            int fy = Mathf.FloorToInt(pos.y - halfH - 0.02f);
            for (int x = x0; x <= x1; x++)
                if (IsSolid(TileAt(x, fy))) { grounded = true; break; }
        }
    }

    // =========================================================
    //  DIG / CHOP  (slice 2)
    // =========================================================
    void InvalidateTiles() { lastMinX = int.MinValue; }

    void ShowToast(string m) { toast = m; toastT = 1.6f; }

    void TryDig()
    {
        int dir = facingRight ? 1 : -1;
        int px = Mathf.FloorToInt(pos.x);
        int feet = Mathf.FloorToInt(pos.y - PlayerH * 0.5f);

        if (DigAt(px + dir, feet)) return;
        if (DigAt(px + dir, feet - 1)) return;
        if (DigAt(px + dir, feet + 1)) return;

        // Digging the ground you stand on: only if the tile two below your feet is solid,
        // so you drop exactly one tile and can always jump back up (rule 6).
        byte under = TileAt(px, feet - 1);
        if (under != Air && under != Water)
        {
            if (!IsSolid(TileAt(px, feet - 2))) { ShowToast("too deep here - dig forward instead"); return; }
            DigAt(px, feet - 1);
            return;
        }
        ShowToast("nothing to dig here");
    }

    bool DigAt(int tx, int ty)
    {
        byte t = TileAt(tx, ty);
        if (t == Air || t == Water) return false;

        if (t == Trunk)
        {
            tiles[ty * WorldW + tx] = Air;
            wood++;
            ShowToast("+1 wood  (" + wood + ")");
            InvalidateTiles();
            return true;
        }
        if (t == Stone || t == DeepStone)
        {
            if (!hasPickaxe) { ShowToast("need a pickaxe for stone"); return true; }
            tiles[ty * WorldW + tx] = Air;
            stone++;
            ShowToast("+1 stone  (" + stone + ")");
            InvalidateTiles();
            return true;
        }
        tiles[ty * WorldW + tx] = Air;
        dirt++;
        ShowToast("+1 dirt  (" + dirt + ")");
        InvalidateTiles();
        return true;
    }

    // =========================================================
    //  ANIMATION
    // =========================================================
    void UpdateSprite()
    {
        if (anims == null || anims[0] == null) return;
        int row, frame;
        if (!grounded) { row = 1; frame = Mathf.FloorToInt(animT * 6f) % 4; }
        else if (Mathf.Abs(vel.x) > 0.01f) { row = 1; frame = Mathf.FloorToInt(animT * 8f) % 4; }
        else { row = 0; frame = Mathf.FloorToInt(animT * 1.6f) % 4; }

        if (row != curRow || frame != curFrame)
        {
            curRow = row; curFrame = frame;
            playerSr.sprite = anims[row][frame];
        }
        playerSr.flipX = !facingRight;
        playerSr.transform.position = new Vector3(pos.x, pos.y - PlayerH * 0.5f, 0f);
    }

    // =========================================================
    //  CAMERA
    // =========================================================
    void UpdateCamera(float dt)
    {
        float targetY = pos.y + 1.5f;
        Vector3 want = new Vector3(pos.x, targetY, -10f);
        cam.transform.position = Vector3.Lerp(cam.transform.position, want, 1f - Mathf.Exp(-8f * dt));

        // never show under the world or above the sky line
        float halfH = cam.orthographicSize;
        float halfW = halfH * cam.aspect;
        float minY = halfH;
        float maxY = WorldH - halfH;
        var cp = cam.transform.position;
        cp.y = Mathf.Clamp(cp.y, minY, maxY);
        cp.x = Mathf.Clamp(cp.x, halfW, WorldW - halfW);
        cam.transform.position = cp;

        if (Mathf.Abs(Screen.height - lastScreenH) > 2) { lastScreenH = Screen.height; FitCamera(); }
    }
    int lastScreenH = -1;

    // =========================================================
    //  TILE DRAWING (pooled, only when the visible range changes)
    // =========================================================
    void DrawTiles()
    {
        float halfH = cam.orthographicSize;
        float halfW = halfH * cam.aspect;
        float cx = cam.transform.position.x, cy = cam.transform.position.y;

        int minX = Mathf.Max(0, Mathf.FloorToInt(cx - halfW) - 1);
        int maxX = Mathf.Min(WorldW - 1, Mathf.CeilToInt(cx + halfW) + 1);
        int minY = Mathf.Max(0, Mathf.FloorToInt(cy - halfH) - 1);
        int maxY = Mathf.Min(WorldH - 1, Mathf.CeilToInt(cy + halfH) + 1);

        if (minX == lastMinX && maxX == lastMaxX && minY == lastMinY && maxY == lastMaxY) return;
        lastMinX = minX; lastMaxX = maxX; lastMinY = minY; lastMaxY = maxY;

        int i = 0;
        for (int y = minY; y <= maxY && i < PoolMax; y++)
        {
            int rowBase = y * WorldW;
            for (int x = minX; x <= maxX && i < PoolMax; x++)
            {
                byte t = tiles[rowBase + x];
                if (t == Air) continue;
                var sr = pool[i++];
                sr.enabled = true;
                sr.sprite = tileSprites[t];
                sr.transform.position = new Vector3(x + 0.5f, y + 0.5f, 0f);
            }
        }
        usedPool = i;
        for (; i < PoolMax; i++) if (pool[i].enabled) pool[i].enabled = false;
    }

    // =========================================================
    //  HUD
    // =========================================================
    void EnsureStyles(float bh, float padH)
    {
        if (styleH == Screen.height && stBig != null) return;
        styleH = Screen.height;

        stBig = new GUIStyle(GUI.skin.label);
        stBig.fontSize = Mathf.RoundToInt(bh * 0.9f);
        stBig.normal.textColor = Color.white;
        stBig.alignment = TextAnchor.MiddleLeft;

        stSmall = new GUIStyle(GUI.skin.label);
        stSmall.fontSize = Mathf.RoundToInt(bh * 0.7f);
        stSmall.normal.textColor = Color.white;
        stSmall.alignment = TextAnchor.UpperLeft;

        stRight = new GUIStyle(stSmall);
        stRight.alignment = TextAnchor.UpperRight;

        stPad = new GUIStyle(GUI.skin.label);
        stPad.fontSize = Mathf.RoundToInt(padH * 0.5f);
        stPad.alignment = TextAnchor.MiddleCenter;
        stPad.normal.textColor = new Color(1f, 1f, 1f, 0.85f);
    }

    void OnGUI()
    {
        // Only paint on Repaint: the Layout pass would allocate for nothing.
        if (Event.current.type != EventType.Repaint) return;

        float s = Mathf.Min(Screen.width, Screen.height) * 0.18f;
        s = Mathf.Clamp(s, 90f, 220f);
        float m = s * 0.22f;

        float bw = Mathf.Min(Screen.width * 0.34f, 420f);
        float bh = Mathf.Max(14f, Screen.height * 0.045f);
        float bx = m, by = m;

        EnsureStyles(bh, s);

        DrawPad(padLeft.r, "<");
        DrawPad(padRight.r, ">");
        DrawPad(padJump.r, "^");
        DrawPad(padDig.r, "DIG");

        DrawRect(new Rect(bx - 2, by - 2, bw + 4, bh + 4), new Color(0f, 0f, 0f, 0.65f));
        DrawRect(new Rect(bx, by, bw, bh), new Color(0.22f, 0.10f, 0.10f, 0.9f));
        float f = Mathf.Clamp01(health / MaxHealth);
        DrawRect(new Rect(bx, by, bw * f, bh), new Color(0.85f, 0.22f, 0.20f, 1f));

        GUI.Label(new Rect(bx + bw + 8, by - 2, 220, bh + 4), "HP " + Mathf.CeilToInt(health), stBig);
        GUI.Label(new Rect(Screen.width - 260 - m, m, 260, bh), "FPS " + fpsSmooth.ToString("0"), stRight);
        GUI.Label(new Rect(bx, by + bh + 6, 500, bh), "OMEGA SURVIVAL", stSmall);
        GUI.Label(new Rect(bx, by + bh + 6 + bh, 560, bh),
                  "wood " + wood + "   stone " + stone + "   dirt " + dirt, stSmall);
        if (toastT > 0f && toast.Length > 0)
        {
            float tw = Mathf.Min(Screen.width * 0.7f, 620f);
            var tr = new Rect((Screen.width - tw) * 0.5f, Screen.height * 0.18f, tw, bh * 1.6f);
            DrawRect(tr, new Color(0f, 0f, 0f, 0.55f));
            GUI.Label(tr, toast, stPad);
        }
    }

    void DrawPad(Rect r, string glyph)
    {
        DrawRect(r, new Color(0.05f, 0.07f, 0.10f, 0.55f));
        GUI.Label(r, glyph, stPad);
    }

    void DrawRect(Rect r, Color c)
    {
        var old = GUI.color;
        GUI.color = c;
        GUI.DrawTexture(r, white);
        GUI.color = old;
    }
}

#if UNITY_EDITOR
// Import settings must be applied when the texture is imported, not from an
// InitializeOnLoad hook: reimporting assets during a domain reload can loop.
public class OmegaTextureImport : AssetPostprocessor
{
    void OnPreprocessTexture()
    {
        if (!assetPath.StartsWith("Assets/Resources/Art/")) return;
        var ti = assetImporter as TextureImporter;
        if (ti == null) return;
        ti.textureType = TextureImporterType.Default;
        ti.filterMode = FilterMode.Point;
        ti.textureCompression = TextureImporterCompression.Uncompressed;
        ti.mipmapEnabled = false;
        ti.npotScale = TextureImporterNPOTScale.None;
        ti.spritePixelsPerUnit = 16f;
        ti.maxTextureSize = 2048;
        Debug.Log("OmegaTextureImport: " + assetPath + " -> Point/Uncompressed/PPU16");
    }
}

[InitializeOnLoad]
public static class OmegaSetup
{
    const float Ppu = 16f;
    const string ScenePath = "Assets/Scenes/Main.unity";

    static OmegaSetup()
    {
        try { Ensure(); }
        catch (System.Exception e) { Debug.LogError("OmegaSetup failed: " + e); }
    }

    static void Ensure()
    {
        PlayerSettings.companyName = "OmegaLampo";
        PlayerSettings.productName = "OMEGA SURVIVAL";
        PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, "com.omegalampo7.omegasurvival");
        PlayerSettings.defaultInterfaceOrientation = UIOrientation.LandscapeLeft;
        PlayerSettings.allowedAutorotateToPortrait = false;
        PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
        PlayerSettings.allowedAutorotateToLandscapeRight = true;
        PlayerSettings.bundleVersion = "0.1.0";
        PlayerSettings.Android.bundleVersionCode = 10;

        if (!Directory.Exists("Assets/Scenes")) Directory.CreateDirectory("Assets/Scenes");
        if (!File.Exists(ScenePath))
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.Refresh();
            Debug.Log("OmegaSetup: created " + ScenePath);
        }
        bool present = false;
        foreach (var s in EditorBuildSettings.scenes) if (s.path == ScenePath) { present = true; break; }
        if (!present)
        {
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            AssetDatabase.SaveAssets();
            Debug.Log("OmegaSetup: scene added to build settings");
        }
    }

}
#endif
