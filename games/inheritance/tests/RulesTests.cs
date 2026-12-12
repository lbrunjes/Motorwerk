namespace Inheritance.Tests;

/// <summary>The percentile rules: grading rolls, values from the data, point costs, damage and hooks.</summary>
public class RulesTests
{
    [TestCase(1, 0, Grade.Critical)]     // 01 is always critical
    [TestCase(5, 0, Grade.Success)]      // 01-05 always succeed
    [TestCase(5, 50, Grade.Critical)]    // a tenth of the chance
    [TestCase(25, 50, Grade.Hard)]       // half the chance
    [TestCase(50, 50, Grade.Success)]
    [TestCase(51, 50, Grade.Failure)]
    [TestCase(95, 120, Grade.Success)]
    [TestCase(96, 99, Grade.Failure)]    // 96+ always fails...
    [TestCase(96, 40, Grade.Fumble)]     // ...and fumbles when the chance was under 50
    [TestCase(100, 120, Grade.Fumble)]   // 00 always fumbles
    public void RollsAreGradedAgainstTheChance(int roll, int chance, Grade grade)
    {
        Assert.That(Rolls.Judge(roll, chance).Grade, Is.EqualTo(grade));
    }

    [Test]
    public void TheBetterChanceUsuallyWinsAContest()
    {
        var dice = new Dice(5);
        var wins = Enumerable.Range(0, 300).Count(_ => Rolls.Contest(80, 20, dice) > 0);
        Assert.That(wins, Is.GreaterThan(200));
    }

    [Test]
    public void DerivedValuesAndSkillsComeFromTheStats()
    {
        var book = Book.Current;
        var sheet = new Sheet();
        var strong = sheet.WithStat("body", 60);
        Assert.Multiple(() =>
        {
            Assert.That(sheet.Value(book, "body"), Is.EqualTo(40), "stats start at 40");
            Assert.That(sheet.Value(book, "hp"), Is.EqualTo(22), "12 + body / 4");
            Assert.That(strong.Value(book, "hp"), Is.EqualTo(27));
            Assert.That(sheet.Value(book, "dodge"), Is.EqualTo(30), "10 + half reflex");
            Assert.That(sheet.Value(book, "move"), Is.EqualTo(5));
            Assert.That(sheet.Value(book, "carry"), Is.EqualTo(30));
            Assert.That(sheet.Value(book, "might"), Is.EqualTo(0));
            Assert.That(strong.Value(book, "might"), Is.EqualTo(2));
            Assert.That(sheet.Value(book, "guns_pistol"), Is.EqualTo(20), "untrained: half the stat");
            Assert.That(sheet.WithSkill("guns_pistol", 3).Value(book, "guns_pistol"), Is.EqualTo(50), "plus 10 a rank");
            Assert.That(sheet.Value(book, "acrobatics"), Is.EqualTo(0), "trained-only skills need a rank");
            Assert.That(sheet.WithSkill("acrobatics", 1).Value(book, "acrobatics"), Is.EqualTo(30));
            Assert.That(sheet.Value(book, "no_such_thing"), Is.EqualTo(0), "unknown ids are 0");
        });
    }

    [Test]
    public void TraitsAndToolsModifyValuesById()
    {
        var book = Book.Current;
        var sheet = new Sheet().WithSkill("guns_pistol", 2);
        Assert.Multiple(() =>
        {
            Assert.That(sheet.WithTrait("smartlink", 1).Value(book, "guns_pistol"), Is.EqualTo(50));
            Assert.That(sheet.WithTrait("dermal", 3).Value(book, "armor"), Is.EqualTo(3), "per level");
            Assert.That(new Sheet().WithTrait("neural_jack", 1).Value(book, "hacking"), Is.EqualTo(40), "half mind, and jacked in");
            Assert.That(sheet.Value(book, "guns_pistol", 15), Is.EqualTo(55), "extra, e.g. from a tool");
            Assert.That(new Sheet().WithTrait("pain_editor", 1).Value(book, "grit"), Is.EqualTo(70));
        });
    }

    [Test]
    public void PointCostsCountStatStepsRanksAndTraits()
    {
        var book = Book.Current;
        var sheet = new Sheet()
            .WithStat("reflex", 50)
            .WithStat("mind", 35)
            .WithSkill("guns_pistol", 3)
            .WithTrait("smartlink", 1)
            .WithTrait("bad_temper", 1);
        Assert.Multiple(() =>
        {
            Assert.That(new Sheet().Points(book), Is.EqualTo(0));
            Assert.That(sheet.Points(book), Is.EqualTo(2 - 1 + 3 + 2 - 4));
            Assert.That(sheet.FlawPoints(book), Is.EqualTo(-4));
        });
    }

