/**
 * MIT License
 *
 * Copyright (c) 2020 Philip Klatt
 *
 * Permission is hereby granted, free of charge, to any person obtaining a copy
 * of this software and associated documentation files (the "Software"), to deal
 * in the Software without restriction, including without limitation the rights
 * to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
 * copies of the Software, and to permit persons to whom the Software is
 * furnished to do so, subject to the following conditions:
 *
 * The above copyright notice and this permission notice shall be included in all
 * copies or substantial portions of the Software.
 *
 * THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
 * IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
 * FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
 * AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
 * LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
 * OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
 * SOFTWARE.
**/

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using TJT.UI.Forms;
using TJT.UI.SubPanels;
using UtinniCore.ImguiGizmo;
using UtinniCore.Swg.Math;
using UtinniCore.Utinni;
using UtinniCore.Utinni.CuiHud;
using UtinniCoreDotNet.Callbacks;
using UtinniCoreDotNet.Hotkeys;
using UtinniCoreDotNet.PluginFramework;

namespace TJT.SWG
{
    public class WorldSnapshotImpl
    {
        private readonly ISnapshotPanel snapshotPanel;
        private readonly IEditorPlugin editorPlugin;
        private readonly HotkeyManager hotkeyManager;

        public bool EnableNodeEditing;

        // The gizmo is one global that other plugins can use too. TJT only disables it, and only reacts to
        // its changes, while TJT is the one that enabled it. Game thread only
        private bool enablingGizmo;
        private bool ownsGizmo;

        public enum LocationFormats
        {
            LocationTable,
            SpawnSceneObject,
            ChildObjects
        }

        public LocationFormats LocationFormat = LocationFormats.SpawnSceneObject;

        private WorldSnapshotReaderWriter.Node copiedNode;
        private int copiedNodeGeneration;
        private Transform copiedTransform; // In the world, not relative to its room

        public WorldSnapshotImpl(ISnapshotPanel snapshotPanel, IEditorPlugin editorPlugin, HotkeyManager hotkeyManager)
        {
            this.snapshotPanel = snapshotPanel;
            this.editorPlugin = editorPlugin;
            this.hotkeyManager = hotkeyManager;

            GameCallbacks.AddInstallCallback(OnInstallCallback);
            GameCallbacks.AddSetupSceneCall(OnSetupSceneCallback);
            GameCallbacks.AddCleanupSceneCall(OnCleanupCallback);
            ObjectCallbacks.AddOnTargetCallback(OnTarget);
            SnapshotNodes.Changed += OnTarget;

            ImGuiCallbacks.AddOnEnabledCallback(OnGizmoEnabled);
            ImGuiCallbacks.AddOnDisabledCallback(OnGizmoDisabled);
            ImGuiCallbacks.AddOnPositionChangedCallback(OnPositionChanged);
            ImGuiCallbacks.AddOnRotationChangedCallback(OnRotationChanged);

            hotkeyManager.Add(new Hotkey("ToggleSnapshotNodeEditingMode", "Toggle Snapshot Node Editing Mode", "Oemtilde", ToggleNodeEditing, true));
            hotkeyManager.Add(new Hotkey("SaveSnapshot", "Save Snapshot", "Control + S", Save, true));
            hotkeyManager.Add(new Hotkey("CopySnapshotNode", "Copy Snapshot Node", "Control + C", CopyNode, true, true, true));
            hotkeyManager.Add(new Hotkey("PasteSnapshotNode", "Paste Snapshot Node", "Control + V", PasteNode, true, true, true));
            hotkeyManager.Add(new Hotkey("CopySnapshotNodeLocation", "Copy Snapshot Node Location", "Shift, Control + C", CopyLocation, true, true, true));
            hotkeyManager.Add(new Hotkey("DuplicateSnapshotNode", "Duplicate Snapshot Node", "Control + D", DuplicateNode, true, true, true));
            hotkeyManager.Add(new Hotkey("DeleteSnapshotNode", "Delete Snapshot Node", "Delete", RemoveNode, true, true, true));

            hotkeyManager.Add(new Hotkey("SetGizmoTranslateOperationMode", "Set Gizmo Operation Mode to Translate", "Control + Q", SetOperationModeToTranslateHotkey, true, false, true));
            hotkeyManager.Add(new Hotkey("SetGizmoRotationOperationMode", "Set Gizmo Operation Mode to Rotation", "Control + E", SetOperationModeToRotationHotkey, true, false, true));
            hotkeyManager.Add(new Hotkey("ToggleGizmoSnap", "Toggle Gizmo Snap", "Control + B", ToggleGizmoSnapHotkey, true, false, true));
        }

