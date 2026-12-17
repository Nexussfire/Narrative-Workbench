using Mutagen.Bethesda.Plugins;

namespace NarrativeWorkbench.Bethesda.Skyrim;

internal static class SkyrimPreviousDialogReference
{
    public static bool TryGetRecorded(
        FormKey? value,
        out FormKey formKey)
    {
        return SkyrimFormKeyNormalization.TryGetNonNullFormKey(
            value,
            out formKey);
    }
}
