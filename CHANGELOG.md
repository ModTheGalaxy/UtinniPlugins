# The Jawa Toolbox changelog

## 2.0.0 - unreleased

**Added**
* Object Browser: 3D preview, favorite and recent lists, and copying an object's spawn line or server template
* Customization panel to try out an object's colors, shapes and textures, also available in the Object Browser
* Nearby Objects panel that lists what's around you, including sounds, particles and flora, with markers you can click to select them and rings that show how far a sound reaches
* Copy Location, as a location table, `spawnSceneObject` or `childObjects` line
* Orthographic free camera with a top down view
* Extent and collision display for the selected object and the room you're in
* Environment controls: a list of the area's weather, wind speed and heading, sun, ambient and sky colors, fog, freezing the time of day, and hiding the sky, stars, clouds, sun and moons
* View distance and terrain, object, flora and grass detail
* Saved teleport spots per planet, for the player and the free camera
* Favorite and recent lists for scenes, avatars, objects, appearances and snapshots
* Radius changes can be undone

**Changed**
* Saving a snapshot keeps the previous file as a `.bak`, and Save As asks before replacing a snapshot
* The mouse wheel and autorun follow the free camera's speed
* Most hotkeys only work while the game has focus
* Works alongside other plugins that use the gizmo

**Removed**
* The `/tjt reloadSnapshot` chat command, which skipped the undo history. Use the reload button in the Snapshot panel

**Fixed**
* Undo, copy, paste and duplicate losing what's inside a building
* Objects added inside a building landing in the wrong place
* Added objects missing after traveling to another planet and back
* Objects of the previous snapshot staying after loading another one
* Undo steps that did nothing after using the gizmo
* Teleporting the player to the camera going to the wrong place
* The Snapshot panel showing details of the last object after selecting something that isn't in the snapshot
* Crashes when adding, creating or dragging an object with a missing file
* Dragged objects staying in the world when they're dropped outside the game
* Errors when using hotkeys or buttons without a scene

## 1.0

* First release
