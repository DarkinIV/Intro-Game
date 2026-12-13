using UnityEngine;

// The Knight's combat: blocking, parrying, Spin Attack and Unkillable.
// The block animation has events to raise the shield and open/close the parry window,
// and the spin animation has a SpinHit event for when the damage happens.
public class KnightCombat : PlayerCombat, IDamageInterceptor
{
    static readonly int BlockingParam = Animator.StringToHash("Blocking");
    static readonly int SpinTrigger = Animator.StringToHash("Spin");

    [Header("Shield")]
    [SerializeField] Collider shieldCollider;
    [Range(0f, 1f)]
    [SerializeField] float damageNegation = 0.7f;    // 1 blocks the whole hit
    [SerializeField] float staminaPerDamage = 1.2f;  // stamina a blocked hit costs per point of its damage (parries are free)
    [Range(0f, 1f)]
    [SerializeField] float guardStaminaRegen = 0.3f; // stamina comes back this much slower while guarding

    [Header("Parry")]
    [SerializeField] float parryStunTime = 1.2f;     // how long a parried enemy is stunned
    [SerializeField] float riposteMultiplier = 2f;   // extra damage on the next hit = strength * this
    [SerializeField] float riposteWindow = 2f;

    [Header("Effects")]
    [SerializeField] GameObject parryParticles;
    [SerializeField] GameObject spinParticles;
    [SerializeField] GameObject unkillableParticles;

    bool parryWindowOpen;
    SpinAttackData spin;
    float riposteUntil;
    float unkillableUntil;

    public bool IsBlocking { get; private set; }
    public bool ShieldRaised => shieldCollider.enabled;
    public bool RiposteReady => Time.time < riposteUntil;
    public bool UnkillableActive => Time.time < unkillableUntil;
    public float UnkillableRemaining => Mathf.Max(0f, unkillableUntil - Time.time);

    protected override void Awake()
    {
        base.Awake();
        shieldCollider.enabled = false;
    }

    protected override void OnEnable()
    {
        base.OnEnable();
        OnHit += Riposte;
    }

    protected override void OnDisable()
    {
        base.OnDisable();
        OnHit -= Riposte;
    }

    // Called every frame by KnightController with whether right click is held
    public void SetBlocking(bool blocking)
    {
        IsBlocking = blocking;
        animator.SetBool(BlockingParam, blocking);
        playerStats.StaminaRegenMultiplier = blocking ? guardStaminaRegen : 1f;

        // Always drop the shield when letting go, even if the animation got cut off
        if (!blocking)
            LowerShield();
    }

    // Animation events on the block animation

    public void RaiseShield()
    {
        shieldCollider.enabled = true;
    }

    public void LowerShield()
    {
        shieldCollider.enabled = false;
        parryWindowOpen = false;
    }

    public void OpenParryWindow()
    {
        parryWindowOpen = true;
    }

    public void CloseParryWindow()
    {
        parryWindowOpen = false;
    }

    // Called by the Shield when an attack hits it before it hits the Knight
    public void Blocked(CharacterCombat attacker)
    {
        if (parryWindowOpen)
        {
            Parry(attacker);
            return;
        }

        // Harder hits cost more stamina. If he can't afford it the guard breaks:
        // he's staggered and takes the whole hit.
        float cost = attacker.AttackPower * staminaPerDamage;
        bool guardBroken = playerStats.currentStamina < cost;
        playerStats.TrySpendStamina(cost);

        if (guardBroken)
        {
            playerStats.Stagger();
            attacker.DealDamage(playerStats);
        }
        else
        {
            attacker.DealDamage(playerStats, 1f - damageNegation);
        }
    }

    // Blocks all the damage, stuns the enemy and makes the next hit stronger
    void Parry(CharacterCombat attacker)
    {
        riposteUntil = Time.time + riposteWindow;

        EnemyController enemy = attacker.GetComponent<EnemyController>();
        if (enemy != null)
            enemy.Stun(parryStunTime);

        if (parryParticles != null)
            Destroy(Instantiate(parryParticles, shieldCollider.transform.position, Quaternion.identity), 2f);
    }

    void Riposte(CharacterStats victim)
    {
        if (!RiposteReady || victim.IsDead)
            return;

        riposteUntil = 0f;
        DealAbilityDamage(victim, Mathf.RoundToInt(playerStats.strength.Value * riposteMultiplier));
    }

    // Spin Attack (F). Only plays the animation, the damage happens in SpinHit.
    public void Spin(SpinAttackData data)
    {
        spin = data;
        animator.SetTrigger(SpinTrigger);
    }

    // Animation event on the spin animation
    public void SpinHit()
    {
        int damage = Mathf.RoundToInt(playerStats.strength.Value * spin.strengthMultiplier);
        DealAreaDamage(transform.position + Vector3.up, spin.radius, damage, DamageType.Physical, spin.poiseDamage);

        if (spinParticles != null)
            Destroy(Instantiate(spinParticles, transform), 2f);
    }

    // Unkillable (R)
    public void ActivateUnkillable(float duration)
    {
        unkillableUntil = Time.time + duration;

        if (unkillableParticles != null)
            Destroy(Instantiate(unkillableParticles, transform), duration);
    }

    // While Unkillable is on he takes no damage at all, so hits don't flinch or stagger him either
    public int InterceptDamage(int damage, DamageType damageType, CharacterCombat attacker)
    {
        return UnkillableActive ? 0 : damage;
    }
}
