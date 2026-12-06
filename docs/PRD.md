# Amber: Product Requirements Document (v1)

> Status: Draft, ready for implementation
> Owner: Zardakus
> Repository: https://github.com/Zardakus/Amber
> Last updated: 2026-11-29

## 1. Summary

Amber is a .NET CLI that generates **characterization tests** (xUnit) for existing C# code using an LLM. Given a class in a .NET project, Amber analyzes it with Roslyn, asks an LLM to write tests that capture the code's **current** behavior, compiles and runs them in an isolated sandbox, and iterates on failures. In a characterization test, a failing assertion means the *expectation* is wrong, never the production code. Amber only delivers tests that compile, pass deterministically, and assert something meaningful. It also reports, honestly, which methods it could not test and why.

Amber never modifies the code under analysis.

## 2. Problem and motivation

- Legacy code is risky to change without tests, and it is often hard to test. Writing characterization tests by hand is slow and repetitive.
- LLMs can write these tests, but unattended they "cheat". They change the inputs to make a test pass, they assert trivia such as `Assert.NotNull`, and they invent members that don't exist.
- The author already does this manually through a Claude Code skill (`/gerar-testes`), working in short batches and never touching production. Amber is the automated, standalone version of that workflow, with **deterministic guardrails** around the LLM.

Secondary goals: a strong public C# portfolio repository (clean code, tests, CI, a good README), and practice in applied generative-AI engineering: prompt design, evaluation, and cost control.

## 3. Users

- **Primary:** a .NET developer facing an untested legacy class who wants a safety net before refactoring or migrating it.
- **Secondary:** reviewers and recruiters who read the repository, the README demo and the published evaluation numbers.

## 4. Goals and success criteria

v1 is **done** when:

1. `dotnet tool install -g Zardakus.Amber`, followed by `amber generate` on `samples/LegacyPayroll`, produces a test file whose tests compile and pass, plus a report that classifies every public method of the class into the categories in section 6.2.
2. CI is green, including an end-to-end run of the full pipeline using recorded LLM responses (no API key).
3. The README shows a demo and a table of metrics from a live evaluation run: tests accepted, convergence rate, fixes made without the LLM, tokens used, and optionally the mutation score.

## 5. Non-goals (v1)

| Out of scope | Reason / note |
|---|---|
| VB.NET | **Top priority for v2.** Needs its own extractor, prompts and syntax guard. |
| NUnit / MSTest | xUnit only. A later "dialect" abstraction is possible. |
| IDE integration (VS / VS Code extension, analyzer + code fix) | A different product. The CLI is integrable as is. |
| Whole project / solution as input | A script around `--class` covers it short term. |
| Writing directly into an existing test project | Output goes to a separate directory (see 6.5). |
| Interception of statics/time (Microsoft Fakes, Pose, Harmony) | Fragile and partly commercial. Such methods are reported instead. |
| .NET Framework / non-SDK-style `.csproj` | Documented as a known limitation. |
| Stryker as a pass/fail gate | Reported only (see 6.6). |
| Automatic refactoring suggestions | Would break the "never touch production" principle. The report already gives the reason and line. |
| Tuning prompts for Ollama models | Ollama works through the same OpenAI-compatible adapter (6.8), but prompts are tuned for the default Gemini model only. |
| Parallel batch processing | Batches run sequentially. This keeps budgets and logs simple. |

## 6. Functional requirements

### 6.1 Input and invocation

- The unit of input is **one class**. An optional `--method` filter restricts generation to one method.
- The class is processed in **batches of public methods**, which keeps prompts small and fixes local.

```
amber generate --project <path/to/Target.csproj> --class <Namespace.Type>
               [--method <Name>] [--output ./amber-output]
               [--provider gemini|ollama|anthropic] [--model <id>] [--base-url <url>]
               [--effort Medium] [--batch-size 3] [--keep-sandbox]
               [--max-fix-rounds 3] [--max-tokens 200000] [--runs 3] [--no-coverage]
               [--mutation] [--dry-run]

amber analyze  --project <...> --class <...>     # context + classification, no LLM
```

