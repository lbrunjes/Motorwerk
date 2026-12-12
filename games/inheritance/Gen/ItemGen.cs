namespace Inheritance;

/// <summary>Creates items. Each is a Thing too, so it can gain backstory (LoreGen) once the player cares about it.</summary>
public static class ItemGen
{
    public static Item Create(Store s, string defId, ulong seed, int? holderId = null, string slot = "ground", int gx = 0, int gy = 0)
    {
        var def = Book.Current.Items[defId];
        var thing = s.NewThing("item", def.Name, seed);
        return s.Add(new Item
        {
            Id = thing.Id,
            DefId = defId,
            HolderId = holderId,
            Slot = slot,
            GX = gx,
            GY = gy,
            Shots = def.Weapon?.Shots ?? 0,
            Condition = 60 + (int)(Seed.Unit(seed, "condition") * 41),
        });
    }

    /// <summary>Gives an item to a holder: equipped if the slot is an equip slot, otherwise stowed in its grid.
    /// Falls back to dropping it on the holder's tile if the grid is full.</summary>
    public static Item Give(Store s, int holderId, string defId, ulong seed, string slot = "pack")
    {
        var item = Create(s, defId, seed, holderId, slot);
        if (Inventory.EquipSlots.Contains(slot))
        {
            return item;
        }
        return Inventory.Stow(s, item, holderId, slot) ?? item;
    }

    /// <summary>Random loot from tagged tables. The defs are picked deterministically from the Rng (content), so a
    /// container holds the same things however often the player reloads.</summary>
    public static List<Item> Loot(Store s, Rng rng, IReadOnlyList<string> tags, int count, int holderId, string slot)
    {
        var pool = tags.SelectMany(t => Book.Current.Tagged(t)).Distinct().ToList();
        if (pool.Count == 0)
        {
            return [];
        }
        // cheaper things are more common
        var weighted = pool.Select(d => (d, 1.0 / Math.Sqrt(Math.Max(5, d.Cost)))).ToList();
        return [.. Enumerable.Range(0, count).Select(i => Give(s, holderId, rng.Weighted(weighted).Id, rng.Fork("loot", i).Next(), slot))];
    }
}
