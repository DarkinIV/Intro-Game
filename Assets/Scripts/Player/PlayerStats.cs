using System.Collections.Generic;
using UnityEngine;

// The stats shown in the level up menu
public enum LevelStat { Vitality, Energy, Strength, Magic, AttackSpeed, Pace }

// The player's stats. On top of CharacterStats this has levels, karma, potions,
// stamina regen and the abilities from the chosen character.
public class PlayerStats : CharacterStats
{
    [Header("Health Potions")]
    [SerializeField] int maxHealthPotions = 3;
    [SerializeField] int startingHealthPotions = 3;
    [SerializeField] int potionHealAmount = 40;

    [Header("Level Progression")]
    [SerializeField] int startingLevel = 1;
    [SerializeField] int levelUpCost = 100;          // karma for the first level up
    [SerializeField] float levelCostGrowth = 1.1f;   // each level costs this much more than the last (1.1 = 10% more)

    [Header("Rogue Settings")]
    [SerializeField] int levelsLostOnDeath = 1;
    [Range(0f, 1f)]
    [SerializeField] float karmaLostOnDeath = 0.5f;   // 0.5 means half

    [Header("Stamina Regeneration")]
    [SerializeField] float staminaRegenDelay = 0.8f;
    [SerializeField] float staminaRegenPerSecond = 35f;

    [Header("Insanity")]
    public float attackInsanityIncreaseAmount = 1f;
    public float damagedInsanityIncreaseAmount = 2f;

    [Header("Dodge")]
    [Tooltip("Seconds of invulnerability at the start of every dash. The same for every character")]
    [SerializeField] float baseIFrameDuration = 0.3f;

    [Header("Combat")]
    public float attackRate = 1f;   // attacks per second, set from the Attack Speed rank

    [Header("Selected Character")]
    [Tooltip("Only used when testing a scene on its own. Normally the one picked on the selection screen is used")]
    [SerializeField] CharacterData selectedCharacter;

    public int CurrentHealthPotions { get; private set; }
    public int MaxHealthPotions => maxHealthPotions;
    public int CurrentLevel { get; private set; }
    public float CurrentInsanity { get; private set; }

    public int Karma { get; private set; }
    public CharacterData Character => selectedCharacter;

    // Movement bonuses from the Agility rank
    public int AirJumps => selectedCharacter.Agility.AirJumps();
    public float JumpHeightMultiplier => selectedCharacter.Agility.JumpHeightMultiplier();
    public float WallTimeMultiplier => selectedCharacter.Agility.WallTimeMultiplier();

    public IReadOnlyList<Ability> Abilities => abilities;
    public UltimateAbility Ultimate { get; private set; }

    // The Knight's block stops stamina coming back while it's held
    public bool StaminaRegenPaused { get; set; }

    // How long a dash makes you invulnerable. Upgrades can add or take time away later.
    public float IFrameDuration => Mathf.Max(0f, baseIFrameDuration + iFrameBonus);

    public event System.Action<int, int> OnPotionsChanged;
    public event System.Action<float> OnInsanityChanged;
    public event System.Action<int> OnLevelChanged;
    public event System.Action<int> OnKarmaChanged;

    List<Ability> abilities = new List<Ability>();
    float lastStaminaSpendTime;
    float attackRateModifier;
    float iFrameBonus;

    protected override void Awake()
    {
        // Use the character picked on the selection screen (the one set in the inspector is for testing)
        if (RunSelection.SelectedCharacter != null)
            selectedCharacter = RunSelection.SelectedCharacter;

        ApplyCharacterRanks();

        // Put back the levels we had before the scene reloaded
        CurrentLevel = Mathf.Max(startingLevel, RunState.level);
        for (int i = startingLevel; i < CurrentLevel; i++)
            AddLevelStats();

        base.Awake();

        CurrentHealthPotions = startingHealthPotions;
        Karma = RunState.karma;   // kept when the scene reloads after dying or resting

        CreateAbilities();
    }

    void Start()
    {
        if (EquipmentManager.instance != null)
            EquipmentManager.instance.onEquipmentChanged += OnEquipmentChanged;

        lastStaminaSpendTime = -staminaRegenDelay;
    }

    void OnDestroy()
    {
        if (EquipmentManager.instance != null)
            EquipmentManager.instance.onEquipmentChanged -= OnEquipmentChanged;
    }

