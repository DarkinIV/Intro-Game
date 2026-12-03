using System.Collections.Generic;

// Anything that resets with player: enemies, traps, props etc
// Exclude stuff like chests, pickups, defeated bosses
// Call WorldReset.Add(this) in Awake and WorldReset.Remove(this) in OnDestroy
public interface IResettable
{
    void ResetState();
}

public static class WorldReset
{
    static List<IResettable> resettables = new List<IResettable>();

    public static void Add(IResettable resettable) => resettables.Add(resettable);
    public static void Remove(IResettable resettable) => resettables.Remove(resettable);

    public static void ResetAll()
    {
        // Gone through a copy, because resetting can destroy things (like projectiles) which takes them off the list
        foreach (IResettable resettable in resettables.ToArray())
            resettable.ResetState();
    }
}
