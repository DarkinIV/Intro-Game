using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class DamageZone : MonoBehaviour, IResettable
{
    [SerializeField] int damage = 5;
    [SerializeField] float damageInterval = 0.5f;
    [SerializeField] bool slowPlayer = false;

    [SerializeField] float slowAmount = 0.7f;
    float nextDamageTime = 0f;
    
    
    // trigger count is needed to keep track of how many damage zones the player is in, so the damage and slow effects don't stack when touching multiple zones
    int triggerCount = 0; 
    
    PlayerStats playerStats;

    void Awake()
    {
        WorldReset.Add(this);
    }

    void OnDestroy()
    {
        WorldReset.Remove(this);
    }

    void OnTriggerEnter(Collider other)
    {
        if (other is not CharacterController)
            return;
        
        if (other.GetComponentInParent<PlayerStats>() == null)
            return;

        triggerCount++;
        if (triggerCount > 1)
            return; // if in more than one damage zone, return as effect has already been applied
        
        playerStats = other.GetComponentInParent<PlayerStats>();

        playerStats.TakeDamage(damage);

        nextDamageTime = Time.time + damageInterval;

        if (slowPlayer)
            playerStats.RemovePacePercent(slowAmount);

    }

    void OnTriggerStay(Collider other)
    {
    
        if (other is CharacterController && playerStats != null && other.GetComponentInParent<PlayerStats>() == playerStats && Time.time >= nextDamageTime)
        {
            playerStats.TakeDamage(damage);
            nextDamageTime = Time.time + damageInterval;
        }
    }

    // The player gets moved to the altar when they rest or die, and that doesn't count as leaving the zone
    public void ResetState()
    {
        if (playerStats != null && slowPlayer)
            playerStats.AddPacePercent(slowAmount);

        playerStats = null;
        triggerCount = 0;
    }

    void OnTriggerExit(Collider other)
    {
        if (other is CharacterController && playerStats != null && other.GetComponentInParent<PlayerStats>() == playerStats)
        {
            triggerCount--;
            if (triggerCount == 0)
            {
                if (slowPlayer)
                    playerStats.AddPacePercent(slowAmount);
                playerStats = null;
            }
            
        }
    }

}
