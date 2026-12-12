using System.Numerics;
using Motorwerk;

namespace Inheritance;

/// <summary>
/// The tile-grid inventory. Left: the player's pack and the hand/body/head slots. Right (when trading or looting):
/// the shop's stock, a container or a body. Pick an item up, move it, rotate it and put it down where it fits;
/// moving between a shop's grid and the pack buys or sells it.
/// </summary>
public sealed class InventoryScene() : Scene(defaults: false)
{
    const float Cell = 44;
    static readonly Vector2 LeftGrid = new(70, 230);
    static readonly Vector2 RightGrid = new(700, 150);
    static readonly Vector2 SlotsAt = new(70, 120);

    int side;
    int cx;
    int cy;
    int? held;
    bool heldRotated;
    string message = "";
    List<string> facts = [];
    Snapshot snap = new(new Person(), 0, [], [], [], new());

    /// <summary>Everything the screen draws from the save, re-read after each action rather than every frame.</summary>
    /// Lore holds each item's known facts by id, and shop prices under the negated id.
    sealed record Snapshot(Person Me, double Weight, Item?[] Equipped, List<Item> Left, List<Item> Right, Dictionary<int, List<string>> Lore);

    static Store S => Session.S;
    static TradeView View => Session.Trade;
    static int Player => S.Game.PlayerId;
    bool HasRight => View.Mode != "inventory";

    public override void Enter(Engine engine)
    {
        Background = Color.Hex("#07060d");
        Session.Dirty = true;
        Refresh();
        Updates.Add(Update);
        Draws.Add(Draw);
        message = View.Mode switch
        {
            "shop" => "Move items into your pack to buy, into their stock to sell.",
            "loot" => "Move what you want into your pack.",
            _ => "",
        };
    }

    void Refresh()
    {
        snap = new(
            S.Person(Player),
            Inventory.Weight(S, Player),
            [.. Inventory.EquipSlots.Select(slot => Inventory.Held(S, Player, slot).FirstOrDefault())],
            Inventory.Held(S, Player, "pack"),
            HasRight ? Inventory.Held(S, View.Holder, View.Slot) : [],
            []);
    }

    List<Item> Items(int s) => s == 0 ? snap.Left : snap.Right;

    Item? Find(int id) => snap.Left.Concat(snap.Right).Concat(snap.Equipped.OfType<Item>()).FirstOrDefault(i => i.Id == id);

    List<string> LoreOf(int id)
    {
        if (!snap.Lore.TryGetValue(id, out var lines))
        {
            lines = [.. LoreGen.Known(S, id).Select(x => x.Text)];
            snap.Lore[id] = lines;
        }
        return lines;
    }

    (int W, int H) GridSize(int s) => s == 0 ? Inventory.Grid("pack") : Inventory.Grid(View.Slot);

    int HolderOf(int s) => s == 0 ? Player : View.Holder;

    string SlotOf(int s) => s == 0 ? "pack" : View.Slot;

    /// <summary>The item covering a cell of a grid (or in an equip slot when cy is −1 on the left).</summary>
    Item? At(int s, int x, int y)
    {
        if (s == 0 && y < 0)
        {
            return x < snap.Equipped.Length ? snap.Equipped[x] : null;
        }
        return Items(s).FirstOrDefault(i =>
        {
            var (w, h) = Inventory.Footprint(i, Book.Current.Items[i.DefId]);
            return new RectI(i.GX, i.GY, w, h).Contains(x, y);
        });
    }

    void Update(World w, Frame f)
    {
        var a = f.Engine.Actions;
        if (new[] { "ui_confirm", "use", "inspect", "haggle", "drop" }.Any(name => a.Pressed(name, 0)))
        {
            Act(w, f);
            Refresh();
            return;
        }
        Act(w, f);
    }

