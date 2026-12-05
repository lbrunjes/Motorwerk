using Motorwerk;

namespace Slash;

/// <summary>The game's sound effects. Each is assets/sounds/&lt;name in lower case&gt;.wav, made by tools/make-sounds.py.</summary>
enum Sfx
{
    Shoot, Slash, Jump, DoubleJump, Hurt, Die, Door, Pickup, TeleportIn, TeleportOut, Clear, Wipeout,
    Hit, Kill, Turret, Fire,
    Crate, Smash, Explode,
    Click,
}

static class Sounds
{
    /// <summary>Plays a sound effect (the engine loads each file once and keeps it).</summary>
    public static void Play(Engine engine, Sfx sound, float volume = 1) =>
        engine.Audio.Play(engine.Assets.Sound($"sounds/{sound.ToString().ToLowerInvariant()}.wav"), volume);
}
