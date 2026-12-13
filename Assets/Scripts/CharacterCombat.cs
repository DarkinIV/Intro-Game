// AI use: Claude added target checks, ability and area damage, and simplified the rest.

using System;
using System.Collections.Generic;
using UnityEngine;

// Attacking for both the player and the enemies.
// Animation events (OpenHitbox, FireProjectile, the combo window) decide when things happen during a swing,
// and AttackStateBehaviour tells us whether we're in an attack animation at all.
// A swing commits you until RecoveryStart (rolling allowed) and EndAttack (walking allowed).
// Where the hitboxes and projectiles come from is up to each kind of character:
// PlayerCombat uses the weapon being held, EnemyCombat uses the enemy's own body parts and stats.
[RequireComponent(typeof(CharacterStats))]
public class CharacterCombat : MonoBehaviour
{
    // How long the animator gets to actually start the attack after it's pressed
    const float AttackStartGrace = 0.3f;
    static readonly int AttackTrigger = Animator.StringToHash("Attack");
    static readonly int StopAttackTrigger = Animator.StringToHash("StopAttack");
    protected static readonly int AttackSpeedParam = Animator.StringToHash("AttackSpeed");

    public Transform Target;

    protected CharacterStats stats;
    public Animator animator;

    int activeAttackStates; // can be 2 for a moment while blending into the next combo hit
    float pendingUntil; // attack pressed but the animator hasn't started it yet
    bool canCombo; // pressing now queues the next hit
    bool canContinue; // from ContinueCombo until the window closes, the next hit can start straight away
    bool queued;
    bool interrupted; // ignore events from an attack that got cancelled
    bool committed; // the hit has happened
    bool canRollOut;
    float recoveryStartTime;
    bool recovered; // the hit is over so we can move again
    bool hasStopTrigger; // enemies' animators don't have StopAttack

    bool Busy => activeAttackStates > 0 || Time.time < pendingUntil;

    // True from pressing attack until the attack animation has finished
    public bool IsAttacking => Busy;

    public bool IsMovementLocked => Busy && !recovered;
    public bool IsCommitted => committed && !recovered;
    public bool CanCancel => !Busy || recovered || canRollOut;   // roll or block out of the swing
    public int AttackPower => GetAttackDamage() + BonusDamage;
    public bool IsBuffering => canCombo || canContinue || canRollOut;
    public float MoveMultiplier => IsMovementLocked ? AttackMoveMultiplier : 1f;

    public event System.Action OnAttack; // attack was pressed
    public event System.Action OnStrike; // the hitbox opened or the projectile was fired
    public event System.Action<CharacterStats> OnHit;

    static readonly List<Hitbox> noHitboxes = new List<Hitbox>();

    protected virtual void Awake()
    {
        stats = GetComponent<CharacterStats>();
        animator = GetComponentInChildren<Animator>();

        foreach (AnimatorControllerParameter parameter in animator.parameters)
        {
            if (parameter.nameHash == StopAttackTrigger)
                hasStopTrigger = true;
        }
    }

    protected virtual void OnEnable()
    {
        stats.OnHealthReachedZero += CancelAttack;
    }

    protected virtual void OnDisable()
    {
        stats.OnHealthReachedZero -= CancelAttack;

        // The animator might get disabled before it calls exit on the attack state
        activeAttackStates = 0;
        pendingUntil = 0f;
        committed = false;
        recovered = false;
        ResetAttackFlags();

        if (animator.isActiveAndEnabled)
            animator.ResetTrigger(AttackTrigger);
    }

    protected virtual bool CanQueueCombo => true;

    public virtual void TryAttack()
    {
        if (stats.IsDead || !IsArmed)
            return;

        // Also once the swing is over
        if (!Busy || recovered)
        {
            StartAttack();
            return;
        }

        // A press in the combo window is remembered and the next hit starts once ContinueCombo has happened
        if ((canCombo || canContinue) && CanQueueCombo)
        {
            queued = true;
            TryContinue();
        }
    }