    void Act(World w, Frame f)
    {
        var a = f.Engine.Actions;
        if (a.Pressed("ui_cancel", 0) || a.Pressed("inventory", 0) && View.Mode == "inventory")
        {
            if (held is not null)
            {
                held = null;
                return;
            }
            Session.Dirty = true;
            f.Engine.Scenes.Pop();
            return;
        }
        Navigate(a);
        if (a.Pressed("rotate", 0) && held is not null)
        {
            heldRotated = !heldRotated;
        }
        if (a.Pressed("ui_confirm", 0))
        {
            if (held is { } id)
            {
                Place(id);
            }
            else if (At(side, cx, cy) is { } item)
            {
                held = item.Id;
                heldRotated = item.Rotated;
                message = $"Holding {S.NameOf(item.Id)}. {(View.Mode == "shop" ? PriceText(item) : "")}";
            }
        }
        if (a.Pressed("use", 0) && held is null && At(side, cx, cy) is { } target)
        {
            Use(target);
        }
        if (a.Pressed("inspect", 0) && (held is { } h ? Find(h) : At(side, cx, cy)) is { } look)
        {
            var found = Interest.Inspect(S, look.Id);
            facts = [.. LoreGen.Known(S, look.Id).Select(x => x.Text)];
            message = found.Count > 0 ? "You notice something new about it." : facts.Count > 0 ? "Nothing more to learn just now." : "Nothing remarkable.";
        }
        if (a.Pressed("haggle", 0) && View.Mode == "shop")
        {
            message = Shop.Haggle(S, S.Person(View.Holder), Session.Dice);
        }
        if (a.Pressed("drop", 0) && held is { } drop && View.Mode != "shop")
        {
            var item = S.Db.Items.Single(i => i.Id == drop);
            var me = S.Person(Player);
            S.Put(item with
            {
                HolderId = me.PlaceId,
                Slot = "ground",
                GX = (int)me.X,
                GY = (int)me.Y,
                Rotated = false,
            });
            message = $"Dropped {S.NameOf(item.Id)}.";
            held = null;
        }
    }

    void Navigate(ActionMap a)
    {
        var dx = (a.Pressed("ui_right", 0) ? 1 : 0) - (a.Pressed("ui_left", 0) ? 1 : 0);
        var dy = (a.Pressed("ui_down", 0) ? 1 : 0) - (a.Pressed("ui_up", 0) ? 1 : 0);
        if (dx == 0 && dy == 0)
        {
            return;
        }
        var (w, h) = GridSize(side);
        var nx = cx + dx;
        var ny = cy + dy;
        if (side == 0 && ny < 0)
        {
            ny = -1;
            nx = Math.Clamp(nx, 0, Inventory.EquipSlots.Length - 1);
        }
        else if (side == 0 && cy == -1 && dy == 0)
        {
            if (nx >= Inventory.EquipSlots.Length && HasRight)
            {
                (side, nx, ny) = (1, 0, 0);
            }
            nx = Math.Clamp(nx, 0, side == 0 ? Inventory.EquipSlots.Length - 1 : GridSize(1).W - 1);
        }
        else if (nx >= w && side == 0 && HasRight)
        {
            (side, nx) = (1, 0);
            ny = Math.Clamp(ny, 0, GridSize(1).H - 1);
        }
        else if (nx < 0 && side == 1)
        {
            (side, nx) = (0, GridSize(0).W - 1);
            ny = Math.Clamp(ny, 0, GridSize(0).H - 1);
        }
        else
        {
            nx = Math.Clamp(nx, 0, w - 1);
            ny = Math.Clamp(ny, side == 0 ? -1 : 0, h - 1);
        }
        (cx, cy) = (nx, ny);
    }

