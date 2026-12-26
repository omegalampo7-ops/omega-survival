
// Whole file is behind a define: add OMEGA_NO_ENEMIES to the scripting define symbols to drop it
// from a build without touching any other file.
#if !OMEGA_NO_ENEMIES
using UnityEngine;

// OMEGA SURVIVAL - Enemy
// One enemy: walks on the tile world, sees the player, closes in, attacks on a cooldown, dies.
// It knows nothing about OmegaSurvival. The spawner hands it a solid-check delegate, a target
// position delegate and a damage callback, so this file compiles and runs on its own.
// Every number is a public field so it can be tuned without touching code.
public class Enemy : MonoBehaviour
{
    public enum Kind { Grunt = 0, Crawler = 1, Wisp = 2 }

    [Header("Identity")]
    public Kind kind = Kind.Grunt;

    [Header("Stats")]
    public float maxHealth = 30f;
    public float moveSpeed = 2.4f;        // cells per second
    public float sightRange = 9f;         // cells
    public float loseRange = 14f;         // gives up past this distance
    public float attackRange = 1.2f;      // cells, centre to centre
    public float attackDamage = 8f;
    public float attackCooldown = 1.2f;   // seconds between hits
    public float attackWindup = 0.25f;    // the attack pose shows this long before the hit lands
    public float hurtFlash = 0.12f;

    [Header("Physics (same constants as the player)")]
    public float gravity = 91.25f;
    public float maxFall = 48.75f;
    public float bodyWidth = 0.55f;       // cells, used for the wall probe
    public float knockback = 2.5f;        // cells of push-back per hit taken

    // ---- wiring, set by the spawner; nothing here is searched for at runtime ----
    public System.Func<int, int, bool> solidAt;   // (cellX, cellY) -> solid?
    public System.Func<Vector2> targetPos;        // player feet position, in cells
    public System.Action<float> hitTarget;        // damage the player
    public System.Action<Enemy> died;

    SpriteRenderer sr;
    Sprite idleSprite, attackSprite;

    float px, py;              // centre of the feet, in cells (same space as the player)
    float vy;
    float hp;
    float coolT;               // seconds until the next attack is allowed
    float windT;               // > 0 while the attack is winding up
    bool pendingHit;           // the wind-up finished: apply the damage once
    bool facingRight = true;
    bool dead;
    float flashT;
    float animT;

    // ------------------------------------------------------------------
    public void Setup(Sprite idle, Sprite attack, float cellX, float cellY, float healthScale = 1f)
    {
        idleSprite = idle;
        attackSprite = attack;
        hp = maxHealth * Mathf.Max(0.1f, healthScale);
        px = cellX;
        py = cellY;
        vy = 0f;

        sr = gameObject.GetComponent<SpriteRenderer>();
        if (sr == null) sr = gameObject.AddComponent<SpriteRenderer>();
        sr.sortingOrder = 9;                 // one below the player (10)
        sr.sprite = idleSprite;
        if (idleSprite != null) sr.flipX = !facingRight;
    }

    public float Health { get { return hp; } }
    public bool Dead { get { return dead; } }
    public Vector2 Feet { get { return new Vector2(px, py); } }

    // ------------------------------------------------------------------
    void Update()
    {
        if (dead) return;
        float dt = Time.deltaTime;
        if (dt > 0.1f) dt = 0.1f;            // same clamp the player uses
        animT += dt;

        if (coolT > 0f) coolT -= dt;
        if (flashT > 0f) flashT -= dt;

        StepPhysics(dt);
        Think(dt);
        UpdateVisual();
    }

    // ------------------------------------------------------------------
    bool SolidCell(int x, int y)
    {
        if (solidAt == null) return false;
        return solidAt(x, y);
    }

    void StepPhysics(float dt)
    {
        // gravity
        vy -= gravity * dt;
        if (vy < -maxFall) vy = -maxFall;
        py += vy * dt;

        // land on the first solid cell under the feet
        int feetX = Mathf.FloorToInt(px);
        int feetY = Mathf.FloorToInt(py);
        if (vy <= 0f && SolidCell(feetX, feetY))
        {
            py = feetY + 1f;
            vy = 0f;
        }
        if (py < 0f) { py = 0f; vy = 0f; }
    }

    void Think(float dt)
    {
        if (targetPos == null) return;
        Vector2 t = targetPos();
        float dx = t.x - px;
        float dy = t.y - py;
        float dist = Mathf.Sqrt(dx * dx + dy * dy);

        if (dist > loseRange)
        {
            windT = 0f;
            pendingHit = false;
            SetPose(false);
            return;
        }

        bool inSight = dist <= sightRange;
        bool inRange = dist <= attackRange;

        if (inSight && !inRange)
        {
            // walk toward the player, stopping at a wall instead of pushing into it
            int dir = dx > 0f ? 1 : -1;
            facingRight = dir > 0;
            int probeX = Mathf.FloorToInt(px + dir * (bodyWidth * 0.5f + 0.05f));
            int probeY = Mathf.FloorToInt(py);
            if (!SolidCell(probeX, probeY))
            {
                px += dir * moveSpeed * dt;
                SetPose(false);
            }
            else
            {
                SetPose(false);
            }
        }
        else if (inRange)
        {
            facingRight = dx > 0f;
            if (coolT <= 0f && windT <= 0f)
            {
                windT = attackWindup;
                pendingHit = true;
                SetPose(true);
            }
        }
        else
        {
            SetPose(false);
        }

        // the wind-up: show the attack pose, then land the hit once
        if (windT > 0f)
        {
            windT -= dt;
            if (windT <= 0f && pendingHit)
            {
                pendingHit = false;
                coolT = attackCooldown;
                SetPose(false);
                float now = Mathf.Sqrt((t.x - px) * (t.x - px) + (t.y - py) * (t.y - py));
                if (now <= attackRange * 1.3f && hitTarget != null) hitTarget(attackDamage);
            }
        }
    }

    void SetPose(bool attack)
    {
        if (sr == null) return;
        Sprite want = attack && attackSprite != null ? attackSprite : idleSprite;
        if (sr.sprite != want) sr.sprite = want;
        sr.flipX = !facingRight;
    }

    void UpdateVisual()
    {
        if (sr == null) return;
        transform.position = new Vector3(px, py, 0f);
        if (flashT > 0f) sr.color = new Color(1f, 0.55f, 0.55f, 1f);
        else if (sr.color != Color.white) sr.color = Color.white;
    }

    // ------------------------------------------------------------------
    public void TakeDamage(float amount, float fromX)
    {
        if (dead) return;
        hp -= amount;
        flashT = hurtFlash;
        // a small push away from the hit, so a hit reads on screen
        float dir = px >= fromX ? 1f : -1f;
        px += dir * knockback * 0.1f;
        if (hp <= 0f) Die();
    }

    void Die()
    {
        dead = true;
        if (died != null) died(this);
        Destroy(gameObject);
    }
}
#endif
