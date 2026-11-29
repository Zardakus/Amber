# LegacyPayroll (sample)

A small, **fictional** payroll/HR codebase written in a deliberately legacy style: nullable reference types off, nested `if`s, magic numbers, `decimal` rounding, concrete infrastructure calls. It is Amber's demo and end-to-end fixture.

Identifiers are in **Portuguese on purpose**: real Brazilian legacy code looks like this (INSS, IRRF, férias, CPF), and it shows that Amber does not depend on English names. All tax tables and rules here are made up for the demo. Do not use them in a real payroll.

## Case catalog

Each class exists to exercise one or more branches of Amber's pipeline.

| Class | Method | Expected classification | Why |
|---|---|---|---|
| `CalculadoraInss` | `CalcularContribuicao`, `CalcularAliquotaEfetiva` | Testable | Pure logic with brackets and rounding |
| `CalculadoraIrrf` | `CalcularImposto`, `DescreverFaixa` | Testable | Nested `if`s, magic numbers |
| `ServicoFerias` | `CalcularDiasDeDireito`, `CalcularValorFerias` | Testable | Depends on `IRepositorioFuncionario`, which gets a mock; throws on missing data |
| `ControlePonto` | `RegistrarEntrada`, `EstaAtrasado` | Not testable | Reads `DateTime.Now` |
| `ControlePonto` | `EhDiaUtil` | Not testable | Reads `DateTime.Today` **through a private helper** (transitive detection) |
| `ControlePonto` | `CalcularHorasExtras` | Testable | Pure, in the same class as untestable methods |
| `ExportadorFolha` | `ExportarCsv` | Not testable | Writes to the file system |
| `ExportadorFolha` | `ContarRegistrosExportados` | Not testable | Creates a `SqlConnection` |
| `ExportadorFolha` | `MontarLinhaCsv` | Testable | Pure formatting |
| `ValidadorCpf` (static) | `RemoverMascara`, `EhValido`, `Formatar` | Testable | Static class; exceptions are characterized with `Assert.Throws` |
| `GeradorMatricula` | `GerarSenhaProvisoria`, `GerarProtocolo` | Not testable | Unseeded `Random`, `Guid.NewGuid` |
| `GeradorMatricula` | `GerarMatricula` | Testable statically, then **quarantined** at run time (M2) | `string.GetHashCode()` changes between processes, and no static rule catches it |
