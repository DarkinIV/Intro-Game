using TMPro;
using UnityEngine;

// One line in the level up menu showing a stat's current value, so you can see what a level up gave you.
// Type the stat's name on the row yourself, this only fills in the number.
public class LevelUpStatRow : MonoBehaviour
{
    [SerializeField] LevelStat stat;
    [SerializeField] TMP_Text valueText;

    public void Refresh(PlayerStats stats)
    {
        valueText.text = stats.GetStatValue(stat).ToString("0.##");
    }
}
