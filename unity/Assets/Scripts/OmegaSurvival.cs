using System.Collections.Generic;
using UnityEngine;
#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
#endif

// OMEGA SURVIVAL - movement rebuilt on the Aground model (26 Dec 2026)
// No jump. Four directions. Down digs the tile under your feet and you step into it.
// Up climbs, but only where there is a wall (dirt/stone) behind or beside you.
// You fall only when nothing holds you: no solid under your feet, no wall behind you.
public class OmegaSurvival : MonoBehaviour
{
    // ---------------- world ----------------
    const int WorldW = 600;
    const int WorldH = 120;
    const int SurfaceRow = 78;

    const byte Air = 0, Grass = 1, Dirt = 2, Stone = 3, DeepStone = 4, Trunk = 5, Sand = 6, Water = 7, Table = 8;

    static byte[] tiles;      // foreground: what stops you and what you dig
    static byte[] walls;      // background: the dirt behind you, what you climb
    static readonly string[] TileNames = { null, "tile-grass", "tile-dirt", "tile-stone", "tile-deep-stone", "tile-wood-trunk", "tile-sand", "tile-water", "tile-plank" };
    static Sprite[] tileSprites;

    // ---------------- player: one cell at a time ----------------
    const float Ppu = 16f;
    // ---------------- physics: the HTML5 feel, in cells ----------------
    // HTML5 (px, TILE = 16) -> cells/s: MOVE 99 -> 6.19 · JUMPV 338 -> 21.13 · GRAV 1460 -> 91.25
    // MAXFALL 780 -> 48.75 · CLIMB 76 -> 4.75.  Jump height = JUMPV^2/(2*GRAV) = 2.44 cells.
    const float MoveSpeed = 6.19f;
    const float RunSpeed = MoveSpeed * 1.5f;   // the run the user asked to keep (1.5x)
    const float JumpVel = 21.13f;
    const float Gravity = 91.25f;
    const float MaxFall = 48.75f;
    const float ClimbSpeed = 4.75f;
    const float HeroW = 0.96f;   // one tile wide (Aground): he fills the cell he stands in
    const float HeroH = 0.96f;   // one tile tall - the sprite is a 16x16 square at ppu 16

    const float WalkStep = 0.162f;   // 6.19 cells/s - matched to the HTML5 build the user praised (MOVE 99px / TILE 16)
    const float ClimbStep = 0.21f;   // 4.75 cells/s - matched to HTML5 CLIMB 76px / TILE 16
    const float FallStep = 0.22f;
    const float RunStep  = WalkStep / 1.5f;   // hold a direction past RunAfter and he runs 1.5x (still one cell per step: no tunnelling)
    const float RunAfter = 0.35f;

    // per-frame smoothing (kept out of Update as literals - parent rule: every number is a const)
    const float DtClamp = 0.1f, FpsMinDt = 0.0001f, FpsLerpK = 0.05f, FpsLogEvery = 5f, MsPerSec = 1000f;

    // hero poses: ONE strip, bottom aligned. Drawn at 2x the tile density so he is ~1.2 tiles tall.
    const int HeroStand = 0, HeroWalk1 = 1, HeroWalk2 = 2, HeroDig = 3, HeroChop = 4, HeroClimb = 5, HeroRun = 6;
    // 16x16 SQUARE HERO (Aground rule: a human, square, filling exactly one tile).
    // The sheet is hero-poses-16.png, 8 columns x 3 rows of 16x16 cells; row 0 is the axe set,
    // row 1 the sword set, row 2 bare hands. Unity rects are bottom-origin, so the used row is
    // the TOP row: y = 2*16 = 32. One ppu for the whole sheet: 16 px = one cell exactly.
    const float HeroPpu = Ppu;
    const float HeroCell = 16f;
    const int HeroCellPx = 16;        // pixels per cell in the sheet: one cell = one tile
    const int HeroPoseCount = 7;      // stand, walk1, walk2, dig, chop, climb, run (row 0 of the sheet)
    int cx, cy;               // the cell the feet are in
    int spawnX;               // the column the run starts on, used by respawn
    int fx, fy;               // the cell he came from
    float stepT;              // accumulator inside the current step: 0..1, carries the leftover
    bool stepping;            // a step is in flight
    float stepDur = WalkStep;
    float vx, vy;             // visual feet position, smoothed
    bool facingRight = true;
    float animT;
    float health = 100f;
    const float MaxHealth = 100f;

    SpriteRenderer playerSr;
    Sprite[] hero;                      // the 7 poses, one per state
    int curPose = -1;
    int stepKind;                       // 0 walk, 1 climb, 2 fall
    float moveHeld;                     // seconds the direction has been held without stopping
    float px, py;                       // physics position: px = centre of the feet, py = the feet, in cells
    float velX, velY;                   // cells/s
    bool onGround;                      // a solid tile is under the feet
    bool upHeldLast;                    // edge trigger so one press is one jump

    Camera cam;
    int lastScreenH = -1;

    // ---------------- tile rendering pool ----------------
    // the whole visible terrain is ONE texture: no seams between tiles, one draw call
    const int ChunkW = 30, ChunkH = 20;
    Texture2D chunkTex;
    Color32[] chunkBuf;
    Color32[] atlasBuf;
    int atlasW;
    SpriteRenderer chunkSr;
    int chunkX = int.MinValue, chunkY = int.MinValue;

    // ---------------- mountains: two purple parallax layers (Aground sky) ----------------
    SpriteRenderer[][] mountains;
    const string MountainAtlas = "Art/bg-mountains";
    static readonly float[] MountainParallax = { 0.22f, 0.40f };
    const int MountainCopies = 4;
    const float MountainSpacing = 24f;

    // ---------------- clouds (parallax, fills the sky) ----------------
    SpriteRenderer[] clouds;
    const int CloudCount = 5;
    const float CloudSpacing = 22f;

    // ---------------- hud ----------------
    Texture2D white;
    float fpsSmooth = 60f;
    float msSmooth = 16.7f;
    float fpsTimer;
    GUIStyle stBig, stSmall, stRight, stPad, stCenter, stToast, stHudL, stHudR;
    int styleH = -1;

    // ---------------- rain ----------------
    const int RainCount = 72;
    float[] rainX, rainY, rainSpd;

    // ---------------- input ----------------
    struct Pad { public Rect r; public int dir; }   // dir 0 up, 1 down, 2 left, 3 right, 4 = action
    Pad[] pads = new Pad[5];
    int heldDir = -1;
    bool actPressed;
    int padHeld = -1;        // set by IMGUI events, works without the legacy Input class
    bool padAct;             // a pad action press is waiting to be consumed

    // ---------------- resources and the quest chain ----------------
    // the real store is Inventory.cs; these four keep every existing line of quest code working.
    // With OMEGA_NO_INVENTORY they fall back to plain fields, so the game still builds and plays.
#if OMEGA_NO_INVENTORY
    int wood, stone, dirt;
    bool hasPickaxe;
#else
    readonly Inventory inv = new Inventory();
    int wood     { get { return inv.Get(Inventory.Item.Wood); }     set { inv.Set(Inventory.Item.Wood, value); } }
    int stone    { get { return inv.Get(Inventory.Item.Stone); }    set { inv.Set(Inventory.Item.Stone, value); } }
    int dirt     { get { return inv.Get(Inventory.Item.Dirt); }     set { inv.Set(Inventory.Item.Dirt, value); } }
    bool hasPickaxe { get { return inv.Get(Inventory.Item.Pickaxe) > 0; } set { inv.Set(Inventory.Item.Pickaxe, value ? 1 : 0); } }
#endif
    enum ToastKind { None, GotWood, GotStone, GotDirt, GotTable, EightWood, Deep40, Need8Wood, Crafted, NoRoom, Placed, NeedPick, PickMade, Nothing }
    ToastKind toastKind = ToastKind.None;
    int toastA, toastB;
    float toastT;
    enum Stage { GatherWood, CraftTable, PlaceTable, DigDeep, CraftPickaxe, Done }
    Stage stage = Stage.GatherWood;
    int depth;

    // ---------------- digging ----------------
    int digX, digY, digDir;
    float digProg, digDur;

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
        I = this;
        Application.targetFrameRate = 60;
        QualitySettings.vSyncCount = 0;

        BuildWorld();
        LoadSprites();
        BuildCamera();
        BuildChunk();
        BuildMountains();
        // BuildClouds();  // the cloud strip reads as flat grey blobs: off until it is redrawn
        BuildRain();
        SpawnPlayer();
#if OMEGA_NO_SAVE
        bool loaded = false;
#else
        bool loaded = TryLoad();   // a saved run wins over the fresh spawn
#endif
        if (loaded) spawnX = cx;   // enemies must appear where the player actually is
#if !OMEGA_NO_ENEMIES
        SpawnEnemies();
#endif
        white = Texture2D.whiteTexture;
        Debug.Log("OMEGA SURVIVAL aground-move: world " + WorldW + "x" + WorldH + " spawn " + cx + "," + cy);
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
        walls = new byte[WorldW * WorldH];

        SmoothSurface();

        for (int x = 0; x < WorldW; x++)
        {
            int s = SurfaceCol(x);
            // the layer boundaries wander per column, so no straight ruler line across the screen
            int dirtDepth = 4 + (Hash(x * 17) & 1);
            int stoneDepth = 18 + (int)(Hash(x * 31) % 9) - 4;
            for (int y = 0; y <= s; y++)
            {
                byte t;
                if (y == s) t = Grass;
                else if (y > s - dirtDepth) t = Dirt;
                else if (y > s - stoneDepth) t = Stone;
                else t = DeepStone;
                int i = y * WorldW + x;
                tiles[i] = t;
                walls[i] = t;           // the ground body is wall behind you, all the way down
            }
        }

