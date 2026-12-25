# Neon Snake — Control Nodes demo

A small native Windows arcade game built with C# and WinUI 3. This is a throwaway demo to verify the app workflow, not a design decision for the eventual Control Nodes product.

## Run it

1. Open `ControlNodes.sln` in Visual Studio 2026.
2. Allow NuGet restore to finish.
3. Select the **Unpackaged** launch profile.
4. Press **F5**.

Requirements: Windows 10 version 19041 or newer, the .NET 10 SDK, and Visual Studio with the WinUI application development workload.

## Controls

- **Arrow keys** or **W A S D** — steer
- **Space** or **P** — pause / resume
- **R** — restart
- **Start / Resume** and **Pause** buttons are also available in the window.

Collect the glowing food, avoid the walls and your own tail, and try to beat your best score for the current session.

The game is self-contained: it does not scan, modify, or monitor anything on the PC.