    void StartAttack()
    {
        if (!CanAttack())
            return;

        queued = false;
        canCombo = false;
        recovered = false;
        committed = false;
        pendingUntil = Time.time + AttackStartGrace;

        animator.SetTrigger(AttackTrigger);
        OnAttack?.Invoke();
    }

    // Used by rolling, blocking, jumping or walking out of a swing, stuns and dying. Also cuts the animation
    public void CancelAttack()
    {
        if (Busy && hasStopTrigger)
            animator.SetTrigger(StopAttackTrigger);

        interrupted = true;
        recovered = true;
        pendingUntil = 0f;
        ResetAttackFlags();
        animator.ResetTrigger(AttackTrigger);
    }

    public void ClearQueuedAttack()
    {
        queued = false;
    }

    // Moving can cut the swing a moment after it can be rolled out of, unless the next hit is queued
    public bool CanMoveOut(float delay)
    {
        return !queued && (recovered || (canRollOut && Time.time >= recoveryStartTime + delay));
    }

    void ResetAttackFlags()
    {
        canCombo = false;
        canContinue = false;
        canRollOut = false;
        queued = false;
        CloseAllHitboxes();
        OnAttackFinished();
    }

    // The attack ended, got cancelled, or the character was switched off (enemies let go of grabs here)
    protected virtual void OnAttackFinished() { }

    // True after an attack got cancelled, until the next attack starts
    protected bool Interrupted => interrupted;

    // Called by AttackStateBehaviour
    public void AttackStateEntered()
    {
        activeAttackStates++;
        pendingUntil = 0f;
        interrupted = false;
        canCombo = false;
        canContinue = false;
        canRollOut = false;
        committed = false;
        recovered = false;

        if (hasStopTrigger)
            animator.ResetTrigger(StopAttackTrigger);
    }

    public void AttackStateExited()
    {
        activeAttackStates = Mathf.Max(0, activeAttackStates - 1);

        if (activeAttackStates == 0)
        {
            committed = false;
            recovered = false;
            ResetAttackFlags();
        }
    }

    // Animation events

    public void OpenComboWindow()
    {
        if (!interrupted)
            canCombo = true;
    }

    public void CloseComboWindow()
    {
        canCombo = false;
        canContinue = false;
        queued = false;
    }

    // From here until CloseComboWindow (or EndAttack) the next hit can start
    public void ContinueCombo()
    {
        canContinue = !interrupted;
        TryContinue();
    }

    // Starts the next hit if attack was pressed and ContinueCombo has happened
    void TryContinue()
    {
        if (!queued || !canContinue || !CanAttack())
            return;

        queued = false;
        canContinue = false;   // only one next hit per window
        canRollOut = false;    // committed to the next hit now
        CloseAllHitboxes();
        animator.SetTrigger(AttackTrigger);
        OnAttack?.Invoke();
    }

    // From here some actions can cancel the swing
    public void RecoveryStart()
    {
        if (interrupted)
            return;

        canRollOut = true;
        recoveryStartTime = Time.time;
    }

    // No next hit was queued, so the attack is over
    public virtual void EndAttack()
    {
        committed = false;
        recovered = true;
        ResetAttackFlags();
        animator.ResetTrigger(AttackTrigger);
    }

    // Leave "part" empty to open every hitbox or type a part
    public void OpenHitbox(string part)
    {
        if (interrupted)
            return;

        committed = true;

        List<Hitbox> hitboxes = GetHitboxes(part);
        if (hitboxes.Count == 0 || !ConsumeAttackCost())
            return;

        foreach (Hitbox hitbox in hitboxes)
            hitbox.StartSwing();

        OnStrike?.Invoke();
    }

    public void CloseHitbox(string part)
    {
        foreach (Hitbox hitbox in GetHitboxes(part))
            hitbox.StopSwing();
    }

    void CloseAllHitboxes()
    {
        foreach (Hitbox hitbox in AllHitboxes)
            hitbox.StopSwing();
    }

