# Zoom Lab

This is an isolated browser prototype. It does not change or get loaded by the WinUI application.

## Run it

1. Pull the latest `main` branch.
2. Open the repository folder in File Explorer.
3. Open `prototypes/zoom-lab.html` directly in a browser. No Visual Studio build is required.

## Controls

- Mouse wheel: zoom toward the pointer.
- Drag: pan around the graph.
- Double-click or Reset: restore the starting view.
- Smoothing: adjust how quickly the camera catches up to the requested position and zoom.
- Plus/minus: zoom around the center of the view.

The graph uses sample labels and positions only. It does not scan or read the computer.

The prototype uses one animation loop and eases a single camera state. Wheel input updates a target camera; it does not start a new animation for every wheel event. This is the behavior to evaluate before porting the camera model into WinUI.


## AppData Expansion Lab

Open `appdata-expansion-lab.html` in a browser to test the AppData navigation model before it is ported into WinUI.

- Zoom into or pan near **Microsoft Edge** to reveal its Local, LocalLow, and Roaming roots.
- Zoom into or pan near one of those roots to reveal its immediate child folders.
- Continue into a child to reveal the next level. Parent folders remain visible as context.
- Zoom out to frame the full path; the expanded branch and its ancestry stay visible at any zoom level.
- Use **Fold** to collapse the active AppData branch. **Reset** also folds it and restores the starting camera.
- Zooming in or panning to a different app can switch the active branch; simply zooming out never does.
- The highlighted path and state label show which app/folder is currently expanded.

This prototype uses a small, hand-authored sample tree, including NVIDIA App as a directional test. It does not scan the PC and is not loaded by the WinUI app. AppData roots fan outward from each app along its System-to-app direction. Each deeper generation fans around the parent's outward radial direction, so a descendant always increases its distance from System instead of reversing toward the root. The intended behavior is to be validated here before changing the production renderer.