    void Update()
    {
        if (!IsDead)
            RegenerateStamina();
    }

    void ApplyCharacterRanks()
    {
        maxHealth.baseValue = selectedCharacter.Vitality.StartVitality();
        maxStamina.baseValue = selectedCharacter.Energy.StartEnergy();
        strength.baseValue = selectedCharacter.Strength.StartStrength();
        magic.baseValue = selectedCharacter.Magic.StartMagic();
        attackRate = selectedCharacter.AttackSpeed.StartAttackSpeed();
        moveSpeedBase = selectedCharacter.Pace.StartPace();
    }

    void CreateAbilities()
    {
        foreach (CharacterData.AbilityBinding binding in selectedCharacter.abilities)
        {
            if (binding.ability == null)
                continue;

            Ability ability = binding.ability.CreateRuntime();
            ability.Key = binding.key;
            abilities.Add(ability);
        }

        if (selectedCharacter.ultimateAbility != null)
        {
            Ultimate = (UltimateAbility)selectedCharacter.ultimateAbility.CreateRuntime();
            Ultimate.Key = KeyCode.R;
        }
    }

    public float GetAttackSpeed() => attackRate + attackRateModifier;

    // For upgrades and items, in seconds (negative makes the window shorter)
    public void AddIFrameTime(float seconds) => iFrameBonus += seconds;
    public void RemoveIFrameTime(float seconds) => iFrameBonus -= seconds;

    public bool CanDrinkPotion => !IsDead && CurrentHealthPotions > 0 && currentHealth < maxHealth.Value;

    // Animation Event
    public void TryDrinkPotion()
    {
        if (!CanDrinkPotion)
            return;

        CurrentHealthPotions--;
        Heal(potionHealAmount);
        OnPotionsChanged?.Invoke(CurrentHealthPotions, maxHealthPotions);
    }

    // Resting or respawning also refills the potions and clears insanity. The ultimate keeps its charge.
    public override void ResetStats()
    {
        base.ResetStats();

        StaminaRegenPaused = false;
        CurrentHealthPotions = startingHealthPotions;
        OnPotionsChanged?.Invoke(CurrentHealthPotions, maxHealthPotions);
        SetInsanity(0f);
    }

    public void AddUltimateCharge(int damageDealt)
    {
        if (Ultimate != null && damageDealt > 0)
            Ultimate.AddCharge(damageDealt);
    }

    // Stamina

    void RegenerateStamina()
    {
        if (StaminaRegenPaused || currentStamina >= maxStamina.Value)
            return;

        // Wait a moment after using stamina before it starts coming back
        if (Time.time - lastStaminaSpendTime < staminaRegenDelay)
            return;

        RegainStamina(staminaRegenPerSecond * Time.deltaTime);
    }

    // Works as long as there's at least 1 stamina left, even if the cost is more than that
    public bool TrySpendStamina(float amount, bool showDamageEffect = true)
    {
        if (IsDead || amount <= 0 || currentStamina < 1)
            return false;

        TakeStaminaDamage(amount, showDamageEffect);
        lastStaminaSpendTime = Time.time;
        return true;
    }

    // Levels. Like Nightreign, a level up raises every stat at once,
    // by the amounts from the character's ranks.

    // Every level costs a bit more than the last one
    public int LevelUpCost => Mathf.RoundToInt(levelUpCost * Mathf.Pow(levelCostGrowth, CurrentLevel - startingLevel));
    public bool CanLevelUp => !IsDead && Karma >= LevelUpCost;

    // Pays karma for a level at an altar
    public bool TryLevelUp()
    {
        if (!CanLevelUp)
            return false;

        Karma -= LevelUpCost;
        OnKarmaChanged?.Invoke(Karma);

        LevelUp();
        return true;
    }

    // Free level up, used when we pick our lost karma back up
    public void LevelUp()
    {
        CurrentLevel++;

        int oldMaxHealth = maxHealth.Value;
        int oldMaxStamina = maxStamina.Value;

        AddLevelStats();

        // Fill up the extra health and stamina we just got
        Heal(maxHealth.Value - oldMaxHealth);
        RegainStamina(maxStamina.Value - oldMaxStamina);

        OnLevelChanged?.Invoke(CurrentLevel);
    }

