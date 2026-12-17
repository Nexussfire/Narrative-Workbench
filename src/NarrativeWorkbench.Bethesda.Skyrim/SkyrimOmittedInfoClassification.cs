namespace NarrativeWorkbench.Bethesda.Skyrim;

internal enum SkyrimOmittedInfoClassification
{
    Unknown,
    ExternalOrUnresolvedOwner,
    SceneOwned,
    Shared,
}

internal static class SkyrimOmittedInfoClassifier
{
    public static SkyrimOmittedInfoClassification Classify(
        bool isShared,
        bool isSceneOwned,
        bool hasDeclaredOwner)
    {
        if (isShared)
        {
            return SkyrimOmittedInfoClassification.Shared;
        }
        if (isSceneOwned)
        {
            return SkyrimOmittedInfoClassification.SceneOwned;
        }
        return hasDeclaredOwner
            ? SkyrimOmittedInfoClassification.ExternalOrUnresolvedOwner
            : SkyrimOmittedInfoClassification.Unknown;
    }
}
