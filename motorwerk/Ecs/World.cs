namespace Motorwerk;

public readonly record struct Entity(int Id, int Gen)
{
    public override string ToString() => $"#{Id}";
}

/// <summary>
/// A bag of entities, each holding any set of components. Components are plain records
/// stored by their exact type; add new ones at any time to grow what an entity can do.
/// </summary>
public sealed class World
{
    readonly Dictionary<Type, Dictionary<int, object>> stores = [];
    readonly Dictionary<Type, object> resources = [];
    readonly List<int> generations = [];
    readonly Stack<int> free = new();

    public int Count { get; private set; }

    public Entity Create(params object[] components)
    {
        var id = free.Count > 0 ? free.Pop() : generations.Count;
        if (id == generations.Count) generations.Add(0);
        Count++;
        var entity = new Entity(id, generations[id]);
        foreach (var c in components)
            StoreFor(c.GetType())[id] = c;
        return entity;
    }

    public bool Alive(Entity e) => e.Id >= 0 && e.Id < generations.Count && generations[e.Id] == e.Gen;

    public void Destroy(Entity e)
    {
        if (!Alive(e)) return;
        foreach (var store in stores.Values) store.Remove(e.Id);
        generations[e.Id]++;
        free.Push(e.Id);
        Count--;
    }

    public void Set<T>(Entity e, T component) where T : notnull
    {
        if (!Alive(e)) throw new InvalidOperationException($"Entity {e} has been destroyed.");
        StoreFor(typeof(T))[e.Id] = component;
    }

    public T Get<T>(Entity e) => TryGet<T>(e, out var c)
        ? c
        : throw new KeyNotFoundException($"Entity {e} has no {typeof(T).Name} component.");

    public bool TryGet<T>(Entity e, out T component)
    {
        if (Alive(e) && stores.TryGetValue(typeof(T), out var store) && store.TryGetValue(e.Id, out var c))
        {
            component = (T)c;
            return true;
        }
        component = default!;
        return false;
    }

    public bool Has<T>(Entity e) => Alive(e) && stores.TryGetValue(typeof(T), out var s) && s.ContainsKey(e.Id);

    public void Remove<T>(Entity e)
    {
        if (Alive(e) && stores.TryGetValue(typeof(T), out var s)) s.Remove(e.Id);
    }

    /// <summary>A single shared object per type for this world (UI focus, score, timers...).</summary>
    public T Res<T>() where T : class, new()
    {
        if (!resources.TryGetValue(typeof(T), out var r)) resources[typeof(T)] = r = new T();
        return (T)r;
    }

    // Queries snapshot the first store, so systems may freely add, change or destroy while iterating.
    public IEnumerable<(Entity Entity, T1 A)> Query<T1>()
    {
        foreach (var (id, a) in StoreFor(typeof(T1)).ToArray())
            yield return (new(id, generations[id]), (T1)a);
    }

    public IEnumerable<(Entity Entity, T1 A, T2 B)> Query<T1, T2>()
    {
        var s2 = StoreFor(typeof(T2));
        foreach (var (id, a) in StoreFor(typeof(T1)).ToArray())
        {
            if (s2.TryGetValue(id, out var b))
                yield return (new(id, generations[id]), (T1)a, (T2)b);
        }
    }

    public IEnumerable<(Entity Entity, T1 A, T2 B, T3 C)> Query<T1, T2, T3>()
    {
        var (s2, s3) = (StoreFor(typeof(T2)), StoreFor(typeof(T3)));
        foreach (var (id, a) in StoreFor(typeof(T1)).ToArray())
        {
            if (s2.TryGetValue(id, out var b) && s3.TryGetValue(id, out var c))
                yield return (new(id, generations[id]), (T1)a, (T2)b, (T3)c);
        }
    }

    Dictionary<int, object> StoreFor(Type t)
    {
        if (!stores.TryGetValue(t, out var store)) stores[t] = store = [];
        return store;
    }
}
