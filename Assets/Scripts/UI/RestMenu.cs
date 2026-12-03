using TMPro;
using UnityEngine;
using UnityEngine.UI;

// The menu that opens when you wake up kneeling at an altar.
// Put this on something that's always active (like the Canvas) and hook the buttons up in the inspector:
// Level Up (main panel) -> ShowLevelUp, Crafting -> ShowCrafting, Back -> ShowMain, Leave -> Leave.
// The Level Up button inside the level up panel is hooked up here in code.
public class RestMenu : MonoBehaviour
{
    public static RestMenu instance;

    [Header("Panels")]
    [SerializeField] GameObject menu;            // the whole rest menu, hidden when we're not resting
    [SerializeField] GameObject mainPanel;
    [SerializeField] GameObject levelUpPanel;
    [SerializeField] GameObject craftingPanel;   // optional, there's no crafting yet
    [SerializeField] Button craftingButton;      // optional, greyed out until there's a crafting panel

    [Header("Level Up")]
    [SerializeField] Button levelUpButton;       // only clickable when we have enough karma
    [SerializeField] TMP_Text levelText;
    [SerializeField] TMP_Text karmaText;
    [SerializeField] TMP_Text costText;

    PlayerStats playerStats;
    CameraController cameraController;
    LevelUpStatRow[] statRows;

    void Awake()
    {
        instance = this;

        statRows = menu.GetComponentsInChildren<LevelUpStatRow>(true);
        levelUpButton.onClick.AddListener(LevelUp);

        if (craftingButton != null)
            craftingButton.interactable = craftingPanel != null;

        menu.SetActive(false);
    }

    public void Open()
    {
        playerStats = Player.instance.playerStats;
        cameraController = Camera.main.GetComponent<CameraController>();

        menu.SetActive(true);
        cameraController.SetMenuOpen(true);
        ShowMain();
    }

    public void Close()
    {
        if (!menu.activeSelf)
            return;

        menu.SetActive(false);
        cameraController.SetMenuOpen(false);
    }

    // Buttons

    public void ShowMain() => ShowPanel(mainPanel);

    public void ShowLevelUp()
    {
        ShowPanel(levelUpPanel);
        RefreshLevelUp();
    }

    public void ShowCrafting()
    {
        if (craftingPanel != null)
            ShowPanel(craftingPanel);
    }

    public void Leave() => Player.instance.StandUp();

    void LevelUp()
    {
        if (playerStats.TryLevelUp())
            RefreshLevelUp();
    }

    void ShowPanel(GameObject panel)
    {
        mainPanel.SetActive(panel == mainPanel);
        levelUpPanel.SetActive(panel == levelUpPanel);

        if (craftingPanel != null)
            craftingPanel.SetActive(panel == craftingPanel);
    }

    void RefreshLevelUp()
    {
        levelText.text = "Level " + playerStats.CurrentLevel;
        karmaText.text = playerStats.Karma.ToString();
        costText.text = playerStats.LevelUpCost.ToString();
        levelUpButton.interactable = playerStats.CanLevelUp;

        foreach (LevelUpStatRow row in statRows)
            row.Refresh(playerStats);
    }
}
