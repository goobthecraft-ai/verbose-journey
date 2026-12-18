# Build the Windows EXE online (no SDK installation)

1. Create a free GitHub account and choose **New repository**. Name it `GalactorianStylus`.
2. Extract this ZIP on your PC. Open the extracted `GalactorianStylus` folder and upload its **contents** to the new repository (including the hidden `.github` folder). You can use **Add file → Upload files** on GitHub.
3. Open the repository's **Actions** tab. If GitHub asks, enable workflows.
4. Select **Build Galactorian Stylus (Windows EXE)**, click **Run workflow**, then **Run workflow** again.
5. Wait for the run to finish. Open the completed run and download the `GalactorianStylus-Windows-x64` artifact. Extract that download; it contains `GalactorianStylus.exe`.

The workflow builds on a Windows runner and publishes a self-contained x64 Windows app. The EXE includes the .NET runtime. The first build may take a few minutes.
