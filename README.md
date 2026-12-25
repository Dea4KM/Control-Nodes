# BLOCK//DROP — Tetris

A small native Windows arcade game built with C# and WinUI 3. This is a throwaway demo to exercise the app workflow, not a design decision for the eventual Control Nodes product.

## Run it

1. Open `ControlNodes.sln` in Visual Studio 2026.
2. Allow NuGet restore to finish.
3. Select the **Unpackaged** launch profile.
4. Press **F5**.

Requirements: Windows 10 version 19041 or newer, the .NET 10 SDK, and Visual Studio with the WinUI application development workload.

## Controls

| Key | Action |
| --- | --- |
| ← / A, → / D | Move left / right |
| ↓ / S | Soft drop |
| ↑ / X | Rotate clockwise |
| Z | Rotate counter-clockwise |
| Space | Hard drop |
| C / Shift | Hold or swap the current piece |
| P | Pause / resume |
| R | Restart |
| Enter | Start / resume |

Fit the seven tetrominoes together, clear complete rows, and survive as the drop speed increases. The game uses a seven-piece random bag, a landing ghost, next-piece preview, hold slot, line and level tracking, and session-best score.

The game is self-contained: it does not scan, modify, or monitor anything on the PC.
