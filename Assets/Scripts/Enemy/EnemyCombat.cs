// AI use: Claude (Anthropic) wrote the attack list support, body-part hitboxes, enemy stats and projectiles.

using System.Collections.Generic;
using UnityEngine;

// Enemy attacks. EnemyController picks which attack to do, this plays it.
// Enemies don't need a weapon: their damage is their Strength, and their hitboxes are Hitbox
// components anywhere on their body (jaw, claws, spikes...), each with a part name.
// It also lets the player's scripts know whenever any enemy starts an attack.
public class EnemyCombat : CharacterCombat
{
    [System.Serializable]
    public class ProjectileSettings
    {
        public GameObject prefab;
        public Transform muzzle;               // where the projectile comes out
        public float speed = 12f;
        public float lifetime = 4f;
        public bool homing;
        public float turnSpeed = 180f;
    }

    // Used by the Acrobat's auto dodge and the Fortune Teller's foresight
    public static event System.Action<EnemyCombat> OnAnyEnemyAttack;

    static readonly int AttackIDParam = Animator.StringToHash("AttackID");

    public Transform lockOnTransform;

    // How hard it hits is Strength on CharacterStats, times the attack's damage multiplier
    [Header("Damage")]
    [SerializeField] DamageType damageType = DamageType.Physical;

    [Header("Projectile (ranged enemies)")]
    [SerializeField] List<ProjectileSettings> projectiles = new List<ProjectileSettings>();

    // Set by BossPhases while the game runs
    public float attackSpeedMultiplier = 1f;

    [Header("Grabs")]
    [Tooltip("How far outside the grab hitbox the player can be and still get caught")]
    [SerializeField] float grabReach = 0.4f;
    [Tooltip("Where a grabbed player is held (the middle of their body goes here). Put it under the grabbing hand so they get carried. Leave empty to hold them where they were caught")]
    [SerializeField] Transform grabPoint;

    PlayerController grabbedPlayer;
    public bool IsGrabbing => grabbedPlayer != null;
    float damageMultiplier = 1f; // from the attack being played
    List<Hitbox> hitboxes;
    List<Hitbox> chosenHitboxes = new List<Hitbox>();

    // The enemy only attacks when the controller tells it to, so it shouldn't queue combos
    protected override bool CanQueueCombo => false;

    protected override DamageType AttackDamageType => damageType;

    protected override void OnEnable()
    {
        base.OnEnable();
        OnAttack += AnnounceAttack;
    }

    protected override void OnDisable()
    {
        base.OnDisable();
        OnAttack -= AnnounceAttack;
    }

    // Picks the animation for this attack (AttackID) and starts it
    public void StartAttack(EnemyAttack attack)
    {
        if (IsAttacking)
            return;

        damageMultiplier = attack.damageMultiplier;
        stats.HyperArmour = attack.hyperArmour;
        animator.SetFloat(AttackIDParam, attack.animationID);
        // A bit faster or slower each time, so every swing isn't the same rhythm
        float variation = Random.Range(1f - attack.speedVariation, 1f + attack.speedVariation);
        animator.SetFloat(AttackSpeedParam, attack.animationSpeed * variation * attackSpeedMultiplier);
        TryAttack();
    }

    protected override int GetAttackDamage()
    {
        return Mathf.RoundToInt(stats.strength.Value * damageMultiplier);
    }

    protected override void OnSuccessfulHit(CharacterStats target, int damageDealt)
    {
        // Enemies hitting the player increases insanity
        if (target is PlayerStats player)
            player.IncreaseInsanity(player.damagedInsanityIncreaseAmount);
    }

    // Every hitbox on the enemy, found once the first time they're needed
    protected override List<Hitbox> AllHitboxes
    {
        get
        {
            if (hitboxes == null)
            {
                hitboxes = new List<Hitbox>(GetComponentsInChildren<Hitbox>(true));
                foreach (Hitbox hitbox in hitboxes)
                    hitbox.Setup(this);
            }

            return hitboxes;
        }
    }

    // The part name typed into the animation event picks the hitbox
    // empty means use all of them
    protected override List<Hitbox> GetHitboxes(string part)
    {
        if (string.IsNullOrEmpty(part))
            return AllHitboxes;

        chosenHitboxes.Clear();

        foreach (Hitbox hitbox in AllHitboxes)
        {
            if (hitbox.partName == part)
                chosenHitboxes.Add(hitbox);
        }

        return chosenHitboxes;
    }

    protected override bool CanShoot => projectiles[0].prefab != null;

    protected override void Shoot(int index)
    {
        Transform muzzle = projectiles[index].muzzle != null ? projectiles[index].muzzle : transform;
        LaunchProjectile(projectiles[index].prefab, muzzle, projectiles[index].speed, projectiles[index].lifetime, projectiles[index].homing, projectiles[index].turnSpeed);
    }

    void AnnounceAttack()
    {
        OnAnyEnemyAttack?.Invoke(this);
    }

    // Grabs

    // Animation event: grabs the player if they're touching the hitbox with this part name (empty means any).
    // They can't move until ReleaseGrab, or until this attack ends or gets cancelled. Shields don't stop grabs, dodging does.
    public void StartGrab(string part)
    {
        if (Interrupted || Target == null)
            return;

        PlayerController player = Target.GetComponentInParent<PlayerController>();
        if (player == null || !CanDamage(Target.GetComponentInParent<CharacterStats>()))
            return;

        Bounds body = player.GetComponent<Collider>().bounds;

        foreach (Hitbox hitbox in GetHitboxes(part))
        {
            // A little bigger than the hitbox, so a grab doesn't miss by a hair
            Bounds reach = hitbox.GetComponent<Collider>().bounds;
            reach.Expand(grabReach * 2f);

            if (reach.Intersects(body))
            {
                grabbedPlayer = player;
                player.GetGrabbed(this, grabPoint);
                return;
            }
        }
    }

    // Animation event: lets go of the player
    public void ReleaseGrab()
    {
        if (grabbedPlayer != null)
            grabbedPlayer.Release(this);

        grabbedPlayer = null;
    }

    // Never keep hold of the player once the attack is over or got cancelled (stun, stagger, death)
    protected override void OnAttackFinished()
    {
        ReleaseGrab();
        stats.HyperArmour = 0f;
    }
}
