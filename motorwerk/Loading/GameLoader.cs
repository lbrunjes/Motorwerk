using System.Reflection;
using System.Runtime.Loader;
using System.Text;
using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Emit;
using Microsoft.CodeAnalysis.Text;

namespace Motorwerk;

/// <summary>A game ready to run, and the folder it came from (its assets/ live there).</summary>
public sealed record LoadedGame(IGame Game, string Directory);

public sealed class GameLoadException(string message) : Exception(message);

/// <summary>Loads a game from a built .dll or by compiling a .csproj's sources with Roslyn.</summary>
public static class GameLoader
{
    static readonly string[] ImplicitUsings =
        ["System", "System.Collections.Generic", "System.IO", "System.Linq", "System.Net.Http", "System.Threading", "System.Threading.Tasks"];

    public static LoadedGame Load(string path)
    {
        var full = Path.GetFullPath(path);
        if (!File.Exists(full)) throw new GameLoadException($"Game not found: {full}");
        var context = new GameLoadContext(Path.GetDirectoryName(full)!);
        var assembly = Path.GetExtension(full).ToLowerInvariant() switch
        {
            ".dll" => context.LoadFromAssemblyPath(full),
            ".csproj" => context.Load(Compile(full)),
            var ext => throw new GameLoadException($"Can't load a '{ext}' file. Point at a .dll or .csproj."),
        };

        var type = assembly.GetExportedTypes().FirstOrDefault(t =>
            typeof(IGame).IsAssignableFrom(t) && !t.IsAbstract && t.GetConstructor(Type.EmptyTypes) is not null)
            ?? throw new GameLoadException($"{Path.GetFileName(full)} has no public class implementing IGame with an empty constructor.");
        return new((IGame)Activator.CreateInstance(type)!, Path.GetDirectoryName(full)!);
    }

    /// <summary>Compiles every .cs file under the project folder (skipping bin/ and obj/) into an in-memory assembly.</summary>
    internal static (byte[] Pe, byte[] Pdb) Compile(string csprojPath, bool inMemoryReferences = false)
    {
        var dir = Path.GetDirectoryName(csprojPath)!;
        var project = XDocument.Load(csprojPath);
        var name = project.Descendants("AssemblyName").LastOrDefault()?.Value ?? Path.GetFileNameWithoutExtension(csprojPath);
        var implicitUsings = project.Descendants("ImplicitUsings").LastOrDefault()?.Value is "enable" or "true";
        var nullable = project.Descendants("Nullable").LastOrDefault()?.Value is "enable" ? NullableContextOptions.Enable : NullableContextOptions.Disable;
        var usings = (implicitUsings ? ImplicitUsings : [])
            .Concat(project.Descendants("Using").Select(u => u.Attribute("Include")?.Value).OfType<string>());

        var parse = new CSharpParseOptions(LanguageVersion.Latest);
        var skip = new[] { "bin", "obj" }.Select(d => Path.Combine(dir, d) + Path.DirectorySeparatorChar).ToArray();
        var trees = Directory.EnumerateFiles(dir, "*.cs", SearchOption.AllDirectories)
            .Where(f => !skip.Any(f.StartsWith))
            .Select(f => CSharpSyntaxTree.ParseText(SourceText.From(File.ReadAllText(f), Encoding.UTF8), parse, f))
            .Append(CSharpSyntaxTree.ParseText(SourceText.From(string.Join("\n", usings.Select(u => $"global using global::{u};")), Encoding.UTF8), parse, "GlobalUsings.g.cs"));

        var compilation = CSharpCompilation.Create(name, trees, References(inMemoryReferences),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: nullable, allowUnsafe: true));
        using var pe = new MemoryStream();
        using var pdb = new MemoryStream();
        var result = compilation.Emit(pe, pdb, options: new EmitOptions(debugInformationFormat: DebugInformationFormat.PortablePdb));
        if (!result.Success)
        {
            throw new GameLoadException("The game didn't compile:\n" + string.Join("\n",
                result.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.ToString())));
        }

        return (pe.ToArray(), pdb.ToArray());
    }

    /// <summary>
    /// Everything the engine itself can see: the .NET runtime, the engine and its dependencies.
    /// Normally these are files on disk. In a single-file build they live inside the executable,
    /// so every runtime assembly is loaded and its metadata is read straight from memory.
    /// </summary>
    static IEnumerable<MetadataReference> References(bool inMemory)
    {
#pragma warning disable IL3000 // Location is empty in single-file builds; that case is detected and handled below.
        var engineFile = typeof(IGame).Assembly.Location;
#pragma warning restore IL3000
        var files = ((AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") as string) ?? "")
            .Split(Path.PathSeparator).Append(engineFile).Where(File.Exists).Distinct().ToList();
        if (!inMemory && engineFile.Length > 0 && files.Count > 0)
            return files.Select(p => MetadataReference.CreateFromFile(p));

        // No file list (or DependencyContext) in a single-file app, but assemblies still load by name.
        // Following references from the engine and netstandard (which forwards to most of the BCL) finds them all.
        var pending = new Queue<AssemblyName>([typeof(IGame).Assembly.GetName(), new("netstandard"), new("Microsoft.CSharp")]);
        var seen = new HashSet<string>();
        while (pending.TryDequeue(out var name))
        {
            if (name.Name is null || !seen.Add(name.Name)) continue;
            try
            {
                foreach (var reference in AssemblyLoadContext.Default.LoadFromAssemblyName(name).GetReferencedAssemblies())
                    pending.Enqueue(reference);
            }
            catch (Exception e) when (e is FileNotFoundException or FileLoadException or BadImageFormatException) { }
        }
        return [.. AssemblyLoadContext.Default.Assemblies
            .Where(a => !a.IsDynamic)
            .DistinctBy(a => a.GetName().Name)
            .Select(FromMemory)
            .OfType<MetadataReference>()];
    }

    static unsafe MetadataReference? FromMemory(Assembly assembly) =>
        System.Reflection.Metadata.AssemblyExtensions.TryGetRawMetadata(assembly, out var blob, out var length)
            ? AssemblyMetadata.Create(ModuleMetadata.CreateFromMetadata((nint)blob, length)).GetReference()
            : null;

    /// <summary>
    /// Isolates game assemblies but shares the engine (and anything the host already loaded),
    /// so the game's IGame is the same type the engine knows about.
    /// </summary>
    sealed class GameLoadContext(string directory) : AssemblyLoadContext("game")
    {
        public Assembly Load((byte[] Pe, byte[] Pdb) image) => LoadFromStream(new MemoryStream(image.Pe), new MemoryStream(image.Pdb));

        protected override Assembly? Load(AssemblyName name)
        {
            if (Default.Assemblies.Any(a => a.GetName().Name == name.Name)) return null;
            var local = Path.Combine(directory, name.Name + ".dll");
            return File.Exists(local) && name.Name != typeof(IGame).Assembly.GetName().Name ? LoadFromAssemblyPath(local) : null;
        }
    }
}
