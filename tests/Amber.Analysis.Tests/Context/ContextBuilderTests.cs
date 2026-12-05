namespace Amber.Analysis.Tests.Context;

public class ContextBuilderTests
{
    private const string Source = """
        using System;
        using System.Collections.Generic;
        namespace App;

        public enum Status { Active = 1, Inactive = 2 }

        public class Employee
        {
            public Employee(string name) { Name = name; }
            public string Name { get; }
            public decimal Salary { get; set; }
            public Status Status { get; init; }
            public void Promote() { Salary *= 1.1m; }
        }

        public interface IEmployees
        {
            Employee Find(int id);
        }

        public class Payroll
        {
            private readonly IEmployees _employees;
            public Payroll(IEmployees employees) { _employees = employees; }

            public decimal Net(int id)
            {
                var employee = _employees.Find(id);
                return employee.Salary * 0.8m;
            }

            public string Describe(List<Employee> employees) => string.Join(",", employees);

            public int Count => 3;
        }
        """;

    [Fact]
    public void ClassSource_KeepsBodiesOnlyForTheBatch()
    {
        var context = TestCompilation.Analyze("App.Payroll", Source, method: "Net").Context!;

        Assert.Contains("return employee.Salary * 0.8m;", context.ClassSource, StringComparison.Ordinal);
        Assert.Contains("public Payroll(IEmployees employees);", context.ClassSource, StringComparison.Ordinal);
        Assert.Contains("public string Describe(List<Employee> employees);", context.ClassSource, StringComparison.Ordinal);
        Assert.DoesNotContain("string.Join", context.ClassSource, StringComparison.Ordinal);
        Assert.Contains("public int Count { get; }", context.ClassSource, StringComparison.Ordinal);
        Assert.Contains("namespace App;", context.ClassSource, StringComparison.Ordinal);
        Assert.Contains("using System.Collections.Generic;", context.ClassSource, StringComparison.Ordinal);
    }

    [Fact]
    public void ReferencedTypes_IncludeMockedInterfacesTheirSignatureTypesAndEnums()
    {
        var context = TestCompilation.Analyze("App.Payroll", Source, method: "Net").Context!;

        Assert.Equal(["App.Employee", "App.IEmployees", "App.Status"], context.ReferencedTypes.Select(t => t.FullName));
    }

    [Fact]
    public void ReferencedTypes_UnwrapGenericArguments_AndSkipBclTypes()
    {
        var context = TestCompilation.Analyze("App.Payroll", Source, method: "Describe").Context!;

        var names = context.ReferencedTypes.Select(t => t.FullName).ToList();
        Assert.Contains("App.Employee", names);
        Assert.DoesNotContain(names, n => n.StartsWith("System.", StringComparison.Ordinal));
    }

    [Fact]
    public void ClassSurface_ShowsConstructorsAndUsableAccessorsWithoutMethods()
    {
        var context = TestCompilation.Analyze("App.Payroll", Source, method: "Net").Context!;

        var employee = Assert.Single(context.ReferencedTypes, t => t.FullName == "App.Employee");
        Assert.Equal("class", employee.Kind);
        Assert.Contains("public Employee(string name);", employee.Source, StringComparison.Ordinal);
        Assert.Contains("public string Name { get; }", employee.Source, StringComparison.Ordinal);
        Assert.Contains("public decimal Salary { get; set; }", employee.Source, StringComparison.Ordinal);
        Assert.Contains("public Status Status { get; init; }", employee.Source, StringComparison.Ordinal);
        Assert.DoesNotContain("Promote", employee.Source, StringComparison.Ordinal);
    }

    [Fact]
    public void InterfaceAndEnumSurfaces_ListTheirMembers()
    {
        var context = TestCompilation.Analyze("App.Payroll", Source, method: "Net").Context!;

        var employees = Assert.Single(context.ReferencedTypes, t => t.FullName == "App.IEmployees");
        Assert.Contains("Employee Find(int id);", employees.Source, StringComparison.Ordinal);

        var status = Assert.Single(context.ReferencedTypes, t => t.FullName == "App.Status");
        Assert.Contains("Active = 1,", status.Source, StringComparison.Ordinal);
        Assert.Contains("Inactive = 2,", status.Source, StringComparison.Ordinal);
    }

    [Fact]
    public void NoTestableMethods_MeansNoContext()
    {
        var analysis = TestCompilation.Analyze("App.Clock", """
            namespace App;
            public class Clock { public System.DateTime Now() => System.DateTime.Now; }
            """);

        Assert.Null(analysis.Context);
    }
}