        private void OnInstallCallback()
        {
            var dirInfo = Game.Repository.GetDirectoryInfo("snapshot");

            List<string> snapshots = new List<string>();

            for (int i = 0; i < dirInfo.Size; i++)
            {
                string snapshotFile = Game.Repository.GetFilenameAt(dirInfo.StartIndex + i);

                if (snapshotFile.EndsWith(".ws"))
                {
                    snapshots.Add(Path.GetFileNameWithoutExtension(snapshotFile));
                }
            }

            snapshotPanel.SetCmbSnapshots(snapshots);
        }

        private void OnSetupSceneCallback()
        {
            SnapshotNodes.OnSnapshotChanged();
            snapshotPanel.UpdateSceneAvailability(true);

            // The client stops loading a node by distance when its object already exists, which is always the case for added
            // ones. Without this they'd be gone after traveling, until the snapshot is loaded again
            GroundSceneCallbacks.AddUpdateLoopCall(SnapshotNodes.TrackAll);
            GroundSceneCallbacks.AddUpdateLoopCall(SnapshotFile.Update);
        }

        private void OnCleanupCallback()
        {
            SnapshotNodes.OnSnapshotChanged();
            snapshotPanel.UpdateSceneAvailability(false);
        }

        public void Load(string filename)
        {
            GroundSceneCallbacks.AddUpdateLoopCall(() =>
            {
                SnapshotNodes.OnSnapshotChanged();
                SnapshotFile.Load(filename);
                OnTarget();
            });
        }

        public void Unload()
        {
            GroundSceneCallbacks.AddUpdateLoopCall(() =>
            {
                SnapshotNodes.OnSnapshotChanged();
                SnapshotFile.Unload();
                OnTarget();
            });
        }

        public void Reload()
        {
            GroundSceneCallbacks.AddUpdateLoopCall(() =>
            {
                SnapshotNodes.OnSnapshotChanged();
                SnapshotFile.Reload();
                OnTarget();
            });
        }

        public void Save()
        {
            Save(null);
        }

        public void SaveAs(string snapshotName)
        {
            Save(snapshotName);
        }

        private void Save(string snapshotName)
        {
            // The hotkey also works without a scene, where this would wait and save once in the next one
            if (GroundScene.Get() == null)
            {
                return;
            }

            GroundSceneCallbacks.AddUpdateLoopCall(() =>
            {
                bool isSaved = SnapshotFile.Save(snapshotName, out string message);
                snapshotPanel.SetMessage(message);
                if (isSaved && snapshotName != null)
                {
                    snapshotPanel.OnSavedAs(snapshotName);
                }
            });
        }

        public void AddNode(string objectFilename)
        {
            GroundSceneCallbacks.AddUpdateLoopCall(() =>
            {
                string problem = GetAddNodeProblem(objectFilename);
                if (problem == null)
                {
                    var player = Game.Player;
                    var node = player != null ? CreateNode(objectFilename, player.TransformO2w) : null;
                    if (node != null)
                    {
                        editorPlugin.AddUndoCommand(this, new AddUndoCommandEventArgs(new SnapshotNodeAddRemoveCommand(node, true)));
                    }
                    else
                    {
                        problem = "This object can't be added";
                    }
                }

                snapshotPanel.SetMessage(problem ?? "");
            });
        }

        // Game thread only. Takes a world transform. Utinni puts the node in the room the camera is in, and expects a
        // transform relative to that room
        public static WorldSnapshotReaderWriter.Node CreateNode(string objectFilename, Transform worldTransform)
        {
            var transform = new Transform(worldTransform);
            var room = GroundScene.Get()?.CurrentCamera?.ParentObject;
            if (room != null)
            {
                MakeRelative(transform, room.TransformO2w);
            }

            return WorldSnapshot.CreateAddNode(objectFilename, transform);
        }

        // Game thread only. Why the object can't be added where the camera is, null if nothing is known to be wrong
        private static string GetAddNodeProblem(string objectFilename)
        {
            if (objectFilename.Length == 0 || !TjtPreview.FileExists(objectFilename))
            {
                return "Object file not found";
            }

            // New nodes go into the room the camera is in, which has to be a node itself
            var room = GroundScene.Get().CurrentCamera.ParentObject;
            if (room != null && WorldSnapshotReaderWriter.Get().GetNodeById((int)room.NetworkId, room.ParentObject) == null)
            {
                return "This building isn't in the snapshot";
            }

            return FormObjectBrowser.IsAppearanceMissing(objectFilename) ? "Its appearance file is missing" : null;
        }

