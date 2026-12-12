namespace Inheritance;

/// <summary>
/// Tile-based inventory: every container is a grid, and items take up their footprint (w×h cells, rotatable).
/// Equipped items sit in the "hand", "body" and "head" slots outside the grid. Pure functions over the save.
/// </summary>
public static class Inventory
{
    public static readonly string[] EquipSlots = ["hand", "body", "head"];

    /// <summary>Grid size of a holder's slot: a backpack, a shop's stock, a crate, the ground.</summary>
    public static (int W, int H) Grid(string slot) => slot switch
    {
        "pack" => (8, 6),
        "stock" => (10, 8),
        "prop" => (6, 4),
        "ground" => (8, 4),
        _ => (0, 0),
    };

    public static (int W, int H) Footprint(Item item, ItemDef def) => item.Rotated ? (def.H, def.W) : (def.W, def.H);

    public static List<Item> Held(Store s, int holderId, string? slot = null) =>
        [.. s.Db.Items.Where(i => i.HolderId == holderId && (slot == null || i.Slot == slot)).OrderBy(i => i.Id)];

    /// <summary>True if a w×h footprint at (x, y) is inside the grid and overlaps nothing (ignoring one item, the one being moved).</summary>
    public static bool Fits(IEnumerable<Item> occupants, (int W, int H) grid, int x, int y, int w, int h, int? ignoreId = null)
    {
        if (x < 0 || y < 0 || x + w > grid.W || y + h > grid.H)
        {
            return false;
        }
        var box = new RectI(x, y, w, h);
        return occupants.Where(o => o.Id != ignoreId)
            .All(o => !box.Overlaps(new RectI(o.GX, o.GY, Footprint(o, Book.Current.Items[o.DefId]).W, Footprint(o, Book.Current.Items[o.DefId]).H)));
    }

    /// <summary>The first spot (top-left first, then rotated) where the item fits, or null if the grid is full.</summary>
    public static (int X, int Y, bool Rotated)? FindSpot(IReadOnlyList<Item> occupants, (int W, int H) grid, ItemDef def, int? ignoreId = null)
    {
        foreach (var rotated in new[] { false, true })
        {
            var (w, h) = rotated ? (def.H, def.W) : (def.W, def.H);
            for (var y = 0; y < grid.H; y++)
            {
                for (var x = 0; x < grid.W; x++)
                {
                    if (Fits(occupants, grid, x, y, w, h, ignoreId))
                    {
                        return (x, y, rotated);
                    }
                }
            }
        }
        return null;
    }

    /// <summary>Moves an item into a holder's grid wherever it fits. Returns the stored item, or null if there's no room.</summary>
    public static Item? Stow(Store s, Item item, int holderId, string slot = "pack")
    {
        var def = Book.Current.Items[item.DefId];
        var occupants = Held(s, holderId, slot);
        if (FindSpot(occupants, Grid(slot), def, item.Id) is not { } spot)
        {
            return null;
        }
        return s.Put(item with
        {
            HolderId = holderId,
            Slot = slot,
            GX = spot.X,
            GY = spot.Y,
            Rotated = spot.Rotated,
        });
    }

    /// <summary>Equips an item, swapping whatever was in that slot back into the pack (or onto the ground if the pack is full).</summary>
    public static void Equip(Store s, int personId, Item item, string slot)
    {
        foreach (var old in Held(s, personId, slot).Where(i => i.Id != item.Id))
        {
            if (Stow(s, old, personId) is null)
            {
                var person = s.Person(personId);
                s.Put(old with
                {
                    HolderId = person.PlaceId,
                    Slot = "ground",
                    GX = (int)person.X,
                    GY = (int)person.Y,
                });
            }
        }
        s.Put(item with
        {
            HolderId = personId,
            Slot = slot,
            GX = 0,
            GY = 0,
            Rotated = false,
        });
    }

    /// <summary>The slot an item equips into, or null if it can't be equipped.</summary>
    public static string? EquipSlotFor(ItemDef def) => def switch
    {
        { Weapon: not null } => "hand",
        { Armor: { } a } => a.Slot,
        _ => null,
    };

    public static double Weight(Store s, int personId) =>
        Held(s, personId).Sum(i => Book.Current.Items[i.DefId].Weight);

    public static (Item Item, ItemDef Def)? Weapon(Store s, int personId) =>
        Held(s, personId, "hand").Select(i => (i, Book.Current.Items[i.DefId])).Cast<(Item, ItemDef)?>().FirstOrDefault();

    /// <summary>The armour value worn in an equip slot ("body" or "head").</summary>
    public static int Armor(Store s, int personId, string slot) =>
        Held(s, personId, slot).Sum(i => Book.Current.Items[i.DefId].Armor?.Value ?? 0);

    /// <summary>The best bonus carried tools give a value (a cyberdeck for hacking, lockpicks for locks). Tools don't stack.</summary>
    public static int ToolBonus(Store s, int personId, string id) =>
        Held(s, personId).Select(i => Book.Current.Items[i.DefId].Mods?.GetValueOrDefault(id) ?? 0).DefaultIfEmpty(0).Max();
}

public readonly record struct RectI(int X, int Y, int W, int H)
{
    public bool Overlaps(RectI o) => X < o.X + o.W && o.X < X + W && Y < o.Y + o.H && o.Y < Y + H;

    public bool Contains(int x, int y) => x >= X && x < X + W && y >= Y && y < Y + H;
}
