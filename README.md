# Amber

[![CI](https://github.com/Zardakus/Amber/actions/workflows/ci.yml/badge.svg)](https://github.com/Zardakus/Amber/actions/workflows/ci.yml)

Amber is a .NET CLI that generates **characterization tests** (xUnit) for legacy C# code with an LLM. It never modifies the code it analyzes. When a generated test fails, Amber adjusts the assertion to the observed behavior, never the production code. It only delivers tests that compile, pass deterministically and assert something real.

> **Status: early development (milestone M3).** `amber analyze` classifies a class's methods without calling an LLM. `amber generate` asks the LLM for tests, then compiles, runs and fixes them in an isolated sandbox until they pass. The fix always goes to the assertion, never to the code. Trivial tests are rejected, and every run writes a Markdown and a JSON report with coverage. Packaging as a `dotnet tool` comes in M4. See the [product requirements](docs/PRD.md) for the full plan.

Requires the .NET 10 SDK.

## `amber analyze`: what can be tested, and why not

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

## `amber generate`: tests that compile and pass

Amber runs at zero cost by default, on **Gemini's free tier**. Create a key at [aistudio.google.com/apikey](https://aistudio.google.com/apikey) (no billing needed) and store it:

```bash
dotnet user-secrets set GEMINI_API_KEY <key> --id amber-cli   # or export GEMINI_API_KEY=...
dotnet run --project src/Amber.Cli -- generate \
  --project samples/LegacyPayroll/LegacyPayroll.csproj \
  --class LegacyPayroll.Calculos.CalculadoraInss
```

The test file is written to `amber-output/<Class>Tests.cs`. Options: `--method`, `--output`, `--batch-size` (methods per prompt, default 3), `--keep-sandbox`, and for the model:

| Provider | How | Notes |
|---|---|---|
| `gemini` (default) | `GEMINI_API_KEY`; `--model` defaults to `gemini-4-hydrogen` | Free tier. **Google may use free-tier content to improve its products**: don't send code you can't share. |
| `ollama` | `--provider ollama --model <name>` (after `ollama pull <name>`) | Local and offline. Endpoint `http://localhost:11434/v1/`, change it with `--base-url`. |
| `anthropic` | `ANTHROPIC_API_KEY`; `--model` defaults to `claude-opus-5-5` | Paid API. |

`--effort Low|Medium|High|ExtraHigh` sets the reasoning effort for models that support it.

### How a failing test gets fixed

A characterization test records what the code does *today*, so when a test disagrees with the code, the test is what changes:

| What went wrong | What Amber does |
|---|---|
| `Assert.Equal(80m, result)` but the code returned `75.00` | Replaces the literal with the observed value. **No LLM call.** |
| `Assert.True` failed, or `Assert.IsType<A>` saw a `B` | Flips the assertion, or expects `B`. **No LLM call.** |
| The test does not compile, the code threw, or the value isn't a simple literal | Asks the LLM to fix it, continuing the same conversation. |
| The LLM's fix changes the test's inputs (Arrange) or the call (Act) | **Refused** by the Arrange/Act guard: only the Assert may change, or the call may be wrapped in `Record.Exception` when it throws. |
| A corrected value changes on the next run, or a test fails under another culture | **Quarantined** as non-deterministic or culture-dependent, and never delivered. |

Limits: `--max-fix-rounds` (LLM fix requests per batch, default 3), `--max-tokens` (budget for the run, default 200,000; when it runs out, no new batch or fix starts, and what already passed is still delivered), `--runs` (how many times a test must pass, in separate processes, default 3).

### Tests that assert nothing are rejected

A test that passes without characterizing anything is worse than no test. Before any build, and again after the fix loop, each test goes through six syntax checks. A test is rejected if it has no `// Act`/`// Assert` markers, has no assertion, has only constant assertions (`Assert.True(true)`, `Assert.Equal(x, x)`), only checks null or type, never reads what the Act produced, or repeats another test's Arrange and Act. The report names the rule.

### The report

Next to `<Class>Tests.cs`, every run writes `<Class>Tests.report.md` and `<Class>Tests.report.json`, even when nothing was delivered. Example from the sample:

| | |
|---|---|
| Methods | 4 (1 testable, 3 not testable without refactoring) |
| Tests | 6 generated, **6 delivered** |
| Coverage | lines 44% (11/25), branches 66.7% (4/6) |
| Tokens | 886 in, 860 out (1,746 of 200,000 budget) |

The report also lists why each untestable method is untestable (`clock: DateTime.Today at Ponto/ControlePonto.cs:43 (via ObterHoje)`), what happened to every rejected or quarantined test, and the coverage of each method. Coverage is measured with [coverlet](https://github.com/coverlet-coverage/coverlet), installed on first use; `--no-coverage` skips it.

### Recording and replaying LLM calls

`AMBER_LLM_MODE` switches how the model is reached, and `AMBER_RECORDINGS_DIR` says where replies are kept:

| Mode | What happens |
|---|---|
| `live` (default) | Calls the API. |
| `record` | Calls the API and saves each request and reply as JSON. |
| `replay` | Answers only from saved replies: no API key, no cost. CI runs the end-to-end tests this way. |

A recording is keyed by a hash of the exact request. Changing a prompt changes the hash on purpose, so the old reply is not reused for a new prompt.

## Repository layout

| Path | What |
|---|---|
| `src/Amber.Cli` | Command-line entry point (`amber`) |
| `src/Amber.Analysis` | Roslyn/MSBuild loading, dependency classification, prompt context |
| `src/Amber.Generation` | Prompts, `IChatClient` setup (Microsoft.Extensions.AI: Gemini/Ollama via the OpenAI-compatible adapter, Anthropic SDK), record/replay, reply parsing |
| `src/Amber.Verification` | Sandbox project, build and test runs, assertion fixer, Arrange/Act guard, triviality gate, coverage |
| `src/Amber.Core` | The generate pipeline |
| `src/Amber.Reporting` | Markdown and JSON reports |
| `tests/` | Unit tests, integration tests over the sample, and end-to-end pipeline tests |
| `samples/LegacyPayroll` | Fictional legacy payroll code used as the demo and test fixture ([case catalog](samples/LegacyPayroll/README.md)) |
| `docs/PRD.md` | Product requirements |

## License

[MIT](LICENSE)
