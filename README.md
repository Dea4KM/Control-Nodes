# Control Nodes — Live System Map

A C# / WinUI 3 prototype that maps the local Windows environment as a constellation-style graph.

## Graph layers

- **Layer 01 — System:** one permanent center node showing the current Windows computer name and Windows username.
- **Layer 02 — Installed Apps:** visible Programs and Features uninstall entries discovered from the 32-bit and 64-bit machine and current-user registry views.
- **Layer 03 — AppData folders:** directories discovered recursively under the current user's `AppData\Local`, `AppData\LocalLow`, and `AppData\Roaming` folders.

Layer 2 application nodes are rendered 25% larger than the original prototype. Their saved coordinates remain unchanged between scans.

Layer 3 contains directory nodes, not individual file nodes. The complete directory inventory is scanned, but the graph reveals only the part that can be associated with the focused application:

1. Zoom into or pan near an installed app. A **Local**, **LocalLow**, or **Roaming** entry point appears only when the scanner found a matching folder for that app in that scope.
2. Open a scope to follow the real parent path to its matched application folder. Unrelated sibling trees are not displayed as application data.
3. Open the matched folder to explore its actual descendants. The ancestry remains visible as context.
4. Zoom out to frame the full path; zooming out does not collapse it. Use **Fold AppData** to close the active branch. **Reset View** also folds the branch and recenters the camera.

Folder-to-app links are based on the scanner's strongest name/path match for each application and scope. Only the matched path and that folder's descendants are displayed; unrelated folders are not presented as if they belonged to the application. Known product-specific aliases are used where folder names differ from the installed display name. No relationship is fabricated.

The AppData inventory has a 5,000-directory safety limit shared across the three areas. The limit is distributed across Local, LocalLow, and Roaming so one large tree cannot prevent the other areas from being scanned. Inaccessible directories and reparse points (junctions or symbolic links) are skipped.

## Graph display

Applications and AppData folders appear as luminous points with floating labels. Connections use subtle curves and intermediate waypoints, with routes checked against label backgrounds. AppData sibling placement also checks label rectangles against other folders, installed-app labels, and the System label; crowded sibling groups are arranged in spaced outward rows. There is no orbit or fixed circular layout.

A connection from the System node to an application means only that the application was discovered as installed. It does not represent an application dependency.

Use the mouse wheel over the graph to zoom. The point under the cursor remains anchored while zooming. Drag to pan. Scrollbar sliders are hidden.

## Discovery and storage

- No sample or preloaded environment data.
- Every scan reads Windows again.
- Layer 2 application positions are saved to `%LOCALAPPDATA%\ControlNodes\application-layout.json`.
- Existing Layer 2 positions are preserved across scans and restarts.
- Layer 3 AppData nodes are discovered live and their positions are rebuilt for each scan; they are not added to the Layer 2 layout cache.
- AppData file contents are not read or uploaded. The graph shows directory names and full paths locally in tooltips.

The Layer 2 inventory is based on distinct uninstall registry entries across the machine and current-user 32-bit and 64-bit views. Identical registrations exposed through both views are counted once; separate product codes and per-user / per-machine registrations are retained. The registry-backed count is not guaranteed to exactly match every Windows Programs and Features view. Some Store apps, Windows components, or other software may not appear in that inventory.

## Run

1. Open `ControlNodes.sln` in Visual Studio.
2. Select the **Unpackaged** launch profile.
3. Press **F5**, then click **Rescan**.

Requirements: Windows 10 version 19041 or newer, .NET 10 SDK, and the Visual Studio WinUI application development workload.
