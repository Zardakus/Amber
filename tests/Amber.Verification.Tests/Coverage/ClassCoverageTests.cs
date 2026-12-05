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
}
