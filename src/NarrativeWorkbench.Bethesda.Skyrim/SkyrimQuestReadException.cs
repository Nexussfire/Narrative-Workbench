namespace NarrativeWorkbench.Bethesda.Skyrim;

public sealed class SkyrimQuestReadException : Exception
{
    public SkyrimQuestReadException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
