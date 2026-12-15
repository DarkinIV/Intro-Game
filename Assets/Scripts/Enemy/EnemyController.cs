using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

// The enemy's brain. It's always in one of these states:
//   Idle           hasn't noticed the player yet
//   Chase          gets in range of the attack it picked
//   Attack         plays the attack, only tracking the player for the first moment
//   Recover        a short pause after attacking
//   Staggered      ran out of poise from taking hits
//   Stunned        whip pull, parry
//   Busy           playing a special animation, like a boss roaring
//   Dead           Dead enemies get switched off so they can come back when the player rests or dies
// The attacks are a list on this component, so the same brain works for every enemy.
[RequireComponent(typeof(NavMeshAgent))]
[RequireComponent(typeof(CharacterStats))]
[RequireComponent(typeof(EnemyCombat))]
public class EnemyController : MonoBehaviour, IResettable
{
    public enum State { Idle, Ambush, Chase, Circle, Attack, Recover, Block, Staggered, Stunned, Busy, Dead }

    // Animator parameters, turned into numbers once instead of looking up the name every frame
    static readonly int SpeedParam = Animator.StringToHash("Speed");
    static readonly int HorizontalParam = Animator.StringToHash("Horizontal");
    static readonly int VerticalParam = Animator.StringToHash("Vertical");
    static readonly int StunnedParam = Animator.StringToHash("isStunned");
    static readonly int StaggerTrigger = Animator.StringToHash("Stagger");
    static readonly int StaggerIDParam = Animator.StringToHash("StaggerID");
    static readonly int DeathIDParam = Animator.StringToHash("DeathID");
    static readonly int DieTrigger = Animator.StringToHash("Die");

    public State currentState; // just so you can see what it's doing in the inspector

    [Header("Sight")]
    [SerializeField] float detectionRadius = 10f; // how far it can see
    [SerializeField] float viewAngle = 120f;
    [SerializeField] float hearingRadius = 3f; // notices the player this close even from behind
    [SerializeField] float eyeHeight = 1.6f;
    [SerializeField] LayerMask sightBlockers = ~0;
    [SerializeField] float loseTargetRadius = 13f;
    [SerializeField] float forgetTime = 5f; // gives up after not seeing the player for this long
    [SerializeField] float allyAlertRadius = 8f; // enemies this close join in when one spots the player

    // Run speed and turn speed are on CharacterStats
    [Header("Movement")]
    [Range(0f, 1f)][SerializeField] float walkMultiplier = 0.5f;

    [Header("Attacks")]
    [SerializeField] List<EnemyAttack> attacks = new List<EnemyAttack>();
    [SerializeField] float recoveryTime = 0.8f; // pause after every attack
    [Tooltip("When the attack it picked doesn't fit the distance, how long it waits before checking again, in seconds")]
    [SerializeField] float repickTime = 0.5f;
    [Tooltip("If the player is more than this far outside the attack's min-max range at that check, it picks another attack")]
    [SerializeField] float repickDistance = 2f;

    [Header("Spotting")] // Optional
    [SerializeField] string spotAnimation;
    [SerializeField] float spotAnimationTime = 1.5f;

    [Header("Type")]
    [SerializeField] bool isHeavy;
    [SerializeField] bool isBoss;

    [Header("UI")]
    [SerializeField] Transform uiAnchor;

    [Header("Stagger")]
    [Tooltip("How many stagger animations its animator picks from with StaggerID. Leave at 1 if it only has one (then it doesn't need StaggerID)")]
    [SerializeField] int staggerAnimations = 1;

    [Header("Death")]
    [SerializeField] int deathAnimations = 5;
    [SerializeField] float corpseTime = 6f;

    // Every enemy in the scene, so they can alert each other
    static List<EnemyController> allEnemies = new List<EnemyController>();

    static RaycastHit[] sightHits = new RaycastHit[8];

    NavMeshAgent agent;
    Animator animator;
    CharacterStats stats;
    EnemyCombat combat;

