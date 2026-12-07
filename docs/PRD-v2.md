# Amber: Product Requirements Document (v2, VB.NET)

> Status: Draft, for review
> Owner: Zardakus
> Repository: https://github.com/Zardakus/Amber
> Last updated: 2026-12-06
> Builds on: [PRD v1](PRD.md). Anything this document doesn't change stays as in v1.

## 1. Summary

v2 lets Amber characterize **VB.NET** code. Given a class or module in an SDK-style `.vbproj`, Amber analyzes it with Roslyn and writes **C#** xUnit tests that pin down its current behavior. Like v1, it never changes the code under analysis.

The tests stay in C#. The whole verification loop of v1 is reused as it is: sandbox, build and run, the Arrange/Act guard, fixes made without the LLM, quarantine and triviality gates. What v2 adds is reading VB: loading `.vbproj` files, classifying dependencies in VB code, and showing the model VB logic next to the C# shape of the API its tests call.

## 2. Motivation

- VB.NET is everywhere in Brazilian enterprise software (HR, payroll, ERP), and much of it has no tests. v1 listed it as the top priority for v2.
- The author works with C# and VB.NET legacy code every day.
- C# characterization tests are the natural safety net for a **VB-to-C# migration**. The tests are written against the API, not the language, so the same tests check the code before the rewrite (VB) and after it (C#).

## 3. Decisions (interview, 2026-12-06)

| Question | Decision | Rejected, and why |
|---|---|---|
| Language of the generated tests | **C#** | VB tests would need VB versions of the prompts, the Arrange/Act guard, the six triviality rules and the fixes made without the LLM. Models also write VB worse than C#. A `--test-language` flag would add both costs together. |
| Which VB projects | **SDK-style, .NET 8 or later**, as in v1 | .NET Framework (SDK-style `net48` or old-style `.vbproj`) is where most real VB legacy code lives, but it needs Windows-only test runs and, for old-style projects, Visual Studio's MSBuild. It is a release of its own. |
| Sample | **Port of `LegacyPayroll` to VB**, plus cases only VB has | A new domain loses the direct C# vs VB comparison. A mixed C#/VB solution blurs the two samples. |
| Late binding (`Option Strict Off`) | **Testable, with a warning** in the report | "Not testable" would skip much of VB legacy code, where `Option Strict Off` is the default (a new `dotnet new classlib -lang VB` project has it off). Repeated runs and quarantine still catch non-determinism. |

## 4. Goals and success criteria

v2 is **done** when:

1. `amber generate --project samples/LegacyPayrollVB/LegacyPayrollVB.vbproj --class <Class>` produces a C# test file whose tests compile and pass, plus a report that classifies every public method of the class or module.
2. `amber analyze` works on VB classes and modules: same categories, findings with the `.vb` file and line, VB signatures in the output.
3. CI is green on Ubuntu and Windows, including an end-to-end replay of the pipeline over the VB sample.
4. **No regression for C#.** The prompts for C# targets stay byte-for-byte the same, so every v1 recording still replays, and the v1 test suite passes unchanged.
5. The README has a VB section and an evaluation table with C# and VB side by side, from a live run.

## 5. Non-goals (v2)

| Out of scope | Reason / note |
|---|---|
| Tests written in VB | See section 3. The C# output can be its own test project next to the VB code. |
| .NET Framework, old-style `.vbproj` | Same limitation as v1. A candidate for v3, since that is where most VB legacy code is. |
| Mutation testing of VB code | Stryker.NET mutates C# and F# only. Its maintainers state that VB.NET support is not planned ([stryker-net#3666](https://github.com/stryker-mutator/stryker-net/issues/3666), which also reports a crash on solutions that contain a `.vbproj` under the .NET 10 SDK). |
| Seeing what a late-bound call reaches | Only known at run time. The report says which calls were not seen (6.2). |
| `My.Computer` in the sample | It exists only in Windows Forms projects (`net10.0-windows`, `UseWindowsForms`); a plain `net10.0` library doesn't have it. The rules still cover it (6.2); the cross-platform sample can't use it. |
| F# | No demand, different idioms. |

## 6. Functional requirements (changes from v1)

### 6.1 Input and invocation

- `--project` accepts a `.csproj` or a `.vbproj`. The language comes from the project Roslyn opens, not from the file extension alone.
- `--class` takes the full metadata name, **including the VB root namespace**, which VB adds to every type implicitly (`LegacyPayrollVB.Calculos.CalculadoraInss`). The "did you mean" suggestions already list full names.
- A VB **`Module`** is accepted like a class and treated like a C# `static class`: its members are `Shared`, there is no construction to analyze, and tests call `Module.Method()`. Roslyn reports a module as `TypeKind.Module` with `IsStatic = false`, so this needs explicit handling.
- `Sub` and `Function` are both ordinary methods, so method selection (public, ordinary, not abstract) doesn't change.
- Preconditions don't change: SDK-style, .NET 8 or later, the project builds. A `-windows` target framework is accepted as in v1, but then its tests only run on Windows.

