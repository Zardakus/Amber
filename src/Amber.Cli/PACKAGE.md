# Amber

Amber generates **characterization tests** (xUnit) for legacy C# code with an LLM. It never modifies the code it analyzes. When a generated test fails, Amber adjusts the assertion to the observed behavior, never the production code. It only delivers tests that compile, pass deterministically and assert something real.

```bash
dotnet tool install -g Zardakus.Amber

# Which methods can be tested, and why the others can't (no LLM call)
amber analyze --project src/Payroll/Payroll.csproj --class Payroll.Calculations.InssCalculator

# Generate, compile, run and fix tests in an isolated sandbox; write the test file and a report
amber generate --project src/Payroll/Payroll.csproj --class Payroll.Calculations.InssCalculator
```

- Runs at zero cost by default on **Gemini's free tier** (`GEMINI_API_KEY`). Ollama (local) and Anthropic are also supported.
- A failing test is fixed in its **assertion only**: deterministically from the observed value when possible, otherwise by the LLM. An Arrange/Act guard refuses fixes that change the test's inputs.
- Tests that assert nothing, and tests that are non-deterministic or culture-dependent, are rejected and never delivered.
- Every run writes a Markdown and a JSON report: why each untestable method is untestable, what happened to every test, line and branch coverage, tokens, and with `--mutation` the Stryker.NET mutation score.

Requires the .NET 10 SDK. The analyzed project must be SDK-style and target .NET 8 or later.

Documentation, demo and evaluation results: [github.com/Zardakus/Amber](https://github.com/Zardakus/Amber).