    Transform target;
    float targetRadius; // how wide the player's body is, so small enemies stop at it
    EnemyAttack currentAttack;
    float nextRepickTime;
    Quaternion homeRotation;
    float stateStartTime;
    float stunnedUntil;
    float lastSeenTime;
    float nextSightCheck;
    float busyUntil; // when the special animation ends
    float recoverUntil; // when the pause after an attack ends
    Vector3 lastDestination;
    float stoppingDistance;
    float lungeScale = 1f;
    float groundOffset;          // the agent's baseOffset when standing on the NavMesh
    const float fallSpeed = 6f;  // how fast it drops back down if an attack in the air gets interrupted
    bool hasSpottedPlayer;

    // How it started, for ResetState
    Vector3 startPosition;
    Quaternion startRotation;
    List<EnemyAttack> startAttacks;
    List<Collider> collidersOffWhenDead = new List<Collider>();

    public bool IsHeavy => isHeavy;
    public bool IsStunned => Time.time < stunnedUntil;
    public Transform Target => target;

    // BossPhases uses these to show and hide the boss health bar
    public event System.Action OnSpottedPlayer;
    public event System.Action OnLostPlayer;

    // After it's been reset, so EnemyAmbush can hide again
    public event System.Action OnReset;

    float TimeInState => Time.time - stateStartTime;

    void Awake()
    {
        agent = GetComponent<NavMeshAgent>();
        animator = GetComponent<Animator>();
        stats = GetComponent<CharacterStats>();
        combat = GetComponent<EnemyCombat>();
        stoppingDistance = agent.stoppingDistance;
        groundOffset = agent.baseOffset;

        startPosition = transform.position;
        startRotation = transform.rotation;
        startAttacks = attacks;
        WorldReset.Add(this);
    }

    void OnDestroy()
    {
        WorldReset.Remove(this);
    }

    void OnEnable()
    {
        allEnemies.Add(this);
        stats.OnDamaged += OnHurt;
        stats.OnStaggered += Stagger;
    }

    void OnDisable()
    {
        allEnemies.Remove(this);
        stats.OnDamaged -= OnHurt;
        stats.OnStaggered -= Stagger;
    }

    void Start()
    {
        // We turn the enemy ourselves so it can face the player while attacking
        agent.updateRotation = false;

        homeRotation = transform.rotation;

        // Spread out the sight checks so the enemies don't all raycast on the same frame
        nextSightCheck = Time.time + Random.value * 0.2f;

        stats.OnHealthReachedZero += Die;

        if (!isBoss)
            EnemyUIManager.instance.Create(this, uiAnchor);
    }

    void Update()
    {
        if (currentState == State.Dead)
            return;

        if (IsStunned)
        {
            SetState(State.Stunned);
            UpdateAnimator();
            return;
        }

        // Let the stagger or special animation (like a boss roar) play out
        if ((currentState == State.Staggered && stats.IsStaggered) || (currentState == State.Busy && Time.time < busyUntil))
        {
            UpdateAnimator();
            return;
        }

        // The stun, stagger or special animation just ran out
        if (currentState == State.Stunned || currentState == State.Staggered || currentState == State.Busy)
            SetState(target != null ? State.Chase : State.Idle);

        UpdateSight();

        switch (currentState)
        {
            case State.Idle: UpdateIdle(); break;
            case State.Chase: UpdateChase(); break;
            case State.Attack: UpdateAttack(); break;
            case State.Recover: UpdateRecover(); break;
        }

        UpdateAnimator();
    }

    void SetState(State state)
    {
        if (currentState == state)
            return;

        currentState = state;
        stateStartTime = Time.time;
    }

    // The agent moves the enemy normally. During attacks we use the animation's own movement
    void OnAnimatorMove()
    {
        if (!agent.enabled || !agent.isOnNavMesh)
            return;

        if (currentState != State.Attack)
        {
            // Knocked out of a jump or plunge (stagger, stun), so it falls back down
            agent.baseOffset = Mathf.MoveTowards(agent.baseOffset, groundOffset, fallSpeed * Time.deltaTime);
            return;
        }

        Vector3 step = animator.deltaPosition;

        // The agent can't leave the NavMesh, so the animation's height (a jump or plunge) lifts the body above the agent instead
        agent.baseOffset = Mathf.Max(groundOffset, agent.baseOffset + step.y);

        step *= lungeScale; // lungeScale alters the distance covered by a move
        step.y = 0f;
        agent.Move(step);
    }