Preconditions, checked before any LLM call. Amber exits early with a clear error if one fails:

- The target is an SDK-style project targeting **.NET 8 or later**.
- The target **restores and builds** successfully (it is loaded via `MSBuildWorkspace`).
- The class exists and has at least one public method.
- An API key is available for the selected provider (except with `--dry-run`).

### 6.2 Dependency classification (static, before the LLM)

A Roslyn analysis assigns each method to one category:

1. **Testable.** The method has no problematic dependencies, or only dependencies injected through interfaces or virtual members. Those are mocked with **NSubstitute**.
2. **Not testable without refactoring.** The method calls a configured list of problematic APIs, or uses `new` on a concrete infrastructure type. The method is skipped, and the report states the **reason and source line**.
3. **Quarantined (non-deterministic).** Detected at run time: a test that passes and fails across repeated runs (default 3 runs). It is never delivered.

The problematic-API list lives in a **configuration file** (`src/Amber.Analysis/Rules/default-rules.json`, replaced as a whole with `--rules <file>`), not in code. Each rule matches members (`System.IO.File.*` for a whole type) or constructions (`new` of a type or any type derived from it). The built-in rules are:

| Rule | Covers |
|---|---|
| `clock` | `DateTime.Now`/`UtcNow`/`Today`, `DateTimeOffset.Now`/`UtcNow`, `TimeProvider.System`, `Stopwatch` |
| `filesystem` | `File.*`, `Directory.*`, `Path.GetTempFileName`, `new FileStream`/`FileInfo`/`DirectoryInfo`/`FileSystemWatcher` |
| `database` | `new` of any `DbConnection` or `DbCommand` (so `SqlConnection` too), or of an EF Core or EF6 `DbContext` |
| `network` | `new HttpClient`/`WebClient`/`Socket`/`TcpClient`/`SmtpClient`, `WebRequest.*`, `Dns.*` |
| `environment` | `Environment` values that differ per machine or process (variables, machine and user name, current directory, tick count, process id, folders, command line, `Exit`), `Path.GetTempPath` |
| `configuration` | `ConfigurationManager.*` (`app.config`/`web.config`) |
| `registry` | `Registry.*`, `RegistryKey.*` |
| `process` | `Process.*`, `new Process` |
| `randomness` | `new Random()` without a seed, `Random.Shared`, `Guid.NewGuid`, `Path.GetRandomFileName`, `RandomNumberGenerator.*` |
| `timing` | `Thread.Sleep`, `Task.Delay`, `new Timer` (both) |
| `console` | `Console.Read`/`ReadLine`/`ReadKey`/`In` |

Deterministic members of the same types stay allowed: `Environment.NewLine`, `new Random(seed)`, `Path.Combine`.

### 6.3 Prompt context (Roslyn extraction)

Each batch prompt includes:

- the **full source** of the methods in the batch;
- a **skeleton** of the rest of the class: signatures without bodies, constructors, fields and properties;
- the **construction surface** of the referenced types (parameters, return types, constructor dependencies), **one level deep**: public constructors, settable or `init` properties, members of interfaces to be mocked, and enum values. Method bodies are never included;
- two narrow extensions of that level, because a test cannot be written without them:
  - the types in the member signatures of **mocked** interfaces and abstract classes (for example the `Funcionario` that `IRepositorioFuncionario.ObterPorId` returns), so the mock can be configured;
  - **enums** used by the referenced types' properties and constructors, because the model cannot guess their members;
- **no BCL or NuGet-package types**, which the model already knows;
- the classification from section 6.2, for example "depends on `IRepositorioFuncionario`: mock it with NSubstitute";
- the required test conventions: one `[Fact]` per test (no `[Theory]`), self-contained tests (no fields or helpers), **`// Arrange`, `// Act`, `// Assert` comments required**, an Act that is a single statement (`var result = ...`), exceptions captured in the Act with `var exception = Record.Exception(() => ...)` and checked in the Assert, and names in the form `Method_Scenario_ExpectedResult`. Self-contained tests let Amber drop one test without breaking the others.

Prompts are written in English. The LLM answers with **one fenced C# code block**, which Roslyn parses and validates. Amber does not use JSON or structured output for code.

