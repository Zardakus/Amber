# LegacyPayrollVB (sample)

The Visual Basic port of [`LegacyPayroll`](../LegacyPayroll/README.md): the same **fictional** payroll/HR code, written from scratch in the same legacy style, plus cases only Visual Basic has. Where the languages allow, the behavior is the same as the C# sample, so the results of the two can be compared.

The project keeps the defaults of a new Visual Basic project, spelled out in `LegacyPayrollVB.vbproj`: `Option Strict Off`, `Option Explicit On`, `Option Infer On`. Its root namespace is `LegacyPayrollVB`, which Visual Basic adds to every type, so the full names that `--class` takes start with it (`LegacyPayrollVB.Calculos.CalculadoraInss`).

Identifiers are in **Portuguese on purpose**, as in the C# sample. All tax tables and rules here are made up for the demo. Do not use them in a real payroll.

It uses no `My.Computer`: that only exists in Windows Forms projects, and the sample builds on Linux and Windows.

## Case catalog

| Class | Method | Expected classification | Why |
|---|---|---|---|
| `CalculadoraInss` | `CalcularContribuicao`, `CalcularAliquotaEfetiva` | Testable | Pure logic with brackets and rounding |
| `CalculadoraInss` | `CalcularContribuicaoInteira` | Testable | `CInt` rounds half to even |
| `CalculadoraIrrf` | `CalcularImposto`, `DescreverFaixa` | Testable | Nested `If`s, magic numbers |
| `CalculadoraIrrf` | `DividirEmParcelas` | Testable | `\` (integer division) and `Mod`; throws on zero parcels |
| `ServicoFerias` | `CalcularDiasDeDireito`, `CalcularValorFerias` | Testable | Depends on `IRepositorioFuncionario`, mocked from C#; throws on missing data |
| `ControlePonto` | `RegistrarEntrada`, `EstaAtrasado` | Not testable | Reads `Now` from the Visual Basic runtime (`DateAndTime.Now`) |
| `ControlePonto` | `EhDiaUtil` | Not testable | Reads `Today` **through a private helper** (transitive detection) |
| `ControlePonto` | `CalcularHorasExtras` | Testable | Pure, in the same class as untestable methods |
| `ExportadorFolha` | `ExportarCsv` | Not testable | `FreeFile`/`FileOpen`/`PrintLine` write to the file system |
| `ExportadorFolha` | `ContarRegistrosExportados` | Not testable | Creates a `SqlConnection` |
| `ExportadorFolha` | `MontarLinhaCsv` | Testable | Pure formatting |
| `ValidadorCpf` (`Shared` methods) | `RemoverMascara`, `EhValido`, `Formatar` | Testable | Exceptions; `Len`, `Mid` and `Val`, which count from 1 |
| `GeradorMatricula` | `GerarSenhaProvisoria`, `GerarProtocolo` | Not testable | `Randomize`/`Rnd`, `Guid.NewGuid` |
| `GeradorMatricula` | `GerarMatricula` | Testable statically, then **quarantined** at run time | `String.GetHashCode()` changes between processes |
| `FuncoesFolha` (`Module`) | `ArredondarValor`, `AcumularDesconto`, `MinutosParaHoras`, `ContarDiasUteis` | Testable | Module functions, `ByRef` and `Optional` parameters, `/` as `Double` division, `CInt` |
| `FuncoesFolha` (`Module`) | `SomarAcimaDe` | Testable | A lambda (`Function(v)`), which compiles to a `_Closure$__` class: coverage counts it in its method by source lines |
| `CadastroDependentes` | `Adicionar`, `Quantidade`, `ContarMenoresDe` | Testable | A default property (`Item`) and a parameterized one (`Idade`) |
| `CadastroDependentes` | `TamanhoDoDocumento` | Testable, **with a warning** | `documento.Length` on an `Object` is late-bound: the analysis can't see what it calls |
