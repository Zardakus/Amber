namespace Amber.Analysis;

/// <summary>
/// A failure the user can act on: the target project is unsupported, does not compile,
/// or the requested class or method does not exist. The message is meant to be shown as is.
/// </summary>
public sealed class AmberAnalysisException : Exception
{
    public AmberAnalysisException(string message)
        : base(message)
    {
    }

    public AmberAnalysisException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
