namespace Motorwerk;

/// <summary>A loaded sound effect. Load with <c>engine.Assets.Sound("coin.wav")</c>.</summary>
public sealed record Sound(int Id, string Name);

/// <summary>Plays sound effects. Any number can play at once; they are mixed together.</summary>
public interface IAudio
{
    /// <summary>Master volume for everything, 0 (silent) to 1.</summary>
    float Volume { get; set; }

    /// <summary>Makes a sound from a .wav file's bytes. Name is for error messages.</summary>
    Sound Load(byte[] data, string name);

    /// <summary>Starts a sound. Volume is 0 to 1 (higher values get louder but may distort).</summary>
    void Play(Sound sound, float volume = 1);
}

/// <summary>Audio that makes no noise: used in tests and when no sound device is available.</summary>
public sealed class NullAudio : IAudio
{
    int next;

    public float Volume { get; set; } = 1;
    public List<Sound> Played { get; } = [];

    public Sound Load(byte[] data, string name) => new(next++, name);

    public void Play(Sound sound, float volume = 1) => Played.Add(sound);
}
