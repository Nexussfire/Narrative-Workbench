using System.Collections.ObjectModel;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Skyrim;

namespace NarrativeWorkbench.Bethesda.Skyrim;

internal enum SkyrimConditionParameterStorageKind
{
    Unused,
    Scalar,
    Enumeration,
    FormLink,
    FormLinkOrIndex,
    Unknown,
}

internal enum SkyrimConditionVerificationLevel
{
    Unknown,
    Structural,
    Explanation,
    Authoring,
}

internal sealed record SkyrimConditionVerificationAssessment(
    string FunctionName,
    SkyrimConditionVerificationLevel Level,
    IReadOnlyList<SkyrimConditionStructuralDescriptor> StructuralVariants,
    string EvidenceSource);

internal sealed record SkyrimConditionParameterShape(
    int Slot,
    SkyrimConditionParameterStorageKind StorageKind,
    string? ValueKind,
    bool IsUnused);

internal sealed record SkyrimConditionStructuralDescriptor(
    Condition.Function Function,
    string FunctionName,
    string DataKind,
    IReadOnlyList<SkyrimConditionParameterShape> Parameters);

/// <summary>
/// Describes the structural CTDA surface exposed by the pinned Mutagen Skyrim
/// adapter. Structural recognition does not imply that a function is safe to
/// author or explain semantically.
/// </summary>
internal sealed class SkyrimConditionStructuralCatalog
{
    public const string EvidenceSource =
        "bethesda.skyrim.ctda-structure/0.54.2";

    public static SkyrimConditionStructuralCatalog Default { get; } =
        Create(typeof(ConditionData).Assembly);

    private readonly IReadOnlyDictionary<string,
        IReadOnlyList<SkyrimConditionStructuralDescriptor>> _byFunction;
    private readonly IReadOnlyDictionary<Type,
        SkyrimConditionStructuralDescriptor> _byDataType;

    private SkyrimConditionStructuralCatalog(
        IEnumerable<(Type DataType,
            SkyrimConditionStructuralDescriptor Descriptor)> entries)
    {
        var materialized = entries
            .OrderBy(entry => entry.Descriptor.FunctionName,
                StringComparer.Ordinal)
            .ThenBy(entry => entry.DataType.FullName, StringComparer.Ordinal)
            .ToArray();
        Descriptors = Array.AsReadOnly(materialized
            .Select(entry => entry.Descriptor)
            .ToArray());
        _byFunction = new ReadOnlyDictionary<string,
            IReadOnlyList<SkyrimConditionStructuralDescriptor>>(materialized
                .GroupBy(entry => entry.Descriptor.FunctionName,
                    StringComparer.Ordinal)
                .ToDictionary(
                    group => group.Key,
                    group => (IReadOnlyList<SkyrimConditionStructuralDescriptor>)
                        Array.AsReadOnly(group
                            .Select(entry => entry.Descriptor)
                            .ToArray()),
                    StringComparer.Ordinal));
        _byDataType = new ReadOnlyDictionary<Type,
            SkyrimConditionStructuralDescriptor>(materialized.ToDictionary(
                entry => entry.DataType,
                entry => entry.Descriptor));
    }

    public IReadOnlyList<SkyrimConditionStructuralDescriptor> Descriptors
        { get; }

    public SkyrimConditionStructuralDescriptor? FindByFunction(
        string functionName) => string.IsNullOrWhiteSpace(functionName)
            ? null
            : _byFunction.GetValueOrDefault(functionName)?.FirstOrDefault();

    public IReadOnlyList<SkyrimConditionStructuralDescriptor>
        FindAllByFunction(string functionName) =>
        string.IsNullOrWhiteSpace(functionName)
            ? []
            : _byFunction.GetValueOrDefault(functionName) ?? [];

