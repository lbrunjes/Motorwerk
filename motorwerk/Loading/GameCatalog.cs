using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace Motorwerk;

/// <summary>
/// A game found on disk, described by its assembly's own attributes, which the SDK fills from the
/// game's .csproj: &lt;AssemblyTitle&gt;, &lt;Version&gt;, &lt;Authors&gt; (or &lt;Company&gt;) and &lt;Description&gt;.
/// Also what the <see cref="Sandbox"/> check found (empty = sandboxed) and its <see cref="Authenticode"/> signature.
/// </summary>
/// <see cref="Version"/> is the game's own version (&lt;Version&gt;); <see cref="DllVersion"/> is the dll's assembly version.
/// <see cref="Icon"/> is the game's assets/icon.png (from its zip, else its assets folder), or null if it has none.
public sealed record GameInfo(string Path, string Title, string Version, string Author, string Description,
    IReadOnlyList<string> SandboxProblems, SignatureInfo Signature, string DllVersion = "", byte[]? Icon = null)
{
    public bool Sandboxed => SandboxProblems.Count == 0;
}

/// <summary>Finds loadable games without loading them, so a menu can list them safely.</summary>
public static class GameCatalog
{
    /// <summary>
    /// Every .dll in the folders (and one level of subfolders, e.g. games/space/space.dll) that has a
    /// public class implementing IGame. Files that aren't .NET assemblies are skipped.
    /// </summary>
    public static List<GameInfo> Discover(params IEnumerable<string> folders) =>
        [.. folders.Where(Directory.Exists)
            .SelectMany(f => Directory.EnumerateFiles(f, "*.dll").Concat(Directory.EnumerateDirectories(f).SelectMany(d => Directory.EnumerateFiles(d, "*.dll"))))
            .Select(System.IO.Path.GetFullPath)
            .Distinct()
            .Select(Describe)
            .OfType<GameInfo>()
            .OrderBy(g => g.Title, StringComparer.OrdinalIgnoreCase)];

    /// <summary>Reads a game's details from its metadata, or null if it isn't a game.</summary>
    public static GameInfo? Describe(string path)
    {
        try
        {
            var image = File.ReadAllBytes(path);
            using var pe = new PEReader(System.Collections.Immutable.ImmutableArray.Create(image));
            if (!pe.HasMetadata) return null;
            var md = pe.GetMetadataReader();
            if (!md.IsAssembly || !HasGame(md)) return null;

            var name = md.GetString(md.GetAssemblyDefinition().Name);
            var attributes = new Dictionary<string, string>();
            foreach (var handle in md.GetAssemblyDefinition().GetCustomAttributes())
            {
                var attribute = md.GetCustomAttribute(handle);
                if (attribute.Constructor.Kind != HandleKind.MemberReference) continue;
                var parent = md.GetMemberReference((MemberReferenceHandle)attribute.Constructor).Parent;
                if (parent.Kind != HandleKind.TypeReference) continue;
                // The attributes we want all take one string: prolog 0x0001, then the string.
                var blob = md.GetBlobReader(attribute.Value);
                if (blob.Length < 3 || blob.ReadUInt16() != 1) continue;
                try { attributes.TryAdd(md.GetString(md.GetTypeReference((TypeReferenceHandle)parent).Name), blob.ReadSerializedString() ?? ""); }
                catch (BadImageFormatException) { } // not a string argument
            }

            // The SDK defaults title, product and company to the assembly name: treat that as "not set".
            string? Get(string attribute) => attributes.GetValueOrDefault(attribute) is { Length: > 0 } v && v != name ? v : null;
            return new GameInfo(
                path,
                Get("AssemblyTitleAttribute") ?? Get("AssemblyProductAttribute") ?? System.IO.Path.GetFileNameWithoutExtension(path),
                Get("AssemblyInformationalVersionAttribute")?.Split('+')[0] ?? md.GetAssemblyDefinition().Version.ToString(),
                Get("AssemblyCompanyAttribute") ?? "",
                Get("AssemblyDescriptionAttribute") ?? "",
                Sandbox.Check(image, System.IO.Path.GetDirectoryName(path)!),
                Authenticode.Verify(image),
                md.GetAssemblyDefinition().Version.ToString(),
                IconOf(path));
        }
        catch (Exception e) when (e is BadImageFormatException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>assets/icon.png from the game's zip (game.dll → game.zip), else from the assets folder beside it.</summary>
    static byte[]? IconOf(string path)
    {
        var zipPath = System.IO.Path.ChangeExtension(path, ".zip");
        if (File.Exists(zipPath))
        {
            try
            {
                using var zip = System.IO.Compression.ZipFile.OpenRead(zipPath);
                if (zip.GetEntry("assets/icon.png") is { } entry)
                {
                    using var stream = entry.Open();
                    using var copy = new MemoryStream();
                    stream.CopyTo(copy);
                    return copy.ToArray();
                }
            }
            catch (InvalidDataException e)
            {
                Log.Warn($"Can't read {zipPath}: {e.Message}");
            }
        }
        var loose = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(path)!, "assets", "icon.png");
        return File.Exists(loose) ? File.ReadAllBytes(loose) : null;
    }

    /// <summary>True if a public, non-abstract class implements Motorwerk.IGame directly.</summary>
    static bool HasGame(MetadataReader md) => md.TypeDefinitions.Select(md.GetTypeDefinition).Any(type =>
        (type.Attributes & System.Reflection.TypeAttributes.Public) != 0
        && (type.Attributes & System.Reflection.TypeAttributes.Abstract) == 0
        && type.GetInterfaceImplementations().Select(i => md.GetInterfaceImplementation(i).Interface).Any(i =>
            i.Kind == HandleKind.TypeReference
            && md.GetTypeReference((TypeReferenceHandle)i) is var r
            && md.GetString(r.Namespace) == "Motorwerk" && md.GetString(r.Name) == nameof(IGame)));
}
