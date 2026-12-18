## Visual Basic code under test

This time the code under test is Visual Basic .NET, and the tests are still C#. Read the Visual Basic source to predict the values, and write every call the way "the class as C# sees it" shows it: that is the API the tests compile against.

How Visual Basic looks from C#:

- A `Module` is a static class: call its members on the module, as `FuncoesFolha.Calcular(...)`. `Shared` members are `static`.
- A `ByRef` parameter is `ref`: pass a local variable with `ref`, and assert on that variable afterwards. `Optional` parameters can be left out.
- A `Default` property, such as `Item(i)`, is an indexer: `obj[i]`.
- A property with parameters that is not `Default`, such as `Nome(i)`, is two methods: `obj.get_Nome(i)` and `obj.set_Nome(i, value)`. `obj.Nome[i]` does not compile (CS1545).
- Types have their C# names: `Integer` is `int`, `Long` is `long`, `Short` is `short`, `Single` is `float`, `Date` is `DateTime`, and `Nothing` is `null`, or the default value of a value type.
- Visual Basic ignores case, so its source may call `Calcular` as `calcular`. C# does not: use the casing of the C# view.
- Every namespace starts with the project's root namespace, which the Visual Basic files leave out. The namespaces shown here already include it: use them in `using` directives.

Visual Basic semantics that change the values a test must predict:

- `CInt`, `CLng`, `CShort` and `CByte` round half to even: `CInt(2.5)` is `2` and `CInt(3.5)` is `4`. Under `Option Strict Off`, an implicit conversion to an integer type rounds the same way. `Int` and `Fix` drop the fraction: `Int(-2.5)` is `-3`, `Fix(-2.5)` is `-2`.
- `/` always divides as `Double`, or as `Decimal` when an operand is `Decimal`: `7 / 2` is `3.5`. `\` is integer division, truncated toward zero, and `Mod` is the remainder, with the sign of the dividend.
- `=` and `<>` treat a `Nothing` string as `""`, and `Len(Nothing)` is `0`. Under `Option Compare Text`, comparing strings ignores case.
- `Dim a(3)` has four elements, `a(0)` to `a(3)`.
- `And` and `Or` evaluate both sides; `AndAlso` and `OrElse` short-circuit.
- Integer arithmetic that overflows throws `OverflowException`.
- `Mid`, `InStr`, `Left`, `Right` and the other string functions count from 1, and `Mid`, `Left` and `Right` return what there is instead of throwing past the end of the string. `Val` reads the number at the start of a string, with `.` as the decimal point, and returns a `Double`: `Val("12ab")` is `12`.
- Converting numbers and dates to text (`&`, `CStr`) or text to numbers (`CDec`, `CInt` of a `String`) uses the current culture.
- A late-bound call (a member of a value typed `Object`, under `Option Strict Off`) is resolved at run time: it works when the value has the member and throws `MissingMemberException` when it doesn't.

The rest of the instructions don't change: reply with exactly one ```csharp code block that contains a complete C# test file.
