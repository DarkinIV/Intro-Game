using System.Collections;
using UnityEngine;

// Lets other scripts find the player easily (Player.instance).
// Also handles dying and resting at an altar. Neither reloads the scene: behind a black screen we get healed,
// moved to the altar and everything else is told to reset (WorldReset), like enemies coming back.
[RequireComponent(typeof(PlayerStats))]
public class Player : MonoBehaviour
{
    public static Player instance;

    public PlayerStats playerStats;
    [HideInInspector] public LostKarma lostKarmaPrefab;   // given by PlayerSpawner, so it's only set once in the scene

    [SerializeField] float deathTime = 3f;   // time for the death animation and the fade before coming back

    [Header("Resting")]
    [SerializeField] float kneelTime = 1.5f;     // how long we kneel before the screen fades out
    [SerializeField] float restTime = 1.5f;      // how long the fade gets before the world resets
    [SerializeField] float standUpTime = 1f;     // length of the stand up animation

    Animator animator;
    PlayerController controller;
    Mana mana;   // only the Fortune Teller has it
    bool respawning;
    bool canStandUp;
    LostKarma lostKarma;   // the karma lying where we last died

    // Where we come back after dying: the last altar we rested at, or where we spawned
    Vector3 respawnPosition;
    Quaternion respawnRotation;

    public bool IsResting => controller.IsResting;

    void Awake()
    {
        instance = this;
        playerStats = GetComponent<PlayerStats>();
        animator = GetComponentInChildren<Animator>();
        controller = GetComponent<PlayerController>();
        mana = GetComponent<Mana>();

        respawnPosition = transform.position;
        respawnRotation = transform.rotation;
    }

    void Start()
    {
        playerStats.OnHealthReachedZero += Die;
    }

    void Update()
    {
        // Esc gets us back up (the rest menu's Leave button does the same)
        if (canStandUp && Input.GetKeyDown(KeyCode.Escape))
            StandUp();
    }

    void OnDestroy()
    {
        playerStats.OnHealthReachedZero -= Die;
    }

    // Dying

    void Die()
    {
        playerStats.ApplyDeathPenalty();
        canStandUp = false;

        if (RestMenu.instance != null)
            RestMenu.instance.Close();

        animator.SetTrigger("Die");
        UIManager.instance.ShowDeathScreen();
        StartCoroutine(RespawnAfterDeath(transform.position));
    }

    // We come back standing at the last altar we rested at, or where the level started
    IEnumerator RespawnAfterDeath(Vector3 deathPosition)
    {
        respawning = true;
        yield return new WaitForSeconds(deathTime);

        // Out of the death animation (and kneeling, if we died at the altar)
        animator.Rebind();
        animator.Update(0f);
        controller.SetResting(false);

        ResetWorld(respawnPosition, respawnRotation);

        // Dropped once we've been moved away, otherwise the body would pick it straight back up
        DropLostKarma(deathPosition + new Vector3(0f,0.5f,0f));

        UIManager.instance.HideDeathScreen();
        respawning = false;
    }

    // Dying again before picking it up replaces the old one, which is gone for good
    void DropLostKarma(Vector3 position)
    {
        if (lostKarma != null)
            Destroy(lostKarma.gameObject);

        if (lostKarmaPrefab != null && RunState.hasLostKarma)
            lostKarma = Instantiate(lostKarmaPrefab, position, Quaternion.identity);
    }

    // Resting

    // Called by a Checkpoint. Kneel, fade out, reset the world, then fade back in still kneeling with the menu open.
    public void Rest(Checkpoint checkpoint)
    {
        if (respawning || IsResting)
            return;

        // Face the altar, or use its rest point if it has one
        Vector3 position = transform.position;
        Vector3 toAltar = checkpoint.transform.position - transform.position;
        toAltar.y = 0f;
        Quaternion rotation = toAltar.sqrMagnitude > 0.01f ? Quaternion.LookRotation(toAltar) : transform.rotation;

        if (checkpoint.RestPoint != null)
        {
            position = checkpoint.RestPoint.position;
            rotation = checkpoint.RestPoint.rotation;
        }

        transform.rotation = rotation;
        respawnPosition = position;
        respawnRotation = rotation;

        // Nothing can hurt us while we kneel and the screen fades
        playerStats.GrantInvulnerability(kneelTime + restTime);
        Kneel();
        StartCoroutine(RestAtAltar(position, rotation));
    }

    IEnumerator RestAtAltar(Vector3 position, Quaternion rotation)
    {
        respawning = true;
        yield return new WaitForSeconds(kneelTime);

        UIManager.instance.ShowRestScreen();
        yield return new WaitForSeconds(restTime);

        ResetWorld(position, rotation);
        UIManager.instance.HideRestScreen();

        if (RestMenu.instance != null)
            RestMenu.instance.Open();

        canStandUp = true;
        respawning = false;
    }

    void Kneel()
    {
        controller.SetResting(true);
        animator.SetBool("isKneeling", true);
    }

    public void StandUp()
    {
        if (!canStandUp)
            return;

        canStandUp = false;

        if (RestMenu.instance != null)
            RestMenu.instance.Close();

        StartCoroutine(GetUp());
    }

    // Controls come back once the stand up animation is done
    IEnumerator GetUp()
    {
        animator.SetBool("isKneeling", false);

        yield return new WaitForSeconds(standUpTime);
        controller.SetResting(false);
    }

    // What used to be a scene reload: back to full, put at the spot, and everything else resets
    void ResetWorld(Vector3 position, Quaternion rotation)
    {
        controller.Respawn(position, rotation);
        playerStats.ResetStats();

        if (mana != null)
            mana.Refill();

        WorldReset.ResetAll();
    }
}
