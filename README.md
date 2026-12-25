# Control Nodes — System and Installed Apps

A small C# / WinUI 3 prototype of the first two graph layers.

- **Layer 01 — System:** one permanent center node showing the current Windows computer name.
- **Layer 02 — Installed Apps:** nodes discovered from the Windows Programs and Features uninstall registry entries.

## Discovery

Press **Scan System** to read the current registry entries and validate executable paths. The scanner checks the 64-bit and 32-bit uninstall entries for both the machine and current user. Only entries with a real, existing `.exe` path in their `DisplayIcon` value are included.

This intentionally keeps the test small:
- No sample or preloaded application list.
- No scan results saved to disk.
- No file/folder nodes or deeper layers.
- Each scan reads Windows again.
- The system node is present even before the first scan.

This is the classic Control Panel / Programs and Features inventory. Some items such as device drivers, Windows components, and Store-only apps may not appear as runnable programs in this layer.

## Run

1. Open `ControlNodes.sln` in Visual Studio.
2. Select the **Unpackaged** launch profile.
3. Press **F5**, then click **Scan System**.

Requirements: Windows 10 version 19041 or newer, .NET 10 SDK, and the Visual Studio WinUI application development workload.
