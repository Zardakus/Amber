using System.Collections.Immutable;
using Amber.Analysis.Rules;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace Amber.Analysis;

/// <summary>What the classifier found in a piece of code.</summary>
internal sealed record Classification(IReadOnlyList<DependencyFinding> Findings, IReadOnlyList<AnalysisWarning> Warnings)
{
    /// <summary>The same findings and warnings, reached through <paramref name="step"/>.</summary>
    public Classification Through(string step) => new(
        Findings.Select(f => f with { Via = [step, .. f.Via] }).ToList(),
        Warnings.Select(w => w with { Via = [step, .. w.Via] }).ToList());
}

/// <summary>
/// Finds the problematic dependencies a piece of code reaches, following calls into any method,
/// property or constructor whose source is available (the target project and the projects it references).
/// It walks Roslyn's <see cref="IOperation"/> tree, which has the same shape for C# and Visual Basic, so one
/// walker serves both and follows calls from one language into the other.
/// Calls to interface or abstract members are not followed: those are what a test mocks.
/// Late-bound calls (C# <c>dynamic</c>, Visual Basic <c>Object</c> under <c>Option Strict Off</c>) can't be
/// followed either: they are reported as warnings, and the method stays testable.
/// </summary>
internal sealed class DependencyClassifier
{
    /// <summary>How many calls deep to follow. Deeper chains are rare and expensive to explain.</summary>
    private const int MaxDepth = 12;

    /// <summary>Longer code in a warning is cut, so one warning stays one line.</summary>
    private const int MaxCodeLength = 80;

    private const string LateBinding = "late-binding";
    private const string LateBindingDescription = "Late-bound call, the classification cannot see what it calls";

    private readonly DependencyRuleSet _rules;
    private readonly SemanticModelProvider _models;
    private readonly Func<string, string> _relativePath;

    public DependencyClassifier(DependencyRuleSet rules, SemanticModelProvider models, Func<string, string> relativePath)
    {
        _rules = rules;
        _models = models;
        _relativePath = relativePath;
    }

    /// <summary>What is reachable from the body of <paramref name="symbol"/> (a method, constructor or property).</summary>
    public Classification Analyze(ISymbol symbol)
    {
        var walk = new Walk();
        VisitSymbol(symbol, ImmutableList<string>.Empty, walk, depth: 0);
        return walk.Result();
    }

    /// <summary>What is reachable from a syntax node, such as a field initializer.</summary>
    public Classification Analyze(SyntaxNode node)
    {
        var walk = new Walk();
        VisitNode(node, ImmutableList<string>.Empty, walk, depth: 0);
        return walk.Result();
    }

    private void VisitSymbol(ISymbol symbol, ImmutableList<string> via, Walk walk, int depth)
    {
        if (depth > MaxDepth || !walk.Visited.Add(symbol.OriginalDefinition))
        {
            return;
        }

        foreach (var reference in symbol.DeclaringSyntaxReferences)
        {
            foreach (var node in SymbolSyntax.Code(symbol, reference.GetSyntax()))
            {
                VisitNode(node, via, walk, depth);
            }
        }
    }

    private void VisitNode(SyntaxNode node, ImmutableList<string> via, Walk walk, int depth)
    {
        if (_models.GetSemanticModel(node.SyntaxTree) is not { } model)
        {
            return;
        }

        foreach (var root in OperationRoots(node, model))
        {
            foreach (var operation in Operations(root))
            {
                VisitOperation(operation, via, walk, depth);
            }
        }
    }

    /// <summary>
    /// The outermost operations in <paramref name="node"/>: its own, or else those of its children. A method has one
    /// (its body); a property has one per accessor, plus its initializer.
    /// </summary>
    private static IEnumerable<IOperation> OperationRoots(SyntaxNode node, SemanticModel model)
    {
        if (model.GetOperation(node) is { } operation)
        {
            yield return operation;
            yield break;
        }

        foreach (var child in node.ChildNodes())
        {
            foreach (var root in OperationRoots(child, model))
            {
                yield return root;
            }
        }
    }

