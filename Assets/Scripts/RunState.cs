using UnityEngine;

// The run's progress, kept while scenes change (static, so it lasts until the game closes)
public static class RunState
{
    // PlayerStats starts with these. Save them here before loading another scene (like going down to Purgatory)
    public static int karma;
    public static int level;   // 0 means use the starting level

    // The karma (and the levels dropped with it) left where we last died
    public static bool hasLostKarma;
    public static int lostKarma;
    public static int lostKarmaLevels;

    // False after a death takes a level, until that karma is picked up again.
    // So you can only ever be one level below where you were.
    public static bool canLoseLevel = true;

    // Called when a new run starts from the selection screen
    public static void Reset()
    {
        karma = 0;
        level = 0;
        hasLostKarma = false;
        canLoseLevel = true;
    }
}