    // Animation events for attacks that jump or lunge at the player
    void StartLunge()
    {
        if (currentState != State.Attack || currentAttack.lungeDistance <= 0f)
            return;

        float distance = Flat(target.position - transform.position).magnitude - stoppingDistance;
        lungeScale = Mathf.Clamp(distance / currentAttack.lungeDistance, 0f, currentAttack.maxLungeStretch);
    }

    void EndLunge()
    {
        lungeScale = 1f;
    }

    void LateUpdate()
    {
        if (isHeavy || target == null || currentState == State.Dead || combat.IsGrabbing || !agent.enabled || !agent.isOnNavMesh)
            return;

        Vector3 away = Flat(transform.position - target.position);
        float overlap = agent.radius + targetRadius - away.magnitude;

        if (overlap > 0f && away.sqrMagnitude > 0.0001f)
            agent.Move(away.normalized * overlap);
    }

    void UpdateAnimator()
    {
        animator.SetBool(StunnedParam, IsStunned);

        Vector3 velocity = agent.velocity;
        velocity.y = 0f;
        animator.SetFloat(SpeedParam, velocity.magnitude);

        // Movement relative to where it's facing
        Vector3 localVelocity = transform.InverseTransformDirection(velocity);
        animator.SetFloat(HorizontalParam, localVelocity.x);
        animator.SetFloat(VerticalParam, localVelocity.z);
    }

    // Noticing and losing the player

    void UpdateSight()
    {
        // raycast for looking
        if (Time.time < nextSightCheck)
            return;

        nextSightCheck = Time.time + 0.2f;

        if (Player.instance == null || Player.instance.playerStats.IsDead)
        {
            if (target != null)
                LoseTarget();
            return;
        }

        Transform player = Player.instance.transform;
        bool seen = CanSee(player);

        if (target == null)
        {
            if (seen)
                Notice(player, true);
            return;
        }

        if (seen)
            lastSeenTime = Time.time;

        // Don't give up halfway through a swing
        if (currentState == State.Attack)
            return;

        bool tooFar = Vector3.Distance(transform.position, target.position) > loseTargetRadius;
        if (tooFar || Time.time - lastSeenTime > forgetTime)
            LoseTarget();
    }

    bool CanSee(Transform player)
    {
        Vector3 eyes = transform.position + Vector3.up * eyeHeight;
        Vector3 toPlayer = player.position + Vector3.up - eyes;
        float distance = toPlayer.magnitude;

        if (distance > detectionRadius)
            return false;

        // Close enough to hear them regardless direction faced
        if (distance <= hearingRadius)
            return true;

        if (Vector3.Angle(transform.forward, toPlayer) > viewAngle * 0.5f)
            return false;

        // Anything solid in between blocks the view (characters don't)
        int hitCount = Physics.RaycastNonAlloc(eyes, toPlayer / distance, sightHits, distance, sightBlockers, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < hitCount; i++)
        {
            if (sightHits[i].collider.GetComponentInParent<CharacterStats>() == null)
                return false;
        }

        return true;
    }

    void Notice(Transform player, bool alertAllies)
    {
        if (target != null || currentState == State.Dead)
            return;

        target = player;
        targetRadius = player.GetComponent<CharacterController>().radius;
        lastSeenTime = Time.time;
        currentAttack = null;
        SetState(State.Chase);
        OnSpottedPlayer?.Invoke();

        // Only the first time
        if (!hasSpottedPlayer && !string.IsNullOrEmpty(spotAnimation))
            PlayAnimation(spotAnimation, spotAnimationTime);
        hasSpottedPlayer = true;

        if (!alertAllies)
            return;

        foreach (EnemyController ally in allEnemies)
        {
            if (ally != this && Vector3.Distance(transform.position, ally.transform.position) <= allyAlertRadius)
                ally.Notice(player, false);
        }
    }

