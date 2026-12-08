using UnityEngine;
using System.Collections.Generic;

[CreateAssetMenu(fileName = "New Crafting Recipe", menuName = "Crafting/Recipe")]
public class CraftingRecipe : ScriptableObject
{
    public List<Ingredient> ingredients;
    public Item craftedItem;
    [Min(1)] public int craftedAmount = 1;
    public bool Craft()
    {
        if (!CanCraft())
            return false;

        Inventory inventory = Inventory.instance;

        foreach (Ingredient ingredient in ingredients)
        {
            inventory.Remove(ingredient.item, ingredient.amount);
        }
    
        int amountAdded = inventory.Add(craftedItem, craftedAmount);

        if (amountAdded < craftedAmount)
        {
            Debug.Log("Not enough space in inventory, couldn't craft items.");
            inventory.Remove(craftedItem, amountAdded);
            foreach (Ingredient ingredient in ingredients)
            {
                inventory.Add(ingredient.item, ingredient.amount);
            }
            return false;
        }
        Debug.Log("Crafted " + craftedItem.name + " x" + craftedAmount);
        return true;
    }
    public bool CanCraft()
    {
        if (craftedItem == null || ingredients == null)
            return false;
            
        Inventory inventory = Inventory.instance;
        foreach (Ingredient ingredient in ingredients)
        {
            int count = inventory.GetItemCount(ingredient.item);
            if (count < ingredient.amount)
                return false;
        }
        return true;
    }
}
