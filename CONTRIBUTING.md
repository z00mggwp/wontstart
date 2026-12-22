# Contributing

Build with `build.ps1 -Tests` and run `build\tests.exe`. The compiler of Windows knows C# 5, so no `$"..."` and no `?.`.

- `src/Pe.cs` reads program files, `src/Machine.cs` asks Windows, `src/Diagnosis.cs` puts both together.
- `Packages` in `src/Diagnosis.cs` knows which package brings a DLL.
- A new kind of problem needs a `Case` in `tests/Tests.cs`: how to make such a program, and which error code Windows gives.

For a false alarm, open an issue with the result and the name of the program. Do not attach the program.