    /// <summary>Every operation under <paramref name="root"/>, parents first. <c>nameof</c> only names a member, so it isn't entered.</summary>
    private static IEnumerable<IOperation> Operations(IOperation root)
    {
        var pending = new Stack<IOperation>();
        pending.Push(root);
        while (pending.Count > 0)
        {
            var operation = pending.Pop();
            yield return operation;
            if (operation is INameOfOperation)
            {
                continue;
            }

            foreach (var child in operation.ChildOperations.Reverse())
            {
                pending.Push(child);
            }
        }
    }

    private void VisitOperation(IOperation operation, ImmutableList<string> via, Walk walk, int depth)
    {
        switch (operation)
        {
            case IObjectCreationOperation creation:
                VisitCreation(creation, via, walk, depth);
                break;
            case IInvocationOperation invocation:
                VisitInvocation(invocation, via, walk, depth);
                break;
            case IPropertyReferenceOperation property:
                VisitMember(property.Property, property.Syntax, follow: true, via, walk, depth);
                break;
            case IMethodReferenceOperation method:
                VisitMember(method.Method, method.Syntax, follow: true, via, walk, depth);
                break;
            case IFieldReferenceOperation field:
                VisitMember(field.Field, field.Syntax, follow: false, via, walk, depth);
                break;
            case IEventReferenceOperation @event:
                VisitMember(@event.Event, @event.Syntax, follow: false, via, walk, depth);
                break;
            case IDynamicMemberReferenceOperation member:
                VisitLateBoundMember(member, via, walk);
                break;
            case IDynamicObjectCreationOperation creation:
                VisitLateBoundCreation(creation, via, walk);
                break;
            case IDynamicIndexerAccessOperation:
            case IDynamicInvocationOperation { Operation: not IDynamicMemberReferenceOperation }:
                // A late-bound member call is reported once, at its member reference.
                walk.Add(LateBound(operation.Syntax, via));
                break;
        }
    }

    private void VisitCreation(IObjectCreationOperation creation, ImmutableList<string> via, Walk walk, int depth)
    {
        if (creation.Constructor is not { ContainingType: { } type } constructor)
        {
            return;
        }

        if (_rules.MatchCreation(type, ExplicitArguments(creation.Arguments)) is { } rule)
        {
            walk.Add(new DependencyFinding(
                rule.Id,
                rule.Description,
                $"new {type.ToDisplayString(SymbolNames.ShortType)}",
                LocationOf(creation.Syntax),
                via));
            return;
        }

        if (Followable(constructor) is { } source)
        {
            VisitSymbol(source, via.Add($"new {type.Name}"), walk, depth + 1);
        }
    }

    private void VisitInvocation(IInvocationOperation invocation, ImmutableList<string> via, Walk walk, int depth)
    {
        if (invocation.TargetMethod.MethodKind != MethodKind.Constructor)
        {
            VisitMember(invocation.TargetMethod, invocation.Syntax, follow: true, via, walk, depth);
            return;
        }

        // A constructor calling another one (this/base, Me.New/MyBase.New). Constructing the type already
        // matched the creation rules, so the chained constructor is only followed.
        if (Followable(invocation.TargetMethod) is { } chained)
        {
            var step = SymbolSyntax.ChainedConstructor(invocation.Syntax, invocation.Language);
            VisitSymbol(chained, via.Add(step), walk, depth + 1);
        }
    }

    private void VisitMember(ISymbol symbol, SyntaxNode syntax, bool follow, ImmutableList<string> via, Walk walk, int depth)
    {
        if (symbol is IMethodSymbol { ReducedFrom: { } extension })
        {
            symbol = extension;
        }

        if (_rules.MatchMember(symbol) is { } rule)
        {
            walk.Add(new DependencyFinding(
                rule.Id,
                rule.Description,
                SymbolNames.MemberWithType(symbol),
                LocationOf(SymbolSyntax.MemberName(syntax)),
                via));
            return;
        }

        if (follow && Followable(symbol) is { } source)
        {
            var target = source is IMethodSymbol { PartialImplementationPart: { } implementation } ? implementation : source;
            VisitSymbol(target, via.Add(target.Name), walk, depth + 1);
        }
    }

