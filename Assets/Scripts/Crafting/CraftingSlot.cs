using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class CraftingSlot : MonoBehaviour
{
    public TMP_Text itemName;
    public Image icon;
    public TMP_Text recipeText;
    public CraftingRecipe recipe;
    CraftingUI craftingUI;

    public void Start()
    {
        craftingUI = GetComponentInParent<CraftingUI>();
        
        itemName.text = recipe.craftedItem.name;
        icon.sprite = recipe.craftedItem.icon;
        recipeText.text = "Crafts " + recipe.craftedItem.name + " x" + recipe.craftedAmount;
        
    }
    public void onClick()
    {
        craftingUI.ShowDetails(this); 
    }
}