    void LoseTarget()
    {
        target = null;
        combat.Target = null;
        currentAttack = null;
        StopMoving(); // otherwise it keeps walking to where the player was
        SetState(State.Idle);
        OnLostPlayer?.Invoke();
    }

    // Getting hit or stunned by the player always gets its attention
    void NoticeAttacker()
    {
        if (target == null && Player.instance != null)
            Notice(Player.instance.transform, true);
    }

    void OnHurt(int damage)
    {
        NoticeAttacker();
    }

    // It stays staggered for the Stagger Time
    void Stagger()
    {
        Interrupt(State.Staggered);

        // Picks one of its stagger animations, like the death animations
        if (staggerAnimations > 1)
            animator.SetFloat(StaggerIDParam, Random.Range(0, staggerAnimations));

        animator.SetTrigger(StaggerTrigger);
    }

    // Stops whatever it was doing and switches to a stagger, stun or special animation
    void Interrupt(State state)
    {
        combat.CancelAttack();
        StopMoving();
        SetState(state);
    }

    // States

    void UpdateIdle()
    {
        // Slowly turn back to the way it was facing when it spawned
        TurnTowards(homeRotation * Vector3.forward, 0.3f);
    }

    void UpdateChase()
    {
        Vector3 toTarget = Flat(target.position - transform.position);
        float distance = toTarget.magnitude;

        // Pick an attack, preferring one that fits the distance we're at
        if (currentAttack == null || !currentAttack.IsReady)
        {
            currentAttack = PickAttack(distance) ?? PickAttack(-1f);
            nextRepickTime = Time.time + repickTime;
        }

        // The attack doesn't fit the distance. Every repickTime, if the player is still more than
        // repickDistance outside its range, pick again. Otherwise keep it and get into range.
        float outOfRange = currentAttack != null ? OutOfRange(currentAttack, distance) : 0f;
        if (outOfRange > 0f && Time.time >= nextRepickTime)
        {
            nextRepickTime = Time.time + repickTime;

            if (outOfRange > repickDistance)
                currentAttack = PickAttack(distance) ?? PickAttack(-1f);
        }

        // With every attack on cooldown it just gets close and waits
        float maxRange = currentAttack != null ? currentAttack.maxRange : stoppingDistance;
        float minRange = currentAttack != null ? currentAttack.minRange : 0f;

        if (distance > maxRange)
        {
            // Don't let the agent stop short of a short attack (it would stand there doing nothing)
            agent.stoppingDistance = Mathf.Min(stoppingDistance, maxRange * 0.9f);
            MoveTo(target.position, stats.GetMoveSpeed());
            TurnTowards(agent.desiredVelocity);
            return;
        }

        // Too close for this attack (like a ranged one), so step back while facing the player
        if (distance < minRange)
        {
            MoveTo(transform.position - toTarget.normalized, stats.GetMoveSpeed() * walkMultiplier);
            TurnTowards(toTarget);
            return;
        }

        // In range: stop, turn to face the player, and attack once facing them
        StopMoving();
        TurnTowards(toTarget);

        // Not while the last attack's animation is still finishing
        if (currentAttack != null && currentAttack.IsReady && !combat.IsAttacking && Vector3.Angle(transform.forward, toTarget) <= currentAttack.maxAngle)
            BeginAttack();
    }

    // How far outside the attack's min-max range the player is (0 when it fits)
    float OutOfRange(EnemyAttack attack, float distance)
    {
        if (distance > attack.maxRange)
            return distance - attack.maxRange;
        if (distance < attack.minRange)
            return attack.minRange - distance;
        return 0f;
    }

    void BeginAttack()
    {
        SetState(State.Attack);
        stateStartTime = Time.time;   // a follow-up is already in Attack, so restart the timer for its tracking
        lungeScale = 1f;
        StopMoving();

        currentAttack.readyTime = Time.time + currentAttack.cooldown;
        combat.Target = target;
        combat.StartAttack(currentAttack);
    }

