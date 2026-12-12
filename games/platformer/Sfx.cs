using Motorwerk;

namespace Platformer;

/// <summary>
/// The game's sound effects: synthesized clips baked into assets/sfx/ by tools/SfxBaker (see its Program.cs).
/// Each player slot has its own pitch, so jumps and footsteps are tellable apart. The engine plays clips but
/// can't loop or stop them, so the looping sounds (elevator screech, crate scrape) are short clips started
/// again while they should keep going. M mutes, remembered in the settings.
/// </summary>
public sealed class Sfx(Engine engine)
{
    /// <summary>How many clips of a kind there are (variants), matching what the baker writes.</summary>
    public const int JumpVariants = 3, LandLevels = 3, GrowSteps = 25, RenameVariants = 6;

    readonly Dictionary<string, Sound> sounds = [];
    readonly Dictionary<(string Kind, int Key), double> loops = [];
    readonly Random random = new();

    public bool Muted { get; private set; } = engine.Settings.Get("muted", false);

    public void ToggleMute()
    {
        Muted = !Muted;
        engine.Settings.Set("muted", Muted);
        engine.Settings.Save();
    }

    void Play(string name, float volume = 1)
    {
        if (Muted)
        {
            return;
        }
        if (!sounds.TryGetValue(name, out var sound))
        {
            sound = sounds[name] = engine.Assets.Sound($"sfx/{name}.wav");
        }
        engine.Audio.Play(sound, volume);
    }

    static int Slot(int slot) => slot % Level.MaxPlayers;

    /// <summary>Weights for the three jumps: "woo" most often, then "woo-woo", then the long "woooooo".</summary>
    static readonly int[] JumpWeights = [5, 3, 2];

    public void Jump(int slot)
    {
        var k = random.Next(JumpWeights.Sum());
        var variant = 0;
        while (k >= JumpWeights[variant])
        {
            k -= JumpWeights[variant];
            variant++;
        }
        Play($"jump-{Slot(slot)}-{variant}");
    }

    /// <summary>Footsteps alternate pit (higher) and pat (lower).</summary>
    public void Step(int slot, bool pat) => Play($"step-{Slot(slot)}-{(pat ? "pat" : "pit")}", 0.9f + (float)random.NextDouble() * 0.2f);

    /// <summary>Harder landings (fall speed in px/s) are louder and deeper.</summary>
    public void Land(int slot, float fallSpeed) =>
        Play($"land-{Slot(slot)}-{Level3(Math.Clamp((fallSpeed - 200) / 700, 0, 1))}");

    public void CrateLand(float fallSpeed) => Play($"crate-{Level3(Math.Clamp((fallSpeed - 250) / 650, 0, 1))}");

    static int Level3(float hardness) => Math.Min(LandLevels - 1, (int)(hardness * LandLevels));

    public void Checkpoint(int slot) => Play($"checkpoint-{Slot(slot)}");

    public void Lever(bool on) => Play(on ? "lever-on" : "lever-off");

    public void Goal(int slot) => Play($"goal-{Slot(slot)}");

    public void LevelComplete() => Play("level-complete");

    /// <summary>A grunt and a whoosh from the thrower, and the thrown player going "woooooo".</summary>
    public void Throw(int slot, int thrownSlot)
    {
        Play($"throw-{Slot(slot)}");
        Play($"jump-{Slot(thrownSlot)}-2");
    }

    public void Swing() => Play("swing");

    /// <summary>A blip every 10% of growth, two octaves higher at 3x than at 1x.</summary>
    public void GrowTick(float size) => Play($"grow-{Math.Clamp((int)MathF.Round((size - 1) * 12), 0, GrowSteps - 1)}");

    public void Rename() => Play($"rename-{random.Next(RenameVariants)}");

    /// <summary>
    /// Keeps looping sounds going: call every frame with the keys that should be sounding and their direction
    /// (for elevators -1 is up or right, 1 is down or left). Each is started again every <paramref name="every"/> seconds.
    /// </summary>
    public void Loop(string kind, IReadOnlyDictionary<int, int> active, double now, double every)
    {
        foreach (var key in loops.Keys.Where(k => k.Kind == kind && !active.ContainsKey(k.Key)).ToList())
        {
            loops.Remove(key);
        }
        foreach (var (key, dir) in active)
        {
            if (loops.TryGetValue((kind, key), out var next) && now < next)
            {
                continue;
            }
            loops[(kind, key)] = now + every;
            Play(kind == "scree" ? (dir < 0 ? "scree-up" : "scree-down") : kind);
        }
    }

    /// <summary>Stops starting looping sounds (menu open, level over); what is playing fades by itself.</summary>
    public void Silence() => loops.Clear();
}
