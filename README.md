# Galactorian Stylus

An original Windows 11 drawing application written in C# and WPF. It is independently implemented and does not modify StylusX or its licensing system.

## Current implemented features
- Drawing with mouse, touch, and supported Windows pen devices through WPF InkCanvas
- Pressure-aware ink input where supported by the device/driver
- Brush colour, size, and highlighter mode
- Stroke eraser
- Multiple drawing layers, layer selection, ordering, and opacity
- Clear selected layer
- Undo/redo history snapshots for supported drawing and layer operations
- Import PNG/JPEG/BMP/GIF/TIFF as a document background
- Save/open native `.gstylus` project files, including layers and imported background image
- Export flattened artwork to PNG
- Canvas background presets

## Build on Windows 11
1. Install the .NET 8 SDK.
2. Open this folder in Visual Studio 2022 or a terminal.
3. Run `dotnet build -c Release`.
4. To publish a standalone x64 app:

   `dotnet publish -c Release -r win-x64 --self-contained true /p:PublishSingleFile=true`

The executable is produced in `bin/Release/net8.0-windows/win-x64/publish/`.

## Important limitations
This is a working drawing-editor foundation, not a complete StylusX-equivalent product. Advanced brush-engine features, PSD/PSB interoperability, masks, blend modes, selections/transforms, liquify, animation timeline, MP4 export, and session recording are not implemented yet. The source has not been compiled or tested on Windows in this environment; build and test it on Windows before relying on it.
