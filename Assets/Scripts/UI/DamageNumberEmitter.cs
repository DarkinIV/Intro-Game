using UnityEngine;

// Put this on any character that should show damage numbers when they get hit
[RequireComponent(typeof(CharacterStats))]
public class DamageNumberEmitter : MonoBehaviour
{
    [Header("Position")]
    [SerializeField] Transform damageNumberAnchor;   // optional, otherwise uses the offset below
    [SerializeField] Vector3 fallbackOffset;

    [Header("Display")]
    [SerializeField] bool showDamageNumbers = true;
    [SerializeField] float combineTime = 0.1f;   // hits within this long of the first one add up into one number

    CharacterStats stats;
    DamageNumber lastNumber;
    float lastNumberTime;

    void Awake()
    {
        stats = GetComponent<CharacterStats>();
    }

    void OnEnable()
    {
        stats.OnDamageTaken += OnDamageTaken;
    }

    void OnDisable()
    {
        stats.OnDamageTaken -= OnDamageTaken;
    }

    void OnDamageTaken(int damageAmount, DamageType damageType)
    {
        if (!showDamageNumbers)
            return;

        // A hit straight after another one (riposte, Tower, Death card...) goes on the same number
        if (lastNumber != null && Time.time - lastNumberTime <= combineTime)
        {
            int total = lastNumber.Total + damageAmount;
            lastNumber.AddDamage(damageAmount, DamageNumberManager.instance.GetScale(total));
            return;
        }

        Vector3 position = damageNumberAnchor != null ? damageNumberAnchor.position : transform.position + fallbackOffset;
        lastNumber = DamageNumberManager.instance.ShowDamage(damageAmount, damageType, position);
        lastNumberTime = Time.time;
    }
}
