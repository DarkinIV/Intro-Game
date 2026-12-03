using System.Collections;
using UnityEngine;

// A trap enemy that waits looking harmless, like the Tree Demon standing still as a tree.
// While it waits it plays its hidden animation and its brain is switched off, so it has no health bar,
// can't be locked onto and doesn't notice anyone.
// When the player walks into the trigger area (or hits it) it plays its reveal animation and goes straight into its ambush attack (a grab).
// Put chests or other things inside the trigger area to lure the player in.
[RequireComponent(typeof(EnemyController))]
public class EnemyAmbush : MonoBehaviour
{
    [SerializeField] Collider triggerArea;

    [Header("Animations")]
    [SerializeField] string hiddenState = "Hidden";
    [SerializeField] string revealTrigger = "Reveal";
    [SerializeField] float revealTime = 1f;
    [SerializeField] GameObject revealEffect; //optional

    [Header("Attack")]
    [SerializeField] string ambushAttack = "Grab";

    EnemyController controller;
    CharacterStats stats;
    Collider playerBody;
    bool hidden = true;

    void Awake()
    {
        controller = GetComponent<EnemyController>();
        stats = GetComponent<CharacterStats>();

        // Switching the brain off also stops its health bar being made until it springs
        controller.enabled = false;

        // Subscribed here, not in OnEnable, because a dead enemy is switched off when the reset happens
        controller.OnReset += Hide;
    }

    void Start()
    {
        PlayHiddenAnimation();
    }

    // Goes back into hiding when the player rests or dies
    void Hide()
    {
        hidden = true;
        controller.enabled = false;
        PlayHiddenAnimation();
    }

    void PlayHiddenAnimation()
    {
        Animator animator = GetComponent<Animator>();
        if (animator.HasState(0, Animator.StringToHash(hiddenState)))
            animator.Play(hiddenState);
    }

    void OnEnable()
    {
        stats.OnDamaged += OnHurt;
    }

    void OnDisable()
    {
        stats.OnDamaged -= OnHurt;
    }

    void Update()
    {
        if (!hidden || triggerArea == null || Player.instance == null || Player.instance.playerStats.IsDead)
            return;

        if (playerBody == null)
            playerBody = Player.instance.GetComponent<Collider>();

        // The player walked into the trigger area
        if (triggerArea.bounds.Intersects(playerBody.bounds))
            StartCoroutine(Spring());
    }

    // Hitting it sets it off too
    void OnHurt(int damage)
    {
        if (hidden && Player.instance != null)
            StartCoroutine(Spring());
    }

    IEnumerator Spring()
    {
        hidden = false;
        controller.enabled = true;

        if (revealEffect != null)
            Destroy(Instantiate(revealEffect, transform.position + Vector3.up, Quaternion.identity), 3f);

        // Stands still while the reveal plays (PlayAnimation also stops it being staggered out of it)
        if (!string.IsNullOrEmpty(revealTrigger))
        {
            controller.PlayAnimation(revealTrigger, revealTime);
            yield return new WaitForSeconds(revealTime);
        }

        // Killed or stunned during the reveal, so no ambush attack
        if (stats.IsDead || controller.IsStunned || Player.instance == null)
            yield break;

        controller.AmbushAttack(Player.instance.transform, ambushAttack);
    }
}
