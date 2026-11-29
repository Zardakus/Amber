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

1. `dotnet tool install -g <package-id>`, followed by `amber generate` on `samples/LegacyPayroll`, produces a test file whose tests compile and pass, plus a report that classifies every public method of the class into the categories in section 6.2.
2. CI is green, including an end-to-end run of the full pipeline using recorded LLM responses (no API key).
3. The README shows a demo and a table of metrics from a live evaluation run: tests accepted, convergence rate, fixes made without the LLM, cost, and optionally the mutation score.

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
| Local models (Ollama, etc.) | May work through `IChatClient`, but it is not tested or supported. |
| Parallel batch processing | Batches run sequentially. This keeps budgets and logs simple. |

## 6. Functional requirements

### 6.1 Input and invocation

- The unit of input is **one class**. An optional `--method` filter restricts generation to one method.
- The class is processed in **batches of public methods**, which keeps prompts small and fixes local.

```
amber generate --project <path/to/Target.csproj> --class <Namespace.Type>
               [--method <Name>] [--output ./amber-output]
               [--provider anthropic|openai] [--model <id>]
               [--max-fix-rounds 3] [--max-tokens 200000]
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

The initial problematic-API list covers `DateTime.Now`/`UtcNow`/`Today`, `DateTimeOffset.Now`, `File.*`, `Directory.*`, `SqlConnection` and other `DbConnection` types, `new HttpClient`, `Environment.*`, `Random` without a seed, `Guid.NewGuid`, and `Thread.Sleep`. The list lives in a **configuration file**, not in code.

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
- the required test conventions: one `[Fact]` per test, **`// Arrange`, `// Act`, `// Assert` comments required**, and names in the form `Method_Scenario_ExpectedResult`.

Prompts are written in English. The LLM answers with **one fenced C# code block**, which Roslyn parses and validates. Amber does not use JSON or structured output for code.

### 6.4 Generate, compile, run, fix loop

All work happens in a **sandbox**, a test project generated by Amber in a temporary or `.amber/work/` directory:

- the target framework (TFM) matches the target project;
- **xUnit v3** and **NSubstitute** are pinned to versions chosen by Amber, not inherited from the user;
- a `ProjectReference` points to the target project;
- `dotnet build` and `dotnet test` run as subprocesses, with results read from the **TRX** logger.

Failure handling:

| Failure | Handling |
|---|---|
| Compilation error | Compiler diagnostics (code, line, message) go back to the LLM. |
| Assertion failure, **scalar** value (number, string, bool, etc.) | **Deterministic fix**: the *Actual* value replaces the expected literal. No LLM call and no token cost. |
| Assertion failure, complex value | Goes to the LLM with the observed values. |
| Method throws | Goes to the LLM. The expected fix is `Assert.Throws<T>(...)`. |

**Arrange/Act guard.** Every LLM-proposed fix to a test is compared with the previous version through the syntax tree. The **Arrange and Act blocks must stay syntactically identical**. Only the expected values in assertions may change, or a direct Act may become `Assert.Throws`. A fix that violates this is rejected and counts as a used round.

Once a test passes, it runs repeatedly (default 3 times) to detect non-determinism, and failing tests are quarantined (section 6.2).

### 6.5 Output

The Amber tool writes to only two places: the sandbox and `--output`. Under `--output`:

- `<Class>Tests.cs`, with only the tests that passed every gate;
- `report.md`, a human-readable report;
- `report.json`, a machine-readable report.

The report covers:

- each method's category (testable, not testable with reason and line, quarantined);
- accepted tests, and rejected tests with the reason (did not converge with the last error, trivial with the rule, guard violation);
- number of rounds per batch;
- fixes made without the LLM;
- tokens in and out per batch and in total;
- estimated cost;
- coverage, and the mutation score when `--mutation` is used.

The user copies the test file into their own test project.

### 6.6 Quality gates

1. **Mandatory static gate, inside the loop.** Each rule is a small Roslyn analyzer with its own unit tests. A test is rejected if:
   - it has no assertion;
   - it has a tautological assertion (`Assert.True(true)`, `Assert.Equal(x, x)`);
   - its only assertion is `NotNull` or `IsType` on the result;
   - its assertions do not depend on the result of the Act;
   - it duplicates another test (same Act with the same arguments).
2. **Coverage (coverlet).** Line and branch coverage of the target class, **informational only**.
3. **Mutation testing (Stryker.NET), opt-in** via `--mutation`. It runs once after the loop and the score is reported only. It can be cut to v1.1 if the schedule slips.

### 6.7 Limits and cost

- `--max-fix-rounds` (default **3**) per batch, covering compilation and assertion fixes. A test still failing after this is dropped as "did not converge".
- `--max-tokens` (default about **200k**, to be calibrated) per run. When the budget is reached, Amber **stops starting new batches**, finishes the current one, and delivers the partial result with the report. It does not abort.
- Token counts come from `UsageDetails` in Microsoft.Extensions.AI on every call.
- Cost is estimated from a **price table in a JSON configuration file**, keyed by model. For a model missing from the table, the report shows tokens only.
- `--dry-run` runs the analysis and classification, builds the prompts and estimates tokens, without calling the LLM.