### 6.4 Generate, compile, run, fix loop

All work happens in a **sandbox**, a test project generated by Amber in the system temporary directory (`<temp>/amber/<run id>/`, deleted afterwards unless `--keep-sandbox` is given):

- the target framework (TFM) matches the target project;
- **xUnit v3** and **NSubstitute** are pinned to versions chosen by Amber, not inherited from the user, and empty `Directory.Build.*` files stop MSBuild from importing anything above the sandbox;
- a `ProjectReference` points to the target project;
- `dotnet build` runs as a subprocess, and the built xUnit v3 test executable runs directly, with results read from its XML report (`-result-xml`: test, outcome, and the failure message with *Expected* and *Actual*).

Each batch's tests go into their own file and class (`<Class>Tests_Batch01`), so one batch never breaks another. Tests that do not compile are removed one by one, mapped from the compiler's line and column to their method, before the file is built again. At the end, the passing tests of every batch are merged into one `<Class>Tests` class, which is built and run once more before it is written to `--output`.

Failure handling:

| Failure | Handling |
|---|---|
| Compilation error | The test is set aside so the rest of the file still builds and runs; its compiler diagnostics (code, message) go back to the LLM. Unresolved `using`s are removed. |
| `Assert.Equal` with a **literal** expected value (number, string, char, bool, `null`) | **Deterministic fix**: the *Actual* value replaces the expected literal, read in the culture the tests ran under (xUnit renders numbers in it). No LLM call and no token cost. Truncated values (`···`) are left to the LLM. |
| `Assert.True`/`Assert.False` failure | Deterministic: the assertion is flipped. |
| `Assert.IsType<T>` saw another exception type | Deterministic: `T` becomes the observed type. |
| Assertion failure, complex value | Goes to the LLM with the failure message. |
| Method throws | Goes to the LLM. The expected fix wraps the Act in `Record.Exception(() => ...)` and asserts the exception type in the Assert. |

Fixes are found through the failure's stack trace (the failing line of the test file). The LLM fix **continues the conversation** (system, batch prompt, the model's own reply, then the fix request), so the model sees the code and what it wrote. One fix request per round covers every failing test of the batch.

