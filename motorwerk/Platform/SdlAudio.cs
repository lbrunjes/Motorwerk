using System.Runtime.InteropServices;
using SDL3;

namespace Motorwerk;

/// <summary>
/// IAudio on SDL3's own audio: WAV files, each play gets its own stream bound to the
/// default device, and SDL mixes them. Finished streams are cleaned up every frame.
/// </summary>
sealed class SdlAudio(uint device, SDL.AudioSpec deviceSpec) : IAudio, IDisposable
{
    readonly List<(SDL.AudioSpec Spec, byte[] Data)> clips = [];
    readonly List<nint> playing = [];

    public float Volume { get; set; } = 1;

    /// <summary>Opens the default playback device, or returns silent audio if there isn't one.</summary>
    public static IAudio Open()
    {
        if (!SDL.InitSubSystem(SDL.InitFlags.Audio))
        {
            Log.Warn($"No audio, the game will be silent: {SDL.GetError()}");
            return new NullAudio();
        }
        var device = SDL.OpenAudioDevice(SDL.AudioDeviceDefaultPlayback, IntPtr.Zero);
        if (device == 0 || !SDL.GetAudioDeviceFormat(device, out var spec, out _))
        {
            Log.Warn($"No audio device, the game will be silent: {SDL.GetError()}");
            return new NullAudio();
        }
        Log.Info($"Audio: {SDL.GetCurrentAudioDriver()} driver, {spec.Freq} Hz, {spec.Channels} channels");
        return new SdlAudio(device, spec);
    }

    public unsafe Sound Load(byte[] wav, string name)
    {
        bool loaded;
        SDL.AudioSpec spec;
        nint buffer;
        uint length;
        fixed (byte* bytes = wav) loaded = SDL.LoadWAVIO(SDL.IOFromConstMem((nint)bytes, (nuint)wav.Length), true, out spec, out buffer, out length);
        if (!loaded) throw new IOException($"Couldn't load sound {name} (only .wav is supported): {SDL.GetError()}");
        var data = new byte[length];
        Marshal.Copy(buffer, data, 0, (int)length);
        SDL.Free(buffer);
        clips.Add((spec, data));
        return new(clips.Count - 1, name);
    }

    public void Play(Sound sound, float volume = 1)
    {
        var (spec, data) = clips[sound.Id];
        var stream = SDL.CreateAudioStream(in spec, in deviceSpec);
        if (stream == 0) return;
        SDL.SetAudioStreamGain(stream, Math.Max(0, volume * Volume));
        SDL.PutAudioStreamData(stream, data, data.Length);
        SDL.FlushAudioStream(stream);
        SDL.BindAudioStream(device, stream);
        playing.Add(stream);
    }

    /// <summary>Frees streams that have finished playing.</summary>
    public void Update() => playing.RemoveAll(stream =>
    {
        if (SDL.GetAudioStreamQueued(stream) > 0 || SDL.GetAudioStreamAvailable(stream) > 0) return false;
        SDL.DestroyAudioStream(stream);
        return true;
    });

    public void Dispose()
    {
        foreach (var stream in playing) SDL.DestroyAudioStream(stream);
        playing.Clear();
        SDL.CloseAudioDevice(device);
    }
}
