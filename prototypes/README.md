# Zoom Lab

This is an isolated browser prototype. It does not change or get loaded by the WinUI application.

## Run it

1. Pull the latest `main` branch.
2. Open the repository folder in File Explorer.
3. Open `prototypes/zoom-lab.html directly in a browser. No Visual Studio build is required.

## Controls

- Mouse wheel: zoom toward the pointer.
- Drag: pan around the graph.
- Double-click or Reset: restore the starting view.
- Smoothing: adjust how quickly the camera catches up to the requested position and zoom.
- Plus/minus: zoom around the center of the view.

The graph uses sample labels and positions only. It does not scan or read the computer.

The prototype uses one animation loop and eases a single camera state. Wheel input updates a target camera; it does not start a new animation for every wheel event. This is the behavior to evaluate before porting the camera model into WinUI.
