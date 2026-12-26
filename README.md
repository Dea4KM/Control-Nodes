# Control Nodes — Live System Map

A C# / WinUI 3 prototype that maps the local Windows environment as a constellation-style graph.

## Graph layers

- **Layer 01 — System:** one permanent center node showing the current Windows computer name and Windows username.
- **Layer 02 — Installed Apps:** visible Programs and Features uninstall entries discovered from the 32-bit and 64-bit machine and current-user registry views.
- **Layer 03 — AppData folders:** directories discovered recursively under the current user's `AppData\Local`, `AppData\LocalLow`, and `AppData\Roaming` folders.

Layer 2 application nodes are rendered 25% larger than the original prototype. Their saved coordinates remain unchanged between scans.

Layer 3 contains directory nodes, not individual file nodes. Each directory is connected to its actual parent directory. A directory is also connected directly to a Layer 2 application when its path contains a sufficiently strong name match to that app. Unmatched directories remain in their real folder hierarchy and are not assigned invented app relationships.

The AppData inventory has a 5,000-directory safety limit shared across the three areas. The limit is distributed across Local, LocalLow, and Roaming so one large tree cannot prevent the other areas from being scanned. Inaccessible directories and reparse points (junctions or symbolic links) are skipped.

## Graph display

Applications and AppData folders appear as luminous points with floating labels. Connections use subtle curves and intermediate waypoints, with routes checked against label backgrounds. There is no orbit or fixed circular layout.

A connection from the System node to an application means only that the application was discovered as installed. It does not represent an application dependency.

Use the mouse wheel over the graph to zoom. The point under the cursor remains anchored while zooming. Drag to pan. Scrollbar sliders are hidden.

## Discovery and storage

- No sample or preloaded environment data.
- Every scan reads Windows again.
- Layer 2 application positions are saved to `%LOCALAPPDATA%\ControlNodes\application-layout.json`.
- Existing Layer 2 positions are preserved across scans and restarts.
- Layer 3 AppData nodes are discovered live and their positions are rebuilt for each scan; they are not added to the Layer 2 layout cache.
- AppData file contents are not read or uploaded. The graph shows directory names and full paths locally in tooltips.

The Layer 2 inventory is based on visible Programs and Features registry entries. Some Store apps, Windows components, or other software may not appear in that inventory.

## Run

1. Open `ControlNodes.sln` in Visual Studio.
2. Select the **Unpackaged** launch profile.
3. Press **F5**, then click **Rescan**.

Requirements: Windows 10 version 19041 or newer, .NET 10 SDK, and the Visual Studio WinUI application development workload.
