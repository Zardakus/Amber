using System.Security.Cryptography;
using System.Text;

namespace Amber.Verification;

/// <summary>
/// Serializes sandbox builds that compile the same target project. Every sandbox builds the target through its
/// <c>ProjectReference</c>, which writes the target's own <c>obj/</c> and <c>bin/</c>; two builds at once fail with
/// "file is being used by another process". The lock is a file in the temp folder, so it works across processes
/// (two <c>amber</c> runs) as well as within one (parallel tests). Running the tests is not serialized.
/// </summary>
internal sealed class TargetBuildLock : IDisposable
{
    private static readonly TimeSpan s_retryDelay = TimeSpan.FromMilliseconds(250);

    private readonly FileStream _handle;

    private TargetBuildLock(FileStream handle)
    {
        _handle = handle;
    }

    public static Task<TargetBuildLock> AcquireAsync(string targetProjectPath, CancellationToken cancellationToken) =>
        AcquirePathAsync(LockPath(targetProjectPath), cancellationToken);

    /// <summary>A lock for any shared resource in the temp folder, such as the tool installation.</summary>
    public static Task<TargetBuildLock> AcquireNamedAsync(string name, CancellationToken cancellationToken) =>
        AcquirePathAsync(Path.Combine(Path.GetTempPath(), "amber", "locks", $"{name}.lock"), cancellationToken);

    private static async Task<TargetBuildLock> AcquirePathAsync(string path, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        while (true)
        {
            try
            {
                return new TargetBuildLock(new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None));
            }
            catch (IOException)
            {
                // Another build of the same target holds the lock.
                await Task.Delay(s_retryDelay, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    /// <summary>One lock file per target project, named by a hash of its normalized full path.</summary>
    internal static string LockPath(string targetProjectPath)
    {
        var normalized = Path.GetFullPath(targetProjectPath);
        if (OperatingSystem.IsWindows())
        {
            normalized = normalized.ToUpperInvariant();
        }

        var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(normalized)))[..16];
        return Path.Combine(Path.GetTempPath(), "amber", "locks", $"{hash}.lock");
    }

    public void Dispose() => _handle.Dispose();
}