        public void RemoveNode()
        {
            if (EnableNodeEditing)
            {
                GroundSceneCallbacks.AddUpdateLoopCall(() =>
                {
                    var obj = Game.PlayerLookAtTargetObject;
                    if (obj != null)
                    {
                        var node = WorldSnapshotReaderWriter.Get().GetNodeById((int)obj.NetworkId, obj.ParentObject);
                        if (node != null)
                        {
                            editorPlugin.AddUndoCommand(this, new AddUndoCommandEventArgs(new SnapshotNodeAddRemoveCommand(node, false)));
                            WorldSnapshot.RemoveNode(node);
                            OnTarget(); // Takes the gizmo off it
                        }
                    }
                });
            }
        }

        public void ToggleNodeEditing()
        {
            bool result = !EnableNodeEditing;
            snapshotPanel.UpdateNodeEditingMode(result);
            UpdateNodeEditingMode(result);
        }

        public void UpdateNodeEditingMode(bool value)
        {
            EnableNodeEditing = value;
            OnTarget();
        }

        public void OnTarget()
        {
            var target = Game.PlayerLookAtTargetObject;
            if (target == null)
            {
                DisableGizmo();
                snapshotPanel.UpdateSelectedNodeControls(null);
            }
            else
            {
                var node = WorldSnapshotReaderWriter.Get().GetNodeById((int)target.NetworkId, target.ParentObject);
                if (node != null)
                {
                    if (EnableNodeEditing)
                    {
                        EnableGizmo(target);
                    }
                    else
                    {
                        DisableGizmo();
                    }

                    string cellName = "";
                    if (target.ParentCell != null)
                    {
                        cellName = target.ParentCell.Name;
                    }

                    snapshotPanel.UpdateSelectedNodeControls(node, cellName, target.ClientObject.GameObjectTypeName + " (" + target.ClientObject.GameObjectType + ")");
                }
                else
                {
                    DisableGizmo();
                    snapshotPanel.UpdateSelectedNodeControls(null);
                }
            }
        }

        public void EnableGizmo(UtinniCore.Utinni.Object target)
        {
            GroundSceneCallbacks.AddPreDrawLoopCall(() =>
            {
                // The enabled callback runs inside Enable, and uses this to tell TJT's enable from another plugin's
                enablingGizmo = true;
                try
                {
                    imgui_impl.Enable(target);
                }
                finally
                {
                    enablingGizmo = false;
                }
            });
        }

        public void DisableGizmo()
        {
            GroundSceneCallbacks.AddPreDrawLoopCall(() =>
            {
                if (ownsGizmo)
                {
                    imgui_impl.Disable();
                }
            });
        }

        public void OnPositionChanged()
        {
            if (!ownsGizmo)
            {
                return;
            }

            GroundSceneCallbacks.AddPreDrawLoopCall(() =>
            {
                var obj = Game.PlayerLookAtTargetObject;
                if (obj != null)
                {
                    var node = WorldSnapshotReaderWriter.Get().GetNodeById((int)obj.NetworkId, obj.ParentObject);
                    if (node != null && HasMoved(node.Transform, obj.Transform))
                    {
                        editorPlugin.AddUndoCommand(this, new AddUndoCommandEventArgs(new SnapshotNodeMoveCommand(node, obj.Transform, false)));
                        node.Transform.Position = obj.Transform.Position;
                        snapshotPanel.UpdateSelectedNodeControlsPosition(node.Transform.Position);
                    }
                }
            });
        }

        public void OnRotationChanged()
        {
            if (!ownsGizmo)
            {
                return;
            }

            GroundSceneCallbacks.AddUpdateLoopCall(() =>
            {
                var obj = Game.PlayerLookAtTargetObject;
                if (obj != null)
                {
                    var node = WorldSnapshotReaderWriter.Get().GetNodeById((int)obj.NetworkId, obj.ParentObject);
                    if (node != null && HasRotated(node.Transform, obj.Transform))
                    {
                        editorPlugin.AddUndoCommand(this, new AddUndoCommandEventArgs(new SnapshotNodeMoveCommand(node, obj.Transform, true)));
                        node.Transform.CopyRotation(obj.Transform);
                    }
                }
            });
        }