    /// <summary>
    /// A member that is only resolved at run time. When the type is known (a static method called with a late-bound
    /// argument), its members of that name can still match a rule; otherwise the call is a blind spot.
    /// </summary>
    private void VisitLateBoundMember(IDynamicMemberReferenceOperation member, ImmutableList<string> via, Walk walk)
    {
        var type = member.ContainingType ?? member.Instance?.Type;
        var match = type is INamedTypeSymbol named
            ? named.GetMembers(member.MemberName)
                .Select(candidate => (Candidate: candidate, Rule: _rules.MatchMember(candidate)))
                .FirstOrDefault(m => m.Rule is not null)
            : default;

        if (match.Rule is { } rule)
        {
            walk.Add(new DependencyFinding(
                rule.Id,
                rule.Description,
                SymbolNames.MemberWithType(match.Candidate),
                LocationOf(SymbolSyntax.MemberName(member.Syntax)),
                via));
            return;
        }

        walk.Add(LateBound(member.Syntax, via));
    }

    /// <summary>A constructor chosen at run time: the type is known, so creation rules still apply.</summary>
    private void VisitLateBoundCreation(IDynamicObjectCreationOperation creation, ImmutableList<string> via, Walk walk)
    {
        if (creation.Type is INamedTypeSymbol type && _rules.MatchCreation(type, creation.Arguments.Length) is { } rule)
        {
            walk.Add(new DependencyFinding(
                rule.Id,
                rule.Description,
                $"new {type.ToDisplayString(SymbolNames.ShortType)}",
                LocationOf(creation.Syntax),
                via));
            return;
        }

        walk.Add(LateBound(creation.Syntax, via));
    }

    private AnalysisWarning LateBound(SyntaxNode syntax, ImmutableList<string> via) =>
        new(LateBinding, LateBindingDescription, CodeOf(syntax), LocationOf(SymbolSyntax.MemberName(syntax)), via);

    /// <summary>
    /// The arguments written in the call. Optional parameters left out still get an argument in the operation tree
    /// (their default value), and so does an empty <c>params</c> array: those don't count.
    /// </summary>
    private static int ExplicitArguments(ImmutableArray<IArgumentOperation> arguments) =>
        arguments.Count(argument => argument.ArgumentKind switch
        {
            ArgumentKind.DefaultValue => false,
            ArgumentKind.ParamArray => argument.Value is not IArrayCreationOperation { Initializer.ElementValues.Length: 0 },
            _ => true,
        });

    /// <summary>The source of a symbol that will really run in a test (not a member a mock replaces), or null.</summary>
    private ISymbol? Followable(ISymbol symbol) =>
        symbol.IsAbstract || symbol.IsExtern || symbol.ContainingType?.TypeKind is TypeKind.Interface
            ? null
            : _models.SourceDefinition(symbol);

    private SourceLocation? LocationOf(SyntaxNode node)
    {
        var span = node.GetLocation().GetLineSpan();
        return string.IsNullOrEmpty(span.Path)
            ? null
            : new SourceLocation(_relativePath(span.Path), span.StartLinePosition.Line + 1);
    }

    /// <summary>The code on one line, cut when it is long.</summary>
    private static string CodeOf(SyntaxNode node)
    {
        var code = string.Join(' ', node.ToString().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return code.Length <= MaxCodeLength ? code : code[..(MaxCodeLength - 3)] + "...";
    }

    private sealed class Walk
    {
        private readonly HashSet<(string RuleId, string Symbol, SourceLocation? Location)> _seenFindings = [];
        private readonly HashSet<(string Kind, string Code, SourceLocation? Location)> _seenWarnings = [];
        private readonly List<DependencyFinding> _findings = [];
        private readonly List<AnalysisWarning> _warnings = [];

        public HashSet<ISymbol> Visited { get; } = new(SymbolEqualityComparer.Default);

        public void Add(DependencyFinding finding)
        {
            if (_seenFindings.Add((finding.RuleId, finding.Symbol, finding.Location)))
            {
                _findings.Add(finding);
            }
        }

        public void Add(AnalysisWarning warning)
        {
            if (_seenWarnings.Add((warning.Kind, warning.Code, warning.Location)))
            {
                _warnings.Add(warning);
            }
        }

        public Classification Result() => new(_findings, _warnings);
    }
}
