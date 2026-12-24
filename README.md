# Control Nodes — WinUI 3 visual concept

This repository currently contains a small **native Windows desktop UI concept** built with C# and WinUI 3.

The purpose of this first demo is to establish a visual direction before implementing any real system inventory or monitoring features.

## What is included

- A dark, restrained desktop interface with a left navigation rail.
- An overview page with sample metric cards.
- An illustrative relationship map.
- A component inspector panel.
- A sample activity timeline.
- Small navigation and refresh interactions.

**All displayed names, counts, relationships, and events are fictional sample data. The demo does not scan or monitor the computer.**

## Technology

- C#
- .NET 10
- WinUI 3
- Windows App SDK 2.7.2
- Windows 10 version 2004 (build 19041) or later

## Run locally

Open `ControlNodes.sln` in Visual Studio 2026 with the **WinUI application development** workload installed, then select the x64 configuration.

Or build from a Windows developer terminal with the .NET 10 SDK:

```powershell
dotnet restore .\src\ControlNodes.App\ControlNodes.App.csproj
dotnet build .\src\ControlNodes.App\ControlNodes.App.csproj -c Debug
dotnet run --project .\src\ControlNodes.App\ControlNodes.App.csproj
```

This is an unpackaged development build. The project is configured for x64. The Windows App SDK is included self-contained for local execution.

## Design direction

The interface uses a dark graphite foundation, muted green-gray surfaces, fine borders, and a restrained lime accent. The intention is to feel like a precise desktop instrument rather than a web dashboard or a game launcher.

## Status

Visual concept only. No real inventory engine, dependency analysis, persistence, or filesystem monitoring has been implemented yet.
