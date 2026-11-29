# Amber

[![CI](https://github.com/Zardakus/Amber/actions/workflows/ci.yml/badge.svg)](https://github.com/Zardakus/Amber/actions/workflows/ci.yml)

Amber is a .NET CLI that generates **characterization tests** (xUnit) for legacy C# code with an LLM. It never modifies the code it analyzes. When a generated test fails, Amber adjusts the assertion to the observed behavior, never the production code. It only delivers tests that compile, pass deterministically and assert something real.

> **Status: early development (milestone M0).** Only `amber analyze` exists so far: it classifies a class's methods and builds the prompt context, without calling an LLM. See the [product requirements](docs/PRD.md) for the full plan.

## Try it

Requires the .NET 10 SDK.

```bash
dotnet run --project src/Amber.Cli -- analyze \
  --project samples/LegacyPayroll/LegacyPayroll.csproj \
  --class LegacyPayroll.Ponto.ControlePonto
```

```
Methods: 4 (1 testable, 3 not testable)
  [not testable] public string RegistrarEntrada(int funcionarioId)
                   clock: Reads the system clock: DateTime.Now at Ponto/ControlePonto.cs:9
  [not testable] public bool EstaAtrasado(TimeSpan horarioPrevisto)
                   clock: Reads the system clock: DateTime.Now at Ponto/ControlePonto.cs:15
  [not testable] public bool EhDiaUtil()
                   clock: Reads the system clock: DateTime.Today at Ponto/ControlePonto.cs:43 (via ObterHoje)
  [testable    ] public decimal CalcularHorasExtras(TimeSpan entrada, TimeSpan saida, TimeSpan jornada)
```

Options: `--method <name>`, `--context` (print the prompt context), `--format json`, `--rules <file>` (replace the [built-in dependency rules](src/Amber.Analysis/Rules/default-rules.json)).

## Repository layout

| Path | What |
|---|---|
| `src/Amber.Cli` | Command-line entry point (`amber`) |
| `src/Amber.Analysis` | Roslyn/MSBuild loading, dependency classification, prompt context |
| `tests/Amber.Analysis.Tests` | Unit tests (in-memory compilations) and integration tests over the sample |
| `samples/LegacyPayroll` | Fictional legacy payroll code used as the demo and test fixture ([case catalog](samples/LegacyPayroll/README.md)) |
| `docs/PRD.md` | Product requirements |

## License

[MIT](LICENSE)