        // The gizmo's math leaves tiny rounding differences behind. Rotating something indoors also "moves" it, moving it
        // also "rotates" it, and only clicking the gizmo does either. Those would each be an undo step that does nothing
        private const float MinMove = 0.005f; // Meters
        private const float MinRotation = 0.0001f; // Matrix values, about 0.006 degrees

        private static bool HasMoved(Transform before, Transform after)
        {
            return IsDifferent(before, after, true, MinMove);
        }

        private static bool HasRotated(Transform before, Transform after)
        {
            return IsDifferent(before, after, false, MinRotation);
        }

        private static bool IsDifferent(Transform before, Transform after, bool comparePosition, float tolerance)
        {
            // 3 rows of 4 floats, the last of each row is the position
            var a = new float[12];
            var b = new float[12];
            Marshal.Copy(before.__Instance, a, 0, a.Length);
            Marshal.Copy(after.__Instance, b, 0, b.Length);

            for (int i = 0; i < a.Length; i++)
            {
                if ((i % 4 == 3) == comparePosition && Math.Abs(a[i] - b[i]) > tolerance)
                {
                    return true;
                }
            }

            return false;
        }

        public void SetSelectedNodePosition(float x, float y, float z)
        {
            GroundSceneCallbacks.AddUpdateLoopCall(() =>
            {
                var obj = Game.PlayerLookAtTargetObject;
                if (obj != null)
                {
                    var node = WorldSnapshotReaderWriter.Get().GetNodeById((int)obj.NetworkId, obj.ParentObject);
                    if (node != null)
                    {
                        // Relative to the room inside a building, the client works out the world position
                        obj.Transform.SetPosition(x, y, z);
                        obj.PositionAndRotationChanged(false, node.Transform.Position);

                        editorPlugin.AddUndoCommand(this, new AddUndoCommandEventArgs(new SnapshotNodeMoveCommand(node, obj.Transform, false)));
                        node.Transform.SetPosition(x, y, z);
                    }
                }
            });
        }

        public void SetRadius(float radius)
        {
            GroundSceneCallbacks.AddUpdateLoopCall(() =>
            {
                var obj = Game.PlayerLookAtTargetObject;
                if (obj != null)
                {
                    var node = WorldSnapshotReaderWriter.Get().GetNodeById((int)obj.NetworkId, obj.ParentObject);
                    if (node != null && node.Radius != radius)
                    {
                        editorPlugin.AddUndoCommand(this, new AddUndoCommandEventArgs(new SnapshotNodeRadiusCommand(node, radius)));
                        node.Radius = radius;
                    }
                }
            });
        }

        public void CopyNode()
        {
            GroundSceneCallbacks.AddUpdateLoopCall(() =>
            {
                var obj = Game.PlayerLookAtTargetObject;
                if (obj != null)
                {
                    var node = WorldSnapshotReaderWriter.Get().GetNodeById((int)obj.NetworkId, obj.ParentObject);
                    if (node != null)
                    {
                        copiedNode = node;
                        copiedNodeGeneration = SnapshotNodes.Generation;
                        copiedTransform = new Transform(obj.TransformO2w);
                    }
                }
            });
        }

        public void CopyLocation()
        {
            var format = LocationFormat;

            GroundSceneCallbacks.AddUpdateLoopCall(() =>
            {
                var obj = Game.PlayerLookAtTargetObject;
                if (obj == null)
                {
                    return;
                }

                var node = WorldSnapshotReaderWriter.Get().GetNodeById((int)obj.NetworkId, obj.ParentObject);
                if (node == null)
                {
                    return;
                }

                string text = BuildLocationString(format, node.ObjectTemplateName, format == LocationFormats.LocationTable ? obj.Transform : node.Transform, obj.ParentObject != null ? obj.ParentObject.NetworkId : 0);
                snapshotPanel.SetClipboardText(text);
                ObjectHistory.AddRecent(node.ObjectTemplateName);
            });
        }

