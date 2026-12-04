using System.Reflection;
using System.Runtime.InteropServices;

namespace Motorwerk;

public enum LogLevel { Info, Warn, Error }

/// <summary>
/// The engine's log: logs/motorwerk.log next to the engine, with the run before kept as
/// logs/motorwerk.previous.log. Everything is echoed to the console too (warnings and errors to stderr).
/// Games log through <c>engine.Log</c>, which tags lines with the game's name.
/// </summary>
public static class Log
{
    static readonly Lock gate = new();
    static StreamWriter? file;

    /// <summary>The file being written, or null before <see cref="Start"/> (lines then only go to the console).</summary>
    public static string? Path { get; private set; }

    /// <summary>The engine version, from Motorwerk.Engine's &lt;Version&gt;.</summary>
    public static string EngineVersion { get; } = VersionOf(typeof(Log).Assembly);

    /// <summary>Starts a new log in the folder, keeping the last run's log as motorwerk.previous.log.</summary>
    public static void Start(string folder)
    {
        Directory.CreateDirectory(folder);
        var current = System.IO.Path.Combine(folder, "motorwerk.log");
        lock (gate)
        {
            file?.Dispose();
            if (File.Exists(current)) File.Move(current, System.IO.Path.Combine(folder, "motorwerk.previous.log"), overwrite: true);
            file = new StreamWriter(current) { AutoFlush = true };
            Path = current;
        }

        Info($"Motorwerk {EngineVersion} started {DateTime.Now:yyyy-MM-dd HH:mm:ss zzz}");
        Info($"OS: {RuntimeInformation.OSDescription} ({RuntimeInformation.OSArchitecture}), process {RuntimeInformation.ProcessArchitecture}");
        Info($"Runtime: {RuntimeInformation.FrameworkDescription}, {Environment.ProcessorCount} CPUs, "
            + $"{GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / (1024 * 1024)} MB memory available");
        Info($"Engine folder: {AppContext.BaseDirectory}");
        Info($"Command line: {string.Join(' ', Environment.GetCommandLineArgs().Skip(1))}");
    }

    public static void Info(string message, string source = "engine") => Write(LogLevel.Info, source, message);
    public static void Warn(string message, string source = "engine") => Write(LogLevel.Warn, source, message);
    public static void Error(string message, Exception? error = null, string source = "engine") =>
        Write(LogLevel.Error, source, error is null ? message : $"{message}\n{error}");

    public static void Write(LogLevel level, string source, string message)
    {
        var line = $"{DateTime.Now:HH:mm:ss.fff} {level.ToString().ToUpperInvariant(),-5} [{source}] {message}";
        lock (gate)
        {
            file?.WriteLine(line);
            (level == LogLevel.Info ? Console.Out : Console.Error).WriteLine(line);
        }
    }

    /// <summary>Closes the file; later lines only go to the console.</summary>
    public static void Stop()
    {
        lock (gate)
        {
            file?.Dispose();
            file = null;
        }
    }

    /// <summary>An assembly's informational version (without the +commit suffix), else its version number.</summary>
    internal static string VersionOf(Assembly assembly) =>
        assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0]
        ?? assembly.GetName().Version?.ToString()
        ?? "?";
}

/// <summary>A log tagged with a source name: <c>engine.Log.Info("level 2 started")</c>.</summary>
public sealed record Logger(string Source)
{
    public void Info(string message) => Log.Info(message, Source);
    public void Warn(string message) => Log.Warn(message, Source);
    public void Error(string message, Exception? error = null) => Log.Error(message, error, Source);
}
