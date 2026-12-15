using UnityEngine;

// Goes on the Knight's shield collider. The collider is only on while the shield is raised.
// If an attack touches the shield before the Knight, KnightCombat decides how much gets through.
public class Shield : MonoBehaviour
{
    KnightCombat knight;
    public string blockHitAnim;
    [SerializeField] float blockAngle = 70f;

    public CharacterStats Owner { get; private set; }

    void Awake()
    {
        knight = GetComponentInParent<KnightCombat>();
        Owner = GetComponentInParent<CharacterStats>();
    }

    public void Block(CharacterCombat attacker)
    {
        knight.Blocked(attacker);
        knight.animator.Play(blockHitAnim);
    }

    public static bool TryBlock(CharacterStats victim, CharacterCombat attacker, Vector3 hitFrom)
    {
        Shield shield = victim.GetComponentInChildren<Shield>();
        if (shield == null || !shield.knight.ShieldRaised)
            return false;

        Vector3 toHit = hitFrom - victim.transform.position;
        toHit.y = 0f;
        if (Vector3.Angle(victim.transform.forward, toHit) > shield.blockAngle)
            return false;

        shield.Block(attacker);
        return true;
    }
}