    [Test]
    public void EncumbranceSlowsMovement()
    {
        var book = Book.Current;
        var sheet = new Sheet();
        Assert.Multiple(() =>
        {
            Assert.That(sheet.Encumbrance(book, 30), Is.EqualTo(0));
            Assert.That(sheet.Encumbrance(book, 40), Is.EqualTo(1));
            Assert.That(sheet.Encumbrance(book, 100), Is.EqualTo(5));
            Assert.That(sheet.Move(book, 2), Is.LessThan(sheet.Move(book, 0)));
            Assert.That(sheet.Move(book, 5), Is.EqualTo(0));
        });
    }

    [Test]
    public void DiceNotationParses()
    {
        Assert.Multiple(() =>
        {
            Assert.That(Damage.Parse("2d6+1"), Is.EqualTo(new DiceRoll(2, 6, 1)));
            Assert.That(Damage.Parse("1d3-1").ToString(), Is.EqualTo("1d3-1"));
            Assert.That(Damage.Parse("3"), Is.EqualTo(new DiceRoll(0, 0, 3)));
            Assert.That(Damage.Parse("2d6").Most, Is.EqualTo(12));
        });
    }

    [Test]
    public void ArmourAndWoundMultipliers()
    {
        var book = Book.Current;
        var torso = book.Location("torso");
        Assert.Multiple(() =>
        {
            Assert.That(Damage.Injury(10, 4, book.DamageType("ballistic"), torso), Is.EqualTo(6));
            Assert.That(Damage.Injury(10, 4, book.DamageType("cutting"), torso), Is.EqualTo(9), "cuts wound 1.5x");
            Assert.That(Damage.Injury(10, 4, book.DamageType("energy"), torso), Is.EqualTo(8), "energy halves armour");
            Assert.That(Damage.Injury(10, 4, book.DamageType("ballistic"), book.Location("head")), Is.EqualTo(12), "the head wounds 2x");
            Assert.That(Damage.Injury(10, 4, book.DamageType("ballistic"), torso, critical: true), Is.EqualTo(10), "criticals ignore armour");
            Assert.That(Damage.Injury(3, 5, book.DamageType("ballistic"), torso), Is.EqualTo(0), "stopped by armour");
        });
    }

    [Test]
    public void RangeBandsCostTenPercentEach()
    {
        var pistol = Book.Current.Items["pistol"].Weapon!;
        Assert.Multiple(() =>
        {
            Assert.That(Damage.RangeMod(pistol, 1), Is.EqualTo(10), "point blank");
            Assert.That(Damage.RangeMod(pistol, 8), Is.EqualTo(0));
            Assert.That(Damage.RangeMod(pistol, 15), Is.EqualTo(-10));
            Assert.That(Damage.RangeMod(pistol, 25), Is.EqualTo(-20));
        });
    }

    [Test]
    public void LuckRerollsFumbles()
    {
        var book = Book.Current;
        int Fumbles(Sheet sheet)
        {
            var dice = new Dice(9);
            return Enumerable.Range(0, 2000).Count(_ => Rolls.Check(sheet, book, "guns_pistol", 30, dice).Fumble);
        }
        var plain = Fumbles(new Sheet());
        var lucky = Fumbles(new Sheet().WithTrait("luck", 1));
        Assert.That(plain, Is.GreaterThan(50));
        Assert.That(lucky, Is.LessThan(plain / 4));
    }

    [Test]
    public void HardToKillCanKeepSomeoneStanding()
    {
        var book = Book.Current;
        var dice = new Dice(4);
        int Standing(Sheet sheet)
        {
            var hp = sheet.Value(book, "hp");
            var fighter = new Fighter("Victim", sheet, new Vitals(hp, hp), new Kit(null, 0, 0, 0, 0, 0), Order.Hold, 0, default);
            return Enumerable.Range(0, 50).Count(_ => Combat.Wound(fighter, hp, false, book, dice, []) is { Down: false, HP: 1 });
        }
        Assert.Multiple(() =>
        {
            Assert.That(Standing(new Sheet()), Is.EqualTo(0));
            Assert.That(Standing(new Sheet().WithTrait("hard_to_kill", 1)), Is.GreaterThan(5));
        });
    }
}