    /// <summary>Puts the held item down at the cursor: into a grid cell, or an equip slot. Buys or sells across a shop counter.</summary>
    void Place(int id)
    {
        var item = S.Db.Items.Single(i => i.Id == id);
        var def = Book.Current.Items[item.DefId];
        var fromSide = item.HolderId == Player ? 0 : 1;
        if (side == 0 && cy < 0)
        {
            var slot = Inventory.EquipSlots[cx];
            if (Inventory.EquipSlotFor(def) != slot)
            {
                message = $"{def.Name} doesn't go in the {slot} slot.";
                return;
            }
            if (fromSide == 1 && !Transfer(item))
            {
                return;
            }
            Inventory.Equip(S, Player, S.Db.Items.Single(i => i.Id == id), slot);
            message = $"Equipped {def.Name}.";
            held = null;
            return;
        }
        var (w, h) = heldRotated ? (def.H, def.W) : (def.W, def.H);
        var occupants = Inventory.Held(S, HolderOf(side), SlotOf(side));
        if (!Inventory.Fits(occupants, GridSize(side), cx, cy, w, h, item.Id))
        {
            message = "It doesn't fit there.";
            return;
        }
        if (fromSide != side)
        {
            if (View.Mode == "shop")
            {
                var result = side == 0 ? Shop.Buy(S, S.Person(View.Holder), item) : Shop.Sell(S, S.Person(View.Holder), item);
                message = result;
                if (result.StartsWith("Bought") || result.StartsWith("Sold"))
                {
                    item = S.Db.Items.Single(i => i.Id == id);
                }
                else
                {
                    return;
                }
            }
            else if (side == 0)
            {
                Interest.Touch(S, item.Id);
                message = $"Took {def.Name}.";
            }
        }
        S.Put(item with
        {
            HolderId = HolderOf(side),
            Slot = SlotOf(side),
            GX = cx,
            GY = cy,
            Rotated = heldRotated,
        });
        held = null;
        Quests.Check(S);
    }

    /// <summary>Takes an item from the other side into the player's hands (buying it in a shop).</summary>
    bool Transfer(Item item)
    {
        if (View.Mode != "shop")
        {
            return true;
        }
        var result = Shop.Buy(S, S.Person(View.Holder), item);
        message = result;
        return result.StartsWith("Bought");
    }

    /// <summary>Equip, unequip, or use a consumable; on the other side, take it straight into the pack.</summary>
    void Use(Item item)
    {
        var def = Book.Current.Items[item.DefId];
        if (item.HolderId != Player)
        {
            var result = View.Mode == "shop" ? Shop.Buy(S, S.Person(View.Holder), item)
                : Inventory.Stow(S, item, Player) is null ? "No room in your pack." : $"Took {def.Name}.";
            message = result;
            Quests.Check(S);
            return;
        }
        if (Inventory.EquipSlots.Contains(item.Slot))
        {
            message = Inventory.Stow(S, item, Player) is null ? "No room in your pack to unequip it." : $"Unequipped {def.Name}.";
            return;
        }
        if (Inventory.EquipSlotFor(def) is { } slot)
        {
            Inventory.Equip(S, Player, item, slot);
            message = $"Equipped {def.Name}.";
            return;
        }
        if (def.Use is not null && Session.ExploreWorld is { } w && Session.Explore is { } explore)
        {
            var me = w.Query<Actor>().Where(x => x.A.Role == "player").Select(x => (Entity?)x.Entity).FirstOrDefault();
            if (me is { } e)
            {
                var heal = explore.Heal(w, e, item);
                message = $"Used {def.Name}: +{heal} HP.";
                return;
            }
        }
        message = def.Kind == "money" ? "Credsticks are spent automatically at shops. (Sell it for cash.)" : $"You can't use {def.Name} here.";
    }

    /// <summary>The shopkeeper's price for an item, worked out once per snapshot (it reads their feelings from the save).</summary>
    string PriceText(Item item)
    {
        var key = -item.Id;
        if (!snap.Lore.TryGetValue(key, out var text))
        {
            var keeper = S.Person(View.Holder);
            text = [item.HolderId == Player ? $"They'd pay {Shop.Price(S, keeper, item, false)}¢." : $"Costs {Shop.Price(S, keeper, item, true)}¢."];
            snap.Lore[key] = text;
        }
        return text[0];
    }

    // ---------------- drawing ----------------

