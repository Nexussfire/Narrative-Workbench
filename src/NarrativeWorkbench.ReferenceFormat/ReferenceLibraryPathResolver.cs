namespace NarrativeWorkbench.ReferenceFormat;

public interface IReferenceLibraryPathResolver
{
    string ResolvePath();
}

public sealed class ReferenceLibraryPathResolver
    : IReferenceLibraryPathResolver
{
    private readonly string? _overridePath;
    private readonly Func<string> _applicationDirectoryProvider;

    public ReferenceLibraryPathResolver(
        string? overridePath = null,
        Func<string>? applicationDirectoryProvider = null)
    {
        _overridePath = overridePath;
        _applicationDirectoryProvider = applicationDirectoryProvider
            ?? (() => AppContext.BaseDirectory);
    }

    public string ResolvePath()
    {
        var path = string.IsNullOrWhiteSpace(_overridePath)
            ? Path.Combine(_applicationDirectoryProvider(), "reflib")
            : _overridePath;
        return Path.GetFullPath(path);
    }
}
