// AI use: simplified the code and calculations

using UnityEngine;

// Health, stamina and the other stats. Used by the player and the enemies.
public class CharacterStats : MonoBehaviour
{
    // A stat with a base value plus whatever equipment adds to it
    [System.Serializable]
    public class Stat
    {
        public int baseValue;
        int modifiers;

        public int Value => baseValue + modifiers;

        public void AddModifier(int amount) => modifiers += amount;
        public void RemoveModifier(int amount) => modifiers -= amount;
    }

    [Header("Health")]
    public Stat maxHealth;
    public int currentHealth { get; protected set; }

    [Header("Stamina")]
    public Stat maxStamina;
    public float currentStamina { get; protected set; }

    [Header("Combat")]
    public Stat strength; // melee damage (and the damage of every enemy attack)
    public Stat magic; // spell damage

    [Header("Movement")]
    public float moveSpeedBase; // set from the Pace rank and level ups
    float moveSpeedFlat; // bonus from weapons
    float moveSpeedPct; // percent changes, like the Fool's curse
    public float turnSpeed = 10f; // how quickly it turns to face a new direction

    [Header("Poise")]
    [Tooltip("How much damage from hits it can take before it staggers. 0 means it never staggers")]
    public Stat maxPoise;
    [Tooltip("Poise goes back to full after this many seconds without being hit")]
    public float poiseResetTime = 10f;
    [Tooltip("How long a stagger lasts")]
    public float staggerTime = 0.6f;

    [Header("Hit Reaction")]
    [Tooltip("A single hit that takes at least this much of max poise makes it flinch, even if poise doesn't break. 0 means every hit, 1 means only staggers")]
    [Range(0f, 1f)] public float hitReactionThreshold = 0.5f;
    [Tooltip("How long a flinch lasts")]
    public float hitTime = 0.5f;

    [Header("Knockdown")]
    public float knockdownThreshold = 0f; // A hit that breaks poise and takes at least this much of max poise knocks it down instead of staggering. 0 means never
    public float knockdownTime = 2.4f;

    public bool IsDead { get; private set; }
    public bool IsInvulnerable => Time.time < invulnerableUntil;
    public bool IsStaggered => Time.time < staggeredUntil;   // poise broke, the big reaction
    public bool IsFlinching => Time.time < hitUntil;         // the short hit reaction
    public bool IsReeling => IsStaggered || IsFlinching;     // either one, can't act until it's over
    public bool IsKnockedDown => IsStaggered && knockedDown;  // the stagger was a knockdown

    // 0 to 1, how much poise damage is ignored right now. Enemies get it while they attack,
    // so hitting them mid swing doesn't knock them out of it (1 means it can't be staggered at all)
    public float HyperArmour { get; set; }

    // Full again once it hasn't been hit for poiseResetTime
    public int CurrentPoise => Time.time - lastPoiseHitTime >= poiseResetTime ? maxPoise.Value : poise;

    float invulnerableUntil;
    IDamageInterceptor[] damageInterceptors;

    int poise;
    float lastPoiseHitTime = -999f;
    float staggeredUntil;
    bool knockedDown;
    float hitUntil;
    float poiseLockedUntil;

    public event System.Action<int, int> OnHealthChanged;
    public event System.Action<float, int> OnStaminaChanged;
    public event System.Action<int> OnDamaged;
    public event System.Action<int> OnStaminaDamaged;
    public event System.Action<int, DamageType> OnDamageTaken;
    public event System.Action OnHealthReachedZero;
    
    public event System.Action OnHit;
    public event System.Action OnStaggered;

    // An attack hit us while we were invulnerable (used for perfect dodges)
    public event System.Action<CharacterCombat> OnHitAvoided;

    protected virtual void Awake()
    {
        currentHealth = maxHealth.Value;
        currentStamina = maxStamina.Value;
        poise = maxPoise.Value;
        damageInterceptors = GetComponents<IDamageInterceptor>();
    }

    public float GetMoveSpeed() => (moveSpeedBase + moveSpeedFlat) * (1f + moveSpeedPct);

    public void AddPaceFlat(float amount) => moveSpeedFlat += amount;
    public void RemovePaceFlat(float amount) => moveSpeedFlat -= amount;

    // 0.2 means 20% faster, -0.1 means 10% slower
    public void AddPacePercent(float percent) => moveSpeedPct += percent;
    public void RemovePacePercent(float percent) => moveSpeedPct -= percent;

    // Never shortens invulnerability that's already running, so a dash can't cut an ultimate short
    public void GrantInvulnerability(float seconds)
    {
        invulnerableUntil = Mathf.Max(invulnerableUntil, Time.time + seconds);
    }

    public void NotifyHitAvoided(CharacterCombat attacker)
    {
        OnHitAvoided?.Invoke(attacker);
    }