    void Draw(World w, IRenderer r)
    {
        var screen = Gfx.Engine.ScreenSize;
        r.FillRect(new RectF(0, 0, screen.X, screen.Y), new Color(6, 5, 14, 235));
        var me = snap.Me;
        var weight = snap.Weight;
        var enc = me.Sheet.Encumbrance(Book.Current, weight);
        string[] encNames = ["None", "Light", "Medium", "Heavy", "X-Heavy", "Overloaded"];
        r.DrawText("GEAR", new Vector2(70, 24), Gfx.Cyan, 28);
        r.DrawText($"{me.Money}¢ · {weight:0.#} lb · encumbrance {encNames[enc]} · Move {me.Sheet.Move(Book.Current, enc)}", new Vector2(70, 62), Gfx.Dim, 16);

        // equip slots
        for (var i = 0; i < Inventory.EquipSlots.Length; i++)
        {
            var rect = SlotRect(i);
            Gfx.Panel(r, rect, new Color(20, 18, 34, 255), side == 0 && cy == -1 && cx == i ? Gfx.Amber : Gfx.Dim);
            r.DrawText(Inventory.EquipSlots[i], new Vector2(rect.X + 4, rect.Y + 2), Gfx.Dim, 12);
            if (snap.Equipped[i] is { } eq && eq.Id != held)
            {
                Fit(r, eq.DefId, false, new RectF(rect.X + 4, rect.Y + 16, rect.W - 8, rect.H - 20));
            }
        }

        DrawGrid(r, 0, LeftGrid, "Pack");
        if (HasRight)
        {
            DrawGrid(r, 1, RightGrid, View.Title);
        }

        // details of the hovered or held item
        var focus = held is { } h ? Find(h) : At(side, cx, cy);
        var panel = new RectF(70, 530, HasRight ? 600 : 1140, 170);
        Gfx.Panel(r, panel, border: Gfx.Dim);
        if (focus is not null)
        {
            var def = Book.Current.Items[focus.DefId];
            r.DrawText(S.NameOf(focus.Id), new Vector2(panel.X + 12, panel.Y + 8), Gfx.Amber, 20);
            var stats = $"{def.Kind} · {def.W}×{def.H} · {def.Weight} lb · condition {focus.Condition}%";
            if (def.Weapon is { } wpn)
            {
                var type = Book.Current.DamageType(wpn.Type).Name;
                stats += $" · {Damage.Parse(wpn.Damage)} {type}" + (wpn.Ranged
                    ? $" · aim +{wpn.Aim}% · {wpn.Range}/{wpn.Max} yd{(wpn.Burst > 1 ? $" · burst {wpn.Burst}" : "")} · {focus.Shots}/{wpn.Shots}"
                    : $" · melee{(wpn.Parry != 0 ? $" · parry {wpn.Parry:+0;-0}%" : "")}");
            }
            if (def.Armor is { } arm)
            {
                stats += $" · armor {arm.Value} ({arm.Slot})";
            }
            if (def.Use is { } use)
            {
                stats += $" · heals {use.Heal ?? "0"}{(use.Skill is { } k ? $" (+3 on {Book.Current.NameOf(k)})" : "")}";
            }
            if (def.Mods is { } mods)
            {
                stats += string.Concat(mods.Select(m => $" · {m.Value:+0;-0}% {Book.Current.NameOf(m.Key)}"));
            }
            if (View.Mode == "shop")
            {
                stats += " · " + PriceText(focus);
            }
            r.DrawText(stats, new Vector2(panel.X + 12, panel.Y + 36), Color.White, 14);
            var lore = facts.Count > 0 && held is null ? facts : LoreOf(focus.Id);
            var y = panel.Y + 60;
            foreach (var line in lore.TakeLast(2).SelectMany(l => Gfx.Wrap("• " + l, panel.W - 24, 14)).Take(4))
            {
                r.DrawText(line, new Vector2(panel.X + 12, y), Gfx.Dim, 14);
                y += 18;
            }
        }
        foreach (var (line, i) in Gfx.Wrap(message, panel.W - 24, 15).Select((l, i) => (l, i)).Take(2))
        {
            r.DrawText(line, new Vector2(panel.X + 12, panel.Y + panel.H - 44 + i * 18), Gfx.Cyan, 15);
        }
        var hints = "{ui_confirm} pick up/put down  {rotate} rotate  {use} use/equip  {inspect} inspect"
            + (View.Mode == "shop" ? "  {haggle} haggle" : "  {drop} drop") + "  {ui_cancel} close";
        Gfx.Text(w, r, hints, new Vector2(70, screen.Y - 18 - 4), Gfx.Dim, 14);
    }

