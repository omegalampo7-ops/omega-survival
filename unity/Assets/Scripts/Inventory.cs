// OMEGA SURVIVAL - Inventory
// What the player carries. Pure data: no UnityEngine types, no drawing, no input, no Update.
// OmegaSurvival keeps its own getters/setters pointing here, so every existing line of quest
// code (wood++, wood -= 8, hasPickaxe ? ...) keeps working untouched.
// Whole file is behind a define: add OMEGA_NO_INVENTORY to the scripting define symbols to drop it
// from a build without touching any other file.
#if !OMEGA_NO_INVENTORY
public class Inventory
{
    public enum Item { Wood = 0, Stone = 1, Dirt = 2, Table = 3, Pickaxe = 4, Meat = 5, Count = 6 }

    public const int StackMax = 99;      // per item
    public const int SlotCount = 6;      // one slot per Item

    readonly int[] count = new int[(int)Item.Count];

    public int Get(Item it)
    {
        int i = (int)it;
        if (i < 0 || i >= count.Length) return 0;
        return count[i];
    }

    public void Set(Item it, int n)
    {
        int i = (int)it;
        if (i < 0 || i >= count.Length) return;
        if (n < 0) n = 0;
        if (n > StackMax) n = StackMax;
        count[i] = n;
    }

    public bool Has(Item it, int n) { return Get(it) >= n; }

    // returns how many were actually taken in (the stack may have been full)
    public int Add(Item it, int n)
    {
        if (n <= 0) return 0;
        int have = Get(it);
        int room = StackMax - have;
        int add = n < room ? n : room;
        Set(it, have + add);
        return add;
    }

    public bool Remove(Item it, int n)
    {
        if (n <= 0) return false;
        int have = Get(it);
        if (have < n) return false;
        Set(it, have - n);
        return true;
    }

    // uses one of the item; true when it did something
    public bool Use(Item it)
    {
        if (Get(it) <= 0) return false;
        switch (it)
        {
            case Item.Meat:                  // the only consumable so far
                Set(it, Get(it) - 1);
                return true;
            default:
                return false;                // tools are not consumed by using them
        }
    }

    public void Clear()
    {
        for (int i = 0; i < count.Length; i++) count[i] = 0;
    }

    // Latin name, for logs and the English part of the HUD
    public static string Name(Item it)
    {
        switch (it)
        {
            case Item.Wood: return "wood";
            case Item.Stone: return "stone";
            case Item.Dirt: return "dirt";
            case Item.Table: return "table";
            case Item.Pickaxe: return "pickaxe";
            case Item.Meat: return "meat";
        }
        return "?";
    }
}
#endif