    void LevelDown()
    {
        if (CurrentLevel <= 1)
            return;

        CurrentLevel--;

        maxHealth.baseValue -= selectedCharacter.Vitality.LevelVitality();
        maxStamina.baseValue -= selectedCharacter.Energy.LevelEnergy();
        strength.baseValue -= selectedCharacter.Strength.LevelStrength();
        magic.baseValue -= selectedCharacter.Magic.LevelMagic();
        attackRate = Mathf.Max(0.2f, attackRate - selectedCharacter.AttackSpeed.LevelAttackSpeed());
        moveSpeedBase = Mathf.Max(1f, moveSpeedBase - selectedCharacter.Pace.LevelPace());

        RefreshHealth();
        RefreshStamina();

        OnLevelChanged?.Invoke(CurrentLevel);
    }

    void AddLevelStats()
    {
        maxHealth.baseValue += selectedCharacter.Vitality.LevelVitality();
        maxStamina.baseValue += selectedCharacter.Energy.LevelEnergy();
        strength.baseValue += selectedCharacter.Strength.LevelStrength();
        magic.baseValue += selectedCharacter.Magic.LevelMagic();
        attackRate += selectedCharacter.AttackSpeed.LevelAttackSpeed();
        moveSpeedBase += selectedCharacter.Pace.LevelPace();
    }

    // For the level up menu
    public float GetStatValue(LevelStat stat)
    {
        switch (stat)
        {
            case LevelStat.Vitality: return maxHealth.Value;
            case LevelStat.Energy: return maxStamina.Value;
            case LevelStat.Strength: return strength.Value;
            case LevelStat.Magic: return magic.Value;
            case LevelStat.AttackSpeed: return GetAttackSpeed();
            default: return GetMoveSpeed();
        }
    }

    // Like Nightreign: some of our karma is left where we died, and we lose a level with it.
    // Picking it up gives both back. Dying again before that loses the old karma for good,
    // but no more levels, so you can only ever be levelsLostOnDeath below where you were.
    public void ApplyDeathPenalty()
    {
        int levelBefore = CurrentLevel;

        if (RunState.canLoseLevel)
        {
            for (int i = 0; i < levelsLostOnDeath; i++)
                LevelDown();
        }

        int levelsDropped = levelBefore - CurrentLevel;
        int karmaDropped = Mathf.RoundToInt(Karma * karmaLostOnDeath);

        RunState.hasLostKarma = true;
        RunState.lostKarma = karmaDropped;
        RunState.lostKarmaLevels = levelsDropped;

        if (levelsDropped > 0)
            RunState.canLoseLevel = false;

        Karma -= karmaDropped;
        OnKarmaChanged?.Invoke(Karma);
    }

    // Insanity is a percentage, so it stays between 0 and 100

    public void IncreaseInsanity(float amount)
    {
        if (amount > 0)
            SetInsanity(CurrentInsanity + amount);
    }

    public void DecreaseInsanity(float amount)
    {
        if (amount > 0)
            SetInsanity(CurrentInsanity - amount);
    }

    void SetInsanity(float value)
    {
        CurrentInsanity = Mathf.Clamp(value, 0f, 100f);
        OnInsanityChanged?.Invoke(CurrentInsanity);
    }

    // Karma

    public void AddKarma(int amount)
    {
        if (amount <= 0)
            return;

        Karma += amount;
        OnKarmaChanged?.Invoke(Karma);
    }

    // Equipment

    // A weapon's Bonus Damage is added in PlayerCombat, so only these stats change here
    void OnEquipmentChanged(Equipment newItem, Equipment oldItem)
    {
        if (oldItem is WeaponItem oldWeapon)
        {
            attackRateModifier -= oldWeapon.attackRateModifier;
            maxStamina.RemoveModifier(oldWeapon.maxStaminaModifier);
            RemovePaceFlat(oldWeapon.moveSpeedModifier);
        }

        if (newItem is WeaponItem newWeapon)
        {
            attackRateModifier += newWeapon.attackRateModifier;
            maxStamina.AddModifier(newWeapon.maxStaminaModifier);
            AddPaceFlat(newWeapon.moveSpeedModifier);

            if (newWeapon.maxStaminaModifier > 0)
                RegainStamina(newWeapon.maxStaminaModifier);
        }

        RefreshStamina();
    }
}
