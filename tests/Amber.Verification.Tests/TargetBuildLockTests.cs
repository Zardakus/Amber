namespace Amber.Verification.Tests;

public class TargetBuildLockTests
{
    [Fact]
    public async Task SecondBuildOfTheSameTarget_WaitsForTheFirst()
    {
        var target = Path.Combine(Path.GetTempPath(), $"amber-lock-test-{Guid.NewGuid():N}", "Target.csproj");
        var cancellationToken = TestContext.Current.CancellationToken;

        var first = await TargetBuildLock.AcquireAsync(target, cancellationToken);
        var second = TargetBuildLock.AcquireAsync(target, cancellationToken);
        await Task.Delay(600, cancellationToken);
        Assert.False(second.IsCompleted, "The second acquisition must wait while the first is held.");

        first.Dispose();
        using var acquired = await second.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
        Assert.True(second.IsCompletedSuccessfully);
    }

    [Fact]
    public async Task DifferentTargets_DoNotBlockEachOther()
    {
        var root = Path.Combine(Path.GetTempPath(), $"amber-lock-test-{Guid.NewGuid():N}");
        var cancellationToken = TestContext.Current.CancellationToken;

        using var a = await TargetBuildLock.AcquireAsync(Path.Combine(root, "A.csproj"), cancellationToken);
        using var b = await TargetBuildLock.AcquireAsync(Path.Combine(root, "B.csproj"), cancellationToken).WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);
    }

    [Fact]
    public void LockPath_IsStablePerTarget()
    {
        var path = Path.Combine(Path.GetTempPath(), "x", "Target.csproj");

        Assert.Equal(TargetBuildLock.LockPath(path), TargetBuildLock.LockPath(Path.Combine(Path.GetTempPath(), "x", ".", "Target.csproj")));
        Assert.NotEqual(TargetBuildLock.LockPath(path), TargetBuildLock.LockPath(Path.Combine(Path.GetTempPath(), "y", "Target.csproj")));
    }
}
