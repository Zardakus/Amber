namespace Amber.Cli;

internal static class ExitCodes
{
    public const int Success = 0;

    /// <summary>The input or the target project does not meet a precondition (not found, unsupported, does not compile).</summary>
    public const int PreconditionFailed = 2;

    public const int Cancelled = 130;
}
