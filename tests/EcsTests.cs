using System.Numerics;
using Motorwerk;

namespace tests;

public class EcsTests
{
    record Health(int Value);
    record Tag;

    [Test]
    public void ComponentsCanBeAddedChangedAndRemoved()
    {
        var w = new World();
        var e = w.Create(new Health(3));
        Assert.That(w.Get<Health>(e).Value, Is.EqualTo(3));

        w.Set(e, w.Get<Health>(e) with { Value = 5 });
        w.Set(e, new Tag());
        Assert.That(w.Get<Health>(e).Value, Is.EqualTo(5));
        Assert.That(w.Has<Tag>(e));

        w.Remove<Tag>(e);
        Assert.That(w.Has<Tag>(e), Is.False);
        Assert.That(w.TryGet<Tag>(e, out _), Is.False);
        Assert.Throws<KeyNotFoundException>(() => w.Get<Tag>(e));
    }

    [Test]
    public void DestroyedHandlesStayDeadWhenIdsAreReused()
    {
        var w = new World();
        var a = w.Create(new Health(1));
        w.Destroy(a);
        var b = w.Create(new Health(2));

        Assert.That(b.Id, Is.EqualTo(a.Id));
        Assert.That(w.Alive(a), Is.False);
        Assert.That(w.Has<Health>(a), Is.False);
        Assert.That(w.Get<Health>(b).Value, Is.EqualTo(2));
        Assert.That(w.Count, Is.EqualTo(1));
        Assert.Throws<InvalidOperationException>(() => w.Set(a, new Tag()));
    }

    [Test]
    public void QueriesMatchOnlyEntitiesWithAllComponents()
    {
        var w = new World();
        w.Create(new Health(1));
        var both = w.Create(new Health(2), new Tag());
        w.Create(new Tag());

        Assert.That(w.Query<Health>().Count(), Is.EqualTo(2));
        Assert.That(w.Query<Health, Tag>().Select(x => x.Entity), Is.EqualTo(new[] { both }));
    }

    [Test]
    public void QueriesAllowChangesWhileIterating()
    {
        var w = new World();
        for (var i = 0; i < 5; i++) w.Create(new Health(i));
        foreach (var (e, h) in w.Query<Health>())
        {
            if (h.Value % 2 == 0) w.Destroy(e);
            else w.Create(new Health(100));
        }
        Assert.That(w.Query<Health>().Select(x => x.A.Value).Order(), Is.EqualTo(new[] { 1, 3, 100, 100 }));
    }

    [Test]
    public void MoveSystemAppliesVelocity()
    {
        using var dir = new TempDir();
        var w = new World();
        var e = w.Create(new Transform(new(10, 10)), new Velocity(new(100, -50)));
        Systems.Move(w, new Frame(TestEngine.Create(dir), 0.5f, 0));
        Assert.That(w.Get<Transform>(e).Position, Is.EqualTo(new Vector2(60, -15)));
    }

    [Test]
    public void ResourcesAreSingletons()
    {
        var w = new World();
        w.Res<UiState>().TextSize = 99;
        Assert.That(w.Res<UiState>().TextSize, Is.EqualTo(99));
    }
}
