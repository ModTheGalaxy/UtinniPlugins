# Official Utinni plugins
This is the official [ModTheGalaxy.com](https://modthegalaxy.com/) plugin repository for [Utinni](https://github.com/ptklatt/Utinni).

## The Jawa Toolbox
Version 2.0.0, see the [changelog](CHANGELOG.md).

An in-game editor for world snapshots, with tools for finding objects, changing the environment and getting around.

**Preview**

| | |
|---|---|
| ![Object Browser](images/object-browser.png)<br>Object Browser with a 3D preview | ![Nearby Objects](images/nearby-objects.png)<br>Nearby Objects, with the gizmo and a sound's range |
| ![Collision](images/collision.png)<br>Extent and collision display | ![Environment](images/environment.png)<br>Environment controls, with custom fog |
| ![Top down](images/top-down.png)<br>Orthographic top down view | |

[Video of version 1.0](https://www.youtube.com/watch?v=QVe-oY_Sx1Y)

**Features**
* Gizmo for easy snapshot node manipulation
* The ability to create, edit and remove snapshot nodes, with undo and redo
* Object Browser populated from the loaded files of the game, with a 3D preview and the ability to drop objects into the scene as snapshot nodes
* Nearby Objects list with clickable markers, including sounds, particles and flora
* Targetable sound and particle objects, with a visual representation of sounds
* Customization panel to try out an object's colors, shapes and textures
* Copy Location, as a location table, `spawnSceneObject` or `childObjects` line
* Extent box and collision rendering
* Orthographic camera with a top down view
* Environment controls, such as time of day, weather, wind, lighting, fog and sky
* Graphical options, such as view distance, detail, wireframe and rendering of animation skeletons
* Improved controls for easier maneuverability previously unavailable in offline mode
* Saved teleport spots for each planet
* Favorite and recent lists for various controls and forms
* Ability to instantly load into a scene at startup
* Reload ability for multiple things, such as scene, snapshot and ui, to avoid the need to restart the client

**Installing**
1. Install [Utinni](https://github.com/ptklatt/Utinni) and close the game.
2. Put `TheJawaToolboxDotNet.dll` and `TjtPreview.dll` in `Plugins\TheJawaToolbox\` in the Utinni folder.
3. Start the game through Utinni.

Keep backups of the plugin outside of `Plugins`, Utinni loads every folder in there.

**Default hotkeys**

| Key | Action |
|---|---|
| Shift + Tab | Toggle the free camera |
| F4 / F5 | Half / double the player and camera speed |
| ` (tilde key) | Toggle snapshot node editing |
| Ctrl + S | Save the snapshot |
| Ctrl + C / V / D | Copy / paste / duplicate the node |
| Ctrl + Shift + C | Copy the node's location |
| Delete | Delete the node |
| Ctrl + Q / E | Gizmo move / rotate |
| Ctrl + B | Toggle gizmo snapping |
| Ctrl + Shift + T | Keep the Object Browser on top |
| Ctrl + F | Favorite the selected object in the Object Browser |

Undo and redo are Utinni's own, on Ctrl + Z and Ctrl + Y.

**Saving snapshots**

Saving writes to the `snapshot` folder of the game. The previous file is kept next to it as a `.bak`, which the next save replaces, so keep your own copies of anything important.

**Compatibility**
* Made for the 32-bit SWGEmu client (`SWGEmu.exe`). `TjtPreview.dll` checks the client first, and on a client it doesn't know, the features that need it stay off. That includes the 3D preview, markers, collision display and most environment controls.
* Every plugin gets every key press. If two plugins use the same hotkey, both act on it.
* Utinni has a single gizmo that all plugins share, including its mode and snapping.
* Plugins that change the same parts of the client can conflict. If something breaks, try it with only one of them installed.

**Building**
1. Clone [Utinni](https://github.com/ptklatt/Utinni) and this repository next to each other, as `Utinni` and `UtinniPlugins`.
2. Build Utinni as `RelWithDbgInfo`. The plugin needs its `UtinniCoreDotNet.dll`.
3. Build `TheJawaToolboxDotNet.csproj` (x86) and `TjtPreview.vcxproj` (Win32) as `RelWithDbgInfo`, with Visual Studio 2022.

Both end up in `Utinni\bin\RelWithDbgInfo\Plugins\TheJawaToolbox\`.

## Planned plugins
* Director cam with settable paths and keyframes
* Graphical improvements