    // poiseDamage is how hard the hit knocks us. Leave it as -1 to use the damage (abilities, ripostes)
    public void TakeDamage(int amount, DamageType damageType = DamageType.Physical, CharacterCombat attacker = null, int poiseDamage = -1)
    {
        if (IsDead || IsInvulnerable || amount <= 0)
            return;

        int fullDamage = amount;

        // Things like the Knight's Unkillable get to change the damage first
        foreach (IDamageInterceptor interceptor in damageInterceptors)
            amount = interceptor.InterceptDamage(amount, damageType, attacker);

        if (amount <= 0)
            return;

        currentHealth -= amount;

        OnDamaged?.Invoke(amount);
        OnDamageTaken?.Invoke(amount, damageType);
        OnHealthChanged?.Invoke(currentHealth, maxHealth.Value);

        if (currentHealth <= 0)
        {
            IsDead = true;
            OnHealthReachedZero?.Invoke();
            return;
        }

        // Only hits from a character wear down poise, not things like lava.
        // A blocked hit knocks us less, the same way it hurts less.
        if (attacker != null)
        {
            if (poiseDamage < 0)
                poiseDamage = amount;
            else
                poiseDamage = poiseDamage * amount / fullDamage;

            LosePoise(poiseDamage);
        }
    }

    void LosePoise(int amount)
    {
        // No poise at all or still reeling from the last stagger (so it can't be stagger locked)
        if (maxPoise.Value <= 0 || IsStaggered || Time.time < poiseLockedUntil)
            return;

        poise = CurrentPoise - Mathf.RoundToInt(amount * (1f - HyperArmour));
        lastPoiseHitTime = Time.time;

        // Poise ran out, so it's a full stagger (or a knockdown if the hit was big enough)
        if (poise <= 0)
        {
            Stagger(knockdownThreshold > 0f && amount >= maxPoise.Value * knockdownThreshold);
            return;
        }

        // A big hit that didn't break poise still makes it flinch, unless hyper armour keeps it going
        if (HyperArmour <= 0f && amount >= maxPoise.Value * hitReactionThreshold)
            Hit();
    }

    // A flinch
    public void Hit()
    {
        if (IsDead || IsStaggered)
            return;

        hitUntil = Time.time + hitTime;
        OnHit?.Invoke();
    }

    // Staggers straight away (poise ran out, or the player got dropped by a grab)
    public void Stagger(bool knockdown = false)
    {
        if (IsDead)
            return;

        poise = maxPoise.Value;
        hitUntil = 0f;   // the stagger replaces any flinch
        knockedDown = knockdown;
        staggeredUntil = Time.time + (knockdown ? knockdownTime : staggerTime);
        OnStaggered?.Invoke();
    }

    // Hits don't wear down poise for a while (like during a stun)
    public void LockPoise(float seconds)
    {
        poiseLockedUntil = Mathf.Max(poiseLockedUntil, Time.time + seconds);
    }

    // Back to full with nothing going on, for when the world resets (the player rests or dies)
    public virtual void ResetStats()
    {
        IsDead = false;
        currentHealth = maxHealth.Value;
        currentStamina = maxStamina.Value;
        poise = maxPoise.Value;
        lastPoiseHitTime = -999f;
        staggeredUntil = 0f;
        hitUntil = 0f;
        poiseLockedUntil = 0f;
        invulnerableUntil = 0f;

        OnHealthChanged?.Invoke(currentHealth, maxHealth.Value);
        OnStaminaChanged?.Invoke(currentStamina, maxStamina.Value);
    }

    public void Heal(int amount)
    {
        if (IsDead || amount <= 0 || currentHealth >= maxHealth.Value)
            return;

        currentHealth = Mathf.Min(currentHealth + amount, maxHealth.Value);
        OnHealthChanged?.Invoke(currentHealth, maxHealth.Value);
    }

    // showDamageEffect is false for things like sprinting so the bar doesn't flash all the time
    public void TakeStaminaDamage(float amount, bool showDamageEffect = true)
    {
        if (IsDead || amount <= 0 || currentStamina <= 0f)
            return;

        float lost = Mathf.Min(amount, currentStamina);
        currentStamina -= lost;

        if (showDamageEffect)
            OnStaminaDamaged?.Invoke(Mathf.RoundToInt(lost));

        OnStaminaChanged?.Invoke(currentStamina, maxStamina.Value);
    }

    public void RegainStamina(float amount)
    {
        if (IsDead || amount <= 0 || currentStamina >= maxStamina.Value)
            return;

        currentStamina = Mathf.Min(currentStamina + amount, maxStamina.Value);
        OnStaminaChanged?.Invoke(currentStamina, maxStamina.Value);
    }

    // Called after the max changes (level ups, equipment)
    protected void RefreshHealth()
    {
        currentHealth = Mathf.Min(currentHealth, maxHealth.Value);
        OnHealthChanged?.Invoke(currentHealth, maxHealth.Value);
    }

    protected void RefreshStamina()
    {
        currentStamina = Mathf.Min(currentStamina, maxStamina.Value);
        OnStaminaChanged?.Invoke(currentStamina, maxStamina.Value);
    }
}
