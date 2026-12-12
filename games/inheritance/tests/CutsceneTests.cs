namespace Inheritance.Tests;

/// <summary>The cutscene scripts: written from the save, in order, and one per ending.</summary>
public class CutsceneTests
{
    static void InOrder(CutScript script)
    {
        Assert.That(script.Lines, Is.Not.Empty);
        Assert.That(script.Lines.Select(l => l.At), Is.Ordered, $"{script.Id}: lines in time order");
        Assert.That(script.Lines.All(l => l.At >= 0 && l.At < script.Length - 1), Is.True, $"{script.Id}: every line has time to be read");
        Assert.That(script.Lines.All(l => !l.Text.Contains('{')), Is.True, $"{script.Id}: no unfilled names");
    }

    [Test]
    public void TheIntroIsWrittenFromTheSave()
    {
        using var save = Fixture.Started();
        var s = save.Store;
        s.Put(s.Game with { Phase = "cutscene" });
        var intro = Cutscenes.For(s);
        var first = s.NameOf(s.Game.PlayerId).Split(' ')[0];
        var drone = s.NameOf(s.Db.People.Where(p => p.Role == "drone").OrderBy(p => p.Id).First().Id);
        Assert.Multiple(() =>
        {
            InOrder(intro);
            Assert.That(intro.Id, Is.EqualTo("intro"));
            Assert.That(intro.Next, Is.EqualTo("explore"));
            Assert.That(intro.Lines.Any(l => l.Speaker == drone), Is.True, "the family drone speaks");
            Assert.That(intro.Lines.Any(l => l.Text.Contains(first)), Is.True, "and calls the heir by name");
            Assert.That(intro.Lines.Any(l => l.Text.Contains(s.NameOf(s.Game.AttackerCorpId).Split(' ')[0])), Is.True, "the attacker is named");
        });
    }

    [TestCase("blood")]
    [TestCase("ruin")]
    [TestCase("exposure")]
    public void EachRouteHasItsOwnEnding(string vector)
    {
        using var save = Fixture.Started();
        var s = save.Store;
        s.Add(new Quest
        {
            Title = "final",
            Vector = vector,
            Stage = Revenge.Stages,
            State = "done",
        });
        s.Put(s.Game with { Phase = "won" });
        var ending = Cutscenes.For(s);
        Assert.Multiple(() =>
        {
            InOrder(ending);
            Assert.That(ending.Id, Is.EqualTo("ending:" + vector));
            Assert.That(ending.Next, Is.EqualTo("end"));
            Assert.That(ending.Lines.Any(l => l.Text == Revenge.Ending(vector, s.NameOf(s.Game.AttackerCorpId))), Is.True, "it closes on the route's ending");
        });
    }

    [Test]
    public void DyingPlaysTheDeathScene()
    {
        using var save = Fixture.Started();
        var s = save.Store;
        s.Put(s.Game with { Phase = "dead" });
        var death = Cutscenes.For(s);
        Assert.Multiple(() =>
        {
            InOrder(death);
            Assert.That(death.Id, Is.EqualTo("death"));
            Assert.That(death.Lines.Last().Text, Is.EqualTo("THE LINE ENDS"));
        });
    }
}
