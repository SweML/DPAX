# Code formatting

- Format all code you write or modify, regardless of language. Apply the same formatting standard to code snippets you provide.
- Use the repository's configured formatter and style when available. Run CSharpier for C# and use the frontend's Prettier configuration for TypeScript, TSX, and other supported frontend files.
- Run the formatter on the affected files and verify the result before handing off. Follow the surrounding code and `.editorconfig` when the repository has no formatter for the language.
- After C# changes, restore `Dpax.slnx` as needed and run both CI checks from the repository root:
  - `dotnet csharpier check .`
  - `dotnet format Dpax.slnx --verify-no-changes --no-restore --severity warn`
- Resolve any formatting or analyzer issues introduced by the changes and rerun both checks. Apply these checks to EF Core migrations as well.
