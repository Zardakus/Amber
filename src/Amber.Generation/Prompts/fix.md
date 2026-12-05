Some of the tests you wrote don't work yet. Remember: these are characterization tests, so when a test disagrees with the code, the test is wrong and the code is right.

How to fix each test, by problem:

- **Does not compile**: fix the test so it compiles, using only members that exist in the code shown before. Keep the test's name and what it checks.
- **Fails**: keep the Arrange and Act sections exactly as they are, character for character. Change only the Assert section so it expects what the code actually did, as reported below.
- **Throws**: the code threw for that input, and that is its behavior. Keep the Arrange section as it is. In the Act section, wrap the same call in `var exception = Record.Exception(() => ...);`, then assert the exception's type in the Assert section.

{{Failures}}

Reply with exactly one ```csharp code block that contains only the corrected test methods: complete declarations with `[Fact]`, the same names, and the `// Arrange`, `// Act` and `// Assert` comments.