**Arrange/Act guard.** Every LLM-proposed fix to a *failing* test is compared with the previous version through the syntax tree, token by token (formatting and comments don't count; string contents do). The **Arrange and Act blocks must stay identical**. Only the Assert section may change, or the Act's call may be wrapped in `Record.Exception` (or unwrapped, when it turns out not to throw). A fix that violates this is refused, and the test keeps failing until the rounds run out. Compile fixes are not guarded: a test that doesn't compile exercises nothing yet.

**Rounds.** `--max-fix-rounds` counts LLM fix requests per batch. Deterministic fixes don't count, but the loop stops after 10 build-run iterations either way.

**Quarantine.** A test whose deterministically fixed value changes on the next run is quarantined at once as non-deterministic. A test that converges must pass `--runs` times in total (default 3) in separate processes: the extra runs are once more under the machine's culture, and once under a culture with a different decimal separator (invariant culture if the machine uses `,`, `pt-BR` otherwise). A test that fails a rerun is quarantined as non-deterministic or culture-dependent, with the reason in the report.

### 6.5 Output

The Amber tool writes to only two places: the sandbox and `--output`. Under `--output`:

- `<Class>Tests.cs`, with only the tests that passed every gate;
- `<Class>Tests.report.md`, a human-readable report;
- `<Class>Tests.report.json`, a machine-readable report with a `schemaVersion`.

The reports are named after the test class so several classes can share one `--output`, and they are written even when no test is delivered (they explain why). Both are rendered from one model, so they never disagree. They cover:

- the run's settings (provider, model, effort, limits) and when it ran;
- each method's category (testable, or not testable with the rule, the symbol, the line and the call chain);
- per batch: generated and delivered tests, the names of the delivered ones, rejected tests with their kind (trivial with the rule, did not converge with the last problem and what each fix round did, budget reached, not run) and quarantined tests with the reason;
- fixes made without the LLM, LLM fix rounds, tests the LLM fixed, fixes the guard refused;
- tokens in and out per batch and in total, against the budget (no money: the project runs at zero cost, see 6.8);
- line and branch coverage of the class and of each method;
- with `--mutation`, the mutation score and every mutant the tests did not detect (line, mutator, original code and replacement), which points at behavior the tests don't pin down.

The user copies the test file into their own test project.

### 6.6 Quality gates

1. **Mandatory static gate, inside the loop** (`TrivialityGate`). Each rule is a small syntax check with its own unit tests; the first one that matches names the rejection. It runs on the model's first reply, before any build, so no fix round is spent on a test that asserts nothing, and again after the loop, because an LLM fix could weaken an assertion. A test is rejected if:
   - it has no `// Act` and `// Assert` markers (`NoSections`);
   - its Assert section has no assertion (`NoAssertion`); an NSubstitute check such as `repo.Received(1).Save(x)` counts as one;
   - every assertion is constant (`ConstantAssertion`): only literals, like `Assert.True(true)` or `Assert.Equal(1, 1)`, or the same expression on both sides, like `Assert.Equal(x, x)`;
   - it only checks null-ness or type (`TypeOrNullOnly`): `NotNull`, `IsType` and similar on a **returned value**, or only `NotNull`/`Null` on an exception captured with `Record.Exception` (that says it threw, not what). `Assert.IsType<ArgumentException>(exception)` is the exception's characterization and is kept;
   - no assertion reads what the Act produced (`IndependentOfAct`), or, for a `void` call, anything the Arrange set up;
   - it repeats an earlier test's Arrange and Act exactly (`Duplicate`).

   Format checks such as `Assert.Matches("^2020-[0-9]{5}$", result)` read the result and are kept: for code that is partly non-deterministic, they are the most a test can pin down.
2. **Coverage (coverlet), informational.** After delivery, the delivered tests run once more under `coverlet.console`, which instruments the sandbox's copy of the target assembly (never the user's build output). The tool is installed on first use into `<temp>/amber/tools` (`--no-coverage` skips it), and runs with `DOTNET_ROLL_FORWARD=Major` so a machine with only the .NET 10 runtime can use it. Line and branch coverage are reported for the class and per method, with lambdas folded into their method. A coverage failure is reported, never fatal.
3. **Mutation testing (Stryker.NET), opt-in** via `--mutation`. It runs once, last (Stryker leaves a mutated copy of the target assembly in the sandbox), and the score is reported only. Stryker.NET 5.2.0 is installed on first use like coverlet, and runs in the sandbox with its Microsoft.Testing.Platform runner (`--test-runner mtp`, needed for xUnit v3). Only the target class is mutated: each of its declarations is passed as a character span (`--mutate "**/File.cs{start..end}"`). The target framework is passed explicitly, because Stryker's project analysis can't read a TFM set in a `Directory.Build.props` (it then falls back to the .NET Framework MSBuild and fails). Stryker compiles the mutants in memory and swaps the assembly in the sandbox's output only: the user's source is never changed. The score is detected (killed or timed out) over valid mutants (detected, survived, not covered); compile errors and ignored mutants don't count.

### 6.7 Limits and cost

- `--max-fix-rounds` (default **3**): LLM fix requests per batch, for compilation and behavior fixes. Deterministic fixes are free. A test still failing after this is dropped as "did not converge", with its last problem and what happened in each round.
- `--max-tokens` (default **200,000**, calibrated in section 13) per run. When the budget is reached, Amber **stops starting new batches**, finishes the current one, and delivers the partial result with the report. It does not abort.
- Token counts come from `UsageDetails` in Microsoft.Extensions.AI on every call.
- The project runs at **zero cost** (see 6.8), so the report shows **tokens**, not money. An optional price table (JSON, keyed by model) can add an estimated cost for paid providers; a model missing from the table shows tokens only.
- `--dry-run` runs the analysis and classification, builds the prompts and estimates tokens, without calling the LLM.

### 6.8 LLM providers

