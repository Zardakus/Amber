namespace Amber.Analysis.Tests;

public class TargetResolverTests
{
    private const string Source = """
        namespace App.Billing;
        public class Invoice
        {
            public decimal Total(decimal a) => a;
            public decimal Total(decimal a, decimal b) => a + b;
            public string Number() => "1";
            protected void Hidden() { }
            public class Line { public int Qty() => 1; }
        }
        public struct Money { public int Cents() => 0; }
        public class Empty { private void Nothing() { } }
        """;

    [Fact]
    public void UnknownClass_SuggestsClassesWithTheSameName()
    {
        var exception = Assert.Throws<AmberAnalysisException>(() => TestCompilation.Analyze("Invoice", Source));

        Assert.Contains("Did you mean: App.Billing.Invoice?", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Struct_IsRejected()
    {
        var exception = Assert.Throws<AmberAnalysisException>(() => TestCompilation.Analyze("App.Billing.Money", Source));

        Assert.Contains("is a struct, not a class", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void NestedClass_IsFoundWithPlusSyntax()
    {
        var analysis = TestCompilation.Analyze("App.Billing.Invoice+Line", Source);

        Assert.Equal("Qty", Assert.Single(analysis.Methods).Name);
    }

    [Fact]
    public void Methods_ArePublicOnly_InSourceOrder_WithOverloads()
    {
        var analysis = TestCompilation.Analyze("App.Billing.Invoice", Source);

        Assert.Equal(["Total", "Total", "Number"], analysis.Methods.Select(m => m.Name));
    }

    [Fact]
    public void MethodFilter_KeepsAllOverloads()
    {
        var analysis = TestCompilation.Analyze("App.Billing.Invoice", Source, method: "Total");

        Assert.Equal(2, analysis.Methods.Count);
    }

    [Fact]
    public void UnknownMethod_ListsTheAvailableOnes()
    {
        var exception = Assert.Throws<AmberAnalysisException>(() =>
            TestCompilation.Analyze("App.Billing.Invoice", Source, method: "Hidden"));

        Assert.Contains("Available: Total, Number.", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ClassWithoutPublicMethods_IsRejected()
    {
        var exception = Assert.Throws<AmberAnalysisException>(() => TestCompilation.Analyze("App.Billing.Empty", Source));

        Assert.Contains("has no public methods", exception.Message, StringComparison.Ordinal);
    }

    private const string VisualBasicSource = """
        Namespace Folha
            Public Module FuncoesFolha
                Public Function Dobro(x As Integer) As Integer
                    Return x * 2
                End Function
            End Module

            Public Structure Valor
                Public Function Centavos() As Integer
                    Return 0
                End Function
            End Structure
        End Namespace
        """;

    [Fact]
    public void VisualBasicModule_IsFoundByItsFullNameWithTheRootNamespace()
    {
        var analysis = TestCompilation.AnalyzeVisualBasic("App.Folha.FuncoesFolha", VisualBasicSource);

        Assert.Equal("App.Folha.FuncoesFolha", analysis.ClassName);
        Assert.True(analysis.IsStaticClass);
        Assert.Equal("Dobro", Assert.Single(analysis.Methods).Name);
    }

    [Fact]
    public void VisualBasicNameWithoutTheRootNamespace_SuggestsTheFullName()
    {
        var exception = Assert.Throws<AmberAnalysisException>(() =>
            TestCompilation.AnalyzeVisualBasic("Folha.FuncoesFolha", VisualBasicSource));

        Assert.Contains("Did you mean: App.Folha.FuncoesFolha?", exception.Message, StringComparison.Ordinal);
        Assert.Contains("root namespace 'App'", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void VisualBasicStructure_IsRejected()
    {
        var exception = Assert.Throws<AmberAnalysisException>(() =>
            TestCompilation.AnalyzeVisualBasic("App.Folha.Valor", VisualBasicSource));

        Assert.Contains("is a struct, not a class or module", exception.Message, StringComparison.Ordinal);
    }
}