        // trees: a trunk sits ON the grass, never floating, never inside the ground
        for (int x = 3; x < WorldW - 3; x++)
        {
            int h = Hash(x);
            if ((h & 63) != 0) continue;
            int s = SurfaceCol(x);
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

    static int[] surfCache;
    static void SmoothSurface()
    {
        surfCache = new int[WorldW];
        for (int x = 0; x < WorldW; x++) surfCache[x] = SurfaceAt(x);
        for (int pass = 0; pass < 3; pass++)
        {
            // single-column dips
            for (int x = 1; x < WorldW - 1; x++)
            {
                int a = surfCache[x - 1], b = surfCache[x], c = surfCache[x + 1];
                if (b < a && b < c) surfCache[x] = Mathf.Min(a, c);
            }
            // short runs (2..3 columns) that sit lower or higher than both neighbours
            int i0 = 0;
            while (i0 < WorldW)
            {
                int i1 = i0;
                while (i1 + 1 < WorldW && surfCache[i1 + 1] == surfCache[i0]) i1++;
                int len = i1 - i0 + 1;
                if (len >= 2 && len <= 3 && i0 > 0 && i1 < WorldW - 1)
                {
                    int left = surfCache[i0 - 1], right = surfCache[i1 + 1];
                    int h = surfCache[i0];
                    if (left == right && h != left && Mathf.Abs(h - left) == 1)
                        for (int k = i0; k <= i1; k++) surfCache[k] = left;
                }
                i0 = i1 + 1;
            }
        }
    }

    static int SurfaceCol(int x)
    {
        if (surfCache == null || x < 0 || x >= WorldW) return SurfaceAt(x);
        return surfCache[x];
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

    static bool Solid(byte t) { return t != Air && t != Water; }

    byte TileAt(int x, int y)
    {
        if (x < 0 || x >= WorldW || y < 0 || y >= WorldH) return Stone;
        return tiles[y * WorldW + x];
    }

    bool SolidAt(int x, int y) { return Solid(TileAt(x, y)); }

    byte WallAt(int x, int y)
    {
        if (x < 0 || x >= WorldW || y < 0 || y >= WorldH) return Air;
        return walls[y * WorldW + x];
    }

    bool HasWall(int x, int y)
    {
        if (x < 0 || x >= WorldW) return true;
        if (y < 0) return true;
        if (y >= WorldH) return false;
        return walls[y * WorldW + x] != 0;
    }

    // held up by: the block under your feet, the wall behind you, or the edge you are standing on
    bool Supported(int x, int y)
    {
        if (SolidAt(x, y - 1)) return true;
        if (HasWall(x, y)) return true;
        if (SolidAt(x - 1, y - 1)) return true;
        if (SolidAt(x + 1, y - 1)) return true;
        return false;
    }

    bool CanClimb(int tx, int ty)
    {
        return HasWall(cx, cy) || HasWall(cx, ty) || HasWall(tx, ty) || HasWall(cx - 1, ty) || HasWall(cx + 1, ty);
    }

    // =========================================================
    //  SPRITES
    // =========================================================
    void LoadSprites()
    {
        tileSprites = new Sprite[TileNames.Length];
        var atlas = Resources.Load<Texture2D>("Art/tiles");
        if (atlas == null) Debug.LogError("missing Art/tiles atlas");
        else
        {
            atlas.filterMode = FilterMode.Point;
            for (int i = 1; i < TileNames.Length; i++)
                tileSprites[i] = Sprite.Create(atlas, new Rect((i - 1) * 16, 0, 16, 16), new Vector2(0.5f, 0.5f), Ppu, 0, SpriteMeshType.FullRect);
        }

        var heroTex = Resources.Load<Texture2D>("Art/hero-poses-16");
        if (heroTex == null) { Debug.LogError("missing Art/hero-poses"); return; }
        heroTex.filterMode = FilterMode.Point;          // no smoothing: the pixels must stay hard
        heroTex.wrapMode = TextureWrapMode.Clamp;
        heroTex.anisoLevel = 0;
        // The rects are DERIVED from the texture, never hard-coded: if the import changes the sheet
        // size, the log says so instead of the hero silently drawing cropped or not at all.
        if (heroTex.width % HeroCellPx != 0 || heroTex.height < HeroCellPx * 3)
        {
            Debug.LogError("hero sheet is " + heroTex.width + "x" + heroTex.height +
                           " - need width % " + HeroCellPx + " == 0 and at least 3 rows of " + HeroCellPx);
            return;
        }
        int heroTopRowY = heroTex.height - HeroCellPx;   // Unity rects are bottom-origin: row 0 is the TOP row
        hero = new Sprite[HeroPoseCount];
        for (int i = 0; i < HeroPoseCount; i++)
        {
            var hr = new Rect(i * HeroCellPx, heroTopRowY, HeroCellPx, HeroCellPx);
            hero[i] = Sprite.Create(heroTex, hr, new Vector2(0.5f, 0f), HeroPpu, 0, SpriteMeshType.FullRect);
        }
        Debug.Log("hero poses: " + hero.Length + " from " + heroTex.width + "x" + heroTex.height +
                  " cells of " + HeroCellPx + " at ppu " + HeroPpu);
    }

    // =========================================================
    //  SAVE / LOAD - the ONE place GameSave.cs is wired into the game
    // =========================================================
#if OMEGA_NO_SAVE
    public void SaveRun() { }
    public void DeleteSave() { }
    bool TryLoad() { return false; }
#else
    public void SaveRun()
    {
        GameSave.Save(tiles, walls, WorldW, WorldH, cx, cy, px, py, (int)stage, depth, inv);
    }

    public void DeleteSave() { GameSave.Delete(); }

    bool TryLoad()
    {
        int lx, ly, lstage, ldepth;
        float lpx, lpy;
        if (!GameSave.Load(tiles, walls, WorldW, WorldH, out lx, out ly, out lpx, out lpy, out lstage, out ldepth, inv))
            return false;
        cx = lx; cy = ly;
        px = lpx; py = lpy;
        vx = px; vy = py;
        velX = 0f; velY = 0f;
        stage = (Stage)lstage;
        depth = ldepth;
        InvalidateTiles();         // the saved tiles replace the generated ones: rebuild the meshes
        BuildChunk();
        Debug.Log("save loaded: cell " + cx + "," + cy + " stage " + stage);
        return true;
    }
#endif

    void OnApplicationQuit() { SaveRun(); }
    void OnApplicationPause(bool paused) { if (paused) SaveRun(); }

    // =========================================================
    //  ENEMIES - the ONE place Enemy.cs is wired into the game
    // =========================================================
    static readonly Rect[] EnemyRects =
    {
        new Rect(0f,   0f, 32f, 40f),    // grunt idle
        new Rect(32f,  0f, 32f, 40f),    // grunt attack
        new Rect(64f,  0f, 32f, 40f),    // crawler idle
        new Rect(96f,  0f, 32f, 40f),    // crawler attack
        new Rect(128f, 0f, 32f, 40f),    // wisp idle
        new Rect(160f, 0f, 32f, 40f)     // wisp attack
    };
    const int EnemyCount = 6;
    const float EnemySpawnMin = 8f;       // cells from the spawn column
    const float EnemySpawnMax = 17f;
    const float RespawnInvuln = 1.5f;     // seconds of grace after a respawn
    const int   NightEnemyMax = 10;       // how many may be alive at once at night
    const float NightSpawnEvery = 8f;     // seconds between night spawns
    Sprite[] enemyFrames;                 // kept so night waves can spawn without reloading
    float nightSpawnT;
    const float DeathCardTime = 2.2f;     // how long the death card stays up
    const float SwingTime = 0.18f;        // how long the swing pose holds
    float invulnT;
    float swingT;                         // > 0 while the swing pose is showing
    float deadT;                          // > 0 while the death card is up
    string killerName = "";

    public static OmegaSurvival I;

#if !OMEGA_NO_ENEMIES
    readonly List<Enemy> enemies = new List<Enemy>();
    const float PlayerHitRange = 1.7f;   // cells, how far a swing reaches
    const float PlayerHitDamage = 12f;
    const float PlayerHitHeight = 1.8f;  // cells, vertical tolerance of a swing

    Enemy EnemyInFront()
    {
        for (int i = 0; i < enemies.Count; i++)
        {
            var e = enemies[i];
            if (e == null || e.Dead) continue;
            Vector2 f = e.Feet;
            if (Mathf.Abs(f.y - py) > PlayerHitHeight) continue;
            float dx = f.x - px;
            if (Mathf.Abs(dx) > PlayerHitRange) continue;
            if ((dx >= 0f) == facingRight) return e;
        }
        return null;
    }
#else
    object EnemyInFront() { return null; }   // enemies disabled: nothing is ever in front
#endif

    public Vector2 PlayerFeet() { return new Vector2(px, py); }
    public bool SolidCellAt(int x, int y) { return SolidAt(x, y); }

    public void DamagePlayer(float amount)
    {
        if (invulnT > 0f || deadT > 0f) return;
        health -= amount;
        invulnT = 0.35f;
        if (health <= 0f)
        {
            health = MaxHealth;
            killerName = NearestEnemyName();
            deadT = DeathCardTime;
            invulnT = DeathCardTime + RespawnInvuln;
        }
    }

    // runs once per death, never per frame
    string NearestEnemyName()
    {
#if OMEGA_NO_ENEMIES
        return "";
#else
        Enemy best = null;
        float bd = float.MaxValue;
        Vector2 me = new Vector2(px, py);
        for (int i = 0; i < enemies.Count; i++)
        {
            var e = enemies[i];
            if (e == null || e.Dead) continue;
            float d = (e.Feet - me).sqrMagnitude;
            if (d < bd) { bd = d; best = e; }
        }
        return best == null ? "" : best.kind.ToString();
#endif
    }

    // =========================================================
    //  INVENTORY STRIP - in the gap between the d-pad and the action pad
    // =========================================================
#if OMEGA_NO_INVENTORY
    void DrawInventory() { }
#else
    static byte IconTile(Inventory.Item it)
    {
        switch (it)
        {
            case Inventory.Item.Wood:    return Trunk;      // the trunk tile is the wood icon
            case Inventory.Item.Stone:   return Stone;
            case Inventory.Item.Dirt:    return Dirt;
            case Inventory.Item.Table:   return Table;
        }
        return 0;                                           // pickaxe and meat have no tile
    }

    static Color IconColor(Inventory.Item it)
    {
        switch (it)
        {
            case Inventory.Item.Pickaxe: return new Color(0.62f, 0.65f, 0.70f, 1f);
            case Inventory.Item.Meat:    return new Color(0.72f, 0.26f, 0.24f, 1f);
        }
        return new Color(0.30f, 0.30f, 0.34f, 1f);
    }

    void DrawSpriteIn(Rect r, Sprite sp)
    {
        if (sp == null || sp.texture == null) return;
        Rect tr = sp.textureRect;
        if (tr.width <= 0f || tr.height <= 0f) return;
        var uv = new Rect(tr.x / sp.texture.width, tr.y / sp.texture.height,
                          tr.width / sp.texture.width, tr.height / sp.texture.height);
        GUI.DrawTextureWithTexCoords(r, sp.texture, uv);
    }

    void DrawInventory()
    {
        // Measured from the real pad rects, never from a guess: the strip lives in the gap
        // between the d-pad and the action pad, with a 4 px margin on each side.
        if (pads == null || pads.Length < 5) return;
        if (pads[3].r.width <= 0f || pads[4].r.width <= 0f) return;   // pads not laid out yet

        float left = pads[3].r.xMax + 5f;    // +1 for the slot border drawn outside r: 4 px of clear space
        float right = pads[4].r.x - 5f;
        float avail = right - left;
        if (avail < 40f) return;                                     // no room: draw nothing rather than cover a button

        float gap = 4f;
        int cols = Inventory.SlotCount;
        int rows = 1;
        float cell = (avail - gap * (cols - 1)) / cols;
        if (cell > 40f) cell = 40f;
        if (cell < 30f)                                              // too tight for one row: 3 + 3
        {
            cols = 3;
            rows = 2;
            cell = (avail - gap * (cols - 1)) / cols;
            if (cell > 34f) cell = 34f;
            if (cell < 18f) return;
        }

        float totalH = cell * rows + gap * (rows - 1);
        float y0 = pads[4].r.yMax - totalH;                          // bottom aligned with the action pad
        if (y0 < 0f) y0 = 0f;

        for (int i = 0; i < Inventory.SlotCount; i++)
        {
            int c = i % cols;
            int rrow = i / cols;
            var r = new Rect(left + c * (cell + gap), y0 + rrow * (cell + gap), cell, cell);
            DrawRect(new Rect(r.x - 1f, r.y - 1f, r.width + 2f, r.height + 2f), new Color(0.86f, 0.88f, 0.92f, 0.80f));
            DrawRect(r, new Color(0.02f, 0.02f, 0.03f, 0.78f));

            var it = (Inventory.Item)i;
            byte t = IconTile(it);
            if (t != 0 && tileSprites != null && t < tileSprites.Length && tileSprites[t] != null)
                DrawSpriteIn(new Rect(r.x + cell * 0.16f, r.y + cell * 0.16f, cell * 0.68f, cell * 0.68f), tileSprites[t]);
            else
                DrawRect(new Rect(r.x + cell * 0.30f, r.y + cell * 0.30f, cell * 0.40f, cell * 0.40f), IconColor(it));

            int n = inv.Get(it);
            float h = cell * 0.40f;
            float x = r.x + r.width - 3f;
            DrawNum(n.ToString(), ref x, r.y + r.height - h - 1f, h);
        }
    }
#endif

    void DrawDeathCard()
    {
        float bh = Screen.height;
        DrawRect(new Rect(0f, 0f, Screen.width, bh), new Color(0.12f, 0.02f, 0.02f, 0.72f));
        float h = bh * 0.13f;
        float x = Screen.width * 0.62f;
        DrawWord("died", ref x, bh * 0.28f, h);
        float x2 = Screen.width * 0.62f;
        DrawWord("killed_by", ref x2, bh * 0.28f + h * 1.35f, h * 0.55f);
        if (stCenter != null)
        {
            int old = stCenter.fontSize;
            stCenter.fontSize = Mathf.RoundToInt(h * 0.45f);
            GUI.Label(new Rect(0f, bh * 0.28f + h * 2.05f, Screen.width, h), killerName, stCenter);
            stCenter.fontSize = old;
        }
    }

    void Respawn()
    {
        cx = spawnX;
        cy = SurfaceCol(spawnX) + 1;
        px = cx + 0.5f;
        py = cy;
        vx = px; vy = py;                 // visual feet, so the sprite does not slide in
        velX = 0f; velY = 0f;
        stepping = false; stepT = 0f;
        invulnT = RespawnInvuln;
    }

    void SpawnEnemies()
    {
        var tex = Resources.Load<Texture2D>("Art/enemies");
        if (tex == null) { Debug.LogWarning("missing Art/enemies - no enemies this run"); return; }
        tex.filterMode = FilterMode.Point;
        tex.wrapMode = TextureWrapMode.Clamp;
        var frames = new Sprite[EnemyRects.Length];
        for (int i = 0; i < EnemyRects.Length; i++)
            frames[i] = Sprite.Create(tex, EnemyRects[i], new Vector2(0.5f, 0f), HeroPpu, 0, SpriteMeshType.FullRect);
        enemyFrames = frames;                 // night waves reuse them

        for (int i = 0; i < EnemyCount; i++)
        {
            int side = (i % 2 == 0) ? 1 : -1;
            float f = (i + 1) / (float)(EnemyCount + 1);
            int ex = spawnX + side * Mathf.RoundToInt(EnemySpawnMin + (EnemySpawnMax - EnemySpawnMin) * f);
            if (ex < 2 || ex > WorldW - 3) continue;
            int ey = SurfaceCol(ex) + 1;
            if (SolidAt(ex, ey)) continue;

            var go = new GameObject("Enemy" + i);
            var e = go.AddComponent<Enemy>();
            int kindIdx = (i % 3) * 2;
            e.kind = (Enemy.Kind)(i % 3);
            e.solidAt = SolidAt;
            e.targetPos = PlayerFeet;
            e.hitTarget = DamagePlayer;
            e.died = OnEnemyDied;
            e.maxHealth = 30f + 10f * (i % 3);
            e.moveSpeed = 2.0f + 0.5f * (i % 3);
            e.attackDamage = 6f + 2f * (i % 3);
            e.Setup(frames[kindIdx], frames[kindIdx + 1], ex + 0.5f, ey);
            enemies.Add(e);
        }
        Debug.Log("enemies spawned: " + EnemyCount);
    }

#if !OMEGA_NO_ENEMIES
    void OnEnemyDied(Enemy e)
    {
        enemies.Remove(e);
    }
#endif

    void BuildCamera()
    {
        var camGo = new GameObject("Main Camera");
        camGo.tag = "MainCamera";
        cam = camGo.AddComponent<Camera>();
        cam.orthographic = true;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.42f, 0.63f, 0.82f);
        cam.nearClipPlane = -10f;
        cam.farClipPlane = 50f;
        cam.transform.position = new Vector3(0f, 0f, -10f);
        FitCamera();
        DontDestroyOnLoad(camGo);
    }

    void FitCamera()
    {
        // 10.4 tiles tall, and never narrower than 14 tiles wide
        float halfH = 3.1f;                                  // ~6 tiles tall: sky is a thin top strip
        float halfW = halfH * cam.aspect;
        if (halfW < 5.5f) halfH = Mathf.Min(5.5f, 5.5f / Mathf.Max(0.2f, cam.aspect));
        cam.orthographicSize = halfH;
    }

    void BuildChunk()
    {
        var atlas = Resources.Load<Texture2D>("Art/tiles");
        if (atlas == null) { Debug.LogError("missing Art/tiles atlas"); return; }
        atlasBuf = atlas.GetPixels32();
        atlasW = atlas.width;

        chunkTex = new Texture2D(ChunkW * 16, ChunkH * 16, TextureFormat.RGBA32, false);
        chunkTex.filterMode = FilterMode.Point;
        chunkTex.wrapMode = TextureWrapMode.Clamp;
        chunkBuf = new Color32[ChunkW * 16 * ChunkH * 16];

        var go = new GameObject("Terrain");
        DontDestroyOnLoad(go);
        chunkSr = go.AddComponent<SpriteRenderer>();
        chunkSr.sortingOrder = -10;
        chunkSr.sprite = Sprite.Create(chunkTex, new Rect(0, 0, chunkTex.width, chunkTex.height), new Vector2(0f, 0f), Ppu, 0, SpriteMeshType.FullRect);
    }

    void BuildMountains()
    {
        mountains = new SpriteRenderer[2][];
        var root = new GameObject("Mountains");
        DontDestroyOnLoad(root);
        var tex = Resources.Load<Texture2D>(MountainAtlas);
        if (tex != null) tex.filterMode = FilterMode.Point;
        for (int m = 0; m < 2; m++)
        {
            Sprite sp = null;
            if (tex != null)
            {
                float y0 = m == 0 ? tex.height * 0.5f : 0f;
                sp = Sprite.Create(tex, new Rect(0, y0, tex.width, tex.height * 0.5f), new Vector2(0f, 0f), Ppu, 0, SpriteMeshType.FullRect);
            }
            mountains[m] = new SpriteRenderer[MountainCopies];
            for (int i = 0; i < MountainCopies; i++)
            {
                var go = new GameObject("m");
                go.transform.SetParent(root.transform, false);
                var sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = sp;
                sr.sortingOrder = m == 0 ? -40 : -35;
                sr.enabled = sp != null;
                mountains[m][i] = sr;
            }
        }
    }

    void BuildClouds()
    {
        var tex = Resources.Load<Texture2D>("Art/clouds");
        Sprite sp = null;
        if (tex != null)
        {
            tex.filterMode = FilterMode.Point;
            sp = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0f, 0.5f), Ppu, 0, SpriteMeshType.FullRect);
        }
        var root = new GameObject("Clouds");
        DontDestroyOnLoad(root);
        clouds = new SpriteRenderer[CloudCount];
        for (int i = 0; i < CloudCount; i++)
        {
            var go = new GameObject("c");
            go.transform.SetParent(root.transform, false);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sp;
            sr.sortingOrder = -30;
            sr.enabled = sp != null;
            clouds[i] = sr;
        }
    }

    void BuildRain()
    {
        rainX = new float[RainCount];
        rainY = new float[RainCount];
        rainSpd = new float[RainCount];
        for (int i = 0; i < RainCount; i++)
        {
            rainX[i] = (i * 0.6180339f) % 1f;
            rainY[i] = ((i * 0.377f) + 0.13f) % 1f;
            rainSpd[i] = 0.55f + ((i * 37) % 11) * 0.06f;
        }
    }

    void SpawnPlayer()
    {
        var go = new GameObject("Player");
        playerSr = go.AddComponent<SpriteRenderer>();
        playerSr.sortingOrder = 10;
        DontDestroyOnLoad(go);

        // fixed start: the middle of the map, on the first column with no tree in the way
        int x = WorldW / 2;
        for (int d = 0; d < 40; d++)
        {
            int xx = WorldW / 2 + d;
            if (xx >= WorldW - 2) break;
            int s = SurfaceCol(xx);
            if (TileAt(xx, s + 1) == Air && TileAt(xx, s) == Grass) { x = xx; break; }
        }
        spawnX = x;                       // the column actually used, for respawn
        // a few trees either side of the start, so the opening frame is never empty.
        // Nothing inside +1..+6: the player walks into open ground first (main, 08:57).
        int[] offsets = { -11, -6, 13, 18, 24 };
        foreach (int o in offsets)
        {
            int tx = x + o;
            if (tx < 2 || tx > WorldW - 3) continue;
            int ts = SurfaceCol(tx);
            if (TileAt(tx, ts + 1) != Air) continue;
            int th = 2 + (int)(Hash(tx * 7) % 3);      // trees of different heights, not a row of clones
            for (int i = 1; i <= th; i++)
                if (ts + i < WorldH) tiles[(ts + i) * WorldW + tx] = Trunk;
        }

        // A clear, flat corridor in front of the player: six empty cells, no tree, no step.
        // The first ten seconds must teach movement, not stop the player against a trunk.
        int baseS = SurfaceCol(x);
        for (int d = 1; d <= 12; d++)
        {
            int tx = x + d;
            if (tx < 2 || tx > WorldW - 3) continue;
            for (int y = baseS + 1; y <= baseS + 12 && y < WorldH; y++) tiles[y * WorldW + tx] = Air;   // no trunk, no step up
            for (int y = baseS; y > baseS - 12 && y >= 1; y--)
            {
                if (tiles[y * WorldW + tx] == Air) tiles[y * WorldW + tx] = Dirt;                      // no hole to fall in
                walls[y * WorldW + tx] = tiles[y * WorldW + tx];
            }
            tiles[baseS * WorldW + tx] = Grass;
            walls[baseS * WorldW + tx] = Grass;
        }
        if (surfCache != null)                 // the cache was built before the corridor was cut
            for (int d = 0; d <= 12; d++)
            {
                int tx = x + d;
                if (tx >= 0 && tx < WorldW) surfCache[tx] = baseS;
            }
        InvalidateTiles();                     // the corridor must be painted, not just stored

        cx = x; cy = baseS + 1;                 // baseS was read before the cache was dropped
        fx = cx; fy = cy;
        stepping = false; stepT = 0f;
        vx = cx + 0.5f; vy = cy;
        px = cx + 0.5f; py = cy; velX = 0f; velY = 0f; onGround = false;
        if (cam != null) cam.transform.position = new Vector3(vx, vy - 1.15f, -10f);
    }

    // =========================================================
    //  UPDATE
    // =========================================================
    void Update()
    {
        float dt = Time.deltaTime;
        if (dt > DtClamp) dt = DtClamp;
        animT += dt;

        if (swingT > 0f) swingT -= dt;

        // dead: the world keeps drawing, the player does not move, the card counts down
        if (deadT > 0f)
        {
            deadT -= dt;
            if (deadT <= 0f) { deadT = 0f; Respawn(); }
            UpdateVisual();
            UpdateSprite();
            UpdateCamera(dt);
            UpdateMountains();
            DrawTerrain();
            UpdateRain(dt);
            return;
        }

        ReadInput();

        // hold time is measured once per FRAME, not once per step: it used to be incremented inside
        // TickMove (which runs once per step), so RunAfter = 0.35 s really took ~21 steps (~6 s) and
        // the run never came on during a normal hold. One place only - never add it twice.
        if (heldDir >= 0) moveHeld += dt;
        else moveHeld = 0f;

        if (actPressed) { actPressed = false; DoAct(); }
        StepPhysics(dt);
        TickDig(dt);

        UpdateVisual();
        UpdateSprite();
        UpdateCamera(dt);
        UpdateMountains();
        DrawTerrain();
        UpdateRain(dt);

        if (toastT > 0f) toastT -= dt;
        if (invulnT > 0f) invulnT -= dt;

        depth = SurfaceAt(cx) - cy;   // depth is measured from the ground you are standing on, not a global row
        if (stage == Stage.GatherWood && wood >= 8) { stage = Stage.CraftTable; ShowToast(ToastKind.EightWood); }
        if (stage == Stage.DigDeep && depth >= 40) { stage = Stage.CraftPickaxe; ShowToast(ToastKind.Deep40); }

        fpsSmooth = Mathf.Lerp(fpsSmooth, 1f / Mathf.Max(FpsMinDt, dt), FpsLerpK);
        msSmooth = Mathf.Lerp(msSmooth, dt * MsPerSec, FpsLerpK);
        fpsTimer += dt;
        if (fpsTimer > FpsLogEvery) { fpsTimer = 0f; Debug.Log("FPS " + fpsSmooth.ToString("0.0") + "  ms " + msSmooth.ToString("0.0") + "  cell " + cx + "," + cy); }
    }

    // =========================================================
    //  PHYSICS MOVEMENT (the HTML5 feel: gravity, jump, wall climb)
    // =========================================================
    bool SolidCell(int x, int y)
    {
        byte t = TileAt(x, y);
        return t != Air && t != Water;
    }

    bool BoxHits(float bx, float by)
    {
        float l = bx - HeroW * 0.5f + 0.02f, r = bx + HeroW * 0.5f - 0.02f;
        float b = by + 0.02f, tp = by + HeroH - 0.02f;
        int x0 = Mathf.FloorToInt(l), x1 = Mathf.FloorToInt(r);
        int y0 = Mathf.FloorToInt(b), y1 = Mathf.FloorToInt(tp);
        for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
                if (SolidCell(x, y)) return true;
        return false;
    }

    bool WallAtSide(float side)
    {
        int x = Mathf.FloorToInt(px + side * (HeroW * 0.5f + 0.10f));
        int y0 = Mathf.FloorToInt(py + 0.10f), y1 = Mathf.FloorToInt(py + HeroH - 0.10f);
        for (int y = y0; y <= y1; y++) if (SolidCell(x, y)) return true;
        return false;
    }

    void StepPhysics(float dt)
    {
        float dirX = heldDir == 2 ? -1f : (heldDir == 3 ? 1f : 0f);
        float speed = moveHeld > RunAfter ? RunSpeed : MoveSpeed;
        velX = dirX * speed;
        if (dirX != 0f) facingRight = dirX > 0f;

        onGround = BoxHits(px, py - 0.03f);

        // gravity first, then the jump and the climb override it - so both keep their exact HTML5 speed
        velY -= Gravity * dt;
        if (velY < -MaxFall) velY = -MaxFall;

        bool up = heldDir == 0;
        if (up && !upHeldLast && onGround)
        {
            velY = JumpVel;                       // one press = one jump (2.44 cells high)
            onGround = false;
        }
        else if (up && !onGround && (WallAtSide(-1f) || WallAtSide(1f)))
        {
            velY = ClimbSpeed;                    // holding UP against a wall climbs it (4.75 cells/s)
        }
        upHeldLast = up;

        // X: move, or dig the block we are pushing into
        float nx = px + velX * dt;
        if (!BoxHits(nx, py)) px = nx;
        else
        {
            int tx = Mathf.FloorToInt(nx + (velX > 0f ? HeroW * 0.5f : -HeroW * 0.5f));
            int ty = Mathf.FloorToInt(py + HeroH * 0.55f);
            byte t = TileAt(tx, ty);
            if (t != Air && t != Water) StartDig(tx, ty, velX > 0f ? 1 : -1, 0);
            velX = 0f;
        }

        // Y: move, land on top of the block below, or bump the ceiling
        float ny = py + velY * dt;
        if (!BoxHits(px, ny)) py = ny;
        else
        {
            if (velY < 0f) py = Mathf.Floor(ny) + 1f;
            else py = Mathf.Floor(ny);
            velY = 0f;
        }

        // DOWN mines the block under the feet (the hole is entered by falling, not by teleporting)
        if (heldDir == 1)
        {
            int bx = Mathf.FloorToInt(px), by = Mathf.FloorToInt(py) - 1;
            if (SolidCell(bx, by)) StartDig(bx, by, 0, -1);
        }

        cx = Mathf.FloorToInt(px);
        cy = Mathf.FloorToInt(py);
    }

    void TickMove()
    {
        if (actPressed) { actPressed = false; DoAct(); return; }
        if (heldDir >= 0)
        {
            DirVec(heldDir, out int dx, out int dy);
            TryGo(dx, dy);
            return;
        }
        moveHeld = 0f;
        // nothing under you, nothing behind you: you fall
        if (!Supported(cx, cy) && cy > 1) StepTo(cx, cy - 1, FallStep, 2);
    }

    static void DirVec(int dir, out int dx, out int dy)
    {
        dx = 0; dy = 0;
        if (dir == 0) dy = 1;
        else if (dir == 1) dy = -1;
        else if (dir == 2) dx = -1;
        else if (dir == 3) dx = 1;
    }

    bool IsOutdoors(int x, int y)
    {
        // in the open = the player stands above the top ground row of his own column (not inside a tunnel or a hole)
        return y > SurfaceCol(x);
    }

    void TryGo(int dx, int dy)
    {
        int tx = cx + dx, ty = cy + dy;
        if (tx < 1 || tx > WorldW - 2 || ty < 1 || ty > WorldH - 2) return;

        byte t = TileAt(tx, ty);
        if (t != Air && t != Water)
        {
            bool chop = (t == Trunk || t == Table);      // trees and tables are always chopped, in the open or underground
            if (!chop && dy == 0 && IsOutdoors(cx, cy))
            {
                // on the surface you WALK, you do not dig: one block up is a step, anything higher blocks you
                if (TileAt(tx, ty + 1) == Air && TileAt(tx, ty + 2) == Air) StepTo(tx, ty + 1, ClimbStep, 1);
                return;
            }
            StartDig(tx, ty, dx, dy);                    // underground (or digging down) the way through is dug
            return;
        }

        if (dy == 1)
        {
            if (!CanClimb(tx, ty)) return;      // no wall to hold: you cannot climb open air
            StepTo(tx, ty, ClimbStep, 1);
            return;
        }
        if (dy == -1) { StepTo(tx, ty, ClimbStep, 1); return; }
        StepTo(tx, ty, moveHeld > RunAfter ? RunStep : WalkStep);
    }

    void StepTo(int nx, int ny, float dur, int kind = 0)
    {
        fx = cx; fy = cy;
        cx = nx; cy = ny;
        stepDur = Mathf.Max(0.02f, dur);
        stepping = true;          // stepT is owned by the update loop, so the leftover time survives
        stepKind = kind;
    }

    // =========================================================
    //  DIGGING
    // =========================================================
    float Hardness(byte t)
    {
        switch (t)
        {
            case Grass: case Dirt: case Sand: return 0.35f;   // HTML5 hard 0.35
            case Trunk: return 0.5f;
            case Table: return 0.2f;
            case Stone: return hasPickaxe ? 0.85f : 1.0f;     // HTML5 hard 0.85
            case DeepStone: return hasPickaxe ? 1.9f : 2.0f;   // HTML5 hard 1.9
            default: return 0.3f;
        }
    }

    void StartDig(int tx, int ty, int dx, int dy)
    {
        if (digDur > 0f) return;
        digX = tx; digY = ty;
        digDir = dy == 1 ? 0 : (dy == -1 ? 1 : (dx < 0 ? 2 : 3));
        digProg = 0f;
        digDur = Hardness(TileAt(tx, ty));
        if (dx != 0) facingRight = dx > 0;
    }

    void TickDig(float dt)
    {
        if (digDur <= 0f) return;
        if (heldDir != digDir) { digDur = 0f; digProg = 0f; return; }   // let go and the work stops

        digProg += dt;
        if (digProg < digDur) return;

        byte t = TileAt(digX, digY);
        tiles[digY * WorldW + digX] = Air;
        if (t == Trunk)
        {
            // the rest of the tree comes down with it, so nothing is left floating
            for (int yy = digY + 1; yy < WorldH && TileAt(digX, yy) == Trunk; yy++)
            {
                tiles[yy * WorldW + digX] = Air;
                wood++;
            }
        }
        InvalidateTiles();
        Collect(t);

        bool below = (digX == cx && digY == cy - 1);
        digDur = 0f; digProg = 0f;
        if (below) StepTo(cx, cy - 1, FallStep, 2);       // you dig the ground under you and step into the hole
    }

    void Collect(byte t)
    {
        if (t == Trunk) { wood++; ShowToast(ToastKind.GotWood, wood); return; }
        if (t == Stone || t == DeepStone) { stone++; ShowToast(ToastKind.GotStone, stone); return; }
        if (t == Table) { wood += 4; ShowToast(ToastKind.GotTable); return; }
        dirt++; ShowToast(ToastKind.GotDirt, dirt);
    }

    void InvalidateTiles() { chunkX = int.MinValue; }

    // =========================================================
    //  INPUT: four directions, no jump
    // =========================================================
    void LayoutPads()
    {
        float s = Mathf.Clamp(Screen.width * 0.11f, 44f, 96f);
        float gap = Mathf.Max(5f, s * 0.12f);
        float m = Mathf.Max(9f, s * 0.18f);
        float by = Screen.height - s - m;

        pads[0] = NewPad(0, new Rect(m + s + gap, by - s - gap, s, s));   // up
        pads[1] = NewPad(1, new Rect(m + s + gap, by, s, s));             // down
        pads[2] = NewPad(2, new Rect(m, by, s, s));                       // left
        pads[3] = NewPad(3, new Rect(m + (s + gap) * 2f, by, s, s));      // right
        float aw = s * 1.55f;                                             // the action pad is wider so CRAFT / PLACE fit on one line
        pads[4] = NewPad(4, new Rect(Screen.width - aw - m, by, aw, s));   // action
    }

    static Pad NewPad(int dir, Rect r) { Pad p; p.r = r; p.dir = dir; return p; }

    static bool loggedInputMode;   // one log line, not one per frame

    void ReadInput()
    {
        LayoutPads();
        int dir = -1;
        bool act = false;

        // The legacy Input class only exists when Active Input Handling includes the old manager.
        // Unity defines ENABLE_LEGACY_INPUT_MANAGER in that case, so this compiles and runs either
        // way instead of throwing InvalidOperationException on the first frame (see API-REVIEW.md).
        // Said once, out loud, so the first build log tells us which state we are in.
        if (!loggedInputMode)
        {
            loggedInputMode = true;
#if ENABLE_LEGACY_INPUT_MANAGER
            Debug.Log("legacy input ON - keyboard works");
#else
            Debug.Log("legacy input OFF - pads only, no keyboard");
#endif
        }
#if ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetKey(KeyCode.LeftArrow) || Input.GetKey(KeyCode.A)) dir = 2;
        if (Input.GetKey(KeyCode.RightArrow) || Input.GetKey(KeyCode.D)) dir = 3;
        if (Input.GetKey(KeyCode.UpArrow) || Input.GetKey(KeyCode.W)) dir = 0;
        if (Input.GetKey(KeyCode.DownArrow) || Input.GetKey(KeyCode.S)) dir = 1;
        if (Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.E)) act = true;

        int tc = Input.touchCount;
        for (int i = 0; i < tc; i++)
        {
            var t = Input.GetTouch(i);
            if (t.phase == TouchPhase.Ended || t.phase == TouchPhase.Canceled) continue;
            Vector2 p = new Vector2(t.position.x, Screen.height - t.position.y);
            for (int k = 0; k < 5; k++)
            {
                if (!pads[k].r.Contains(p)) continue;
                if (k == 4) { if (t.phase == TouchPhase.Began) act = true; }
                else dir = pads[k].dir;
            }
        }
        if (tc == 0 && Input.GetMouseButton(0))
        {
            Vector2 p = new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y);
            for (int k = 0; k < 5; k++)
            {
                if (!pads[k].r.Contains(p)) continue;
                if (k == 4) { if (Input.GetMouseButtonDown(0)) act = true; }
                else dir = pads[k].dir;
            }
        }
