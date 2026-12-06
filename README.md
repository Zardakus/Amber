# Amber

[![CI](https://github.com/Zardakus/Amber/actions/workflows/ci.yml/badge.svg)](https://github.com/Zardakus/Amber/actions/workflows/ci.yml) [![NuGet](https://img.shields.io/nuget/v/Zardakus.Amber)](https://www.nuget.org/packages/Zardakus.Amber)

**English** · [Português](README.pt-BR.md)

Amber is a .NET CLI that generates **characterization tests** (xUnit) for legacy C# code with an LLM. It never modifies the code it analyzes. When a generated test fails, Amber adjusts the assertion to the observed behavior, never the production code. It only delivers tests that compile, pass deterministically and assert something real.

<p align="center"><img src="docs/demo.svg" alt="amber generate on ServicoFerias: 16 tests delivered, 100% line and branch coverage, mutation score 80.6%"></p>

## Why

Before you refactor or migrate a legacy class, you want a safety net: tests that record what the code does *today*, right or wrong. Writing them by hand is slow. Asking an LLM is fast, but its tests often don't compile, assert what the model *thinks* the code should do, or assert nothing at all.

Amber keeps the LLM and adds what it lacks. It compiles and runs every test in a sandbox, corrects failing assertions to the observed value, refuses fixes that change a test's inputs, and drops tests that are trivial, flaky or culture-dependent. It also tells you which methods can't be tested without refactoring, and why.

## Install

```bash
dotnet tool install -g Zardakus.Amber
```

Requires the .NET 10 SDK. The analyzed project must be SDK-style and target .NET 8 or later. To run your own changes instead, use a clone: `dotnet run --project src/Amber.Cli -- <command>` runs the same CLI.

## Quick start

### `amber analyze`: what can be tested, and why not

```bash
amber analyze --project samples/LegacyPayroll/LegacyPayroll.csproj --class LegacyPayroll.Ponto.ControlePonto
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

No LLM is called. Options: `--method <name>`, `--context` (print the prompt context), `--format json`, `--rules <file>` (replace the [built-in dependency rules](src/Amber.Analysis/Rules/default-rules.json)).

### `amber generate`: tests that compile and pass

Amber runs at zero cost by default, on **Gemini's free tier**. Create a key at [aistudio.google.com/apikey](https://aistudio.google.com/apikey) (no billing needed) and store it:

```bash
dotnet user-secrets set GEMINI_API_KEY <key> --id amber-cli   # or export GEMINI_API_KEY=...
amber generate --project samples/LegacyPayroll/LegacyPayroll.csproj --class LegacyPayroll.Calculos.CalculadoraInss
```

The test file goes to `amber-output/<Class>Tests.cs`, with `<Class>Tests.report.md` and `.report.json` next to it. Copy the test file into your own test project. Add `--dry-run` to see the analysis and the estimated prompt size without calling the LLM, and `--mutation` to also measure the tests with Stryker.NET.

| Provider | How | Notes |
|---|---|---|
| `gemini` (default) | `GEMINI_API_KEY`; `--model` defaults to `gemini-4-hydrogen` | Free tier. **Google may use free-tier content to improve its products**: don't send code you can't share. |
| `ollama` | `--provider ollama --model <name>` (after `ollama pull <name>`) | Local and offline. Endpoint `http://localhost:11434/v1/`, change it with `--base-url`. |
| `anthropic` | `ANTHROPIC_API_KEY`; `--model` defaults to `claude-opus-5-5` | Paid API. |

Other options: `--method`, `--output`, `--batch-size` (methods per prompt, default 3), `--effort Low|Medium|High|ExtraHigh`, `--max-fix-rounds` (default 3), `--max-tokens` (default 200,000), `--runs` (default 3), `--no-coverage`, `--keep-sandbox`.

## Results

Amber on the whole sample with `gemini-4-hydrogen` (free tier). The model's replies come from a live run on 2026-11-29, recorded in [`tests/recordings`](tests/recordings) and replayed through the current pipeline, which measured coverage and mutation:

| Class | Testable methods | Tests generated | Delivered | Converged | Fixed without the LLM | Fixed by the LLM | Line coverage | Branch coverage | Mutation score | Tokens | Time |
|---|---|---|---|---|---|---|---|---|---|---|---|
| `CalculadoraInss` | 2/2 | 13 | 13 | 100% | 0 | 0 | 100% | 100% | 85.3% | 2,270 | 38s |
| `CalculadoraIrrf` | 2/2 | 13 | 13 | 100% | 0 | 0 | 100% | 100% | 86.4% | 2,385 | 33s |
| `ServicoFerias` | 2/2 | 16 | 16 | 100% | 0 | 0 | 100% | 100% | 80.6% | 4,397 | 49s |
| `ValidadorCpf` | 3/3 | 17 | 17 | 100% | 0 | 0 | 100% | 95.8% | 94.9% | 2,808 | 46s |
| `GeradorMatricula` | 1/3 | 5 | 5 | 100% | 0 | 0 | 36.4% | n/a | 33.3% | 1,692 | 40s |
| `ExportadorFolha` | 1/3 | 6 | 6 | 100% | 0 | 0 | 33.3% | 0% | 36.4% | 1,872 | 42s |
| `ControlePonto` | 1/4 | 6 | 6 | 100% | 0 | 0 | 44% | 66.7% | 44.4% | 1,746 | 1m 01s |
| **Total** | 12/19 | 76 | 76 | 100% | 0 | 0 | 81.8% | 93.6% | 79.8% | 17,170 | 5m 08s |

- **Every test Gemini wrote compiled and passed on the first try**, so this run needed no fixes. The fix loop and the Arrange/Act guard are exercised by end-to-end tests with hand-written replies ([`ScriptedPipelineTests`](tests/Amber.E2E.Tests/ScriptedPipelineTests.cs)).
- **Converged** is delivered tests over generated tests that assert something. Nothing was rejected as trivial, quarantined or left unconverged here.
- Coverage and mutation score count the methods Amber reports as not testable (they use the clock, files, a database or `Random`), which no generated test calls: that's why `GeradorMatricula`, `ExportadorFolha` and `ControlePonto` score low.
- Time is per class with replayed replies: building, running every test 3 times, coverage and mutation testing. A live run adds the model's latency.

Reproduce it at no cost, from the recorded replies:

```bash
AMBER_LLM_MODE=replay AMBER_RECORDINGS_DIR=tests/recordings dotnet run --project eval/Amber.Evaluation -c Release
```

The `Evaluate` workflow runs the same evaluation live against Gemini (manual trigger, `GEMINI_API_KEY` as a repository secret) and records the new replies.

## How it works

1. **Analyze** (Roslyn, no LLM). Each public method is classified as testable or not testable. A method that reads the clock, the file system, a database, the network, `app.config`, the registry, `Random` or `Guid.NewGuid`, or starts a process, directly or through private helpers, is reported with the rule, the symbol and the line. Interfaces it depends on are mocked with NSubstitute.
2. **Prompt** in batches of methods. The context has the methods' source, the class's shape, and the constructors of the types they use.
3. **Sandbox.** A temporary xUnit project references your project. Every test is built and run there, never in your repository.
4. **Fix** failing tests in the assertion only, as described below.
5. **Gate.** Trivial tests are rejected. Passing tests run again in new processes, the last time under another culture.
6. **Deliver** one merged test file, verified once more, plus the reports, with coverage (coverlet) and optionally the mutation score (Stryker.NET).

### How a failing test gets fixed

A characterization test records what the code does *today*, so when a test disagrees with the code, the test is what changes:

| What went wrong | What Amber does |
|---|---|
| `Assert.Equal(80m, result)` but the code returned `75.00` | Replaces the literal with the observed value. **No LLM call.** |
| `Assert.True` failed, or `Assert.IsType<A>` saw a `B` | Flips the assertion, or expects `B`. **No LLM call.** |
| The test does not compile, the code threw, or the value isn't a simple literal | Asks the LLM to fix it, continuing the same conversation. |
| The LLM's fix changes the test's inputs (Arrange) or the call (Act) | **Refused** by the Arrange/Act guard: only the Assert may change, or the call may be wrapped in `Record.Exception` when it throws. |
| A corrected value changes on the next run, or a test fails under another culture | **Quarantined** as non-deterministic or culture-dependent, and never delivered. |

Limits: `--max-fix-rounds` caps the LLM fix requests per batch. `--max-tokens` is the budget for the run: when it runs out, no new batch or fix starts, and what already passed is still delivered. `--runs` sets how many times a test must pass, in separate processes.

### Tests that assert nothing are rejected

A test that passes without characterizing anything is worse than no test. Before any build, and again after the fix loop, each test goes through six syntax checks. A test is rejected if it has no `// Act`/`// Assert` markers, has no assertion, has only constant assertions (`Assert.True(true)`, `Assert.Equal(x, x)`), only checks null or type, never reads what the Act produced, or repeats another test's Arrange and Act. The report names the rule.

### Coverage is not enough: mutation testing

Coverage says which lines ran, not whether a test would notice if they changed. With `--mutation`, Stryker.NET changes the class's code in small ways (`<=` to `<`, `/` to `*`, a block removed) and runs the delivered tests against each change. On `ServicoFerias`, the tests cover 100% of lines and branches, yet the report lists the changes no test noticed:

| Line | Mutation | Original | Replaced by |
|---|---|---|---|
| 24 | Equality mutation | `faltas <= 14` | `faltas < 14` |
| 25 | Equality mutation | `faltas <= 23` | `faltas < 23` |
| 44 | Arithmetic mutation | `dias / 3` | `dias * 3` |

No test sits on the absence brackets' boundaries (exactly 14 or 23 absences), and the one-third limit on sold vacation days can be changed without any test failing. That's where to add a test by hand before refactoring.

### The report

Every run writes `<Class>Tests.report.md` and `<Class>Tests.report.json`, even when nothing was delivered. They are rendered from one model, so they never disagree. Example from the sample:

| | |
|---|---|
| Methods | 4 (1 testable, 3 not testable without refactoring) |
| Tests | 6 generated, **6 delivered** |
| Coverage | lines 44% (11/25), branches 66.7% (4/6) |
| Tokens | 886 in, 860 out (1,746 of 200,000 budget) |

The report also lists why each untestable method is untestable (`clock: DateTime.Today at Ponto/ControlePonto.cs:43 (via ObterHoje)`), what happened to every rejected or quarantined test, and the coverage of each method. Here the untestable methods are what pulls coverage down. coverlet and Stryker.NET are installed into the temp folder on first use, at pinned versions; they never touch your global tools.

### Recording and replaying LLM calls

`AMBER_LLM_MODE` switches how the model is reached, and `AMBER_RECORDINGS_DIR` says where replies are kept:

| Mode | What happens |
|---|---|
| `live` (default) | Calls the API. |
| `record` | Calls the API and saves each request and reply as JSON. |
| `replay` | Answers only from saved replies: no API key, no cost. CI runs the end-to-end tests this way. |

A recording is keyed by a hash of the exact request. Changing a prompt changes the hash on purpose, so the old reply is not reused for a new prompt.

## Why the sample is in Portuguese

[`samples/LegacyPayroll`](samples/LegacyPayroll/README.md) is a fictional HR and payroll codebase written as legacy code: nested `if`s, magic numbers, `decimal` rounding, `DateTime.Now` in the middle of business logic. Its identifiers are in Portuguese (INSS, IRRF, férias, CPF) because that's what real Brazilian legacy code looks like, and because it shows that Amber doesn't depend on English names. Each class exercises one branch of the pipeline. The tax tables are made up: don't use them in a real payroll.

## Limitations

- C# and xUnit only. VB.NET is the first item after v1.
- One class at a time. A script around `--class` covers a whole project.
- SDK-style projects targeting .NET 8 or later. .NET Framework projects are not supported.
- Methods that depend on the clock, the file system and similar are reported, not faked: making them testable is a refactoring decision Amber leaves to you.
- Prompts are tuned for the default Gemini model. Other models work through the same interface, with quality that depends on the model.

## Repository layout

| Path | What |
|---|---|
| `src/Amber.Cli` | Command-line entry point (`amber`), packed as a .NET tool |
| `src/Amber.Analysis` | Roslyn/MSBuild loading, dependency classification, prompt context |
| `src/Amber.Generation` | Prompts, `IChatClient` setup (Microsoft.Extensions.AI: Gemini/Ollama via the OpenAI-compatible adapter, Anthropic SDK), record/replay, reply parsing |
| `src/Amber.Verification` | Sandbox project, build and test runs, assertion fixer, Arrange/Act guard, triviality gate, coverage, mutation testing |
| `src/Amber.Core` | The generate pipeline and `--dry-run` |
| `src/Amber.Reporting` | Markdown and JSON reports, the evaluation table |
| `eval/Amber.Evaluation` | Runs the pipeline over the whole sample and writes the metrics above |
| `tests/` | Unit tests, integration tests over the sample, and end-to-end pipeline tests with recorded replies |
| `samples/LegacyPayroll` | Fictional legacy payroll code used as the demo and test fixture ([case catalog](samples/LegacyPayroll/README.md)) |
| `docs/PRD.md` | Product requirements |

Releases are published by pushing a `vX.Y.Z` tag: the `Release` workflow tests, packs, smoke-tests the package and publishes it to NuGet.org with Trusted Publishing (no stored API key).

## License

[MIT](LICENSE)
