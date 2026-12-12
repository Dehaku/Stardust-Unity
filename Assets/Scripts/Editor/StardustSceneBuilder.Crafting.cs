using UnityEngine;
using UnityEngine.InputSystem;

public static partial class StardustSceneBuilder
{
    /// <summary>The ship's crafting machines run from one component; it also reads the Crafting key (J) that opens the crafting window (CraftingWindow, made in code on the Fleet object).</summary>
    static partial void ShipCrafting(GameObject ship, InputActionAsset controls)
    {
        ShipCrafting crafting = ship.AddComponent<ShipCrafting>();
        Set(crafting, "controls", p => p.objectReferenceValue = controls);
    }

}