    public void FireProjectile(int index)
    {
        if (interrupted)
            return;

        committed = true;

        if (!CanShoot || !ConsumeAttackCost())
            return;

        Shoot(index);
        OnStrike?.Invoke();
    }

    // Used by Shoot in the player and enemy combat scripts
    protected void LaunchProjectile(GameObject prefab, Transform muzzle, float speed, float lifetime, bool homing, float turnSpeed)
    {
        Vector3 direction = GetAimDirection(muzzle.position);
        GameObject projectile = Instantiate(prefab, muzzle.position, Quaternion.LookRotation(direction));
        projectile.GetComponent<Projectile>().Launch(this, Target, speed, lifetime, homing, turnSpeed);
    }

    protected virtual Vector3 GetAimDirection(Vector3 origin)
    {
        return Target != null ? (Target.position + Vector3.up - origin).normalized : transform.forward;
    }

    // Each character's combat script can change these
    protected virtual bool IsArmed => true;
    protected virtual float AttackMoveMultiplier => 1f;
    protected virtual int BonusDamage => 0;
    protected virtual List<Hitbox> AllHitboxes => noHitboxes;
    protected virtual List<Hitbox> GetHitboxes(string part) => AllHitboxes;
    protected virtual bool CanShoot => false;
    protected virtual void Shoot(int index) { }
    protected virtual bool CanAttack() => true;
    protected virtual bool ConsumeAttackCost() => true;
    protected virtual int GetAttackDamage() => stats.strength.Value;
    protected virtual int GetPoiseDamage() => GetAttackDamage() + BonusDamage;   // the same as the damage unless changed
    protected virtual DamageType AttackDamageType => DamageType.Physical;
    protected virtual void OnSuccessfulHit(CharacterStats target, int damageDealt) { }

    // Not ourselves, not dead and not on our team (checked with tags)
    public bool IsValidTarget(CharacterStats victim)
    {
        if (victim == null || victim == stats || stats.IsDead || victim.IsDead)
            return false;

        return !gameObject.CompareTag(victim.tag);
    }

    public bool CanDamage(CharacterStats victim)
    {
        if (!IsValidTarget(victim))
            return false;

        // They're dodging. Tell them so perfect dodges can be rewarded.
        if (victim.IsInvulnerable)
        {
            victim.NotifyHitAvoided(this);
            return false;
        }

        return true;
    }

    // multiplier is less than 1 when the hit was partly blocked
    public void DealDamage(CharacterStats victim, float multiplier = 1f)
    {
        if (!CanDamage(victim))
            return;

        int damage = Mathf.RoundToInt((GetAttackDamage() + BonusDamage) * multiplier);
        int poiseDamage = Mathf.RoundToInt(GetPoiseDamage() * multiplier);

        if (damage <= 0)
            return;

        victim.TakeDamage(damage, AttackDamageType, this, poiseDamage);

        OnSuccessfulHit(victim, damage);
        OnHit?.Invoke(victim);
    }

    // Same as a weapon hit but doesn't call OnHit, so things like the riposte don't trigger off it
    // poiseDamage is how hard the ability knocks them. Leave it as -1 to use the damage (a riposte staggers hard)
    public void DealAbilityDamage(CharacterStats victim, int damage, DamageType damageType = DamageType.Physical, int poiseDamage = -1)
    {
        if (!CanDamage(victim))
            return;

        victim.TakeDamage(damage, damageType, this, poiseDamage);
        OnSuccessfulHit(victim, damage);
    }

    public void DealAreaDamage(Vector3 center, float radius, int damage, DamageType damageType = DamageType.Physical, int poiseDamage = -1)
    {
        // A character can have more than one collider so make sure we only hit them once
        HashSet<CharacterStats> alreadyHit = new HashSet<CharacterStats>();

        foreach (Collider col in Physics.OverlapSphere(center, radius, ~0, QueryTriggerInteraction.Ignore))
        {
            CharacterStats victim = col.GetComponentInParent<CharacterStats>();

            if (victim != null && alreadyHit.Add(victim))
                DealAbilityDamage(victim, damage, damageType, poiseDamage);
        }
    }
}
