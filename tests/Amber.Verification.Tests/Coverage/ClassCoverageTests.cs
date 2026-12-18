using Amber.Verification.Coverage;

namespace Amber.Verification.Tests.Coverage;

public class ClassCoverageTests
{
    /// <summary>The shape of coverlet.console 10's JSON report: module, file, class, method.</summary>
    private const string Report = """
        {
          "LegacyPayroll.dll": {
            "C:\\src\\Calc.cs": {
              "App.Calc": {
                "System.Decimal App.Calc::Total(System.Decimal)": {
                  "Lines": { "10": 3, "11": 3, "12": 0 },
                  "Branches": [ { "Line": 11, "Hits": 3 }, { "Line": 11, "Hits": 0 } ]
                },
                "System.Void App.Calc::.ctor()": {
                  "Lines": { "5": 1 },
                  "Branches": []
                }
              },
              "App.Calc/<>c": {
                "System.Boolean App.Calc/<>c::<Total>b__1_0(System.Int32)": {
                  "Lines": { "13": 2 },
                  "Branches": []
                }
              },
              "App.Other": {
                "System.Int32 App.Other::Run()": {
                  "Lines": { "20": 0 },
                  "Branches": []
                }
              }
            }
          }
        }
        """;

    [Fact]
    public void KeepsOnlyTheTargetClass_FoldingLambdasIntoTheirMethod()
    {
        var coverage = ClassCoverage.FromCoverletJson(Report, "App.Calc");

        Assert.NotNull(coverage);
        Assert.Equal((4, 5, 1, 2), (coverage.CoveredLines, coverage.TotalLines, coverage.CoveredBranches, coverage.TotalBranches));
        Assert.Equal(0.8, coverage.LineRate);
        Assert.Equal(0.5, coverage.BranchRate);

        var total = Assert.Single(coverage.Methods, m => m.Method == "Total(System.Decimal)");
        Assert.Equal((3, 4), (total.CoveredLines, total.TotalLines));
        Assert.Contains(coverage.Methods, m => m.Method == ".ctor()");
        Assert.DoesNotContain(coverage.Methods, m => m.Method.Contains("Run", StringComparison.Ordinal));
    }

    [Fact]
    public void UnknownClass_HasNoCoverage()
    {
        Assert.Null(ClassCoverage.FromCoverletJson(Report, "App.Missing"));
    }

    [Fact]
    public void ClassWithoutBranches_HasNoBranchRate()
    {
        Assert.Null(ClassCoverage.FromCoverletJson(Report, "App.Other")!.BranchRate);
    }

    /// <summary>
    /// What coverlet reports for Visual Basic: lambdas in <c>_Closure$__</c> classes, or as <c>_Lambda$__</c> methods of
    /// the class when they use <c>Me</c>, and iterators in <c>VB$StateMachine_</c> classes. Only the state machine
    /// carries its method's name. Here <c>Contar</c> has two overloads, each with a lambda.
    /// </summary>
    private const string VisualBasicReport = """
        {
          "LegacyPayrollVB.dll": {
            "C:\\src\\Folha.vb": {
              "App.Folha": {
                "System.Int32 App.Folha::Contar(System.Collections.Generic.List`1<System.Int32>)": {
                  "Lines": { "5": 1, "6": 1, "9": 1 },
                  "Branches": []
                },
                "System.Int32 App.Folha::Contar(System.Int32[])": {
                  "Lines": { "11": 1, "12": 1, "14": 1 },
                  "Branches": []
                },
                "System.Boolean App.Folha::_Lambda$__3-0(System.Int32)": {
                  "Lines": { "13": 0 },
                  "Branches": []
                },
                "System.Collections.Generic.IEnumerable`1<System.Int32> App.Folha::Listar()": {
                  "Lines": { "17": 1 },
                  "Branches": []
                }
              },
              "App.Folha/_Closure$__": {
                "System.Boolean App.Folha/_Closure$__::_Lambda$__1-0(System.Int32)": {
                  "Lines": { "7": 2, "8": 2 },
                  "Branches": [ { "Line": 7, "Hits": 2 }, { "Line": 7, "Hits": 0 } ]
                }
              },
              "App.Folha/VB$StateMachine_4_Listar": {
                "System.Boolean App.Folha/VB$StateMachine_4_Listar::MoveNext()": {
                  "Lines": { "18": 1, "19": 0 },
                  "Branches": []
                }
              },
              "App.Folha/Interna": {
                "System.Int32 App.Folha/Interna::Valor()": {
                  "Lines": { "30": 1 },
                  "Branches": []
                }
              }
            }
          }
        }
        """;

    [Fact]
    public void VisualBasicLambdas_FoldIntoTheMethodWhoseLinesEncloseThem()
    {
        var coverage = ClassCoverage.FromCoverletJson(VisualBasicReport, "App.Folha");

        Assert.NotNull(coverage);
        Assert.Equal(
            ["Contar(System.Collections.Generic.List`1<System.Int32>)", "Contar(System.Int32[])", "Listar()"],
            coverage.Methods.Select(m => m.Method));

        var list = coverage.Methods[0];
        Assert.Equal((5, 5, 1, 2), (list.CoveredLines, list.TotalLines, list.CoveredBranches, list.TotalBranches));
        var array = coverage.Methods[1];
        Assert.Equal((3, 4), (array.CoveredLines, array.TotalLines));
    }

    [Fact]
    public void VisualBasicStateMachine_FoldsIntoItsMethodByName()
    {
        var listar = Assert.Single(ClassCoverage.FromCoverletJson(VisualBasicReport, "App.Folha")!.Methods, m => m.Method == "Listar()");

        Assert.Equal((2, 3), (listar.CoveredLines, listar.TotalLines));
    }

    [Fact]
    public void NestedClassesWrittenInTheSource_AreNotPartOfTheClass()
    {
        var coverage = ClassCoverage.FromCoverletJson(VisualBasicReport, "App.Folha")!;

        Assert.Equal(12, coverage.TotalLines);
        Assert.DoesNotContain(coverage.Methods, m => m.Method.StartsWith("Valor", StringComparison.Ordinal));
    }
}
