# Control Nodes — Live Relationship Test

A minimal C# / WinUI 3 prototype.

It has two nodes:
- Roblox Player, discovered by scanning the current user's `%LOCALAPPDATA%\Roblox\Versions` folders for `RobloxPlayerBeta.exe`.
- NVIDIA display driver, discovered by reading the current Windows display-driver registry class.

The line between them is an intentionally simulated dependency for this test. It is not a real or detected Roblox dependency on NVIDIA.

## Data handling

- Nothing is preloaded from a sample dataset.
- Nothing is read from an app cache.
- Pressing **Scan System** performs fresh local registry and file-system reads.
- Scan results are held in the window only; the app does not write them to disk.

## Run

1. Open `ControlNodes.sln` in Visual Studio.
2. Select the **Unpackaged** launch profile.
3. Press **F5**, then click **Scan System**.

Requirements: Windows 10 version 19041 or newer, .NET 10 SDK, and the Visual Studio WinUI application development workload.
