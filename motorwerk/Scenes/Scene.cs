namespace Motorwerk;

/// <summary>
/// One screen of a game (title, level, pause menu...). Use it directly with an object
/// initializer, or subclass it and override <see cref="Enter"/> to build the world.
/// </summary>
/// <param name="defaults">Include the built-in move/animate/UI systems and box/sprite/label/icon/UI drawing.</param>
public class Scene(bool defaults = true)
{
    public string Name { get; internal set; } = "";
    public World World { get; } = new();
    public Color Background { get; set; } = Color.Black;
    public List<UpdateSystem> Updates { get; } = defaults ? [Systems.Move, Systems.Animate, Ui.Update] : [];
    public List<DrawSystem> Draws { get; } = defaults ? [Systems.DrawBoxes, Systems.DrawSprites, Systems.DrawLabels, Icons.Draw, Ui.Draw] : [];

    public virtual void Enter(Engine engine) { }
    public virtual void Exit(Engine engine) { }
}

/// <summary>
/// A stack of scenes built from named factories. Changes are queued and applied between
/// updates, so it is safe to switch scenes from inside a system or a button click.
/// </summary>
public sealed class SceneManager
{
    readonly Dictionary<string, Func<Scene>> factories = [];
    readonly List<Scene> stack = [];
    readonly Queue<Action<Engine>> pending = new();

    public Scene? Current => stack.Count > 0 ? stack[^1] : null;
    public IReadOnlyList<Scene> Stack => stack;

    public void Register(string name, Func<Scene> factory) => factories[name] = factory;

    /// <summary>Puts a fresh copy of the named scene on top (e.g. a pause menu).</summary>
    public void Push(string name) => pending.Enqueue(engine =>
    {
        var scene = factories.TryGetValue(name, out var make)
            ? make()
            : throw new KeyNotFoundException($"No scene named '{name}'. Did you call Scenes.Register(\"{name}\", ...)?");
        scene.Name = name;
        stack.Add(scene);
        scene.Enter(engine);
    });

    public void Pop() => pending.Enqueue(engine =>
    {
        if (stack.Count == 0) return;
        stack[^1].Exit(engine);
        stack.RemoveAt(stack.Count - 1);
    });

    /// <summary>Replaces every scene on the stack with a fresh copy of the named one.</summary>
    public void Switch(string name)
    {
        pending.Enqueue(ExitAll);
        Push(name);
    }

    /// <summary>Exits every scene, top first (also done when a game stops).</summary>
    internal void ExitAll(Engine engine)
    {
        foreach (var scene in Enumerable.Reverse(stack)) scene.Exit(engine);
        stack.Clear();
    }

    internal void Apply(Engine engine)
    {
        while (pending.TryDequeue(out var change)) change(engine);
    }
}
