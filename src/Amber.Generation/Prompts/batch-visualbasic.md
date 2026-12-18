Write characterization tests for these methods of `{{ClassFullName}}`: {{MethodList}}.

{{ConstructionNotes}}

## Class under test, in Visual Basic

This is the logic to trace. Only the methods to test have their bodies; the rest of the class is shown as declarations.

```vb
{{ClassSource}}
```

## The class as C# sees it

The public API the tests call, with C# names and types. Write the calls exactly like this.

```csharp
{{CSharpView}}
```

## Types used by these methods, as C# sees them

```csharp
{{ReferencedTypes}}
```

Put the tests in `namespace {{TestNamespace}};`, in `public class {{TestClassName}}`.