    void UpdateAttack()
    {
        // Keep tracking the player for the first moment, then commit, so a well timed sidestep works
        if (TimeInState < currentAttack.trackTime)
            TurnTowards(Flat(target.position - transform.position));

        if (!combat.IsAttacking)
        {
            // The attack's own pause if it has one otherwise default
            recoverUntil = Time.time + (currentAttack.recoveryTime > 0f ? currentAttack.recoveryTime : recoveryTime);
            currentAttack = PickFollowUp();

            if (currentAttack != null)
                BeginAttack();
            else
                SetState(State.Recover);
        }
    }

    // Follow up into another attack instead of recovering so the player can't punish after every single swing
    EnemyAttack PickFollowUp()
    {
        if (Random.value > currentAttack.followUpChance)
            return null;

        float distance = Flat(target.position - transform.position).magnitude;

        return PickAttack(distance);
    }

    void UpdateRecover()
    {
        // A slow turn, so the player has a window to punish it
        TurnTowards(Flat(target.position - transform.position), 0.3f);

        if (Time.time >= recoverUntil)
            SetState(State.Chase);
    }

    // Picks an attack at random. Attacks with a higher weight come up more often.
    // With a distance it only picks attacks in range, with -1 it picks any attack that's ready.
    EnemyAttack PickAttack(float distance)
    {
        float totalWeight = 0f;
        foreach (EnemyAttack attack in attacks)
        {
            if (CanUse(attack, distance))
                totalWeight += attack.weight;
        }

        float roll = Random.value * totalWeight;
        EnemyAttack picked = null;

        foreach (EnemyAttack attack in attacks)
        {
            if (!CanUse(attack, distance))
                continue;

            picked = attack;
            roll -= attack.weight;
            if (roll <= 0f)
                break;
        }

        return picked;
    }

    bool CanUse(EnemyAttack attack, float distance)
    {
        if (!attack.IsReady)
            return false;

        return distance < 0f || OutOfRange(attack, distance) == 0f;
    }

    // Moving and turning

    void MoveTo(Vector3 position, float speed)
    {
        if (!agent.enabled || !agent.isOnNavMesh)
            return;

        agent.speed = speed;
        agent.isStopped = false;

        // Working out a path is slow, so only ask for a new one when the spot has moved a bit (or it has no path)
        if ((position - lastDestination).sqrMagnitude > 0.25f || (!agent.hasPath && !agent.pathPending))
        {
            agent.SetDestination(position);
            lastDestination = position;
        }
    }

    void StopMoving()
    {
        if (agent.enabled && agent.isOnNavMesh)
        {
            agent.isStopped = true;
            agent.ResetPath();

            // Otherwise it keeps its speed and slows down over time, sliding along with the walk animation playing
            agent.velocity = Vector3.zero;
        }
    }

    void TurnTowards(Vector3 direction, float speedScale = 1f)
    {
        direction.y = 0f;
        if (direction.sqrMagnitude < 0.001f)
            return;

        Quaternion rotation = Quaternion.LookRotation(direction);
        transform.rotation = Quaternion.Slerp(transform.rotation, rotation, stats.turnSpeed * speedScale * Time.deltaTime);
    }

    Vector3 Flat(Vector3 vector)
    {
        vector.y = 0f;
        return vector;
    }

    // Called by the player's abilities

    // Stops the enemy and cancels its attack (whip pull, parry)
    public void Stun(float duration)
    {
        if (currentState == State.Dead)
            return;

        stunnedUntil = Mathf.Max(stunnedUntil, Time.time + duration);
        stats.LockPoise(duration); // hits while it's stunned don't count towards a stagger
        Interrupt(State.Stunned);
        NoticeAttacker();
    }

    // Moves the enemy along the NavMesh so it doesn't get pulled through walls (whip pull)
    public void Displace(Vector3 offset)
    {
        if (agent.enabled && agent.isOnNavMesh)
            agent.Move(offset);
        else
            transform.position += offset;
    }

    // Called by BossPhases

