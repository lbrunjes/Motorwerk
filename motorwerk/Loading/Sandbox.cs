using System.Collections.Immutable;
using System.Reflection;
using System.Reflection.Emit;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;

namespace Motorwerk;

/// <summary>
/// Checks a game's code before it is loaded. Every API its method bodies call, read or construct must
/// be on an allowlist: collections, LINQ, maths, text, tasks and the engine's game-facing API. Anything else
/// (files, network, processes, reflection, native code, unsafe code, loading other assemblies) is reported.
/// <para>
/// .NET can't isolate code inside one process, so this is an inspection rather than a hard boundary: it
/// stops games reaching the file system or network by ordinary C#, which is what kids' games need.
/// Hand-written IL that exploits a runtime bug could still get past it.
/// </para>
/// </summary>
public static class Sandbox
{
    /// <summary>Namespaces whose types games may use (exact match: System.Linq is allowed, System.Linq.Expressions isn't).</summary>
    static readonly HashSet<string> Namespaces =
    [
        "System.Collections", "System.Collections.Generic", "System.Collections.ObjectModel", "System.Collections.Concurrent",
        "System.Collections.Immutable", "System.Collections.Frozen", "System.Linq", "System.Numerics", "System.Text",
        "System.Text.RegularExpressions", "System.Globalization", "System.Threading", "System.Threading.Tasks", "System.Buffers", "System.Buffers.Binary",
        "Motorwerk",
    ];

    /// <summary>Single types games may use, outside the namespaces above (plus every System.*Exception).</summary>
    static readonly HashSet<string> Types =
    [
        .. new[]
        {
            "Object", "String", "Char", "Boolean", "Byte", "SByte", "Int16", "UInt16", "Int32", "UInt32", "Int64", "UInt64",
            "Int128", "UInt128", "IntPtr", "UIntPtr", "Single", "Double", "Decimal", "Half", "Void", "Math", "MathF", "Array", "Enum",
            "ValueType", "Span`1", "ReadOnlySpan`1", "Memory`1", "ReadOnlyMemory`1", "MemoryExtensions", "Nullable", "Nullable`1",
            "Random", "DateTime", "DateTimeOffset", "TimeSpan", "DateOnly", "TimeOnly", "DayOfWeek", "Guid", "Version",
            "StringComparer", "StringComparison", "StringSplitOptions", "MidpointRounding", "Convert", "BitConverter", "HashCode",
            "Range", "Index", "Lazy`1", "Type", "RuntimeTypeHandle", "RuntimeFieldHandle", "FormattableString", "Delegate",
            "MulticastDelegate", "EventArgs", "EventHandler", "EventHandler`1", "IDisposable", "IAsyncDisposable", "IComparable",
            "IComparable`1", "IEquatable`1", "IFormattable", "IFormatProvider", "ISpanFormattable", "ICloneable", "IProgress`1",
            "Progress`1", "IObservable`1", "IObserver`1", "Predicate`1", "Comparison`1", "Converter`2", "Exception", "Attribute",
            "GC", "Tuple", "ValueTuple", "ParamArrayAttribute", "Base64FormattingOptions", "StringNormalizationExtensions",
        }.Select(t => "System." + t),
        .. Enumerable.Range(1, 8).SelectMany(n => new[] { $"System.Tuple`{n}", $"System.ValueTuple`{n}" }),
        .. Enumerable.Range(0, 17).SelectMany(n => new[] { $"System.Func`{n + 1}", n == 0 ? "System.Action" : $"System.Action`{n}" }),
        "System.Diagnostics.Stopwatch", "System.Diagnostics.Debug", "System.Diagnostics.UnreachableException",
        // What the C# compiler itself calls for async, iterators, interpolated strings, array/collection initialisers.
        .. new[]
        {
            "DefaultInterpolatedStringHandler", "RuntimeHelpers", "AsyncTaskMethodBuilder", "AsyncTaskMethodBuilder`1",
            "AsyncValueTaskMethodBuilder", "AsyncValueTaskMethodBuilder`1", "AsyncVoidMethodBuilder", "AsyncIteratorMethodBuilder",
            "IAsyncStateMachine", "TaskAwaiter", "TaskAwaiter`1", "ValueTaskAwaiter", "ValueTaskAwaiter`1", "ConfiguredTaskAwaitable",
            "ConfiguredTaskAwaitable`1", "ConfiguredValueTaskAwaitable", "ConfiguredValueTaskAwaitable`1", "YieldAwaitable",
            "INotifyCompletion", "ICriticalNotifyCompletion", "FormattableStringFactory", "ITuple", "IsVolatile", "Unsafe",
        }.Select(t => "System.Runtime.CompilerServices." + t),
        .. Enumerable.Range(2, 15).Select(n => $"System.Runtime.CompilerServices.InlineArray{n}`1"),
        "System.Runtime.InteropServices.CollectionsMarshal", "System.Runtime.InteropServices.MemoryMarshal",
    ];

