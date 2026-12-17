namespace NarrativeWorkbench.Bethesda.Skyrim;

internal static class SkyrimConditionParameterAccess
{
    public static bool TryRead(
        Func<object?> accessor,
        out object? value,
        out string? diagnostic)
    {
        ArgumentNullException.ThrowIfNull(accessor);
        try
        {
            value = accessor();
            diagnostic = null;
            return true;
        }
        catch (NotImplementedException exception)
        {
            value = null;
            diagnostic = $"{exception.GetType().Name}: {exception.Message}";
            return false;
        }
    }
}