    public SkyrimConditionStructuralDescriptor? FindByData(
        IConditionDataGetter data)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (data is UnknownConditionData)
        {
            return null;
        }
        return _byDataType.GetValueOrDefault(data.GetType())
            ?? FindByFunction(data.Function.ToString());
    }

    private static SkyrimConditionStructuralCatalog Create(
        System.Reflection.Assembly assembly)
    {
        var entries = new List<(Type,
            SkyrimConditionStructuralDescriptor)>();
        foreach (var type in assembly.GetTypes()
                     .Where(type => !type.IsAbstract
                         && typeof(ConditionData).IsAssignableFrom(type)
                         && type != typeof(UnknownConditionData)
                         && type.GetConstructor(Type.EmptyTypes) is not null))
        {
            if (System.Activator.CreateInstance(type)
                is not IConditionDataGetter data)
            {
                continue;
            }

            Condition.Function function;
            try
            {
                function = data.Function;
            }
            catch (NotImplementedException)
            {
                continue;
            }

            var parameters = data is IConditionParametersGetter values
                ? new[]
                {
                    Shape(1, values.Parameter1Type,
                        StringParameterKind(type, 1)),
                    Shape(2, values.Parameter2Type,
                        StringParameterKind(type, 2)),
                }
                : new[]
                {
                    Shape(1, null, null),
                    Shape(2, null, null),
                };
            entries.Add((type, new SkyrimConditionStructuralDescriptor(
                function,
                function.ToString(),
                DataKind(type),
                Array.AsReadOnly(parameters))));
        }

        return new SkyrimConditionStructuralCatalog(entries);
    }

    private static SkyrimConditionParameterShape Shape(
        int slot,
        Type? type,
        string? stringValueKind)
    {
        if (type is null && stringValueKind is not null)
        {
            return new SkyrimConditionParameterShape(
                slot,
                SkyrimConditionParameterStorageKind.Scalar,
                stringValueKind,
                false);
        }
        if (type is null)
        {
            return new SkyrimConditionParameterShape(
                slot,
                SkyrimConditionParameterStorageKind.Unused,
                null,
                true);
        }

        var storage = Storage(type);
        return new SkyrimConditionParameterShape(
            slot,
            storage,
            ValueKind(type),
            false);
    }

    private static string? StringParameterKind(Type dataType, int slot)
    {
        foreach (var property in dataType.GetProperties()
                     .Where(property => property.DeclaringType == dataType
                         && property.PropertyType == typeof(string)
                         && property.CanWrite
                         && !property.Name.Contains("Unused",
                             StringComparison.Ordinal)))
        {
            if (System.Activator.CreateInstance(dataType) is not object instance
                || instance is not IConditionParametersGetter parameters)
            {
                continue;
            }

            var marker = $"__parameter_{slot}_{property.Name}__";
            property.SetValue(instance, marker);
            var value = slot == 1
                ? parameters.StringParameter1
                : parameters.StringParameter2;
            if (value == marker)
            {
                return property.Name;
            }
        }
        return null;
    }

    private static SkyrimConditionParameterStorageKind Storage(Type type)
    {
        var candidates = type.IsInterface
            ? type.GetInterfaces().Append(type)
            : type.GetInterfaces();
        foreach (var candidate in candidates)
        {
            if (!candidate.IsGenericType)
            {
                continue;
            }

            var definition = candidate.GetGenericTypeDefinition();
            if (definition == typeof(IFormLinkOrIndexGetter<>)
                || definition == typeof(IFormLinkOrIndex<>))
            {
                return SkyrimConditionParameterStorageKind.FormLinkOrIndex;
            }
            if (definition == typeof(IFormLinkGetter<>)
                || definition == typeof(IFormLinkNullableGetter<>)
                || definition == typeof(IFormLink<>)
                || definition == typeof(IFormLinkNullable<>))
            {
                return SkyrimConditionParameterStorageKind.FormLink;
            }
        }

        if (type.IsEnum)
        {
            return SkyrimConditionParameterStorageKind.Enumeration;
        }
        if (type.IsPrimitive || type == typeof(string)
            || type == typeof(decimal))
        {
            return SkyrimConditionParameterStorageKind.Scalar;
        }
        return SkyrimConditionParameterStorageKind.Unknown;
    }

    private static string ValueKind(Type type)
    {
        if (type.IsGenericType)
        {
            var argument = type.GetGenericArguments().FirstOrDefault();
            if (argument is not null)
            {
                return CleanTypeName(argument);
            }
        }
        return CleanTypeName(type);
    }

    private static string CleanTypeName(Type type)
    {
        var name = type.Name;
        if (name.StartsWith('I'))
        {
            name = name[1..];
        }
        foreach (var suffix in new[] { "Getter", "Setter", "Record" })
        {
            if (name.EndsWith(suffix, StringComparison.Ordinal))
            {
                name = name[..^suffix.Length];
                break;
            }
        }
        var generic = name.IndexOf('`');
        return generic < 0 ? name : name[..generic];
    }

    private static string DataKind(Type type)
    {
        var name = type.Name;
        const string suffix = "ConditionData";
        return name.EndsWith(suffix, StringComparison.Ordinal)
            ? name[..^suffix.Length]
            : name;
    }
}

internal static class SkyrimConditionVerificationCatalog
{
    public static SkyrimConditionVerificationAssessment Assess(
        string functionName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(functionName);
        var structural = SkyrimConditionStructuralCatalog.Default
            .FindAllByFunction(functionName);
        var level = SkyrimConditionLibrary.Default.FindByFunction(functionName)
                is not null
            ? SkyrimConditionVerificationLevel.Authoring
            : SkyrimNarrativeDictionary.TryGet(functionName, out _)
                ? SkyrimConditionVerificationLevel.Explanation
                : structural.Count > 0
                    ? SkyrimConditionVerificationLevel.Structural
                    : SkyrimConditionVerificationLevel.Unknown;
        return new SkyrimConditionVerificationAssessment(
            functionName,
            level,
            structural,
            structural.Count > 0
                ? SkyrimConditionStructuralCatalog.EvidenceSource
                : "Unavailable");
    }
}