#endif

        // IMGUI pad input wins when it is set: it does not need the legacy Input class at all
        if (padHeld >= 0) dir = padHeld;
        if (padAct) { act = true; padAct = false; }

        heldDir = dir;
        if (act) actPressed = true;
    }

    // Pads from IMGUI events, so a build with the new Input System only still plays.
    // Single pointer here; the legacy touch loop handles multi-touch when it is available.
    void HandlePadEvents()
    {
        var e = Event.current;
        if (e == null) return;
        if (e.type == EventType.MouseDown || e.type == EventType.MouseDrag)
        {
            Vector2 p = e.mousePosition;
            for (int k = 0; k < 5; k++)
            {
                if (pads[k].r.width <= 0f) continue;
                if (!pads[k].r.Contains(p)) continue;
                if (k == 4) { if (e.type == EventType.MouseDown) padAct = true; }
                else padHeld = pads[k].dir;
                e.Use();
                return;
            }
            if (e.type == EventType.MouseDrag) padHeld = -1;   // dragged off the pad
        }
        else if (e.type == EventType.MouseUp)
        {
            padHeld = -1;
        }
    }

    // =========================================================
    //  ACT: craft the table, place it, craft the pickaxe
    // =========================================================
    string ActLabel()
    {
        switch (stage)
        {
            case Stage.CraftTable: return L.Craft();
            case Stage.PlaceTable: return L.Place();
            case Stage.CraftPickaxe: return L.Craft();
            default: return L.Use();
        }
    }

    void DoAct()
    {
#if !OMEGA_NO_ENEMIES
        var foe = EnemyInFront();
        if (foe != null)
        {
            foe.TakeDamage(PlayerHitDamage, px);
            swingT = SwingTime;              // UpdateSprite holds the chop pose while this runs
            return;
        }
#endif
        if (stage == Stage.CraftTable)
        {
            if (wood < 8) { ShowToast(ToastKind.Need8Wood, wood); return; }
            wood -= 8;
            stage = Stage.PlaceTable;
            ShowToast(ToastKind.Crafted);
            return;
        }
        if (stage == Stage.PlaceTable)
        {
            int d = facingRight ? 1 : -1;
            int tx = cx + d, ty = cy;
            if (TileAt(tx, ty) != Air) { ShowToast(ToastKind.NoRoom); return; }
            tiles[ty * WorldW + tx] = Table;
            stage = Stage.DigDeep;
            InvalidateTiles();
            ShowToast(ToastKind.Placed);
            return;
        }
        if (stage == Stage.CraftPickaxe)
        {
            if (wood < 5 || stone < 3) { ShowToast(ToastKind.NeedPick, wood, stone); return; }
            wood -= 5; stone -= 3;
            hasPickaxe = true;
            stage = Stage.Done;
            ShowToast(ToastKind.PickMade);
            return;
        }
        ShowToast(ToastKind.Nothing);
    }

    void ShowToast(ToastKind k, int a = 0, int b = 0) { toastKind = k; toastA = a; toastB = b; toastT = 1.8f; }

    // =========================================================
    //  VISUALS
    // =========================================================
    void UpdateVisual()
    {
        vx = px;
        vy = py;
    }

    void UpdateSprite()
    {
        if (hero == null || hero.Length < 7) return;

        int pose;
        bool moving = Mathf.Abs(velX) > 0.1f;
        if (swingT > 0f)                  pose = HeroChop;      // the swing owns the pose while it lasts
        else if (digDur > 0f)                  pose = (TileAt(digX, digY) == Trunk) ? HeroChop : HeroDig;
        else if (!onGround && velY > 0.1f) pose = HeroClimb;
        else if (!onGround)                pose = HeroRun;
        else if (moving)                  pose = (moveHeld > RunAfter) ? HeroRun
                                              : ((Mathf.FloorToInt(animT * 8f) & 1) == 0 ? HeroWalk1 : HeroWalk2);
        else if (moveHeld > RunAfter)     pose = HeroRun;      // still holding the direction: he is running
        else                              pose = HeroStand;

        if (pose != curPose)
        {
            curPose = pose;
            playerSr.sprite = hero[pose];
        }
        playerSr.flipX = !facingRight;
        playerSr.transform.position = new Vector3(vx, vy, 0f);
    }

    void UpdateCamera(float dt)
    {
        float halfH = cam.orthographicSize;
        float targetY = vy - 1.15f;                // camera below the player: sky is a thin strip
        Vector3 want = new Vector3(vx, targetY, -10f);
        Vector3 cp = Vector3.Lerp(cam.transform.position, want, 1f - Mathf.Exp(-9f * dt));

        float halfW = halfH * cam.aspect;
        // The hero jumps 2.44 cells; the camera lerp lags, so he used to climb into the HUD.
        // Hard rule: his centre never goes above 28% of the screen height (head stays under the 15% strip).
        float ppuNow = Screen.height / (2f * halfH);
        float minHeroY = Screen.height * 0.28f;
        float heroScreenY = Screen.height * 0.5f - (vy - cp.y) * ppuNow;
        if (heroScreenY < minHeroY) cp.y = vy - (Screen.height * 0.5f - minHeroY) / ppuNow;
        cp.y = Mathf.Clamp(cp.y, halfH - 0.5f, WorldH - halfH);
        cp.x = Mathf.Clamp(cp.x, halfW, WorldW - halfW);
        // snap to whole art pixels so the tiles stay crisp
        cp.x = Mathf.Round(cp.x * Ppu) / Ppu;
        cp.y = Mathf.Round(cp.y * Ppu) / Ppu;
        cp.z = -10f;
        cam.transform.position = cp;

        if (Mathf.Abs(Screen.height - lastScreenH) > 2) { lastScreenH = Screen.height; FitCamera(); }
    }

    void UpdateMountains()
    {
        if (mountains == null || mountains[0] == null || mountains[0][0].sprite == null) return;
        float camX = cam.transform.position.x;
        float halfW = cam.orthographicSize * cam.aspect;
        for (int m = 0; m < mountains.Length; m++)
        {
            float shift = camX * MountainParallax[m];
            float grid = Mathf.Floor((camX - halfW - shift) / MountainSpacing) * MountainSpacing + shift;
            for (int i = 0; i < MountainCopies; i++)
                mountains[m][i].transform.position = new Vector3(Mathf.Round(grid + i * MountainSpacing), SurfaceRow - 1f, 0f);
        }
    }

    void UpdateClouds()
    {
        if (clouds == null || clouds[0] == null || clouds[0].sprite == null) return;
        float camX = cam.transform.position.x;
        float halfW = cam.orthographicSize * cam.aspect;
        float shift = camX * 0.55f;
        float grid = Mathf.Floor((camX - halfW - shift) / CloudSpacing) * CloudSpacing + shift;
        float y = SurfaceRow + 3.2f;
        for (int i = 0; i < CloudCount; i++)
            clouds[i].transform.position = new Vector3(Mathf.Round(grid + i * CloudSpacing), y, 0f);
    }

    void UpdateRain(float dt)
    {
        for (int i = 0; i < RainCount; i++)
        {
            rainY[i] += rainSpd[i] * dt;
            if (rainY[i] > 1f) { rainY[i] -= 1f; rainX[i] = (rainX[i] + 0.137f) % 1f; }
        }
    }

    // =========================================================
    //  TERRAIN: one texture per camera position, one draw call
    // =========================================================
    void DrawTerrain()
    {
        if (chunkTex == null || atlasBuf == null) return;

        int baseX = Mathf.FloorToInt(cam.transform.position.x) - ChunkW / 2;
        int baseY = Mathf.FloorToInt(cam.transform.position.y) - ChunkH / 2;
        if (baseX == chunkX && baseY == chunkY) return;
        chunkX = baseX; chunkY = baseY;

        int W = ChunkW * 16;
        int H = ChunkH * 16;

        for (int ty = 0; ty < ChunkH; ty++)
        {
            int wy = baseY + ty;
            for (int tx = 0; tx < ChunkW; tx++)
            {
                int wx = baseX + tx;
                byte t = TileAt(wx, wy);
                bool wall = false;
                if (t == Air)
                {
                    byte wt = WallAt(wx, wy);
                    if (wt != Air) { t = wt; wall = true; }
                }

                int dstX = tx * 16;
                int dstY = ty * 16;

                if (t == Air)
                {
                    // clear the cell, then maybe stand a decoration on the grass below
                    for (int py = 0; py < 16; py++)
                    {
                        int row = (dstY + py) * W + dstX;
                        for (int px = 0; px < 16; px++) chunkBuf[row + px] = new Color32(0, 0, 0, 0);
                    }
                    if (TileAt(wx, wy - 1) == Grass)
                    {
                        int h = (wx * 73856093) ^ (wy * 19349663);
                        h = (h ^ (h >> 13)) & 255;
                        if (h < 110)
                        {
                            int deco = h % 7;
                            for (int py = 0; py < 16; py++)
                            {
                                int srcRow = (16 + py) * atlasW + deco * 16;
                                int dstRow = (dstY + py) * W + dstX;
                                for (int px = 0; px < 16; px++)
                                {
                                    Color32 c = atlasBuf[srcRow + px];
                                    if (c.a != 0) chunkBuf[dstRow + px] = c;
                                }
                            }
                        }
                    }
                    continue;
                }

                int srcCol = (t - 1) * 16;
                bool decoRow = false;
                if (t == Trunk && TileAt(wx, wy + 1) == Trunk)
                {
                    srcCol = 7 * 16;      // bark cell in the decoration row
                    decoRow = true;
                }
                for (int py = 0; py < 16; py++)
                {
                    int srcRow = (decoRow ? 16 + py : py) * atlasW + srcCol;
                    int dstRow = (dstY + py) * W + dstX;
                    if (wall)
                    {
                        // the ground behind you, exactly like the HTML5 build (art.js backwallTile): the same
                        // tile with a dark blue-black overlay - 34% dirt, 38% stone, 42% deep rock. Pure black
                        // made every tunnel read as a hole in the world.
                        float ba = (t == Stone) ? 0.38f : (t == DeepStone) ? 0.42f : 0.34f;
                        float bk = 1f - ba;
                        for (int px = 0; px < 16; px++)
                        {
                            Color32 c = atlasBuf[srcRow + px];
                            c.r = (byte)(c.r * bk + 12f * ba);
                            c.g = (byte)(c.g * bk + 16f * ba);
                            c.b = (byte)(c.b * bk + 26f * ba);
                            c.a = 255;
                            chunkBuf[dstRow + px] = c;
                        }
                    }
                    else
                    {
                        // a world-anchored dither: the 16x16 pattern stops repeating visibly,
                        // and it is stable while the camera moves because it comes from world coordinates
                        int wy2 = (wy << 4) + py;
                        for (int px = 0; px < 16; px++)
                        {
                            Color32 c = atlasBuf[srcRow + px];
                            int wx2 = (wx << 4) + px;
                            int h = ((wx2 * 73856093) ^ (wy2 * 19349663));
                            h = (h ^ (h >> 13)) & 15;
                            if (h == 0) { c.r = (byte)(c.r * 0.84f); c.g = (byte)(c.g * 0.84f); c.b = (byte)(c.b * 0.84f); }
                            else if (h == 1) { c.r = (byte)Mathf.Min(255, c.r + 15); c.g = (byte)Mathf.Min(255, c.g + 15); c.b = (byte)Mathf.Min(255, c.b + 15); }
                            chunkBuf[dstRow + px] = c;
                        }
                        // world-anchored pockets so the underground is not one flat colour
                        int hh = (wx * 73856093) ^ (wy * 19349663);
                        if (((hh >> 8) & 3) == 0)
                        {
                            Color32 dark;
                            if (t == DeepStone) dark = new Color32(42, 39, 51, 255);
                            else if (t == Stone) dark = new Color32(63, 58, 71, 255);
                            else dark = new Color32(74, 60, 28, 255);
                            int bx = (hh >> 12) & 11;
                            int by = (hh >> 16) & 11;
                            for (int yy = 0; yy < 3; yy++)
                                for (int xx = 0; xx < 3; xx++)
                                    if (by + yy < 16 && bx + xx < 16)
                                        chunkBuf[(dstY + by + yy) * W + dstX + bx + xx] = dark;
                        }
                        if (((hh >> 20) & 63) == 7)
                        {
                            Color32 ore = new Color32(138, 110, 116, 255);
                            int ox = (hh >> 4) & 13;
                            int oy = (hh >> 2) & 13;
                            chunkBuf[(dstY + oy) * W + dstX + ox] = ore;
                            chunkBuf[(dstY + oy + 1) * W + dstX + ox + 1] = ore;
                        }
                    }
                }
            }
        }

        chunkTex.SetPixels32(chunkBuf);
        chunkTex.Apply(false);
        chunkSr.transform.position = new Vector3(baseX, baseY, 0f);
    }

    // =========================================================
    //  HUD
    // =========================================================
    // Arabic in a smooth serif face next to pixel blocks read as a different game, so the
    // dynamic atlas is sampled with Point filtering and built without anti-aliasing.
    static Font arFont;
    static void SmoothFont(Font f)
    {
        if (f == null || f.material == null) return;
        var t = f.material.mainTexture;
        if (t != null) t.filterMode = FilterMode.Bilinear;   // Point broke the thin Arabic strokes apart
    }
    static void OnFontRebuilt(Font f)
    {
        if (f == arFont) SmoothFont(f);
    }

    // White HUD text disappears into the sky, so every HUD string gets a 1 px black outline.
    static void LabelOutlined(GUIStyle st, Rect r, string s)
    {
        if (st == null) return;
        var keep = st.normal.textColor;
        st.normal.textColor = new Color(0f, 0f, 0f, 0.92f);
        GUI.Label(new Rect(r.x - 1, r.y, r.width, r.height), s, st);
        GUI.Label(new Rect(r.x + 1, r.y, r.width, r.height), s, st);
        GUI.Label(new Rect(r.x, r.y - 1, r.width, r.height), s, st);
        GUI.Label(new Rect(r.x, r.y + 1, r.width, r.height), s, st);
        st.normal.textColor = keep;
        GUI.Label(r, s, st);
    }

    void EnsureStyles(float bh, float padH)
    {
        if (styleH == Screen.height && stBig != null) return;
        styleH = Screen.height;

        Font uiFont = null;
        if (Ar.On)
        {
            uiFont = Resources.Load<Font>("Fonts/Amiri-Bold");
            if (uiFont == null) { Debug.LogError("missing Fonts/Amiri-Bold - Arabic HUD turned off"); Ar.On = false; }
        }
        if (uiFont != null)
        {
            arFont = uiFont;
            SmoothFont(uiFont);
            Font.textureRebuilt -= OnFontRebuilt;
            Font.textureRebuilt += OnFontRebuilt;      // the dynamic atlas is rebuilt as new glyphs appear
        }
        float k = Ar.On ? 1.18f : 1f;      // Arabic needs a little more room for its marks

        stBig = new GUIStyle(GUI.skin.label);
        if (uiFont != null) stBig.font = uiFont;
        stBig.fontSize = Mathf.RoundToInt(bh * 1.10f * k);
        stBig.normal.textColor = Color.white;
        stBig.alignment = TextAnchor.MiddleLeft;

        stSmall = new GUIStyle(GUI.skin.label);
        if (uiFont != null) stSmall.font = uiFont;
        stSmall.fontSize = Mathf.RoundToInt(bh * 0.95f * k);   // HUD strip: two lines must fit the top 15%
        stSmall.normal.textColor = new Color(0.92f, 0.95f, 1f);
        stSmall.alignment = TextAnchor.UpperLeft;

        stRight = new GUIStyle(stSmall);
        stRight.alignment = TextAnchor.UpperRight;

        stHudL = new GUIStyle(stBig);      // row 2: stBig metrics, left aligned
        stHudL.alignment = TextAnchor.UpperLeft;
        stHudR = new GUIStyle(stBig);      // row 2: stBig metrics, right aligned
        stHudR.alignment = TextAnchor.UpperRight;

        // THE REAL BUG (found 13:35 by comparing styles): every style that WRAPS drew its Arabic as
        // two lines on top of each other, which reads as unjoined letters. stPad never wraps and
        // "استعمل" always rendered correctly. Turn wrapping off everywhere in the HUD.
        stBig.wordWrap = false;
        stSmall.wordWrap = false;
        stRight.wordWrap = false;
        stHudL.wordWrap = false;
        stHudR.wordWrap = false;

        stCenter = new GUIStyle(GUI.skin.label);
        stCenter.fontSize = Mathf.RoundToInt(bh * 0.72f);
        stCenter.normal.textColor = new Color(1f, 0.95f, 0.72f);
        stCenter.alignment = TextAnchor.UpperCenter;

        stPad = new GUIStyle(GUI.skin.label);
        if (uiFont != null) stPad.font = uiFont;
        stPad.fontSize = Mathf.RoundToInt(padH * 0.38f * k);
        stPad.alignment = TextAnchor.MiddleCenter;
        stPad.normal.textColor = Color.white;
        stPad.fontStyle = FontStyle.Bold;
        stPad.wordWrap = false;                        // CRAFT must never break into CRA / FT
        stPad.clipping = TextClipping.Overflow;

        stToast = new GUIStyle(GUI.skin.label);        // small: the toast must never shout over the hero
        if (uiFont != null) stToast.font = uiFont;
        stToast.fontSize = Mathf.RoundToInt(padH * 0.155f * (Ar.On ? 1.30f : 1f));
        stToast.alignment = TextAnchor.MiddleCenter;
        stToast.normal.textColor = Color.white;
        stToast.wordWrap = false;
        stToast.clipping = TextClipping.Overflow;
    }

    float ScreenPpu() { return Screen.height / (2f * cam.orthographicSize); }
    float WorldToScreenY(float wy) { return Screen.height * 0.5f - (wy - cam.transform.position.y) * ScreenPpu(); }
    float WorldToScreenX(float wx) { return Screen.width * 0.5f + (wx - cam.transform.position.x) * ScreenPpu(); }

    // ---- sprite words (build #27: a wrapped Arabic label drew as two stacked lines) ----
    // One atlas (Resources/HudWords/hud_atlas.png) packed by tools/make_hud_atlas.py, which also
    // generates HudAtlasRects.cs. The PNGs were shaped once by FreeType/raqm, so nothing can
    // un-shape at run time, and there is only ONE binary to ship.
    Texture2D hudAtlas;

    Texture2D Atlas()
    {
        if (hudAtlas == null)
        {
            hudAtlas = Resources.Load<Texture2D>("HudWords/hud_atlas");
            if (hudAtlas == null)
            {
                // a 2D project imports PNGs as Sprite; the texture is still there behind it
                Sprite sp = Resources.Load<Sprite>("HudWords/hud_atlas");
                if (sp != null) hudAtlas = sp.texture;
            }
            if (hudAtlas != null)
            {
                hudAtlas.filterMode = FilterMode.Point;      // scaled blit: never sample the next word
                hudAtlas.wrapMode = TextureWrapMode.Clamp;
            }
        }
        return hudAtlas;
    }

    void DrawWord(string key, ref float x, float y, float h)     // advances x leftward
    {
        Texture2D t = Atlas();
        Rect uv;
        if (t == null || !HudAtlasRects.Get(key, out uv)) return;
        float aspect = (uv.width * HudAtlasRects.AtlasW) / (uv.height * HudAtlasRects.AtlasH);
        float w = h * aspect;
        var r = new Rect(x - w, y, w, h);
        var old = GUI.color;
        GUI.color = new Color(0f, 0f, 0f, 0.85f);
        GUI.DrawTextureWithTexCoords(new Rect(r.x - 1f, r.y, r.width, r.height), t, uv);
        GUI.DrawTextureWithTexCoords(new Rect(r.x + 1f, r.y, r.width, r.height), t, uv);
        GUI.DrawTextureWithTexCoords(new Rect(r.x, r.y - 1f, r.width, r.height), t, uv);
        GUI.DrawTextureWithTexCoords(new Rect(r.x, r.y + 1f, r.width, r.height), t, uv);
        GUI.color = Color.white;
        GUI.DrawTextureWithTexCoords(r, t, uv);
        GUI.color = old;
        x -= w + 6f;
    }

    void DrawNum(string v, ref float x, float y, float h)        // digits need no shaping
    {
        float w = stBig.CalcSize(new GUIContent(v)).x + 6f;
        LabelOutlined(stBig, new Rect(x - w, y - h * 0.05f, w, h * 1.2f), v);
        x -= w + 6f;
    }

    void QuestRow(float right, float y, float h)
    {
        float x = right;
        DrawWord("quest", ref x, y, h);
        switch (stage)
        {
            case Stage.GatherWood:
                DrawWord("chop", ref x, y, h); DrawNum("8", ref x, y, h); DrawWord("wood", ref x, y, h);
                DrawWord("dash", ref x, y, h); DrawNum(wood + "/8", ref x, y, h);
                break;
            case Stage.CraftTable:
                DrawWord("craft", ref x, y, h); DrawWord("table", ref x, y, h); DrawWord("dash", ref x, y, h);
                DrawNum("8", ref x, y, h); DrawWord("wood", ref x, y, h); DrawWord("ready", ref x, y, h);
                break;
            case Stage.PlaceTable:
                DrawWord("place", ref x, y, h); DrawWord("table", ref x, y, h); DrawWord("on_ground", ref x, y, h);
                break;
            case Stage.DigDeep:
                DrawWord("dig", ref x, y, h); DrawWord("until", ref x, y, h); DrawNum("40", ref x, y, h);
                DrawWord("meter", ref x, y, h); DrawWord("dash", ref x, y, h);
                DrawWord("depth", ref x, y, h); DrawNum(Mathf.Max(0, depth).ToString(), ref x, y, h);
                DrawWord("meter", ref x, y, h);
                break;
            case Stage.CraftPickaxe:
                DrawWord("craft", ref x, y, h); DrawWord("pick", ref x, y, h); DrawWord("dash", ref x, y, h);
                DrawNum("5", ref x, y, h); DrawWord("wood", ref x, y, h); DrawWord("and", ref x, y, h);
                DrawNum("3", ref x, y, h); DrawWord("stone", ref x, y, h);
                break;
            default:
                DrawWord("done", ref x, y, h); DrawWord("dash", ref x, y, h); DrawWord("keep_digging", ref x, y, h);
                break;
        }
    }

    // toasts are sprite words too (main, 14:34): same atlas, same right-to-left order
    void ToastWords(ref float x, float y, float h)
    {
        switch (toastKind)
        {
            case ToastKind.GotWood:
                DrawNum("+1", ref x, y, h); DrawWord("wood", ref x, y, h); DrawWord("dash", ref x, y, h);
                DrawWord("got", ref x, y, h); DrawNum(toastA.ToString(), ref x, y, h); break;
            case ToastKind.GotStone:
                DrawNum("+1", ref x, y, h); DrawWord("stone", ref x, y, h); DrawWord("dash", ref x, y, h);
                DrawWord("got", ref x, y, h); DrawNum(toastA.ToString(), ref x, y, h); break;
            case ToastKind.GotDirt:
                DrawNum("+1", ref x, y, h); DrawWord("dirt", ref x, y, h); DrawWord("dash", ref x, y, h);
                DrawWord("got", ref x, y, h); DrawNum(toastA.ToString(), ref x, y, h); break;
            case ToastKind.GotTable:
                DrawWord("picked", ref x, y, h); DrawWord("table", ref x, y, h); break;
            case ToastKind.EightWood:
                DrawNum("8", ref x, y, h); DrawWord("wood", ref x, y, h); DrawWord("dash", ref x, y, h);
                DrawWord("craft", ref x, y, h); DrawWord("table", ref x, y, h); break;
            case ToastKind.Deep40:
                DrawWord("reached", ref x, y, h); DrawWord("to", ref x, y, h); DrawNum("40", ref x, y, h);
                DrawWord("meter", ref x, y, h); DrawWord("dash", ref x, y, h);
                DrawWord("craft", ref x, y, h); DrawWord("pick", ref x, y, h); break;
            case ToastKind.Need8Wood:
                DrawWord("need", ref x, y, h); DrawNum("8", ref x, y, h); DrawWord("wood", ref x, y, h);
                DrawWord("dash", ref x, y, h); DrawWord("got", ref x, y, h);
                DrawNum(toastA + "/8", ref x, y, h); break;
            case ToastKind.Crafted:
                DrawWord("table", ref x, y, h); DrawWord("gazha", ref x, y, h); DrawWord("dash", ref x, y, h);
                DrawWord("put_now", ref x, y, h); break;
            case ToastKind.NoRoom:
                DrawWord("no_room", ref x, y, h); break;
            case ToastKind.Placed:
                DrawWord("done_verb", ref x, y, h); DrawWord("put_verb", ref x, y, h); DrawWord("table", ref x, y, h);
                DrawWord("dig", ref x, y, h); DrawWord("until", ref x, y, h); DrawNum("40", ref x, y, h);
                DrawWord("meter", ref x, y, h); break;
            case ToastKind.NeedPick:
                DrawWord("need", ref x, y, h); DrawNum("5", ref x, y, h); DrawWord("wood", ref x, y, h);
                DrawWord("and", ref x, y, h); DrawNum("3", ref x, y, h); DrawWord("stone", ref x, y, h);
                DrawWord("dash", ref x, y, h); DrawWord("got", ref x, y, h);
                DrawNum(toastA.ToString(), ref x, y, h); DrawWord("and", ref x, y, h);
                DrawNum(toastB.ToString(), ref x, y, h); break;
            case ToastKind.PickMade:
                DrawWord("pick", ref x, y, h); DrawWord("gazha", ref x, y, h); DrawWord("dash", ref x, y, h);
                DrawWord("but", ref x, y, h); DrawWord("breaks", ref x, y, h); DrawWord("fast", ref x, y, h); break;
            case ToastKind.Nothing:
                DrawWord("no", ref x, y, h); DrawWord("there_is", ref x, y, h); DrawWord("thing", ref x, y, h);
                DrawWord("to_use_it", ref x, y, h); DrawWord("now", ref x, y, h); break;
        }
    }

    void OnGUI()
    {
        HandlePadEvents();                       // every event type, not only Repaint
        if (Event.current == null) return;
        if (Event.current.type != EventType.Repaint) return;

        float bh = Mathf.Max(13f, Screen.height * 0.042f);
        float padS = pads[0].r.width;
        EnsureStyles(bh, padS);

        DrawWeather();
#if !OMEGA_NO_DAYNIGHT && !OMEGA_NO_ENEMIES
        TickNight();                                  // night brings more of them
#endif
#if !OMEGA_NO_DAYNIGHT
        if (DayNight.I != null)                       // night tint with a light hole around the player
        {
            Color tint = DayNight.I.Tint;
            if (tint.a > 0.001f) DrawNightTint(tint);
        }
#endif

        // ---- health: RTL, so the line starts at the right edge ----
        // The bar hugs the right edge and the number sits tight against it on the left,
        // so the reader meets bar + "الصحة 100" in one glance instead of across the line.
        float bw = Mathf.Min(Screen.width * 0.30f, 320f);
        float m = Mathf.Max(9f, padS * 0.18f);
        float bx = Screen.width - m - bw, by = m;          // right edge, not left
        float hp = Mathf.Clamp01(health / MaxHealth);
        DrawRect(new Rect(bx - 2, by - 2, bw + 4, bh + 4), new Color(0f, 0f, 0f, 0.8f));
        DrawRect(new Rect(bx, by, bw, bh), new Color(0.20f, 0.09f, 0.10f, 0.95f));
        DrawRect(new Rect(bx + bw - bw * hp, by, bw * hp, bh), new Color(0.86f, 0.24f, 0.22f, 1f));  // drains to the left

        string hpText = L.HP(Mathf.CeilToInt(health), Mathf.Max(0, depth));
        float hpW = stBig.CalcSize(new GUIContent(hpText)).x + 6f;
        float hpRight = bx - 10f;                          // ink right edge, tight against the bar
        LabelOutlined(stBig, new Rect(hpRight - hpW, by - 6, hpW, bh * 2.2f), hpText);
        LabelOutlined(stRight, new Rect(Screen.width - 190 - m, Screen.height - bh * 2.05f, 190, bh), "FPS " + fpsSmooth.ToString("0") + "   " + msSmooth.ToString("0.0") + " ms");

        // ---- quest and inventory, under the bar ----
        // One right edge for the whole HUD (main, 09:08): every row ends at Screen.width - m,
        // measured with CalcSize so the row sits exactly on that edge whatever its length.
        // HUD rows are SPRITE words + text numbers (main approved the mockups at 13:40).
        // A wrapped Arabic label drew as two stacked lines (build #27), and a PNG cannot wrap.
        float rowH = bh * 1.62f;                    // on-screen sprite height
        float rowY = by + bh * 1.05f;
        float x = bx - 12f;
        DrawWord("hp", ref x, rowY, rowH);
        DrawNum(Mathf.CeilToInt(health).ToString(), ref x, rowY, rowH);
        DrawWord("dot", ref x, rowY, rowH);
        DrawWord("depth", ref x, rowY, rowH);
        DrawNum(Mathf.Max(0, depth).ToString(), ref x, rowY, rowH);
        DrawWord("meter", ref x, rowY, rowH);

        float row2 = rowY + rowH * 1.02f;
        x = Screen.width - m;
        DrawWord("wood", ref x, row2, rowH);
        DrawNum(wood.ToString(), ref x, row2, rowH);
        DrawWord("dot", ref x, row2, rowH);
        DrawWord("stone", ref x, row2, rowH);
        DrawNum(stone.ToString(), ref x, row2, rowH);
        DrawWord("dot", ref x, row2, rowH);
        DrawWord("dirt", ref x, row2, rowH);
        DrawNum(dirt.ToString(), ref x, row2, rowH);

        float row3 = row2 + rowH * 1.02f;
        QuestRow(Screen.width - m, row3, rowH);

        // ---- pads ----
        DrawPad(pads[2].r, 2, "");
        DrawPad(pads[3].r, 3, "");
        DrawPad(pads[1].r, 1, "");
        DrawPad(pads[0].r, 0, "");
        DrawPad(pads[4].r, 4, ActLabel());

        // ---- dig progress over the tile being dug ----
        if (digDur > 0f)
        {
            float sx = WorldToScreenX(digX + 0.5f);
            float sy = WorldToScreenY(digY + 0.5f);
            float w = Mathf.Max(14f, ScreenPpu() * 0.9f);
            DrawRect(new Rect(sx - w * 0.5f - 1, sy - 4, w + 2, 8), new Color(0f, 0f, 0f, 0.7f));
            DrawRect(new Rect(sx - w * 0.5f, sy - 3, w * Mathf.Clamp01(digProg / digDur), 6), new Color(1f, 0.84f, 0.28f, 1f));
        }

        // ---- toast ----
        if (toastT > 0f && toastKind != ToastKind.None)
        {
            float tw = Mathf.Min(Screen.width * 0.74f, 580f);
            float th = bh * 1.95f;
            var tr = new Rect((Screen.width - tw) * 0.5f, Screen.height - padS - m - th - 8f, tw, th);
            DrawRect(new Rect(tr.x - 1, tr.y - 1, tr.width + 2, tr.height + 2), new Color(0.86f, 0.88f, 0.92f, 0.85f));
            DrawRect(tr, new Color(0.02f, 0.02f, 0.03f, 0.86f));
            float tx = tr.x + tr.width - 12f;
            ToastWords(ref tx, tr.y + th * 0.13f, th * 0.74f);
        }

        DrawInventory();
        if (deadT > 0f) DrawDeathCard();
    }

