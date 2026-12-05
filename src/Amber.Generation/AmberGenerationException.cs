namespace Amber.Generation;

/// <summary>A generation failure the user can act on, such as a missing API key or recording. The message is shown as is.</summary>
public sealed class AmberGenerationException : Exception
{
    public AmberGenerationException(string message)
        : base(message)
    {
    }

    public AmberGenerationException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
