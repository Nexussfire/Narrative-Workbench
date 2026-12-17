using Mutagen.Bethesda.Plugins;
using NarrativeWorkbench.ReferenceFormat;

namespace NarrativeWorkbench.Bethesda.Skyrim;

public static class SkyrimFormKeyNormalization
{
    public static bool TryGetNonNullFormKey(
        FormKey? value,
        out FormKey formKey)
    {
        if (value is { IsNull: false } present)
        {
            formKey = present;
            return true;
        }

        formKey = FormKey.Null;
        return false;
    }

    public static bool TryGetSerializedIdentity(
        string? value,
        out string identity)
    {
        identity = string.Empty;
        if (SerializedSourceIdentity.IsAbsent(value))
        {
            return false;
        }

        identity = value!.Trim();
        return true;
    }
}
