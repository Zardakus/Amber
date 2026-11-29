using System.Collections.Immutable;
using Amber.Analysis.Rules;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Amber.Analysis;

/// <summary>
/// Finds the problematic dependencies a piece of code reaches, following calls into any method,
/// property or constructor whose source is available (the target project and the projects it references).
/// Calls to interface or abstract members are not followed: those are what a test mocks.
/// </summary>
internal sealed class DependencyClassifier
{
    /// <summary>How many calls deep to follow. Deeper chains are rare and expensive to explain.</summary>
    private const int MaxDepth = 12;

    private readonly DependencyRuleSet _rules;
    private readonly SemanticModelProvider _models;
    private readonly Func<string, string> _relativePath;

    public DependencyClassifier(DependencyRuleSet rules, SemanticModelProvider models, Func<string, string> relativePath)
    {
        _rules = rules;
        _models = models;
        _relativePath = relativePath;
    }

    /// <summary>Findings reachable from the body of <paramref name="symbol"/> (a method, constructor or property).</summary>
    public IReadOnlyList<DependencyFinding> Analyze(ISymbol symbol)
    {
        var walk = new Walk();
        VisitSymbol(symbol, ImmutableList<string>.Empty, walk, depth: 0);
        return walk.Findings;
    }

    /// <summary>Findings reachable from a syntax node, such as a field initializer.</summary>
    public IReadOnlyList<DependencyFinding> Analyze(SyntaxNode node)
    {
        var walk = new Walk();
        VisitNode(node, ImmutableList<string>.Empty, walk, depth: 0);
        return walk.Findings;
    }

    private void VisitSymbol(ISymbol symbol, ImmutableList<string> via, Walk walk, int depth)
    {
        if (depth > MaxDepth || !walk.Visited.Add(symbol.OriginalDefinition))
        {
            return;
        }

        foreach (var reference in symbol.DeclaringSyntaxReferences)
        {
            VisitNode(reference.GetSyntax(), via, walk, depth);
        }
    }

    private void VisitNode(SyntaxNode root, ImmutableList<string> via, Walk walk, int depth)
    {
        if (_models.GetSemanticModel(root.SyntaxTree) is not { } model)
        {
            return;
        }

        foreach (var node in root.DescendantNodesAndSelf())
        {
            switch (node)
            {
                case BaseObjectCreationExpressionSyntax creation:
                    VisitCreation(creation, model, via, walk, depth);
                    break;
                case SimpleNameSyntax name:
                    VisitName(name, model, via, walk, depth);
                    break;
                case ConstructorInitializerSyntax initializer
                    when model.GetSymbolInfo(initializer).Symbol is IMethodSymbol chained && IsFollowable(chained):
                    VisitSymbol(chained, via.Add(initializer.ThisOrBaseKeyword.Text), walk, depth + 1);
                    break;
            }
        }
    }

    private void VisitCreation(
        BaseObjectCreationExpressionSyntax creation, SemanticModel model, ImmutableList<string> via, Walk walk, int depth)
    {
        if (model.GetSymbolInfo(creation).Symbol is not IMethodSymbol { ContainingType: { } type } constructor)
        {
            return;
        }

        var argumentCount = creation.ArgumentList?.Arguments.Count ?? 0;
        if (_rules.MatchCreation(type, argumentCount) is { } rule)
        {
            walk.Add(new DependencyFinding(
                rule.Id,
                rule.Description,
                $"new {type.ToDisplayString(SymbolNames.ShortType)}",
                LocationOf(creation),
                via));
            return;
        }

        if (IsFollowable(constructor))
        {
            VisitSymbol(constructor, via.Add($"new {type.Name}"), walk, depth + 1);
        }
    }

    private void VisitName(SimpleNameSyntax name, SemanticModel model, ImmutableList<string> via, Walk walk, int depth)
    {
        var symbol = model.GetSymbolInfo(name).Symbol;
        if (symbol is IMethodSymbol { ReducedFrom: { } extension })
        {
            symbol = extension;
        }

        if (symbol is not (IMethodSymbol or IPropertySymbol or IFieldSymbol or IEventSymbol))
        {
            return;
        }

        if (_rules.MatchMember(symbol) is { } rule)
        {
            walk.Add(new DependencyFinding(
                rule.Id,
                rule.Description,
                SymbolNames.MemberWithType(symbol),
                LocationOf(name),
                via));
            return;
        }

        if (symbol is (IMethodSymbol or IPropertySymbol) && IsFollowable(symbol))
        {
            var target = symbol is IMethodSymbol { PartialImplementationPart: { } implementation } ? implementation : symbol;
            VisitSymbol(target, via.Add(target.Name), walk, depth + 1);
        }
    }

    /// <summary>Source code we can read and that will really run in a test (not a member a mock replaces).</summary>
    private static bool IsFollowable(ISymbol symbol) =>
        !symbol.IsAbstract
        && !symbol.IsExtern
        && symbol.ContainingType?.TypeKind is not TypeKind.Interface
        && symbol.DeclaringSyntaxReferences.Length > 0;

    private SourceLocation? LocationOf(SyntaxNode node)
    {
        var span = node.GetLocation().GetLineSpan();
        return string.IsNullOrEmpty(span.Path)
            ? null
            : new SourceLocation(_relativePath(span.Path), span.StartLinePosition.Line + 1);
    }

    private sealed class Walk
    {
        private readonly HashSet<(string RuleId, string Symbol, SourceLocation? Location)> _seen = [];

        public HashSet<ISymbol> Visited { get; } = new(SymbolEqualityComparer.Default);

        public List<DependencyFinding> Findings { get; } = [];

        public void Add(DependencyFinding finding)
        {
            if (_seen.Add((finding.RuleId, finding.Symbol, finding.Location)))
            {
                Findings.Add(finding);
            }
        }
    }
}
