using System.Numerics;

namespace Inheritance.Tests;

/// <summary>Emotions, the grid inventory, and combat with seeded dice.</summary>
public class SystemsTests
{
    [Test]
    public void EmotionsFadeByTheirHalfLife()
    {
        var anger = new Emotion
        {
            Kind = Feeling.Anger,
            Intensity = 8,
            HalfLife = 2,
            At = 0,
        };
        Assert.Multiple(() =>
        {
            Assert.That(Emotions.Current([anger], 0)[Feeling.Anger], Is.EqualTo(8).Within(0.001));
            Assert.That(Emotions.Current([anger], 120)[Feeling.Anger], Is.EqualTo(4).Within(0.001), "two hours later: half");
            Assert.That(Emotions.Current([anger], 240)[Feeling.Anger], Is.EqualTo(2).Within(0.001));
        });
    }

    [Test]
    public void FeelingsStackIntoAnAttitude()
    {
        using var save = Fixture.Started();
        var s = save.Store;
        var player = s.Game.PlayerId;
        var npc = s.Db.People.First(p => p.Role == "npc").Id;
        var before = Emotions.Attitude(s, npc, player);
        Emotions.Push(s, npc, player, Feeling.Trust, 6);
        Emotions.Push(s, npc, player, Feeling.Joy, 4);
        var warmer = Emotions.Attitude(s, npc, player);
        Emotions.Push(s, npc, player, Feeling.Anger, 20);
        var colder = Emotions.Attitude(s, npc, player);
        Assert.Multiple(() =>
        {
            Assert.That(warmer, Is.GreaterThan(before));
            Assert.That(colder, Is.LessThan(warmer));
            Assert.That(colder, Is.InRange(-10, 10));
        });
    }

    [Test]
    public void ItemsFitInTheGrid()
    {
        var rifle = Book.Current.Items["rifle"];
        var occupants = new List<Item>
        {
            new()
            {
                Id = 1,
                DefId = "medkit",
                GX = 0,
                GY = 0,
            },
        };
        var grid = (W: 4, H: 5);
        Assert.Multiple(() =>
        {
            Assert.That(Inventory.Fits(occupants, grid, 0, 0, 1, 1), Is.False, "the medkit is there");
            Assert.That(Inventory.Fits(occupants, grid, 1, 1, 1, 1, ignoreId: 1), Is.True, "moving the medkit itself");
            Assert.That(Inventory.Fits(occupants, grid, 3, 4, 2, 1), Is.False, "off the edge");
            Assert.That(Inventory.Fits(occupants, grid, 2, 0, 2, 2), Is.True);
        });
        var spot = Inventory.FindSpot(occupants, grid, rifle);
        Assert.That(spot, Is.Not.Null, $"a {rifle.W}x{rifle.H} rifle fits a 4x5 grid beside a medkit");
        var (x, y, rotated) = spot!.Value;
        Assert.That(rotated, Is.True, "only stood on end");
        var (w, h) = rotated ? (rifle.H, rifle.W) : (rifle.W, rifle.H);
        Assert.That(Inventory.Fits(occupants, grid, x, y, w, h), Is.True);
    }

    [Test]
    public void StowingFillsThePackUntilItIsFull()
    {
        using var save = Fixture.Started();
        var s = save.Store;
        var player = s.Game.PlayerId;
        var stowed = 0;
        for (var i = 0; i < 100; i++)
        {
            var item = ItemGen.Create(s, "medkit", (ulong)i, player, "ground");
            if (Inventory.Stow(s, item, player) is null)
            {
                break;
            }
            stowed++;
        }
        var (gw, gh) = Inventory.Grid("pack");
        var medkit = Book.Current.Items["medkit"];
        Assert.That(stowed, Is.GreaterThan(0).And.LessThanOrEqualTo(gw * gh / (medkit.W * medkit.H)));
        var packed = Inventory.Held(s, player, "pack");
        foreach (var a in packed)
        {
            var (aw, ah) = Inventory.Footprint(a, Book.Current.Items[a.DefId]);
            Assert.That(Inventory.Fits(packed, (gw, gh), a.GX, a.GY, aw, ah, a.Id), Is.True, $"item {a.Id} overlaps another");
        }
    }

    static Fighter Fighter(string name, Sheet sheet, string? weapon, Vector2 pos)
    {
        var def = weapon is null ? null : Book.Current.Items[weapon];
        var hp = sheet.Value(Book.Current, "hp");
        var vitals = new Vitals(hp, hp);
        var kit = new Kit(def, 1, def?.Weapon?.Shots ?? 0, 0, 0, 0);
        return new(name, sheet, vitals, kit, new Order("attack"), 0, pos);
    }

    [Test]
    public void CombatIsRepeatableWithSeededDice()
    {
        var shooter = Fighter("Shooter", new Sheet().WithStat("reflex", 50).WithSkill("guns_pistol", 4), "pistol", Vector2.Zero);
        var target = Fighter("Target", new Sheet(), null, new Vector2(3, 0));
        List<string> Fight(int seed)
        {
            var dice = new Dice(seed);
            return [.. Enumerable.Range(0, 20).Select(_ => Combat.Attack(shooter, target, Book.Current, dice)).Select(o => $"{o.Hit}:{o.Injury}:{o.Location}")];
        }
        Assert.That(Fight(3), Is.EqualTo(Fight(3)));
        Assert.That(Fight(3), Is.Not.EqualTo(Fight(4)));
    }

    [Test]
    public void SkilledShootersHitMoreAndHitsHurt()
    {
        var dice = new Dice(11);
        var target = Fighter("Target", new Sheet(), null, new Vector2(3, 0));
        int Hits(int ranks)
        {
            var shooter = Fighter("Shooter", new Sheet().WithSkill("guns_pistol", ranks), "pistol", Vector2.Zero);
            return Enumerable.Range(0, 300).Count(_ => Combat.Attack(shooter, target, Book.Current, dice).Hit);
        }
        var novice = Hits(0);
        var expert = Hits(5);
        Assert.That(expert, Is.GreaterThan(novice));
        var shooter = Fighter("Shooter", new Sheet().WithSkill("guns_pistol", 5), "pistol", Vector2.Zero);
        var outcomes = Enumerable.Range(0, 100).Select(_ => Combat.Attack(shooter, target, Book.Current, dice)).ToList();
        Assert.That(outcomes.Where(o => o.Hit).All(o => o.Injury >= 0), Is.True);
        Assert.That(outcomes.Any(o => o.Hit && o.Defender.HP < target.Vitals.HP), Is.True, "some hits do damage");
    }

    [Test]
    public void WoundsCanKnockOut()
    {
        var dice = new Dice(2);
        var victim = Fighter("Victim", new Sheet(), null, Vector2.Zero);
        var log = new List<string>();
        var vitals = Combat.Wound(victim, 25, false, Book.Current, dice, log);
        Assert.That(vitals.HP, Is.EqualTo(victim.Vitals.HP - 25));
        Assert.That(vitals.Down || vitals.Dead || vitals.HP < 0, Is.True);
    }
}
