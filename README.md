# Control Nodes — Live System Map

A small C# / WinUI 3 prototype of the first two graph layers.

- **Layer 01 — System:** one permanent center node showing the current Windows computer name and current Windows username.
- **Layer 02 — Installed Apps:** applications discovered from Windows Programs and Features uninstall registry entries, with an existing executable path.

## Graph display

Installed applications appear as small star-like points scattered irregularly around the System node. Full application names wrap onto additional lines instead of being shortened with ellipses. There is no orbit, circle, grid, or app-to-app connection.

A faint line from an application point to the System node means only that the application was discovered as installed on this PC. It does not mean that applications depend on each other.

Use the mouse wheel over the graph to zoom in and out. The graph keeps the point under the pointer anchored while zooming. Scrollbar sliders are hidden.

## Discovery

Press **Rescan** to read the current registry entries and validate executable paths. The scanner checks the 64-bit and 32-bit uninstall entries for both the machine and current user. Only entries with a real, existing `.exe` path in their `DisplayIcon` value are included.

- No sample or preloaded application list.
- No scan results saved to disk.
- No file/folder nodes or deeper layers.
- Each scan reads Windows again.
- The System node is present even before the first scan.

This is the classic Control Panel / Programs and Features inventory. Some items such as device drivers, Windows components, and Store-only apps may not appear as runnable programs in this layer.

## Run

1. Open `ControlNodes.sln` in Visual Studio.
2. Select the **Unpackaged** launch profile.
3. Press **F5**, then click **Rescan**.

Requirements: Windows 10 version 19041 or newer, .NET 10 SDK, and the Visual Studio WinUI application development workload.
