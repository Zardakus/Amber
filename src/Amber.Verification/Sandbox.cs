using System.Globalization;
using System.Security;
using Amber.Analysis.Loading;

namespace Amber.Verification;

/// <summary>
/// An isolated xUnit test project, created by Amber in a temporary directory, that references the target project.
/// All generate/build/run iterations happen here; nothing is written to the user's repository.
/// Package versions are pinned by Amber instead of inherited from the user's build.
/// </summary>
public sealed class Sandbox : IDisposable
{
    public const string XunitVersion = "4.0.3";
    public const string NSubstituteVersion = "6.2.0";
    private const string ProjectName = "Amber.Sandbox";

    /// <summary>A test run that takes longer than this is killed: legacy code can loop forever on odd inputs.</summary>
    private static readonly TimeSpan s_testTimeout = TimeSpan.FromMinutes(3);

    private readonly bool _keep;
    private readonly string _targetProjectPath;
    private bool _restored;

    private Sandbox(string directory, string targetProjectPath, bool keep)
    {
        Directory = directory;
        _targetProjectPath = targetProjectPath;
        _keep = keep;
    }

    public string Directory { get; }

    private string ProjectPath => Path.Combine(Directory, $"{ProjectName}.csproj");

    private string TestsDirectory => Path.Combine(Directory, "Tests");

    /// <summary>The built test executable (an xUnit v3 test project runs as a program).</summary>
    public string TestAssemblyPath => Path.Combine(Directory, "bin", $"{ProjectName}.dll");

    /// <param name="targetProjectPath">Absolute path of the project under test.</param>
    /// <param name="targetFramework">The sandbox uses the same TFM as the target.</param>
    /// <param name="keep">Leave the directory on disk after the run (for debugging).</param>
    public static Sandbox Create(string targetProjectPath, string targetFramework, bool keep = false)
    {
        var id = string.Create(CultureInfo.InvariantCulture, $"{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid().ToString("N")[..6]}");
        var directory = Path.Combine(Path.GetTempPath(), "amber", id);
        System.IO.Directory.CreateDirectory(Path.Combine(directory, "Tests"));

        var sandbox = new Sandbox(directory, targetProjectPath, keep);
        File.WriteAllText(sandbox.ProjectPath, ProjectFile(targetProjectPath, targetFramework));

        // Stop MSBuild from walking up into whatever directory the temp folder lives in.
        File.WriteAllText(Path.Combine(directory, "Directory.Build.props"), "<Project />\n");
        File.WriteAllText(Path.Combine(directory, "Directory.Build.targets"), "<Project />\n");
        File.WriteAllText(Path.Combine(directory, "Directory.Packages.props"), "<Project />\n");
        return sandbox;
    }

    public void WriteTestFile(string name, string source) =>
        File.WriteAllText(Path.Combine(TestsDirectory, name), source);

    public string ReadTestFile(string name) => File.ReadAllText(Path.Combine(TestsDirectory, name));

    public void DeleteTestFile(string name) => File.Delete(Path.Combine(TestsDirectory, name));

    public string TestFilePath(string name) => Path.Combine(TestsDirectory, name);

    public async Task<BuildResult> BuildAsync(CancellationToken cancellationToken)
    {
        List<string> arguments = ["build", ProjectPath, "-nologo", "-v:q", "-clp:NoSummary", "-nodeReuse:false"];
        if (_restored)
        {
            arguments.Add("--no-restore");
        }

        // The build also restores and compiles the target project into its own obj/ and bin/,
        // which another sandbox (another test, another amber run) may be doing at the same time.
        ProcessResult result;
        using (await TargetBuildLock.AcquireAsync(_targetProjectPath, cancellationToken).ConfigureAwait(false))
        {
            result = await ProcessRunner.RunAsync("dotnet", arguments, Directory, cancellationToken).ConfigureAwait(false);
        }

        var output = result.StandardOutput + "\n" + result.StandardError;
        var errors = BuildOutput.ParseErrors(output);
        var succeeded = result.ExitCode == 0;
        if (succeeded || errors.Any(e => e.File is not null))
        {
            _restored = true; // restore worked: the failure, if any, is in the code
        }

        return new BuildResult(succeeded, errors, output);
    }

    /// <summary>Runs the tests, optionally only one test class, under a given culture, and returns per-test results.</summary>
    /// <param name="culture">
    /// The culture the tests run under. It is always explicit, because xUnit renders numbers in it and the
    /// assertion fixer has to read them back the same way. Null means <see cref="CultureInfo.CurrentCulture"/>.
    /// </param>
    public async Task<TestRunResult> RunTestsAsync(string? testClass, CancellationToken cancellationToken, CultureInfo? culture = null)
    {
        var resultsPath = Path.Combine(Directory, $"results-{Guid.NewGuid():N}.xml");
        var cultureName = (culture ?? CultureInfo.CurrentCulture).Name;
        List<string> arguments =
        [
            TestAssemblyPath,
            "-noLogo", "-noColor", "-result-xml", resultsPath,
            "-culture", cultureName.Length == 0 ? "invariant" : cultureName,
        ];
        if (testClass is not null)
        {
            arguments.AddRange(["-class", testClass]);
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(s_testTimeout);
        ProcessResult run;
        try
        {
            run = await ProcessRunner.RunAsync("dotnet", arguments, Directory, timeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new TestRunResult([], TimedOut: true, $"The test run took longer than {s_testTimeout.TotalMinutes:0} minutes and was stopped.");
        }

        if (!File.Exists(resultsPath))
        {
            return new TestRunResult([], TimedOut: false, (run.StandardOutput + "\n" + run.StandardError).Trim());
        }

        var results = TestResultsReader.Parse(await File.ReadAllTextAsync(resultsPath, cancellationToken).ConfigureAwait(false));
        File.Delete(resultsPath);
        return new TestRunResult(results, TimedOut: false, null);
    }

    public void Dispose()
    {
        if (_keep)
        {
            return;
        }

        try
        {
            System.IO.Directory.Delete(Directory, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Best effort: a lingering build process may still hold a file. It's in the temp folder.
        }
    }

    private static string ProjectFile(string targetProjectPath, string targetFramework) => $"""
        <Project Sdk="Microsoft.NET.Sdk">

          <PropertyGroup>
            <TargetFramework>{targetFramework}</TargetFramework>
            <OutputType>Exe</OutputType>
            <IsPackable>false</IsPackable>
            <ImplicitUsings>disable</ImplicitUsings>
            <Nullable>disable</Nullable>
            <TreatWarningsAsErrors>false</TreatWarningsAsErrors>
            <ManagePackageVersionsCentrally>false</ManagePackageVersionsCentrally>
            <OutputPath>bin/</OutputPath>
            <AppendTargetFrameworkToOutputPath>false</AppendTargetFrameworkToOutputPath>
            <GenerateDocumentationFile>false</GenerateDocumentationFile>
          </PropertyGroup>

          <ItemGroup>
            <PackageReference Include="xunit.v3" Version="{XunitVersion}" />
            <PackageReference Include="NSubstitute" Version="{NSubstituteVersion}" />
          </ItemGroup>

          <ItemGroup>
            <ProjectReference Include="{SecurityElement.Escape(targetProjectPath)}" />
          </ItemGroup>

        </Project>

        """;
}

public sealed record TestRunResult(IReadOnlyList<TestResult> Results, bool TimedOut, string? Problem);
