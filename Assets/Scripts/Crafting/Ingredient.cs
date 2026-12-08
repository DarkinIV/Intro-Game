using UnityEngine;
using System;

[Serializable]
public class Ingredient
{
    public Item item;
    [Min(1)] public int amount = 1;
}