namespace Inheritance;

/// <summary>Trading. Prices follow how the shopkeeper feels about the player (the emotion stack) and any haggling.</summary>
public static class Shop
{
    /// <summary>Haggled discounts this session, per shopkeeper (0..0.3).</summary>
    static readonly Dictionary<int, double> Discounts = [];

    /// <summary>Reaction modifier from traits: charisma always, status with the corporate set, stigma against.</summary>
    public static int TraitReaction(Sheet player, Person other)
    {
        var corporate = other.Occupation is "executive" or "security guard" or "journalist";
        return player.Trait("charisma") + (corporate ? player.Trait("status") - player.Trait("stigma") * 2 : -player.Trait("callous"));
    }

    public static int Reaction(Store s, Person keeper)
    {
        var player = s.Person(s.Game.PlayerId);
        return Emotions.Attitude(s, keeper.Id, player.Id) + TraitReaction(player.Sheet, keeper);
    }

    /// <summary>What the player pays to buy (or gets for selling) an item.</summary>
    public static int Price(Store s, Person keeper, Item item, bool buying)
    {
        var def = Book.Current.Items[item.DefId];
        var reaction = Reaction(s, keeper);
        var condition = 0.5 + item.Condition / 200.0;
        var discount = Discounts.GetValueOrDefault(keeper.Id);
        var factor = buying
            ? Math.Clamp(1.3 - 0.04 * reaction - discount, 0.7, 2.0)
            : Math.Clamp(0.4 + 0.02 * reaction + discount / 2, 0.15, 0.7);
        return Math.Max(1, (int)Math.Round(def.Cost * factor * condition));
    }

    /// <summary>Buys an item from the keeper's stock into the player's pack. Returns a message.</summary>
    public static string Buy(Store s, Person keeper, Item item)
    {
        var player = s.Person(s.Game.PlayerId);
        var price = Price(s, keeper, item, buying: true);
        if (player.Money < price)
        {
            return $"You can't afford that ({price}¢).";
        }
        if (Inventory.Stow(s, item, player.Id) is null)
        {
            return "No room in your pack.";
        }
        s.Put(player with { Money = player.Money - price });
        s.Put(s.Person(keeper.Id) with { Money = keeper.Money + price });
        Emotions.Push(s, keeper.Id, player.Id, Feeling.Joy, 0.5f);
        Entropy.Record(s, "greed", 0.1f, $"bought {item.DefId}");
        return $"Bought {Book.Current.Items[item.DefId].Name} for {price}¢.";
    }

    public static string Sell(Store s, Person keeper, Item item)
    {
        var player = s.Person(s.Game.PlayerId);
        var price = Price(s, keeper, item, buying: false);
        if (Inventory.Stow(s, item, keeper.Id, "stock") is null)
        {
            return "They have no room for it.";
        }
        s.Put(player with { Money = player.Money + price });
        Entropy.Record(s, "greed", 0.2f, $"sold {item.DefId}");
        return $"Sold {Book.Current.Items[item.DefId].Name} for {price}¢.";
    }

    /// <summary>A contest of Haggling. Winning knocks the price down (more for a bigger win); losing badly annoys them.</summary>
    public static string Haggle(Store s, Person keeper, Dice dice)
    {
        var player = s.Person(s.Game.PlayerId);
        var mine = player.Sheet.Value(Book.Current, "merchant", Reaction(s, keeper) * 2);
        var theirs = keeper.Sheet.Value(Book.Current, "merchant");
        var margin = Rolls.Contest(mine, theirs, dice);
        Entropy.Record(s, "greed", 0.5f, "haggled");
        if (margin > 0)
        {
            Discounts[keeper.Id] = Math.Min(0.3, Discounts.GetValueOrDefault(keeper.Id) + 0.05 * margin);
            return $"{s.NameOf(keeper.Id)} grumbles and knocks {Math.Round(Discounts[keeper.Id] * 100)}% off.";
        }
        if (margin <= -2)
        {
            Emotions.Push(s, keeper.Id, player.Id, Feeling.Anger, 1.5f);
            return $"{s.NameOf(keeper.Id)} is getting annoyed with you.";
        }
        return $"{s.NameOf(keeper.Id)} won't budge.";
    }
}