#if !OMEGA_NO_DAYNIGHT && !OMEGA_NO_ENEMIES
    // Night has a reason: more of them, and they see further in the dark.
    void TickNight()
    {
        if (DayNight.I == null || enemyFrames == null) return;
        if (DayNight.I.Tint.a < 0.25f) { nightSpawnT = 0f; return; }   // not dark enough yet
        if (enemies.Count >= NightEnemyMax) return;
        nightSpawnT += Time.deltaTime;
        if (nightSpawnT < NightSpawnEvery) return;
        nightSpawnT = 0f;

        int side = (Random.value < 0.5f) ? -1 : 1;
        int ex = cx + side * Random.Range(9, 15);
        if (ex < 2 || ex > WorldW - 3) return;
        int ey = SurfaceCol(ex) + 1;
        if (SolidAt(ex, ey)) return;

        var go = new GameObject("NightEnemy");
        var e = go.AddComponent<Enemy>();
        int kind = Random.Range(0, 3);
        int kindIdx = kind * 2;
        e.kind = (Enemy.Kind)kind;
        e.solidAt = SolidAt;
        e.targetPos = PlayerFeet;
        e.hitTarget = DamagePlayer;
        e.died = OnEnemyDied;
        e.maxHealth = 30f + 10f * kind;
        e.moveSpeed = 2.0f + 0.5f * kind;
        e.attackDamage = 6f + 2f * kind;
        e.sightRange = 12f;                  // they find you in the dark
        e.Setup(enemyFrames[kindIdx], enemyFrames[kindIdx + 1], ex + 0.5f, ey);
        enemies.Add(e);
    }