    /// <summary>Single harmless members of types that are otherwise off limits (mostly what compiled C# uses).</summary>
    static readonly HashSet<string> AllowedMembers =
    [
        "System.Reflection.MemberInfo::get_Name", "System.Reflection.MemberInfo::get_DeclaringType",
        "System.Environment::get_CurrentManagedThreadId", "System.Environment::get_TickCount", "System.Environment::get_TickCount64",
        "System.Environment::get_NewLine", "System.Environment::get_ProcessorCount",
    ];

    /// <summary>Allowed types, but these members reach outside the game (or around this check).</summary>
    static readonly HashSet<string> DeniedMembers =
    [
        "System.Type::InvokeMember", "System.Type::GetTypeFromProgID", "System.Type::GetTypeFromCLSID", "System.Delegate::CreateDelegate",
        "System.Delegate::DynamicInvoke", "System.Runtime.CompilerServices.RuntimeHelpers::RunClassConstructor",
        "System.Runtime.CompilerServices.RuntimeHelpers::RunModuleConstructor", "System.Runtime.CompilerServices.RuntimeHelpers::GetUninitializedObject",
        // Engine API that takes raw file paths: games use engine.Assets, engine.Settings and engine.Saves instead.
        "Motorwerk.Font::.ctor", "Motorwerk.Font::set_Name", "Motorwerk.Font::set_Data", "Motorwerk.Assets::.ctor", "Motorwerk.IRenderer::LoadTexture",
        "Motorwerk.IAudio::Load", "Motorwerk.EngineConfig::Load", "Motorwerk.EngineConfig::Save", "Motorwerk.GameSettings::Load",
        "Motorwerk.GameSettings::.ctor", "Motorwerk.SaveStore::.ctor", "Motorwerk.SaveStore::ForGame", "Motorwerk.Log::Start",
        "Motorwerk.Log::Stop", "Motorwerk.Engine::.ctor",
    ];

    /// <summary>Engine types that are for the host, not for games.</summary>
    static readonly HashSet<string> DeniedTypes =
        ["Motorwerk.SdlPlatform", "Motorwerk.GameLoader", "Motorwerk.GameCatalog", "Motorwerk.Sandbox", "Motorwerk.Authenticode", "Motorwerk.NullAudio"];

    /// <summary>Memory tricks only the compiler's own helper type may use (for collection expressions and params spans).</summary>
    static readonly HashSet<string> CompilerOnly = ["System.Runtime.CompilerServices.Unsafe", "System.Runtime.InteropServices.MemoryMarshal"];