    static RectF SlotRect(int i) => new(SlotsAt.X + i * 120, SlotsAt.Y, 110, 96);

    void DrawGrid(IRenderer r, int s, Vector2 origin, string title)
    {
        var (gw, gh) = GridSize(s);
        r.DrawText(title, origin - new Vector2(0, 26), s == side ? Gfx.Cyan : Gfx.Dim, 18);
        for (var y = 0; y < gh; y++)
        {
            for (var x = 0; x < gw; x++)
            {
                var rect = new RectF(origin.X + x * Cell, origin.Y + y * Cell, Cell, Cell);
                r.FillRect(rect, (x + y) % 2 == 0 ? new Color(26, 24, 42, 255) : new Color(22, 20, 36, 255));
                r.StrokeRect(rect, new Color(60, 60, 90, 255));
            }
        }
        foreach (var item in Items(s))
        {
            if (item.Id == held)
            {
                continue;
            }
            var def = Book.Current.Items[item.DefId];
            var (w, h) = Inventory.Footprint(item, def);
            var rect = new RectF(origin.X + item.GX * Cell + 2, origin.Y + item.GY * Cell + 2, w * Cell - 4, h * Cell - 4);
            r.FillRect(rect, new Color(60, 50, 90, 140));
            Fit(r, item.DefId, item.Rotated, rect);
        }
        if (s != side || cy < 0)
        {
            return;
        }
        // cursor, and the held item as a ghost where it would land
        if (held is { } id)
        {
            var def = Book.Current.Items[Find(id)?.DefId ?? "credstick"];
            var (w, h) = heldRotated ? (def.H, def.W) : (def.W, def.H);
            var ok = Inventory.Fits(Items(s), (gw, gh), cx, cy, w, h, id);
            var rect = new RectF(origin.X + cx * Cell, origin.Y + cy * Cell, w * Cell, h * Cell);
            r.FillRect(rect, ok ? new Color(90, 255, 160, 60) : new Color(255, 50, 80, 60));
            Fit(r, def.Id, heldRotated, rect);
            r.StrokeRect(rect, ok ? Gfx.Good : Gfx.Danger);
        }
        else
        {
            var under = At(s, cx, cy);
            var rect = under is null
                ? new RectF(origin.X + cx * Cell, origin.Y + cy * Cell, Cell, Cell)
                : FootprintRect(origin, under);
            r.StrokeRect(rect, Gfx.Amber);
            r.StrokeRect(new RectF(rect.X + 1, rect.Y + 1, rect.W - 2, rect.H - 2), Gfx.Amber);
        }
    }

    static RectF FootprintRect(Vector2 origin, Item item)
    {
        var (w, h) = Inventory.Footprint(item, Book.Current.Items[item.DefId]);
        return new RectF(origin.X + item.GX * Cell, origin.Y + item.GY * Cell, w * Cell, h * Cell);
    }

    /// <summary>Draws an item's icon inside a rectangle, keeping its shape; rotated items are drawn turned.</summary>
    static void Fit(IRenderer r, string defId, bool rotated, RectF rect)
    {
        var def = Book.Current.Items[defId];
        var (w, h) = rotated ? (def.H, def.W) : (def.W, def.H);
        var scale = Math.Min(rect.W / (w * 32f), rect.H / (h * 32f));
        var size = new Vector2(def.W * 32 * scale, def.H * 32 * scale);
        var center = new Vector2(rect.X + rect.W / 2, rect.Y + rect.H / 2);
        var sheet = Gfx.ItemSheet;
        r.DrawTexture(sheet.Texture, sheet.Frames[Book.Current.ItemFrame(defId)], new RectF(center - size / 2, size), rotated ? 90 : 0);
    }
}