    // Stands still and plays an animation for a moment, like a boss roaring at the start of the fight or a new phase
    public void PlayAnimation(string trigger, float duration)
    {
        if (currentState == State.Dead)
            return;

        busyUntil = Time.time + duration;
        stats.LockPoise(duration); // a boss can't be staggered out of its roar or heal
        Interrupt(State.Busy);

        if (!string.IsNullOrEmpty(trigger))
            animator.SetTrigger(trigger);
    }

    public void SetAttacks(List<EnemyAttack> newAttacks)
    {
        attacks = newAttacks;

        // Pick from the new list (unless it's in the middle of an attack)
        if (currentState != State.Attack)
            currentAttack = null;
    }

    // Called by EnemyAmbush when it springs: it already knows where the player is,
    // so it skips spotting them and goes straight into the named attack, facing them
    public void AmbushAttack(Transform player, string attackName)
    {
        Notice(player, true);

        foreach (EnemyAttack attack in attacks)
        {
            if (attack.name != attackName)
                continue;

            // Snap round to face them (a rooted tree has no turn speed)
            Vector3 toPlayer = Flat(player.position - transform.position);
            if (toPlayer.sqrMagnitude > 0.01f)
                transform.rotation = Quaternion.LookRotation(toPlayer);

            currentAttack = attack;
            BeginAttack();
            return;
        }

        // No attack with that name, so it just fights normally
    }

    void Die()
    {
        SetState(State.Dead);
        target = null;

        // Corpses shouldn't block anyone or get in the way of the NavMesh.
        // Remember which colliders were on so ResetState only turns those back on.
        StopMoving();

        // Killed in the air, so it lands before the agent is switched off (otherwise the corpse floats)
        transform.position += Vector3.up * (groundOffset - agent.baseOffset);
        agent.baseOffset = groundOffset;
        agent.enabled = false;
        foreach (Collider col in GetComponentsInChildren<Collider>())
        {
            if (!col.enabled)
                continue;

            col.enabled = false;
            collidersOffWhenDead.Add(col);
        }

        // isStunned off first, otherwise the animator jumps back to the stunned animation
        animator.SetBool(StunnedParam, false);
        animator.ResetTrigger(StaggerTrigger);
        animator.SetFloat(DeathIDParam, Random.Range(0, deathAnimations));
        animator.SetTrigger(DieTrigger);

        StartCoroutine(HideCorpse());
    }

    // Switched off instead of destroyed, so WorldReset can bring it back
    IEnumerator HideCorpse()
    {
        yield return new WaitForSeconds(corpseTime);
        gameObject.SetActive(false);
    }

    // Called on every enemy when the player rests or dies
    // Dead ones come back to life and everyone goes back to where they started. A defeated boss stays dead.
    public void ResetState()
    {
        if (isBoss && stats.IsDead)
            return;

        // Switching it off and on again stops anything it was in the middle of (attacks, the corpse timer),
        // puts the animator back to its first state and drops the agent onto the NavMesh where it now stands
        gameObject.SetActive(false);

        foreach (Collider col in collidersOffWhenDead)
            col.enabled = true;
        collidersOffWhenDead.Clear();
        agent.baseOffset = groundOffset;
        agent.enabled = true;

        transform.SetPositionAndRotation(startPosition, startRotation);
        stats.ResetStats();

        attacks = startAttacks;   // a boss's phases might have swapped them
        target = null;
        currentAttack = null;
        hasSpottedPlayer = false;
        stunnedUntil = 0f;
        busyUntil = 0f;
        currentState = State.Idle;

        gameObject.SetActive(true);
        OnReset?.Invoke();
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.position, detectionRadius);

        // Edges of the view cone
        Gizmos.DrawRay(transform.position, Quaternion.Euler(0f, viewAngle * 0.5f, 0f) * transform.forward * detectionRadius);
        Gizmos.DrawRay(transform.position, Quaternion.Euler(0f, -viewAngle * 0.5f, 0f) * transform.forward * detectionRadius);

        Gizmos.color = Color.white;
        Gizmos.DrawWireSphere(transform.position, hearingRadius);

        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(transform.position, loseTargetRadius);
    }
}