        // Must run on the game thread
        public static string BuildLocationString(LocationFormats format, string objectTemplateName, Transform transform, long cellId)
        {
            // Core3 uses x = X, z = height (client Y), y = client Z
            string template = ObjectHistory.ToServerTemplate(objectTemplateName);
            var pos = transform.Position;
            var rot = new Quaternion(transform);

            if (format == LocationFormats.LocationTable)
            {
                return string.Format(CultureInfo.InvariantCulture, "{{\"{0}\", \"ZONENAME\", {1:F6}, {2:F6}, {3:F6}, {4:F6}, {5:F6}, {6:F6}, {7:F6}, {8}}},",
                    objectTemplateName, Math.Round(pos.X, 2), Math.Round(pos.Y, 2), Math.Round(pos.Z, 2), rot.W, rot.X, rot.Y, rot.Z, cellId);
            }

            if (format == LocationFormats.SpawnSceneObject)
            {
                string zone = GroundScene.Get() != null ? GroundScene.Get().Name : "";
                return string.Format(CultureInfo.InvariantCulture, "spawnSceneObject(\"{0}\", \"{1}\", {2:0.###}, {3:0.###}, {4:0.###}, {5}, {6:0.######}, {7:0.######}, {8:0.######}, {9:0.######})",
                    zone, template, pos.X, pos.Y, pos.Z, cellId, rot.W, rot.X, rot.Y, rot.Z);
            }

            // Child objects use the room's number in the building instead of its id
            string cell = "-1";
            if (cellId != 0)
            {
                var room = SnapshotNodes.Find((int)cellId);
                cell = room != null && room.CellIndex > 0 ? room.CellIndex.ToString(CultureInfo.InvariantCulture) : "-1 --[[ room number not found ]]";
            }

            return string.Format(CultureInfo.InvariantCulture, "{{templateFile = \"{0}\", x = {1:0.###}, z = {2:0.###}, y = {3:0.###}, ox = {4:0.######}, oy = {5:0.######}, oz = {6:0.######}, ow = {7:0.######}, cellid = {8}, containmentType = -1}},",
                template, pos.X, pos.Y, pos.Z, rot.X, rot.Y, rot.Z, rot.W, cell);
        }

        public void PasteNode()
        {
            GroundSceneCallbacks.AddUpdateLoopCall(() =>
            {
                if (copiedNode != null && copiedNodeGeneration == SnapshotNodes.Generation)
                {
                    // Like Add Node, it goes into the room the camera is in. Buildings always go outside
                    var room = SnapshotNodes.GetChildCount(copiedNode) == 0 ? GroundScene.Get()?.CurrentCamera?.ParentObject : null;
                    var transform = new Transform(copiedTransform) { Position = cui_hud.GetCursorWorldPosition() };
                    if (room != null)
                    {
                        MakeRelative(transform, room.TransformO2w);
                    }

                    var newNode = SnapshotNodes.Copy(copiedNode, room != null ? (int)room.NetworkId : 0, transform);
                    if (newNode != null)
                    {
                        editorPlugin.AddUndoCommand(this, new AddUndoCommandEventArgs(new SnapshotNodeAddRemoveCommand(newNode, true)));
                    }

                    snapshotPanel.SetMessage(newNode != null ? "" : "This building isn't in the snapshot");
                }
            });
        }

        // Changes a world transform to one relative to the parent
        private static void MakeRelative(Transform transform, Transform parent)
        {
            // 3 rows of 4 floats, the last of each row is the position
            var world = new float[12];
            var p = new float[12];
            var result = new float[12];
            Marshal.Copy(transform.__Instance, world, 0, world.Length);
            Marshal.Copy(parent.__Instance, p, 0, p.Length);

            for (int i = 0; i < 3; i++)
            {
                world[i * 4 + 3] -= p[i * 4 + 3];
            }

            for (int row = 0; row < 3; row++)
            {
                for (int column = 0; column < 4; column++)
                {
                    result[row * 4 + column] = p[row] * world[column] + p[4 + row] * world[4 + column] + p[8 + row] * world[8 + column];
                }
            }

            Marshal.Copy(result, 0, transform.__Instance, result.Length);
        }

        public void DuplicateNode()
        {
            GroundSceneCallbacks.AddUpdateLoopCall(() =>
            {
                var obj = Game.PlayerLookAtTargetObject;
                if (obj != null)
                {
                    var node = WorldSnapshotReaderWriter.Get().GetNodeById((int)obj.NetworkId, obj.ParentObject);
                    if (node != null)
                    {
                        var newNode = SnapshotNodes.Copy(node, node.ParentId, obj.Transform);
                        if (newNode != null)
                        {
                            editorPlugin.AddUndoCommand(this, new AddUndoCommandEventArgs(new SnapshotNodeAddRemoveCommand(newNode, true)));
                        }
                    }
                }
            });
        }

