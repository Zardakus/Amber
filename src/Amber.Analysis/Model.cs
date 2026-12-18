namespace Amber.Analysis;

/// <summary>A position in the analyzed source code. <see cref="FilePath"/> is relative to the target project directory.</summary>
public sealed record SourceLocation(string FilePath, int Line)
{
    public override string ToString() => $"{FilePath}:{Line}";
}

/// <summary>A range of characters in a source file. Unlike <see cref="SourceLocation"/>, <see cref="FilePath"/> is absolute.</summary>
public sealed record SourceSpan(string FilePath, int Start, int End);

public enum MethodCategory
{
    /// <summary>No problematic dependency was found; injected interfaces can be mocked.</summary>
    Testable,

    /// <summary>Calls something that cannot be controlled without refactoring the production code.</summary>
    NotTestable,
}

/// <summary>A problematic dependency reached from a method, directly or through a chain of calls.</summary>
/// <param name="RuleId">The id of the rule that matched, for example <c>clock</c>.</param>
/// <param name="Description">What the rule means, for example "Reads the system clock".</param>
/// <param name="Symbol">The member or type that matched, for example <c>DateTime.Now</c>.</param>
/// <param name="Location">Where the match happens.</param>
/// <param name="Via">The calls between the analyzed method and the match; empty when the method uses it directly.</param>
public sealed record DependencyFinding(
    string RuleId,
    string Description,
    string Symbol,
    SourceLocation? Location,
    IReadOnlyList<string> Via);

/// <summary>
/// Code the classification could not see into. Unlike a <see cref="DependencyFinding"/>, a warning leaves the method
/// testable: repeated runs and quarantine still catch what it hides.
/// </summary>
/// <param name="Kind">What the classification could not see, for example <c>late-binding</c>.</param>
/// <param name="Description">What that means, for example "Late-bound call, the classification cannot see what it calls".</param>
/// <param name="Code">The code involved, for example <c>valor.Length</c>.</param>
/// <param name="Location">Where it happens.</param>
/// <param name="Via">The calls between the analyzed method and the code; empty when the method contains it directly.</param>
public sealed record AnalysisWarning(
    string Kind,
    string Description,
    string Code,
    SourceLocation? Location,
    IReadOnlyList<string> Via);

public enum DependencyKind
{
    Interface,
    AbstractClass,
    ConcreteClass,
    Delegate,
    Value,
}

/// <summary>A parameter of one of the target class's public constructors.</summary>
public sealed record ConstructorDependency(string ParameterName, string TypeName, DependencyKind Kind)
{
    /// <summary>True when a test can replace the dependency with an NSubstitute substitute.</summary>
    public bool IsMockable => Kind is DependencyKind.Interface or DependencyKind.AbstractClass;
}

public sealed record MethodAnalysis(
    string Name,
    string Signature,
    bool IsStatic,
    MethodCategory Category,
    IReadOnlyList<DependencyFinding> Findings)
{
    /// <summary>Code the classification could not see into, such as late-bound calls. They don't change the category.</summary>
    public IReadOnlyList<AnalysisWarning> Warnings { get; init; } = [];
}

/// <summary>The shape of a type the LLM needs to construct or mock, rendered as C#-like text without bodies.</summary>
public sealed record TypeSurface(string FullName, string Kind, string Source);

/// <summary>Everything the prompt needs about the target class for a batch of methods.</summary>
/// <param name="ClassSource">
/// The class with full bodies for the batch's methods and signatures only for the rest, in its own language
/// (see <see cref="Language"/>).
/// </param>
/// <param name="ReferencedTypes">The construction surface of source types the batch's methods use, one level deep, in C#.</param>
public sealed record GenerationContext(
    IReadOnlyList<string> MethodNames,
    string ClassSource,
    IReadOnlyList<TypeSurface> ReferencedTypes)
{
    /// <summary>The language <see cref="ClassSource"/> is written in, as Roslyn names it: <c>C#</c> or <c>Visual Basic</c>.</summary>
    public string Language { get; init; } = "C#";

    /// <summary>
    /// For a Visual Basic class, its public API as C# sees it, which is what the (C#) tests call: a module as a
    /// static class, <c>ByRef</c> as <c>ref</c>, a property with parameters as its <c>get_</c>/<c>set_</c> methods.
    /// Null for a C# class, whose source already is that view.
    /// </summary>
    public string? CSharpView { get; init; }
}

/// <param name="IsStaticClass">A C# <c>static class</c> or a Visual Basic <c>Module</c>: no instance, every member is static.</param>
public sealed record ClassAnalysis(
    string ProjectPath,
    string TargetFramework,
    string ClassName,
    bool IsStaticClass,
    IReadOnlyList<ConstructorDependency> ConstructorDependencies,
    IReadOnlyList<DependencyFinding> ConstructionFindings,
    IReadOnlyList<MethodAnalysis> Methods,
    GenerationContext? Context)
{
    /// <summary>The language of the analyzed code, as Roslyn names it: <c>C#</c> or <c>Visual Basic</c>.</summary>
    public string Language { get; init; } = "C#";
}
