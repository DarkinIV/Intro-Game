using UnityEngine;

// An altar to rest at, like a bonfire. Player.Rest does the kneeling and the reload.
public class Checkpoint : Interactable
{
    [Tooltip("Optional. Where the player kneels and wakes up, facing its blue arrow. Leave empty to kneel where they stand")]
    [SerializeField] Transform restPoint;

    public Transform RestPoint => restPoint;

    // No [E] prompt while we're already kneeling here
    public override bool CanInteract(Transform player)
    {
        return !Player.instance.IsResting && base.CanInteract(player);
    }

    public override void Interact()
    {
        Player.instance.Rest(this);
    }
}