#endif

    // =========================================================
    //  NIGHT LIGHT - a soft hole in the tint around the player, no shader
    //  A grid of blocks, each one's alpha from its distance to the player: cheap, and the
    //  blocky falloff matches the pixel art. Nothing is drawn inside the light radius.
    // =========================================================
    // The camera shows only about 8.3 x 6.2 cells at 640x480 (77.4 px per cell), so a 12 cell
    // DIAMETER light would cover the whole screen and there would be no night at all.
    // 3.5 cells of full light + 3.0 cells of fade leaves the corners properly dark.
    const float NightLightCells = 2.5f;    // fully lit radius, in cells (194 px at 640x480)
    const float NightFadeCells = 2.5f;     // full night is reached 387 px out: the screen edge
    const int NightBlocksX = 16;
    const int NightBlocksY = 12;

    void DrawNightTint(Color tint)
    {
        float pxs = ScreenPpu();
        float lx = WorldToScreenX(px);
        float ly = WorldToScreenY(py - 0.7f);
        float lightR = NightLightCells * pxs;
        float fadeR = NightFadeCells * pxs;
        float bw = Screen.width / (float)NightBlocksX;
        float bh = Screen.height / (float)NightBlocksY;

        for (int by = 0; by < NightBlocksY; by++)
        {
            for (int bx = 0; bx < NightBlocksX; bx++)
            {
                float cxb = (bx + 0.5f) * bw;
                float cyb = (by + 0.5f) * bh;
                float dx = cxb - lx;
                float dy = cyb - ly;
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                if (d <= lightR) continue;                       // lit: no overlay at all
                float k = Mathf.Clamp01((d - lightR) / fadeR);
                DrawRect(new Rect(bx * bw, by * bh, bw + 1f, bh + 1f),
                         new Color(tint.r, tint.g, tint.b, tint.a * k));
            }
        }
    }

    void DrawWeather()
    {
        float horizon = WorldToScreenY(SurfaceRow + 1.5f);
        float skyH = Mathf.Clamp(horizon, 0f, Screen.height);
        if (skyH < 6f) return;
        DrawRect(new Rect(0, 0, Screen.width, skyH), new Color(0.04f, 0.07f, 0.13f, 0.16f));
        for (int i = 0; i < RainCount; i++)
        {
            float x = rainX[i] * Screen.width;
            float y = rainY[i] * skyH;
            DrawRect(new Rect(x, y, 2, 10), new Color(0.74f, 0.84f, 1f, 0.38f));
        }
    }

    string QuestText()
    {
        switch (stage)
        {
            case Stage.GatherWood: return L.QuestChop(wood);
            case Stage.CraftTable: return L.QuestCraftTable();
            case Stage.PlaceTable: return L.QuestPlaceTable();
            case Stage.DigDeep: return L.QuestDig(Mathf.Max(0, depth));
            case Stage.CraftPickaxe: return L.QuestPickaxe();
            default: return L.QuestDone();
        }
    }

    void DrawPad(Rect r, int dir, string label)
    {
        // pixel button: hard corners, 2 px dark border, flat fill, no gloss
        DrawRect(r, new Color(0.05f, 0.06f, 0.09f, 0.96f));
        DrawRect(new Rect(r.x + 2f, r.y + 2f, r.width - 4f, r.height - 4f), new Color(0.17f, 0.23f, 0.31f, 0.98f));
        if (dir == 4) { GUI.Label(r, label, stPad); return; }
        DrawArrow(r, dir);
    }

    void DrawArrow(Rect r, int dir)
    {
        float u = Mathf.Max(2f, Mathf.Floor(r.height / 10f));
        float cxp = Mathf.Round(r.center.x);
        float cyp = Mathf.Round(r.center.y);
        Color c = new Color(0.87f, 0.91f, 0.97f, 1f);
        // GUI space: y grows downward, x grows right. The tip goes to the side the arrow names.
        for (int i = 0; i < 4; i++)
        {
            float w = u * (1f + i);                    // i = 0 is the tip, i = 3 is the base
            if (dir == 3)      DrawRect(new Rect(cxp + u * 4f - (i + 1) * u, cyp - w * 0.5f, u, w), c);   // right
            else if (dir == 2) DrawRect(new Rect(cxp - u * 4f + i * u, cyp - w * 0.5f, u, w), c);         // left
            else if (dir == 0) DrawRect(new Rect(cxp - w * 0.5f, cyp - u * 4f + i * u, w, u), c);         // up
            else               DrawRect(new Rect(cxp - w * 0.5f, cyp + u * 4f - (i + 1) * u, w, u), c);   // down
        }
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
// Runs inside the build, before assets are packed: the one place where changing
// an importer and reimporting is safe and actually takes effect.
public class OmegaPreBuild : UnityEditor.Build.IPreprocessBuildWithReport
{
    public int callbackOrder { get { return 0; } }

    public void OnPreprocessBuild(UnityEditor.Build.Reporting.BuildReport report)
    {
        var guids = AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets/Resources/Art" });
        int n = 0;
        foreach (var g in guids)
        {
            var path = AssetDatabase.GUIDToAssetPath(g);
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti == null) continue;
            ti.textureType = TextureImporterType.Default;
            ti.filterMode = FilterMode.Point;
            ti.textureCompression = TextureImporterCompression.Uncompressed;
            ti.mipmapEnabled = false;
            ti.npotScale = TextureImporterNPOTScale.None;
            ti.spritePixelsPerUnit = 16f;
            ti.maxTextureSize = 2048;
            ti.isReadable = true;
            ti.SaveAndReimport();
            n++;
            Debug.Log("OmegaPreBuild: reimported " + path + " as Point/Uncompressed/PPU16");
        }
        Debug.Log("OmegaPreBuild: " + n + " textures reconfigured before the build");
    }
}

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
        ti.isReadable = true;
        Debug.Log("OmegaTextureImport: " + assetPath + " -> Point/Uncompressed/PPU16");
    }

    void OnPreprocessAsset()
    {
        if (!assetPath.StartsWith("Assets/Resources/Fonts/")) return;
        var fi = assetImporter as TrueTypeFontImporter;
        if (fi == null) return;
        fi.fontTextureCase = FontTextureCase.Dynamic;   // any glyph the HUD asks for is rendered on demand
        fi.includeFontData = true;                      // embed the TTF so WebGL and Android have it
        fi.fontRenderingMode = FontRenderingMode.HintedSmooth;  // anti-aliased: Arabic strokes are too thin to survive without it
        fi.fontSize = 32;
        Debug.Log("OmegaFontImport: " + assetPath + " -> dynamic, embedded");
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
        PlayerSettings.bundleVersion = "0.2.0";

        // WebGL: no compression, so the build runs from any static host with no server config
        PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Disabled;
        PlayerSettings.WebGL.decompressionFallback = true;
        PlayerSettings.WebGL.dataCaching = true;
        PlayerSettings.runInBackground = true;
        PlayerSettings.Android.bundleVersionCode = 11;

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
