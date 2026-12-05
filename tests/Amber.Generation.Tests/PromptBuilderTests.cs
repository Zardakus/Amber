using Amber.Analysis;
using Amber.Analysis.Rules;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.Extensions.AI;

namespace Amber.Generation.Tests;

public class PromptBuilderTests
{
    private const string Source = """
        namespace App.Billing;
        public interface IRates { decimal For(string region); }
        public class Invoice
        {
            private readonly IRates _rates;
            public Invoice(IRates rates, string region) { _rates = rates; }
            public decimal Total(decimal amount) => amount * 1.1m;
            public decimal Tax(decimal amount) => amount * _rates.For("x");
        }
        public static class Money { public static decimal Round(decimal v) => decimal.Round(v, 2); }
        """;

    [Fact]
    public void Build_HasASystemAndAUserMessage_WithTheBatchContext()
    {
        var target = Analyze("App.Billing.Invoice");

        var messages = PromptBuilder.Build(target, target.BuildContext(["Total"]));

        Assert.Equal([ChatRole.System, ChatRole.User], messages.Select(m => m.Role));
        var user = messages[1].Text;
        Assert.StartsWith("Write characterization tests for these methods of `App.Billing.Invoice`: `Total`.", user, StringComparison.Ordinal);
        Assert.Contains("public decimal Total(decimal amount) => amount * 1.1m;", user, StringComparison.Ordinal);
        Assert.Contains("public decimal Tax(decimal amount);", user, StringComparison.Ordinal);
        Assert.Contains("public interface IRates", user, StringComparison.Ordinal);
        Assert.Contains("`namespace App.Billing.Tests;`, in `public class InvoiceTests`", user, StringComparison.Ordinal);
        Assert.DoesNotContain("{{", user, StringComparison.Ordinal);
    }

    [Fact]
    public void Build_IsDeterministic()
    {
        var first = PromptBuilder.Build(Analyze("App.Billing.Invoice"), Analyze("App.Billing.Invoice").BuildContext(["Total", "Tax"]));
        var second = PromptBuilder.Build(Analyze("App.Billing.Invoice"), Analyze("App.Billing.Invoice").BuildContext(["Total", "Tax"]));

        Assert.Equal(first.Select(m => m.Text), second.Select(m => m.Text));
        Assert.DoesNotContain(first, m => m.Text.Contains('\r', StringComparison.Ordinal));
    }

    [Fact]
    public void ConstructionNotes_TellHowToBuildEachDependency()
    {
        var notes = PromptBuilder.ConstructionNotes(Analyze("App.Billing.Invoice").Result);

        Assert.Contains("`IRates rates`: create it with `Substitute.For<IRates>()`", notes, StringComparison.Ordinal);
        Assert.Contains("`string region`: pass a literal value", notes, StringComparison.Ordinal);
    }

    [Fact]
    public void ConstructionNotes_ForAStaticClass()
    {
        Assert.Equal("The class is static: call its methods directly.", PromptBuilder.ConstructionNotes(Analyze("App.Billing.Money").Result));
    }

    [Fact]
    public void SystemPrompt_StatesTheCharacterizationRules()
    {
        var target = Analyze("App.Billing.Money");
        var system = PromptBuilder.Build(target, target.BuildContext(["Round"]))[0].Text;

        Assert.Contains("pins down what the code does today", system, StringComparison.Ordinal);
        Assert.Contains("`// Arrange`, `// Act` and `// Assert`", system, StringComparison.Ordinal);
        Assert.Contains("Record.Exception", system, StringComparison.Ordinal);
        Assert.Contains("Do not use `[Theory]`", system, StringComparison.Ordinal);
    }

    private static AnalyzedClass Analyze(string className)
    {
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator)
            .Select(path => MetadataReference.CreateFromFile(path));
        var compilation = CSharpCompilation.Create(
            "Test",
            [CSharpSyntaxTree.ParseText(Source, path: "Invoice.cs")],
            references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        return new ClassAnalyzer(DependencyRuleSet.LoadDefault()).AnalyzeClass(compilation, [compilation], className, null, string.Empty);
    }
}
