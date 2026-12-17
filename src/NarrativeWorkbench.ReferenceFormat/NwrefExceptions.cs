namespace NarrativeWorkbench.ReferenceFormat;

public sealed class NwrefReadException : Exception
{
    public NwrefReadException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

public class NwrefValidationException : Exception
{
    public NwrefValidationException(string message)
        : base(message)
    {
    }
}

public sealed class NwrefUnsupportedVersionException
    : NwrefValidationException
{
    public NwrefUnsupportedVersionException(string message)
        : base(message)
    {
    }
}
