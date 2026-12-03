using UnityEngine;

// The karma left where the player last died
// Walking into it gives the karma back plus the levels that were lost with it.
// Player drops it where they died when they respawn. Needs a trigger collider.
public class LostKarma : Interactable
{
    public override void Interact()
    {
        PlayerStats stats = Player.instance.playerStats;
        stats.AddKarma(RunState.lostKarma);

        for (int i = 0; i < RunState.lostKarmaLevels; i++)
            stats.LevelUp();

        // Picked up, so the next death can take a level again
        RunState.hasLostKarma = false;
        RunState.canLoseLevel = true;

        Destroy(gameObject);
    }
}