        public void RotateYaw(float value)
        {
            Rotate(transform => transform.Yaw(value));
        }

        public void RotatePitch(float value)
        {
            Rotate(transform => transform.Pitch(value));
        }

        public void RotateRoll(float value)
        {
            Rotate(transform => transform.Roll(value));
        }

        public void ResetRotation()
        {
            Rotate(transform => transform.SetRotationAxis(0, 0, 0));
        }

        private void Rotate(Action<Transform> rotate)
        {
            GroundSceneCallbacks.AddUpdateLoopCall(() =>
            {
                var obj = Game.PlayerLookAtTargetObject;
                var node = obj != null ? WorldSnapshotReaderWriter.Get().GetNodeById((int)obj.NetworkId, obj.ParentObject) : null;
                if (node == null)
                {
                    return;
                }

                rotate(obj.Transform);
                obj.PositionAndRotationChanged(false, obj.Transform.Position);

                if (HasRotated(node.Transform, obj.Transform))
                {
                    editorPlugin.AddUndoCommand(this, new AddUndoCommandEventArgs(new SnapshotNodeMoveCommand(node, obj.Transform, true)));
                    node.Transform.CopyRotation(obj.Transform);
                }
            });
        }

        public void SetOperationModeToTranslate()
        {
            GroundSceneCallbacks.AddUpdateLoopCall(() =>
            {
                imgui_impl.SetOperationModeToTranslate();
            });
        }

        public void SetOperationModeToRotation()
        {
            GroundSceneCallbacks.AddUpdateLoopCall(() =>
            {
                imgui_impl.SetOperationModeToRotate();
            });
        }

        public void SetOperationModeToTranslateHotkey()
        {
            SetOperationModeToTranslate();
            snapshotPanel.UpdateGizmoOperationControls(true);
        }

        public void SetOperationModeToRotationHotkey()
        {
            SetOperationModeToRotation();
            snapshotPanel.UpdateGizmoOperationControls(false);
        }

        public void SetGizmoToLocal()
        {
            GroundSceneCallbacks.AddUpdateLoopCall(() =>
            {
                imgui_impl.SetGizmoModeToLocal();
            });
            //snapshotPanel.UpdateGizmoModeControls(true);
        }

        public void SetGizmoToWorld()
        {
            GroundSceneCallbacks.AddUpdateLoopCall(() =>
            {
                imgui_impl.SetGizmoModeToWorld();
            });
            //snapshotPanel.UpdateGizmoModeControls(false);
        }

        public void SetGizmoSnap(bool value)
        {
            GroundSceneCallbacks.AddUpdateLoopCall(() =>
            {
                imgui_impl.EnableSnap(value);
            });
        }

        public void ToggleGizmoSnapHotkey()
        {
            bool hasSnapOn = !imgui_impl.IsSnapOn();
            GroundSceneCallbacks.AddUpdateLoopCall(() =>
            {
                imgui_impl.EnableSnap(hasSnapOn);
            });
            snapshotPanel.UpdateGizmoSnapControl(hasSnapOn);
        }

        public void SetSnapScale(float value)
        {
            GroundSceneCallbacks.AddUpdateLoopCall(() =>
            {
                imgui_impl.SetSnapSize(value);
            });
        }

        private void OnGizmoEnabled()
        {
            // Another plugin enabling it on its own object takes it over
            ownsGizmo = enablingGizmo;

            hotkeyManager.Hotkeys["SetGizmoTranslateOperationMode"].Enabled = ownsGizmo;
            hotkeyManager.Hotkeys["SetGizmoRotationOperationMode"].Enabled = ownsGizmo;
            hotkeyManager.Hotkeys["ToggleGizmoSnap"].Enabled = ownsGizmo;
        }

        private void OnGizmoDisabled()
        {
            ownsGizmo = false;

            hotkeyManager.Hotkeys["SetGizmoTranslateOperationMode"].Enabled = false;
            hotkeyManager.Hotkeys["SetGizmoRotationOperationMode"].Enabled = false;
            hotkeyManager.Hotkeys["ToggleGizmoSnap"].Enabled = false;
        }

        public void AllowTargetEverything(bool value)
        {
            GroundSceneCallbacks.AddUpdateLoopCall(() =>
            {
                cui_hud.PatchAllowTargetEverything(value);
            });
        }

    }
}
