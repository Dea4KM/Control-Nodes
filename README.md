# Control Nodes — interactive WinUI 3 sandbox

A native Windows desktop prototype built with C# and WinUI 3. This iteration is an interactive product sandbox: it demonstrates how the workspace, application inventory, relationship explorer and activity timeline could feel before connecting real Windows data sources.

## Current experience

- **Overview:** live demo metrics, quick navigation, a simulated scan action and a simulated installation action.
- **Applications:** searchable and filterable sample inventory with a detail inspector.
- **Relationships:** draggable nodes, selectable components, relationship filters, zoom control and reset layout.
- **Activity:** category-filtered timeline with generated sample events.
- **Global search:** enter a term in the top search box and press Enter to search the application catalogue.
- **Demo event:** add an in-memory sample event from the header.

## Important data notice

All application names, publishers, versions, file locations, counts, graph edges and activity entries are illustrative sample data. The app does **not** scan the computer, read the Windows registry, inspect files, monitor processes or collect telemetry. Simulated actions change only the in-memory demo state and are reset when the app closes.

## Technology

- C#
- .NET 10
- WinUI 3
- Windows App SDK 2.7.2
- Windows x64

## Run locally

Open `ControlNodes.sln` in Visual Studio 2026 with the **WinUI application development** workload and .NET 10 SDK installed. Select the x64 configuration and press **F5**.

Or use a Windows developer terminal:

```powershell
dotnet restore .\src\ControlNodes.App\ControlNodes.App.csproj --runtime win-x64
dotnet run --project .\src\ControlNodes.App\ControlNodes.App.csproj
```

The GitHub Actions workflow builds and publishes a self-contained Windows x64 preview artifact.

## Status

Interactive UI prototype. Real inventory collection, dependency verification, persistence, installation monitoring and production packaging are not implemented yet.
