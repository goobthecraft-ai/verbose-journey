GALACTORIAN STYLUS - WPF STARTER PROJECT

Requirements:
- Windows 10 or Windows 11
- .NET 8 SDK (Windows)
- Visual Studio 2022 with the .NET desktop development workload, or the dotnet CLI

Build with Visual Studio:
1. Extract the ZIP.
2. Open GalactorianStylus.csproj.
3. Restore packages if prompted (there are no external NuGet dependencies).
4. Build > Build Solution.
5. Run.

Build with the command line:
  dotnet build GalactorianStylus.csproj -c Release

The project currently includes a drawing workspace, ink brush, stroke eraser,
color presets, background presets, layers, opacity, undo/redo, project save/open,
image import and PNG export.

This is an original application inspired by common digital-art workflows. It does
not include StylusX proprietary code or assets. This starter project has not been
compiled in this environment; build it on Windows with the .NET 8 SDK.