    static readonly Dictionary<short, OperandType> Operands = typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static)
        .Select(f => (OpCode)f.GetValue(null)!).ToDictionary(o => o.Value, o => o.OperandType);

    /// <summary>
    /// What a game .dll uses that the sandbox doesn't allow, including the .dlls next to it that it
    /// references (those load into the game too). Empty means the game is sandboxed.
    /// </summary>
    public static List<string> Check(string dllPath) => Check(File.ReadAllBytes(dllPath), Path.GetDirectoryName(Path.GetFullPath(dllPath))!);

    /// <summary>Checks an assembly image (e.g. one just compiled from a .csproj) and its local references.</summary>
    public static List<string> Check(byte[] image, string directory)
    {
        var problems = new List<string>();
        var pending = new Queue<(string Label, byte[] Image)>([("", image)]);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        while (pending.TryDequeue(out var next))
        {
            using var pe = new PEReader(ImmutableArray.Create(next.Image));
            if (!pe.HasMetadata)
            {
                problems.Add($"{next.Label}not a .NET assembly");
                continue;
            }
            var md = pe.GetMetadataReader();
            problems.AddRange(CheckAssembly(pe, md).Select(p => next.Label + p));
            foreach (var reference in md.AssemblyReferences.Select(r => md.GetString(md.GetAssemblyReference(r).Name)))
            {
                var local = Path.Combine(directory, reference + ".dll");
                if (reference != typeof(IGame).Assembly.GetName().Name && File.Exists(local) && seen.Add(reference))
                    pending.Enqueue(($"{reference}.dll: ", File.ReadAllBytes(local)));
            }
        }
        return [.. problems.Distinct()];
    }

    static IEnumerable<string> CheckAssembly(PEReader pe, MetadataReader md)
    {
        var names = new TypeNames(md);
        var module = md.GetModuleDefinition().GetCustomAttributes().Select(a => names.AttributeType(md.GetCustomAttribute(a)));
        if (module.Contains("System.Security.UnverifiableCodeAttribute")) yield return "unsafe code";

        foreach (var typeHandle in md.TypeDefinitions)
        {
            var type = md.GetTypeDefinition(typeHandle);
            var compilerHelper = md.GetString(type.Name) == "<PrivateImplementationDetails>";
            foreach (var method in type.GetMethods().Select(md.GetMethodDefinition))
            {
                if ((method.Attributes & MethodAttributes.PinvokeImpl) != 0) yield return $"native code (P/Invoke {md.GetString(method.Name)})";
                if (method.RelativeVirtualAddress == 0) continue;
                var il = pe.GetMethodBody(method.RelativeVirtualAddress).GetILReader();
                while (il.RemainingBytes > 0)
                {
                    var code = (short)il.ReadByte();
                    if (code == 0xFE) code = (short)(0xFE00 | il.ReadByte());
                    if (code is unchecked((short)0xFE17) or unchecked((short)0xFE18) or 0x27 or 0x29) // cpblk, initblk, jmp, calli
                        yield return "raw memory or pointer calls";
                    var operand = Operands.TryGetValue(code, out var kind) ? kind : OperandType.InlineNone;
                    if (operand is OperandType.InlineMethod or OperandType.InlineField or OperandType.InlineType or OperandType.InlineTok)
                    {
                        if (names.Problem(MetadataTokens.EntityHandle(il.ReadInt32()), compilerHelper) is { } problem) yield return problem;
                        continue;
                    }
                    var skip = operand switch
                    {
                        OperandType.InlineNone => 0,
                        OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
                        OperandType.InlineVar => 2,
                        OperandType.InlineI8 or OperandType.InlineR => 8,
                        OperandType.InlineSwitch => 4 * il.ReadInt32(),
                        _ => 4,
                    };
                    il.Offset += skip; // (read the switch count first: it moves the reader)
                }
            }
        }
    }

    static bool TypeAllowed(string name)
    {
        if (name == TypeNames.Own) return true;
        if (name.EndsWith('*')) return false; // pointers
        var outer = name.Split('/')[0];
        var dot = outer.LastIndexOf('.');
        var ns = dot < 0 ? "" : outer[..dot];
        return !DeniedTypes.Contains(outer)
            && (Namespaces.Contains(ns) || Types.Contains(outer) || (ns == "System" && outer.EndsWith("Exception")));
    }

    /// <summary>Turns metadata handles into "Namespace.Type" names and decides whether a use is allowed.</summary>
    sealed class TypeNames(MetadataReader md) : ISignatureTypeProvider<string, object?>
    {
        public const string Own = "@own";

        public string? Problem(EntityHandle handle, bool compilerHelper)
        {
            var (type, member, typeArguments) = (Own, (string?)null, "");
            switch (handle.Kind)
            {
                case HandleKind.TypeReference:
                    type = GetTypeFromReference(md, (TypeReferenceHandle)handle, 0);
                    break;
                case HandleKind.TypeSpecification:
                    type = GetTypeFromSpecification(md, null, (TypeSpecificationHandle)handle, 0);
                    break;
                case HandleKind.MemberReference:
                    (type, member) = Member((MemberReferenceHandle)handle);
                    break;
                case HandleKind.MethodSpecification:
                    var spec = md.GetMethodSpecification((MethodSpecificationHandle)handle);
                    typeArguments = string.Join(",", spec.DecodeSignature(this, null));
                    if (spec.Method.Kind == HandleKind.MemberReference) (type, member) = Member((MemberReferenceHandle)spec.Method);
                    break;
            }

            // Generic arguments count too: new T() with T = some blocked type would otherwise slip through.
            var outer = type.Split('<')[0];
            if (member is not null && AllowedMembers.Contains($"{outer}::{member}")) type = TypeNames.Own + type[outer.Length..];
            var parts = $"{type},{typeArguments}".Split(['<', '>', ','], StringSplitOptions.RemoveEmptyEntries);
            if (parts.FirstOrDefault(p => !TypeAllowed(p)) is { } bad) return bad.EndsWith('*') ? "raw memory or pointer calls" : bad.Split('/')[0];
            if (member is not null && DeniedMembers.Contains($"{outer}::{member}")) return $"{outer}.{member}";
            return CompilerOnly.Contains(outer) && !compilerHelper ? outer : null;
        }

        (string Type, string? Member) Member(MemberReferenceHandle handle)
        {
            var reference = md.GetMemberReference(handle);
            var type = reference.Parent.Kind switch
            {
                HandleKind.TypeReference => GetTypeFromReference(md, (TypeReferenceHandle)reference.Parent, 0),
                HandleKind.TypeSpecification => GetTypeFromSpecification(md, null, (TypeSpecificationHandle)reference.Parent, 0),
                HandleKind.ModuleReference => "native code",
                _ => Own,
            };
            return (type, md.GetString(reference.Name));
        }

        public string AttributeType(CustomAttribute attribute) => attribute.Constructor.Kind == HandleKind.MemberReference
            ? Member((MemberReferenceHandle)attribute.Constructor).Type
            : Own;

        public string GetTypeFromReference(MetadataReader reader, TypeReferenceHandle handle, byte rawTypeKind)
        {
            var type = reader.GetTypeReference(handle);
            var name = reader.GetString(type.Name);
            return type.ResolutionScope.Kind == HandleKind.TypeReference
                ? $"{GetTypeFromReference(reader, (TypeReferenceHandle)type.ResolutionScope, 0)}/{name}"
                : type.Namespace.IsNil ? name : $"{reader.GetString(type.Namespace)}.{name}";
        }

        public string GetTypeFromSpecification(MetadataReader reader, object? context, TypeSpecificationHandle handle, byte rawTypeKind) =>
            reader.GetTypeSpecification(handle).DecodeSignature(this, context);

        public string GetGenericInstantiation(string genericType, ImmutableArray<string> typeArguments) =>
            $"{genericType}<{string.Join(",", typeArguments)}>";
        public string GetPrimitiveType(PrimitiveTypeCode typeCode) => "System." + typeCode;
        public string GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle handle, byte rawTypeKind) => Own;
        public string GetSZArrayType(string elementType) => elementType;
        public string GetArrayType(string elementType, ArrayShape shape) => elementType;
        public string GetByReferenceType(string elementType) => elementType;
        public string GetPointerType(string elementType) => elementType + "*";
        public string GetFunctionPointerType(MethodSignature<string> signature) => "function*";
        public string GetGenericMethodParameter(object? context, int index) => Own;
        public string GetGenericTypeParameter(object? context, int index) => Own;
        public string GetModifiedType(string modifier, string unmodifiedType, bool isRequired) => unmodifiedType;
        public string GetPinnedType(string elementType) => elementType;
    }
}