- Amber uses the `IChatClient` abstraction (**Microsoft.Extensions.AI**).
- **Constraint: the project has no budget.** Every provider used for development, recordings, CI and the evaluation must be free. This replaces the original decision (Q7) of Claude as the primary provider.
- **Gemini, free tier, is the primary provider** (`--provider gemini`, default). It is reached through Google's OpenAI-compatible endpoint with the official `Microsoft.Extensions.AI.OpenAI` adapter. The free tier needs no billing. The default model is `gemini-4-hydrogen`, configurable with `--model`; prompts are tuned and measured against it. **On the free tier, Google may use the content to improve its products**: fine for the public sample, not for proprietary code. The README says so.
- **Ollama** (`--provider ollama --model <name>`) is the local, offline option, through the same OpenAI-compatible adapter (`http://localhost:11434/v1/`, `--base-url` to change it). It is supported but not tuned; quality depends on the local model.
- **Anthropic** (`--provider anthropic`, default model `claude-opus-5-5`, effort `Medium` set explicitly because that model always thinks) stays available through the official Anthropic SDK for users with a paid key. It is not used by the project itself.
- **Effort** is only sent when chosen with `--effort` (or set by the provider's defaults, as for Anthropic), because not every model accepts it.
- A **replay client** (`IChatClient`) serves recorded responses for tests (section 8).
- API keys come from environment variables (`GEMINI_API_KEY`, `ANTHROPIC_API_KEY`) or user-secrets (id `amber-cli`), and are never logged.
- A failed call (network, authentication, rate limit after the SDK's retries), a refusal, or an empty or unparseable response fails that batch, not the run. Batches that already produced tests still deliver them.

## 7. Non-functional requirements

- **Safety:** Amber never writes outside the sandbox and `--output`. The target project is only read and built.
- **Determinism:** with the replay client, the same input always produces the same output.
- **Platforms:** Windows and Linux. Amber requires the .NET SDK, because it runs `dotnet build`, `dotnet test` and MSBuild.
- **Code:** .NET 10 and modern C#, nullable enabled, warnings as errors, `dotnet format` enforced.
- **Language:** the code, CLI, messages, commits, prompts and the main README are in **English**, with a `README.pt-BR.md` linked from the top. `samples/LegacyPayroll` is **intentionally in Portuguese** (INSS, IRRF, férias, CPF), which is realistic Brazilian legacy code. The README explains this choice.
- **Confidentiality:** the repository contains no proprietary or employer code.
- **License:** MIT.

## 8. Testing strategy and CI

1. **Unit tests (fast, no LLM):** Roslyn context extractor, dependency classifier, Arrange/Act guard, each triviality analyzer, the deterministic scalar fix, token and cost accounting, and prompt construction (snapshot tests with **Verify**).
2. **End-to-end tests with replay, on every push:** the full pipeline over `samples/LegacyPayroll`, with a real sandbox, `dotnet build` and `dotnet test`, and LLM responses from `tests/recordings/`.
   - Recordings are keyed by a **hash of the normalized request**. Any prompt change invalidates them on purpose.
   - Record mode (`AMBER_LLM_MODE=record`) refreshes them.
   - A missing recording fails the test with a clear message naming the batch and the command to record it.
3. **Live evaluation, manual:** `eval/Amber.Evaluation` runs the generate pipeline on every class of the catalog, with coverage and mutation testing, and writes `evaluation.md`/`evaluation.json`: per class and in total, testable methods, tests generated and delivered, convergence (delivered over non-trivial generated), fixes with and without the LLM, line and branch coverage, mutation score, tokens and time. It reaches the model like the CLI (`AMBER_LLM_MODE`, `AMBER_RECORDINGS_DIR`, `GEMINI_API_KEY`), so the same command replays a recorded run at no cost. The `Evaluate` workflow (`workflow_dispatch`, `GEMINI_API_KEY` as a repository secret) runs it live in record mode, puts the table in the run summary and uploads the results and the recordings as an artifact. The README's table comes from it, replaying the live run recorded in `tests/recordings`, so anyone can reproduce it.

The CI runs on GitHub Actions, on Ubuntu (required) and Windows (see open items). It does build, test and `dotnet format --verify-no-changes`. The `Release` workflow runs on `v*` tags (SemVer, `v1.2.3` or `v1.2.3-beta.1`): it builds and tests with the tag's version, packs the tool, installs the package and runs it on the sample, publishes to NuGet.org and creates a GitHub release with the package attached. Publishing uses **NuGet Trusted Publishing** (GitHub OIDC exchanged for a one-hour key by `NuGet/login`), so no API key is stored; the repository needs a `NUGET_USER` secret (the nuget.org user name) and a trusted-publishing policy on nuget.org for `release.yml`.

## 9. Sample legacy project: `samples/LegacyPayroll`

The sample is written from scratch in a deliberately legacy style (long methods, nested `if`s, `decimal` rounding, magic numbers), with a fictional HR and payroll theme. It is designed as a **catalog with at least one case per branch**:

| Example class | Exercises |
|---|---|
| `CalculadoraInss`, `CalculadoraIrrf` | Pure logic with brackets and rounding (happy path, scalar fixes) |
| `ServicoFerias(IRepositorioFuncionario)` | Interface dependency, mocked with NSubstitute |
| `ControlePonto` (uses `DateTime.Now`) | Not testable, detected statically |
| `ExportadorFolha` (`File.WriteAllText`, `new SqlConnection`) | Not testable |
| `ValidadorCpf` (throws) | Exceptions characterized with `Record.Exception` |
| `GeradorMatricula` (unseeded `Random`, `Guid.NewGuid`) | Not testable, detected statically |
| `GeradorMatricula.GerarMatricula` (`string.GetHashCode()`, which changes between processes) | Quarantine for non-determinism (no static rule catches it) |

The sample is both the E2E fixture and the README demo.

## 10. Distribution

- A **.NET global tool** (`PackAsTool`), command `amber`, published to NuGet.org by the release workflow.
- The package ID is **`Zardakus.Amber`** (free on NuGet.org when checked, 2026-12-05). The package carries its own short README (`src/Amber.Cli/PACKAGE.md`) with absolute links, and only English satellite resources.
- There is no self-contained or AOT build, because the .NET SDK is required anyway and Roslyn/MSBuild do not trim well.

## 11. Proposed architecture (indicative)

```
src/Amber.Cli            command-line parsing, composition root
src/Amber.Core           pipeline orchestration, batches, budgets, report model
src/Amber.Analysis       MSBuildWorkspace loading, context extraction, dependency classifier
src/Amber.Generation     prompt building, IChatClient calls, response parsing
src/Amber.Verification   sandbox, build/test runner (xUnit XML), Arrange/Act guard, triviality analyzers, scalar fixer
src/Amber.Reporting      Markdown / JSON report writers, evaluation table
eval/Amber.Evaluation    the evaluation over the sample catalog (README metrics)
tests/Amber.*.Tests      unit tests
tests/Amber.E2E.Tests    replay-based end-to-end tests
tests/recordings/        recorded LLM responses
samples/LegacyPayroll    sample legacy project
```

## 12. Milestones

Each milestone is a vertical slice that is runnable and demonstrable on its own. The total is about 5 to 7 weeks.

| Milestone | Scope | Estimate |
|---|---|---|
| **M0 Skeleton** | Solution, CI (build/test/format), `samples/LegacyPayroll` catalog, `amber analyze` (context and classification, no LLM; the basis of `--dry-run`) | ~1 week |
| **M1 Happy path** | Prompt, Gemini (free tier) via `IChatClient`, sandbox, build/test, `.cs` output, keeping only passing tests (no fix loop yet); replay client and first E2E test | 1–2 weeks |
| **M2 The loop** | Compile fixes, deterministic scalar fix, Arrange/Act guard, exception fixes, round and token limits, quarantine for non-determinism | 1–2 weeks |
| **M3 Quality and report** | Triviality analyzers, Markdown/JSON report with tokens and cost, coverlet coverage | ~1 week |
| **M4 Publish** | README (animated demo, live evaluation metrics), `README.pt-BR.md`, NuGet release, `--mutation` with Stryker | ~1 week |

Stryker was the first item to cut if time ran out; it made it into M4.

## 13. Open items (calibration, not scope)

- [x] NuGet package ID: `Zardakus.Amber` is free (checked 2026-12-05).
- [x] Default Gemini model (confirmed 2026-12-06): **`gemini-4-hydrogen`** stays. Both models ran the evaluation live on the whole sample, once each:

  | Model | Classes with tests | Delivered | Line / branch coverage | Mutation score | Tokens | Time |
  |---|---|---|---|---|---|---|
  | `gemini-4-hydrogen` | 7 of 7 | 80 | 81.8% / 94.9% | 81.7% | 17,586 | 8m 34s |
  | `gemini-3.8-flash` | 6 of 7 | 56 | 78.0% / 93.9% | 78.7% | 14,307 | 33m 00s |

  `gemini-3.8-flash` wrote fewer tests per class (11 against 15 for `CalculadoraIrrf`, 12 against 16 for `ServicoFerias`), and its call for `CalculadoraInss` failed with `503 Service Unavailable`. Each class took 3.5 to 7.7 minutes with it, against 0.75 to 3 with `gemini-4-hydrogen`; the pipeline after the reply is the same, so the difference is the wait for the model. Both models delivered every test they wrote, with no fix round. Neither run hit a rate limit (14 requests, the largest 4.4k tokens). Google publishes no free-tier RPM, TPM or RPD for these two models: each project sees its own at `aistudio.google.com/rate-limit`. Both are free, and on both Google may use the content to improve its products.
- [x] `--max-tokens` and repeated runs (calibrated 2026-12-06): both defaults stay.
  - **200,000 tokens.** In the live run, one batch used 1.7k to 4.4k tokens (0.9k to 1.4k in, 0.7k to 3.0k out). A fix round resends the conversation and gets back only the corrected tests, so a batch whose every test needs all 3 fix rounds costs at most about 9 times a clean one: about 40k for the largest sample batch. The default covers a class of about 15 methods (5 batches) even in that worst case, and about 45 clean batches. Reaching it stops new batches without losing delivered tests.
  - **3 runs.** The first two run under the machine's culture and the last under one with a different decimal separator, so 3 is the fewest that keeps both a plain repeat and the culture check. None of the 212 tests delivered across the three full runs (the recorded run and both live runs) was quarantined: the clock and `Random`, where flakiness would come from, are excluded before the LLM.
- [x] Problematic-API list (finalized 2026-12-06, section 6.2). Added what legacy .NET code reaches for most and the first list missed: `ConfigurationManager`, the registry, `Process`, Entity Framework contexts, `WebRequest` and `SmtpClient`, `TimeProvider.System`, and the machine-specific `Environment`/`Path` members. Each new pattern has a test.
- [x] Windows CI job (decided 2026-12-06): **required**. Both jobs run with `fail-fast: false` and either one fails the workflow. Reasons: most legacy .NET users run Windows; the release workflow runs on Ubuntu only, so this job is the only Windows check before a release; and running both caught a bug only one OS showed (`912d40a`: a Windows path in a test that `Path.GetFileName` doesn't split on Linux). It costs about 4.5 minutes per run against 2 to 3 on Ubuntu, in parallel. `main` has no branch protection, so "required" means the CI turns red, not that GitHub blocks the merge.
- [x] Culture (decided in M2): tests run under the machine's culture, explicitly, and the last rerun uses a culture with a different decimal separator; a test whose result depends on the culture is quarantined (6.4), because it would fail on a machine or CI agent with another culture.
- [x] Refusals (accepted for v1, 2026-12-06): a refusal or content filter (`ChatFinishReason.ContentFilter`) fails only its batch, with "The model refused the request.", and the other batches still deliver (`ARefusal_FailsOnlyItsBatch`). For the optional Anthropic provider, its server-side refusal fallback (beta) stays off, because `IChatClient` doesn't expose it.

## 14. Roadmap after v1

- v1.1: a price table for paid providers (6.7), and whatever the first users ask for.
- v2: VB.NET support, specified in [PRD v2](PRD-v2.md). Possible later: NUnit/MSTest dialects, whole-project mode, writing into an existing test project, parallel batches.
