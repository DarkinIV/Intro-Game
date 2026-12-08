using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using TMPro;
using UnityEngine.UI;

public class CraftingUI : MonoBehaviour
{
    Inventory inventory;
    CraftingRecipe recipe;
    [Header("Crafting Slots")] // set up in inspector
    public CraftingSlot[] craftingSlots;

    [Header("Crafting Details")]
    [SerializeField] GameObject details;
    [SerializeField] Image itemIcon;
    [SerializeField] TMP_Text itemName;
    [SerializeField] TMP_Text itemDescription;
    [SerializeField] TMP_Text itemIngredients;
    [SerializeField] Button craftButton;
    void Start()
    {
        inventory = Inventory.instance;
        inventory.onItemChangedCallback += UpdateUI;
        UpdateUI();
    }

    void UpdateUI()
    {
        for (int i=0; i < craftingSlots.Length; i++)
        {
            craftingSlots[i].gameObject.SetActive(true);
        }
        craftButton.interactable = recipe != null && recipe.CanCraft();
        WriteRecipeDetails(recipe);
    }

    public void ShowDetails(CraftingSlot slot)
    {
        if (details.activeSelf && recipe == slot.recipe)
        {
            HideDetails();
            return;
        }
        else if (details.activeSelf && recipe != slot.recipe)
        {
            HideDetails();
        }
        if (slot.recipe == null)
            return;
        recipe = slot.recipe;
        WriteRecipeDetails(recipe);
        details.gameObject.SetActive(true);
    }

    public void HideDetails()
    {
        details.gameObject.SetActive(false);
        recipe = null;
        craftButton.interactable = false;
    }

    void WriteRecipeDetails(CraftingRecipe recipe)
    {
        if (recipe == null)
            return;
            
        itemIcon.sprite = recipe.craftedItem.icon;
        itemName.text = recipe.craftedItem.name;
        itemDescription.text = recipe.craftedItem.description;
        itemIngredients.text = "";
        foreach (Ingredient ingredient in recipe.ingredients)
        {
            itemIngredients.text += ingredient.item.name + " (" + inventory.GetItemCount(ingredient.item) + "/" + ingredient.amount + ") \n";
        }
        craftButton.interactable = recipe.CanCraft();
    }
    public void Craft()
    {
        if (recipe == null)
            return;
        recipe.Craft();
    }
    void OnEnable()
    {
        HideDetails();
    }
    void OnDestroy()
    {
        Inventory inventory = Inventory.instance;
        if (inventory != null)
            inventory.onItemChangedCallback -= UpdateUI;
    }
}