### 6.2 Dependency classification

**One walker for both languages.** v1 walks C# syntax nodes (`ObjectCreationExpression`, `SimpleName`, constructor initializers). v2 walks the **`IOperation`** tree instead, which Roslyn builds for both languages with the same shape. The spike (section 14) showed that VB's runtime functions resolve to ordinary symbols there: `Now` is `Microsoft.VisualBasic.DateAndTime.Now`, `Rnd` is `VBMath.Rnd`, `Dir` is `FileSystem.Dir`, `Environ` is `Interaction.Environ`. A field's `As New List(Of String)` becomes an `IFieldInitializerOperation`. One walker also follows calls that cross languages, such as a C# class calling into a referenced VB project. The rewrite comes first and must keep every v1 classifier test passing.

The walker must start from the **block**, not the declaring syntax: in VB a method's or type's declaring syntax is only its header (`MethodStatementSyntax`, `ClassStatementSyntax`), and the body lives in its parent block.

**New rules for the VB runtime and `My`,** added to the existing rule ids where they fit:

| Rule | Adds |
|---|---|
| `clock` | `DateAndTime.Now`/`Today`/`TimeOfDay`/`Timer`/`DateString`/`TimeString`, `My.Computer.Clock` (`Microsoft.VisualBasic.Devices.Clock.*`) |
| `filesystem` | `Microsoft.VisualBasic.FileSystem.*` (`FileOpen`, `Dir`, `Kill`, `PrintLine`, …), `My.Computer.FileSystem` (`Microsoft.VisualBasic.MyServices.FileSystemProxy.*`) and the `Microsoft.VisualBasic.FileIO.FileSystem.*` it wraps, which any project can call |
| `randomness` | `VBMath.Rnd`, `VBMath.Randomize` |
| `environment` | `Interaction.Environ`, `Interaction.Command` |
| `process` | `Interaction.Shell`, `Interaction.AppActivate` |
| `registry` | `Interaction.GetSetting`/`SaveSetting`/`DeleteSetting`/`GetAllSettings` (they use the registry), `My.Computer.Registry` (`Microsoft.VisualBasic.MyServices.RegistryProxy.*`) |
| `network` | `My.Computer.Network` (`Microsoft.VisualBasic.Devices.Network.*`) |
| `configuration` | `My.Settings` (see open items: the generated `MySettings` derives from `ApplicationSettingsBase`, and v1 member rules don't match base types) |
| `user-input` (new) | `Interaction.MsgBox`, `Interaction.InputBox`: they wait for a person |
| `com` (new) | `Interaction.CreateObject`, `Interaction.GetObject`: they start or attach to COM servers |

Each new pattern gets a test, as in v1.

**Late binding.** A late-bound call (`valor.Length` on an `Object` under `Option Strict Off`) shows up as an `IDynamic*Operation`. The method stays **testable**. The finding becomes a **warning**, a new report entry separate from the dependencies, with the call and its line, for example: "late-bound call `valor.Length` at `Cadastro/Dependentes.vb:42`: the classification cannot see what it calls". The walker can't follow such a call any further. C# `dynamic` produces the same operations, so C# gets the warning too.

### 6.3 Prompt context

For a VB target, each batch prompt shows:

- **The class under test in VB**: the methods in the batch with their bodies, the rest as signatures. This is the logic the model has to trace. It needs a VB skeleton renderer, because v1's is a C# syntax rewriter.
- **The C# view of the API the tests call**: the class's public members and the referenced types' construction surfaces, rendered with Roslyn's C# symbol display. That display works on VB symbols. In the spike, `Public Function Soma(ByRef total As Integer, Optional incremento As Integer = 1) As Integer` in a module came out as `public static int Soma(ref int total, int incremento = 1)`. The model reads VB logic but writes C# calls, and showing it the C# shape saves compile-fix rounds.

The C# view must handle what C# sees differently:

| VB | In the C# view |
|---|---|
| `Module` | `static class`, members `static` |
| `ByRef`, `Optional` | `ref`, optional parameter (the spike compiled both from C#) |
| `Default Property Item(i)` | indexer `this[int i]` |
| Parameterized property `Nome(i)` | `get_Nome(int i)` / `set_Nome(int i, string value)`. C# can't use it as a property (`CS1545`). The display prints it as an invalid `Nome[int i]`, so it needs its own rendering. |
| `Date`, `Integer`, `Single` | `DateTime`, `int`, `float` |
| Name casing | The declared casing. VB is case-insensitive, so the VB source may call `calcular` for `Calcular`, but C# must use `Calcular`. |

The **prompts for C# targets don't change** (success criterion 4). VB targets get one extra section in the system prompt. It says the code is VB.NET and the tests are C#, maps the constructs in the table above, and lists the VB semantics that change the values a test must predict:

- `CInt`/`CLng` round half to even (`CInt(2.5)` is `2`);
- `/` always divides as `Double`, `\` is integer division, `Mod` is the remainder;
- `=` treats a `Nothing` string as `""`, and `Len(Nothing)` is `0`;
- `Dim a(3)` has four elements;
- `And`/`Or` evaluate both sides, `AndAlso`/`OrElse` short-circuit;
- integer overflow throws `OverflowException` by default;
- `Mid`, `InStr` and the other string functions count from 1.

### 6.4 Generate, compile, run, fix loop

Unchanged, because the tests are C#. The sandbox's `ProjectReference` points to the `.vbproj`: the spike built a C# project against a VB one, calling a module, `ByRef`/`Optional` parameters, a default property and `get_`/`set_` accessors. Compiler errors about VB members (such as `CS1545`) go back to the model through the normal fix loop.

### 6.5 Output

- The test file stays `<Class>Tests.cs`.
- The reports name the target's language, show VB signatures, and point findings and warnings to `.vb` files.
- The JSON report gains `language` and `warnings`. Both are additive, and `schemaVersion` goes up.

### 6.6 Quality gates

1. **Triviality gate:** unchanged (the tests are C#).
2. **Coverage:** coverlet instruments IL, so VB assemblies work. Per-method coverage needs a change: v1 folds lambdas into their method by C# compiler names (`<Method>b__0_0`). VB names them `_Closure$__1-0` / `_Lambda$__0`, without the method name (spike). v2 assigns compiler-generated methods to their method by **source lines**: coverlet reports lines, and Roslyn knows each method's span. This works the same for both languages.
3. **Mutation:** `--mutation` on a VB target is reported as "not available for VB.NET (Stryker.NET mutates C# and F# only)". The run continues without it.

### 6.7 Limits and cost

Unchanged. VB is wordier than C# (`End If`, `As Integer`), and VB prompts carry the C# view too, so they are larger. The budget is checked with the VB evaluation (open items).

### 6.8 LLM providers

Unchanged: Gemini free tier, `gemini-4-hydrogen` by default, no cost.

## 7. Non-functional requirements

Unchanged, plus:

- **Platforms:** VB targets work on Windows and Linux. The VB compiler ships with the .NET SDK.
- **Dependencies:** Amber adds `Microsoft.CodeAnalysis.VisualBasic.Workspaces`, at the same version as the C# one, so `MSBuildWorkspace` can open `.vbproj` files. Amber itself stays C#.
- **Confidentiality:** the VB sample is written from scratch. No employer code.

## 8. Testing strategy and CI

1. **Unit tests:**
   - the `IOperation` walker, which must keep every v1 classifier test passing, plus VB cases for each new rule;
   - module resolution and the root namespace;
   - late-binding warnings in VB and C# `dynamic`;
   - the VB skeleton renderer and the C# view of VB symbols (snapshot tests with Verify: `ByRef`, `Optional`, default and parameterized properties, modules);
   - coverage mapping of VB lambdas.
2. **End-to-end replay** over `samples/LegacyPayrollVB`, with its recordings in `tests/recordings` next to the C# ones.
3. **Live evaluation:** the catalog covers both samples, and the table splits the results by language.

## 9. Sample: `samples/LegacyPayrollVB`

A port of `LegacyPayroll` to VB, written from scratch in the same legacy style and in Portuguese. Where the languages allow, the behavior is the same, so the C# and VB results can be compared. The project keeps VB's defaults (`Option Strict Off`, `Option Explicit On`, `Option Infer On`).

| Example | Exercises |
|---|---|
| `CalculadoraInss`, `CalculadoraIrrf` | Pure logic with brackets and rounding, plus VB's half-to-even `CInt`, `\` and `Mod` |
| `ServicoFerias(IRepositorioFuncionario)` | Interface dependency, mocked from C# |
| `ControlePonto` | `Now`/`Today` from the VB runtime: not testable |
| `ExportadorFolha` | `FileOpen`/`PrintLine` and `New SqlConnection`: not testable |
| `ValidadorCpf` | Exceptions, and VB string functions (`Mid`, `Len`, `Val`) |
| `GeradorMatricula` | `Rnd`/`Randomize` and `Guid.NewGuid`: not testable; `String.GetHashCode()`: quarantine |
| `FuncoesFolha` (new, a `Module`) | Module functions, `ByRef` and `Optional` parameters |
| `CadastroDependentes` (new) | Default and parameterized properties; a late-bound call: testable with a warning |

## 10. Distribution

The same package, `Zardakus.Amber`, and the same release workflow. The version number is an open item.

## 11. Architecture changes (indicative)

```diff
 src/Amber.Analysis
   Loading/ProjectLoader          + accepts .vbproj; language from the project
   DependencyClassifier           ~ walks IOperation, both languages; late-binding warnings
   ClassAnalyzer, TargetResolver  ~ modules; initializers through IOperation
   Context/ClassSkeletonRenderer  + VB renderer next to the C# one
+  Context/CSharpApiRenderer        C# view of VB symbols
   Rules/default-rules.json       + VB runtime and My rules, user-input, com
 src/Amber.Generation/Prompts
+  visualbasic.md                   extra system section for VB targets
 src/Amber.Verification
   Coverage/ClassCoverage         ~ compiler-generated methods mapped by source lines
   Mutation/MutationRunner        ~ skipped for VB targets
+samples/LegacyPayrollVB
```

## 12. Milestones

| Milestone | Scope | Estimate |
|---|---|---|
| **M5 Reading VB** | `IOperation` walker (C# parity first), `.vbproj` loading, modules, VB rules, late-binding warnings, the VB sample, `amber analyze` on it | 1–2 weeks |
| **M6 Generating for VB** | VB skeleton and C# view, VB prompt section, sandbox against a `.vbproj`, coverage mapping, mutation skip, E2E replay over the VB sample | 1–2 weeks |
| **M7 Evaluate and publish** | Live evaluation of both samples, README VB section and C# vs VB table (EN and PT), release | ~1 week |

## 13. Open items

- [ ] **Prompt shape for VB:** VB source plus the C# view (proposed), against the C# view alone. Decide on the live VB evaluation: convergence and compile-fix rounds.
- [ ] **The rest of the C# view:** events and `WithEvents`, optional parameters defaulting to `Nothing`, `Date` literals (`#1/1/2020#`), `Shared` members of classes.
- [ ] **`My.Settings`:** either let member rules match base types (`System.Configuration.ApplicationSettingsBase.*`), or document it as a gap.
- [ ] **Token budget for VB:** check that 200,000 still covers a class of about 15 methods.
- [ ] **Default model for VB:** `gemini-4-hydrogen` stays unless the VB evaluation shows otherwise.
- [ ] **Version number** of the v2 release.

## 14. Spike findings (2026-12-06)

Checked in a throwaway project before writing this document, with the .NET 10.0.404 SDK and Roslyn 5.12.0.

| Question | Finding |
|---|---|
| Defaults of a new VB library | `Option Strict Off`, `Option Explicit On`, `Option Infer On`. `RootNamespace` is the project name, and VB prepends it to every type. |
| `My.Computer` on `net10.0` | Not there: `error BC30456: 'Computer' is not a member of 'My'`. Setting `MyType` to `Windows` or `Console` fails too (`Microsoft.VisualBasic.Devices.Computer` is not defined). It works on `net10.0-windows` with `UseWindowsForms` and `MyType=WindowsForms`. |
| VB runtime calls in `IOperation` | `Now`, `Today` → `IPropertyReferenceOperation` on `DateAndTime`; `Rnd`, `Randomize`, `Dir`, `Environ` → `IInvocationOperation` on `VBMath`, `FileSystem`, `Interaction`. |
| Late binding | `valor.Length` on `Object` → `IDynamicMemberReferenceOperation`. |
| Field initializer `As New` | `IFieldInitializerOperation`. |
| Declaring syntax | VB types and methods point to their header (`ClassStatementSyntax`, `MethodStatementSyntax`); the body is in the parent block. |
| Modules | `TypeKind.Module`, `IsStatic = false`, `IsSealed = true`; members `IsStatic = true`. |
| C# display of VB symbols | Works, and prints module members as `static`. A parameterized property comes out as `Nome[int indice]`, which isn't valid C#. |
| C# calling VB | Builds: a module, `ref` for `ByRef`, a call without the `Optional` argument, a default property as an indexer, `get_Nome`/`set_Nome`. `c.Nome[0]` fails with `CS1545`. |
| VB lambdas | `ComLambda+_Closure$__` / `_Lambda$__2-0` and `ComLambda+_Closure$__1-0` / `_Lambda$__0`: the method name is not in them. |