### 6.8 LLM providers

- Amber uses the `IChatClient` abstraction (**Microsoft.Extensions.AI**).
- **Anthropic (Claude) is the primary provider.** Prompts are tuned and measured against it. The planned default model is `claude-opus-5-5` (USD 4 / 20 per million input/output tokens at the time of writing), configurable with `--model`. Note that thinking cannot be disabled on that model, so cost is controlled through the effort setting, which defaults to `medium`. Amber should set it explicitly.
- **OpenAI is supported** through the official `Microsoft.Extensions.AI.OpenAI` adapter, but prompts are not tuned for it. It can be cut to v1.1.
- A **replay client** (`IChatClient`) serves recorded responses for tests (section 8).
- API keys come from environment variables (`ANTHROPIC_API_KEY`, `OPENAI_API_KEY`) or user-secrets, and are never logged.
- A model refusal or an empty or unparseable response is treated as a failed round, not as a crash.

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
3. **Live evaluation, manual:** a GitHub Actions `workflow_dispatch` job (or a local run) against the real Claude API, with the key stored as a secret. It produces the metrics table for the README.

The CI runs on GitHub Actions, on Ubuntu (required) and Windows (see open items). It does build, test and `dotnet format --verify-no-changes`. A release workflow on `v*` tags packs and publishes to NuGet.org with SemVer.

## 9. Sample legacy project: `samples/LegacyPayroll`

The sample is written from scratch in a deliberately legacy style (long methods, nested `if`s, `decimal` rounding, magic numbers), with a fictional HR and payroll theme. It is designed as a **catalog with at least one case per branch**:

| Example class | Exercises |
|---|---|
| `CalculadoraInss`, `CalculadoraIrrf` | Pure logic with brackets and rounding (happy path, scalar fixes) |
| `ServicoFerias(IRepositorioFuncionario)` | Interface dependency, mocked with NSubstitute |
| `ControlePonto` (uses `DateTime.Now`) | Not testable, detected statically |
| `ExportadorFolha` (`File.WriteAllText`, `new SqlConnection`) | Not testable |
| `ValidadorCpf` (throws) | Characterization with `Assert.Throws` |
| `GeradorMatricula` (unseeded `Random`, `Guid.NewGuid`) | Not testable, detected statically |
| `GeradorMatricula.GerarMatricula` (`string.GetHashCode()`, which changes between processes) | Quarantine for non-determinism (no static rule catches it) |

The sample is both the E2E fixture and the README demo.

## 10. Distribution

- A **.NET global tool** (`PackAsTool`), command `amber`, published to NuGet.org by the release workflow.
- The package ID is prefixed (for example `Zardakus.Amber`). Its availability still has to be checked.
- There is no self-contained or AOT build, because the .NET SDK is required anyway and Roslyn/MSBuild do not trim well.

## 11. Proposed architecture (indicative)

```
src/Amber.Cli            command-line parsing, composition root
src/Amber.Core           pipeline orchestration, batches, budgets, report model
src/Amber.Analysis       MSBuildWorkspace loading, context extraction, dependency classifier
src/Amber.Generation     prompt building, IChatClient calls, response parsing
src/Amber.Verification   sandbox, build/test runner (TRX), Arrange/Act guard, triviality analyzers, scalar fixer
src/Amber.Reporting      Markdown / JSON report writers, price table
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
| **M1 Happy path** | Prompt, Claude via `IChatClient`, sandbox, build/test, `.cs` output, keeping only passing tests (no fix loop yet); replay client and first E2E test | 1–2 weeks |
| **M2 The loop** | Compile fixes, deterministic scalar fix, Arrange/Act guard, `Assert.Throws`, round and token limits, quarantine for non-determinism | 1–2 weeks |
| **M3 Quality and report** | Triviality analyzers, Markdown/JSON report with tokens and cost, coverlet coverage | ~1 week |
| **M4 Publish** | README (demo GIF, live evaluation metrics), `README.pt-BR.md`, NuGet release, OpenAI support, `--mutation` with Stryker | ~1 week |

OpenAI support and Stryker are the first items to cut. If time runs out, they move to **v1.1**.

## 13. Open items (calibration, not scope)

- [ ] Check that the NuGet package ID is available (`Zardakus.Amber` or an alternative).
- [ ] Confirm the default model and the effort level after the first evaluation, and fill in the initial price table.
- [ ] Calibrate the `--max-tokens` default and the number of repeated runs for non-determinism (start at 3) once M2 runs.
- [ ] Finalize the initial problematic-API list (section 6.2) in its configuration file.
- [ ] Decide whether the Windows CI job is required or optional after the first E2E test.

## 14. Roadmap after v1

- v1.1: whatever is cut from M4 (OpenAI, Stryker).
- v2: VB.NET support. Possible later: NUnit/MSTest dialects, whole-project mode, writing into an existing test project, parallel batches.
