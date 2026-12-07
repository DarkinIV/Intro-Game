using UnityEngine;

// Settings for the Knight's ultimate. While it's on he takes no damage.
[CreateAssetMenu(fileName = "Unkillable", menuName = "Abilities/Unkillable (Knight)")]
public class UnkillableData : UltimateAbilityData
{
    [Header("Unkillable")]
    public float duration = 8f;
}
