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
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using TJT.SWG;
using UtinniCore.Swg.Math;
using UtinniCore.Utinni;
using UtinniCore.Utinni.CuiHud;
using UtinniCoreDotNet.Callbacks;
using UtinniCoreDotNet.Hotkeys;
using UtinniCoreDotNet.PluginFramework;
using UtinniCoreDotNet.UI;
using UtinniCoreDotNet.UI.Forms;
using UtinniCoreDotNet.UI.Theme;
using UtinniCoreDotNet.Utility;
using Appearance = UtinniCore.Utinni.Appearance;

namespace TJT.UI.Forms
{
    public partial class FormObjectBrowser : UtinniForm, IEditorForm
    {
        private readonly IEditorPlugin editorPlugin;
        private readonly UtINI ini;

        private readonly Dictionary<string, List<string>> objectRepo = new Dictionary<string, List<string>>();

        private readonly string[] excludeDirectories = 
        {
            "cell",
            "construction_contract",
            "counting",
            "draft_schematic",
            "factory",
            "group",
            "guild",
            "jedi_manager",
            "manufacture_schematic",
            "mission",
            "object",
            "player",
            "path_waypoint",
            "token",
            "universe",
            "waypoint"
        };

        private static UtinniCore.Utinni.Object dragDropObject;
        private static IntPtr dragDropObjectVtable; // The game deletes objects whose effect ends, a changed vtable means it's gone
        private static Vector lastDragPosition;
        private bool hasValidDragLocation;

        private UtinniCore.Utinni.Object previewObject;
        private readonly ObjectPreviewPane previewPane;
        private const int PreviewPaneWidth = 300;
        private const int PreviewPaneGap = 6;
        private bool isPreviewPaneShown; // Control.Visible reads false until the form itself is shown

        private enum ListModes
        {
            Directory,
            Recent,
            Favorites
        }

        private ListModes listMode = ListModes.Directory;
        private readonly ToolStripMenuItem tsmiToggleFavorite = new ToolStripMenuItem("Add to favorites");
        private readonly ToolStripMenuItem tsmiCopySpawnLine = new ToolStripMenuItem("Copy spawn line at player");
        private readonly ToolStripMenuItem tsmiCopyServerTemplate = new ToolStripMenuItem("Copy server template path");
        private readonly ToolStripMenuItem tsmiClearRecent = new ToolStripMenuItem("Clear recent list");

        private readonly Hotkey keepOnTopHotkey;
        private readonly Hotkey toggleFavoriteHotkey;

        public FormObjectBrowser(IEditorPlugin editorPlugin)
        {
            InitializeComponent();

            previewPane = new ObjectPreviewPane { Visible = false, Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Right };
            Controls.Add(previewPane);

            this.editorPlugin = editorPlugin;
            ini = editorPlugin.GetConfig();

            CreateSettings();
            ini.Load();
            ObjectHistory.Load();

            Width = ini.GetInt("ObjectBrowser", "width");
            Height = ini.GetInt("ObjectBrowser", "height");
            chkKeepOnTop.Checked = ini.GetBool("ObjectBrowser", "keepOnTop");
            chkPreview.Checked = ini.GetBool("ObjectBrowser", "preview");

            tvDirectories.BackColor = Colors.PrimaryHighlight();
            lbFiles.BackColor = Colors.PrimaryHighlight();

            tvDirectories.ForeColor = Colors.Font();
            lbFiles.ForeColor = Colors.Font();

            tvDirectories.BorderStyle = BorderStyle.None;
            lbFiles.BorderStyle = BorderStyle.None;

            Task loadRepo = LoadRepo();

            GameDragDropEventHandlers.OnDragDrop += OnDragDrop;
            GameDragDropEventHandlers.OnDragEnter += OnDragEnter;
            GameDragDropEventHandlers.OnDragOver += OnDragOver;
            GameDragDropEventHandlers.OnDragLeave += (sender, e) => CleanUpDragDropObject();

            lbFiles.QueryContinueDrag += lbFiles_QueryContinueDrag;

            tsmiToggleFavorite.Click += (s, e) => ObjectHistory.ToggleFavorite(GetSelectedObjectFilename());
            tsmiCopySpawnLine.Click += (s, e) => CopySpawnLineAtPlayer(GetSelectedObjectFilename());
            tsmiCopyServerTemplate.Click += (s, e) => Clipboard.SetText(ObjectHistory.ToServerTemplate(GetSelectedObjectFilename()));
            tsmiClearRecent.Click += (s, e) => ObjectHistory.ClearRecent();
            cmsObjectFile.Items.AddRange(new ToolStripItem[] { tsmiToggleFavorite, tsmiCopySpawnLine, tsmiCopyServerTemplate, tsmiClearRecent });
            cmsObjectFile.Opening += cmsObjectFile_Opening;

            ObjectHistory.Changed += OnObjectHistoryChanged;
            cmbListMode.SelectedIndex = 0;

            // Registered with the plugin so they show in the hotkey editor, and also checked in ProcessCmdKey,
            // since the main window only sees keys while it has focus
            keepOnTopHotkey = new Hotkey("ToggleObjectBrowserKeepOnTop", "Toggle Object Browser KeepOnTop", "Shift, Control + T", ToggleKeepOnTop, false);
            toggleFavoriteHotkey = new Hotkey("ToggleObjectBrowserFavorite", "Toggle Object Browser Favorite", "Control + F", ToggleSelectedFavorite, false);
            AddHotkey(keepOnTopHotkey);
            AddHotkey(toggleFavoriteHotkey);

            NumberBoxLimits.Apply(this);
        }

        // Every time the browser is opened it's a new form, which takes over the keys the last one had
        private void AddHotkey(Hotkey hotkey)
        {
            var hotkeyManager = editorPlugin.GetHotkeyManager();
            if (hotkeyManager.Hotkeys.TryGetValue(hotkey.Name, out Hotkey previous))
            {
                hotkey.UpdateKeys(previous.ModifierKeys, previous.Key);
                hotkey.Enabled = previous.Enabled;
            }
            hotkeyManager.Add(hotkey);
        }

        private void CreateSettings()
        {
            ini.AddSetting("ObjectBrowser", "width", "525", UtINI.Value.Types.VtInt);
            ini.AddSetting("ObjectBrowser", "height", "510", UtINI.Value.Types.VtInt);
            ini.AddSetting("ObjectBrowser", "keepOnTop", "true", UtINI.Value.Types.VtBool);
            ini.AddSetting("ObjectBrowser", "excludeJunkDirectories", "true", UtINI.Value.Types.VtBool);
            ini.AddSetting("ObjectBrowser", "preview", "false", UtINI.Value.Types.VtBool);
        }

        private async Task LoadRepo()
        {
            while (!Game.IsRunning)
            {
                await Task.Delay(1);
            }

            var dirInfo = Game.Repository.GetDirectoryInfo("object");

            for (int i = 0; i < dirInfo.Size; i++)
            {
                string fn = Game.Repository.GetFilenameAt(dirInfo.StartIndex + i);

                if (fn.EndsWith(".iff"))
                {
                    int posStart = fn.IndexOf('/');
                    int posEnd = fn.LastIndexOf('/');

                    if (posStart == posEnd)
                    {
                        // Skip root files as they're not proper Object files
                        continue;
                    }

                    string dir = fn.Substring(posStart + 1, posEnd - posStart);
                    List<string> filenames;
                    if (objectRepo.TryGetValue(dir, out filenames))
                    {
                        filenames.Add(fn);
                    }
                    else
                    {
                        filenames = new List<string> { fn };
                        objectRepo.Add(dir, filenames);
                    }
                }
            }

            bool excludeJunkDirs = ini.GetBool("ObjectBrowser", "excludeJunkDirectories");

            TreeNode tmpRootNode = new TreeNode();
            foreach (KeyValuePair<string, List<string>> dir in objectRepo)
            {
                if (excludeJunkDirs)
                {
                    // ToDo do better
                    bool skip = false;
                    foreach (string excludeDir in excludeDirectories)
                    {
                        if (dir.Key.StartsWith(excludeDir))
                        {
                            skip = true;
                            break;
                        }
                    }

                    if (skip)
                    {
                        continue;
                    }
                }

                // Split and loop through the directory's subdirectories and created nested nodes
                TreeNode curNode = tmpRootNode;
                string dirPath = dir.Key;
                string[] splitPaths;
                while ((splitPaths = dirPath.Split('/')).Length > 1)
                {
                    if (!curNode.Nodes.ContainsKey(splitPaths[0]))
                    {
                        curNode.Nodes.Add(splitPaths[0], splitPaths[0]);
                    }
                    curNode = curNode.Nodes[curNode.Nodes.IndexOfKey(splitPaths[0])];
                    dirPath = dirPath.Substring(splitPaths[0].Length + 1);
                }
            }

            tvDirectories.SuspendLayout();
            TreeNode[] tmpNodes = new TreeNode[tmpRootNode.Nodes.Count];
            tmpRootNode.Nodes.CopyTo(tmpNodes, 0);
            tvDirectories.Nodes.AddRange(tmpNodes);
            tvDirectories.ResumeLayout();
        }

        public string GetName()
        {
            return this.Text;
        }

        public Form Create(IEditorPlugin editorPlugin, List<Form> parentChildren)
        {
            // Check if the form is already open
            foreach (Form form in parentChildren)
            {
                if (form.GetType() == typeof(FormObjectBrowser))
                {
                    form.Activate();
                    return null;
                }
            }

            // If not, create a new one
            FormObjectBrowser formObjectBrowser = new FormObjectBrowser(editorPlugin);
            formObjectBrowser.Show();
            parentChildren.Add(formObjectBrowser);
            return formObjectBrowser;
        }

        private List<string> currentFilenames;
        private TreeNode previousNode;
        private void tvDirectories_AfterSelect(object sender, TreeViewEventArgs e)
        {
            if (tvDirectories.SelectedNode != null && tvDirectories.SelectedNode != previousNode)
            {
                string dirPath = tvDirectories.SelectedNode.Text + '/';
                // Loop backwards through the TreeView nodes to assemble the full path
                TreeNode curNode = tvDirectories.SelectedNode;
                while (curNode.Parent != null)
                {
                    curNode = curNode.Parent;
                    dirPath = curNode.Text + "/" + dirPath;
                }
                txtDirectoryPath.Text = dirPath;
                RemovePreviewObject();

                if (listMode != ListModes.Directory)
                {
                    cmbListMode.SelectedIndex = (int)ListModes.Directory; // reloads this directory
                    return;
                }

                lbFiles.BeginUpdate();
                lbFiles.Items.Clear();
                if (objectRepo.TryGetValue(dirPath, out List<string> filenames))
                {
                    currentFilenames = new List<string>();
                    foreach (string fn in filenames)
                    {
                        currentFilenames.Add(fn.Substring(fn.LastIndexOf('/') + 1));
                    }

                    FilterFiles();
                    previousNode = tvDirectories.SelectedNode;
                }
                lbFiles.EndUpdate();
            }
        }

        private void txtFilter_TextChanged(object sender, EventArgs e)
        {
            lbFiles.BeginUpdate();
            lbFiles.Items.Clear();
            FilterFiles();
            lbFiles.EndUpdate();
            RemovePreviewObject();
        }

        private void FilterFiles()
        {
            if (currentFilenames == null)
            {
                return;
            }

            if (txtFilter.Text == "")
            {
                lbFiles.Items.AddRange(currentFilenames.ToArray());
            }
            else
            {
                foreach (string filename in currentFilenames)
                {
                    if (filename.Contains(txtFilter.Text))
                    {
                        lbFiles.Items.Add(filename);
                    }
                }
            }
        }

        private System.Drawing.Point mouseDownPos;
        private void lbFiles_MouseDown(object sender, MouseEventArgs e)
        {
            mouseDownPos = e.Location;
            lbFiles.SelectedIndex = lbFiles.IndexFromPoint(e.X, e.Y);

            UpdateSelectionControls();
            if (lbFiles.SelectedItem == null)
            {
                return;
            }

            UpdatePreviewObject();

            if (e.Button == MouseButtons.Right)
            {
                cmsObjectFile.Show(Cursor.Position);
            }
        }

        private void lbFiles_MouseMove(object sender, MouseEventArgs e)
        {
            var moveDelta = e.Location - (Size)mouseDownPos;
            if (e.Button == MouseButtons.Left && lbFiles.SelectedItem != null) //  && (moveDelta.X >= 1 || moveDelta.Y >= 1)
            {
                lbFiles.DoDragDrop(GetSelectedObjectFilename(), DragDropEffects.Copy);

            }
        }

        private void lbFiles_MouseDoubleClick(object sender, MouseEventArgs e)
        {
            // ToDo SelectChanged events for listbox are broken with manual add, implement enable/disable of the controls down the road instead of this check
            if (lbFiles.SelectedIndex == -1 || GroundScene.Get() == null)
            {
                return;
            }
            if (e.Button == MouseButtons.Left)
            {
                CreateSnapshotNodeAtPlayer(); // ToDo add a different spawn location if in freecam
            }
        }

        private void CreateDragDropObject(string filename)
        {
            var player = Game.Player;
            var camera = GroundScene.Get()?.CurrentCamera;
            if (player == null || camera == null || dragDropObject != null) // ToDo Sometimes this function ets called twice, why
            {
                return;
            }

            ClearLastDragPosition();
            dragDropObject = CreateTemporaryObject(filename, camera);
            dragDropObjectVtable = dragDropObject != null ? Marshal.ReadIntPtr(dragDropObject.__Instance) : IntPtr.Zero;
        }

        // Game thread only. Null once the game has deleted it, e.g. a particle effect that ran out
        private static UtinniCore.Utinni.Object GetLiveDragDropObject()
        {
            if (dragDropObject == null)
            {
                return null;
            }

            if (Marshal.ReadIntPtr(dragDropObject.__Instance) != dragDropObjectVtable)
            {
                Log.Warning("Drag and drop object was deleted by the game");
                dragDropObject = null;
            }

            return dragDropObject;
        }

        // Game thread only. Some templates point at appearance files that aren't in the client, which makes it fatal
        internal static bool IsAppearanceMissing(string filename)
        {
            var objTemplate = ObjectTemplateList.GetObjectTemplateByFilename(filename);
            if (objTemplate == null)
            {
                return false;
            }

            string appearanceFilename = GetAppearanceFilename(objTemplate);
            if (string.IsNullOrEmpty(appearanceFilename) || TjtPreview.FileExists(appearanceFilename))
            {
                return false;
            }

            Log.Warning(filename + " skipped, its appearance file " + appearanceFilename + " is missing");
            return true;
        }

        // Creates a client-only object with the template's appearance, used for drag and drop and previews
        private static UtinniCore.Utinni.Object CreateTemporaryObject(string filename, UtinniCore.Utinni.Camera camera)
        {
            if (IsAppearanceMissing(filename))
            {
                return null;
            }

            var objTemplate = ObjectTemplateList.GetObjectTemplateByFilename(filename);
            if (objTemplate == null || (objTemplate.AppearanceFilename == "" && objTemplate.ClientDataFilename == "" && objTemplate.PortalLayoutFilename == ""))
            {
                return null;
            }

            var obj = UtinniCore.Utinni.Object.Ctor;
            obj.AddNotification(0x019136E4, false); // ToDo Label the magic number

            var apperance = Appearance.Create(GetAppearanceFilename(objTemplate));
            if (apperance == null)
            {
                obj.Remove();
                return null;
            }
            obj.SetAppearance(apperance);
            obj.ClientObject.SetParentCell(camera.ParentCell);
            UtinniCore.Utinni.RenderWorld.render_world.AddObjectNotifications(obj);

            obj.AddToWorld();
            return obj;
        }

        private static string GetAppearanceFilename(SharedObjectTemplate objTemplate)
        {
            if (objTemplate.PortalLayoutFilename == "")
            {
                return objTemplate.AppearanceFilename;
            }

            var pob = PortalPropertyTemplateList.GetPobByCrcString(PersistentCrcString.Ctor(objTemplate.PortalLayoutFilename));
            return pob?.ExteriorAppearanceName ?? "";
        }

        // Creates an object that only lives in the preview window, it's never added to the world
        private static UtinniCore.Utinni.Object CreatePreviewObject(string filename)
        {
            var objTemplate = ObjectTemplateList.GetObjectTemplateByFilename(filename);
            if (objTemplate == null)
            {
                return null;
            }

            string appearanceFilename = GetAppearanceFilename(objTemplate);
            if (string.IsNullOrEmpty(appearanceFilename))
            {
                return null;
            }

            var apperance = Appearance.Create(appearanceFilename);
            if (apperance == null)
            {
                return null;
            }

            var obj = UtinniCore.Utinni.Object.Ctor;
            TjtPreview.AddCustomization(obj.__Instance, objTemplate.__Instance);
            obj.SetAppearance(apperance);
            return obj;
        }

        // Directory mode lists names inside txtDirectoryPath, Recent and Favorites list paths below object/
        private string GetSelectedObjectFilename()
        {
            if (lbFiles.SelectedItem == null)
            {
                return "";
            }

            if (listMode == ListModes.Directory)
            {
                return "object/" + txtDirectoryPath.Text + lbFiles.SelectedItem;
            }

            return "object/" + lbFiles.SelectedItem;
        }

        private void cmbListMode_SelectedIndexChanged(object sender, EventArgs e)
        {
            listMode = cmbListMode.SelectedIndex < 0 ? ListModes.Directory : (ListModes)cmbListMode.SelectedIndex;

            if (listMode == ListModes.Directory)
            {
                // Force tvDirectories_AfterSelect to rebuild the list for the selected directory
                previousNode = null;
                currentFilenames = null;
                lbFiles.Items.Clear();
                if (tvDirectories.SelectedNode != null)
                {
                    tvDirectories_AfterSelect(tvDirectories, new TreeViewEventArgs(tvDirectories.SelectedNode));
                }
                else
                {
                    txtDirectoryPath.Text = "";
                }
                return;
            }

            txtDirectoryPath.Text = listMode == ListModes.Recent ? "Recently used objects" : "Favorite objects";
            ReloadHistoryList();
        }

        private void OnObjectHistoryChanged()
        {
            if (IsDisposed || listMode == ListModes.Directory)
            {
                return;
            }

            if (InvokeRequired)
            {
                BeginInvoke((MethodInvoker)OnObjectHistoryChanged);
                return;
            }

            ReloadHistoryList();
        }

        private void ReloadHistoryList()
        {
            object selected = lbFiles.SelectedItem;

            var filenames = listMode == ListModes.Recent ? ObjectHistory.Recent : ObjectHistory.Favorites;
            currentFilenames = filenames.Select(fn => fn.Substring("object/".Length)).ToList();

            lbFiles.BeginUpdate();
            lbFiles.Items.Clear();
            FilterFiles();
            lbFiles.EndUpdate();

            if (selected != null && lbFiles.Items.Contains(selected))
            {
                lbFiles.SelectedItem = selected;
            }
            else
            {
                RemovePreviewObject();
                UpdateSelectionControls();
            }
        }

        private void UpdateSelectionControls()
        {
            bool hasSelection = lbFiles.SelectedItem != null;
            btnCreateSnapshotNodesAtPlayer.Enabled = hasSelection;
            nudSnapshotNodeCount.Enabled = hasSelection;
        }

        private void cmsObjectFile_Opening(object sender, System.ComponentModel.CancelEventArgs e)
        {
            string filename = GetSelectedObjectFilename();
            tsmiToggleFavorite.Text = ObjectHistory.IsFavorite(filename) ? "Remove from favorites" : "Add to favorites";
            tsmiToggleFavorite.ShortcutKeyDisplayString = toggleFavoriteHotkey.GetKeyComboString();
            tsmiCopySpawnLine.Enabled = GroundScene.Get() != null;
            tsmiClearRecent.Visible = listMode == ListModes.Recent;
        }

        // Copies a spawn line for the object as if it stood where the player is, in the Snapshot panel's format
        private void CopySpawnLineAtPlayer(string filename)
        {
            if (string.IsNullOrEmpty(filename))
            {
                return;
            }

            var format = (WorldSnapshotImpl.LocationFormats)ini.GetInt("Snapshot", "locationExportFormat");
            if (format == WorldSnapshotImpl.LocationFormats.LocationTable)
            {
                // The location table describes a targeted object, so use the closest per-object format
                format = WorldSnapshotImpl.LocationFormats.SpawnSceneObject;
            }

            GroundSceneCallbacks.AddUpdateLoopCall(() =>
            {
                var player = Game.Player;
                if (player == null)
                {
                    return;
                }

                long cellId = player.ParentObject != null ? player.ParentObject.NetworkId : 0;
                string text = WorldSnapshotImpl.BuildLocationString(format, filename, player.Transform, cellId);
                ObjectHistory.AddRecent(filename);
                BeginInvoke((MethodInvoker)(() => Clipboard.SetText(text)));
            });
        }

        private void UpdatePreviewObject()
        {
            if (!chkPreview.Checked)
            {
                SetPreviewPaneVisible(false);
                RemovePreviewObject();
                return;
            }

            SetPreviewPaneVisible(true);

            if (lbFiles.SelectedItem == null)
            {
                previewPane.SetObjectName(null);
                RemovePreviewObject();
                return;
            }

            string filename = GetSelectedObjectFilename();
            ObjectPreviewPane form = previewPane;
            string objectName = lbFiles.SelectedItem.ToString();
            form.SetObjectName(objectName);

            GameCallbacks.AddPreMainLoopCall(() =>
            {
                try
                {
                    RemovePreviewObjectNow();

                    switch (TjtPreview.Install())
                    {
                        case TjtPreview.InstallResult.Ok:
                            break;
                        case TjtPreview.InstallResult.MissingDll:
                            form.SetProblem(objectName, "Preview needs TjtPreview.dll in the plugin's folder");
                            return;
                        case TjtPreview.InstallResult.UnsupportedClient:
                            form.SetProblem(objectName, "Preview isn't supported on this client");
                            return;
                        default:
                            form.SetProblem(objectName, "Preview couldn't hook into UtinniCore");
                            return;
                    }

                    if (IsAppearanceMissing(filename))
                    {
                        form.SetProblem(objectName, "Its appearance file is missing from the client");
                        return;
                    }

                    previewObject = CreatePreviewObject(filename);
                    if (previewObject == null)
                    {
                        form.SetProblem(objectName, "No appearance to preview");
                        return;
                    }

                    TjtPreview.SetObject(previewObject.__Instance);

                    var shownObject = previewObject;
                    var options = TjtPreview.GetCustomization(shownObject.__Instance);
                    if (options != null && options.Count > 0)
                    {
                        form.SetCustomization(new CustomizationTarget(options, null, () => previewObject == shownObject ? shownObject.__Instance : IntPtr.Zero));
                    }
                }
                catch (Exception ex)
                {
                    // Never let a bad template take the game thread down
                    Log.Warning("Object preview failed for " + filename + ": " + ex.Message);
                    form.SetProblem(objectName, "This object couldn't be loaded");
                }
            });
        }

        // Widens the browser to make room on the right, so the tree and list keep their size
        private void SetPreviewPaneVisible(bool visible)
        {
            if (isPreviewPaneShown == visible)
            {
                return;
            }
            isPreviewPaneShown = visible;

            // Put these back where they were afterwards, so only the new space on the right changes.
            // Setting the bounds again also refreshes their anchor distances for later resizes
            Control[] keepBounds = { lbFiles, txtDirectoryPath, cmbListMode };
            Rectangle[] bounds = new Rectangle[keepBounds.Length];
            for (int i = 0; i < keepBounds.Length; i++)
            {
                bounds[i] = keepBounds[i].Bounds;
            }

            int delta = PreviewPaneWidth + PreviewPaneGap;
            Width += visible ? delta : -delta;

            for (int i = 0; i < keepBounds.Length; i++)
            {
                keepBounds[i].Bounds = bounds[i];
            }

            if (visible)
            {
                previewPane.Bounds = new Rectangle(lbFiles.Right + PreviewPaneGap, txtDirectoryPath.Top, PreviewPaneWidth, lbFiles.Bottom - txtDirectoryPath.Top);
            }
            previewPane.Visible = visible;
        }

        private void RemovePreviewObject()
        {
            GameCallbacks.AddPreMainLoopCall(RemovePreviewObjectNow);
        }

        // Must run on the game thread
        private void RemovePreviewObjectNow()
        {
            if (previewObject != null)
            {
                TjtPreview.SetObject(IntPtr.Zero);
                previewPane.SetCustomization(null);
                previewObject.Remove();
                previewObject = null;
            }
        }

        // Game thread only. Vectors and transforms leak unless they're disposed
        private static void ClearLastDragPosition()
        {
            lastDragPosition?.Dispose();
            lastDragPosition = null;
        }

        private void UpdateDragDropObjectPosition(Vector position)
        {
            ClearLastDragPosition();
            lastDragPosition = new Vector(position);

            var obj = GetLiveDragDropObject();
            if (obj == null)
            {
                return;
            }

            using (Vector oldPos = obj.TransformO2w.Position)
            using (Transform newTransform = new Transform { Position = position })
            {
                obj.TransformO2w = newTransform;
                obj.PositionAndRotationChanged(false, oldPos);
            }
        }

        private void ConvertDragDropObjectToWorldSnapshotNode(string objectFilename)
        {
            GroundSceneCallbacks.AddUpdateLoopCall(() =>
            {
                // Still placed if the temporary object was deleted on the way, at the last spot it was dragged to
                if (!hasValidDragLocation || lastDragPosition == null)
                {
                    // Cleanup the temporary DragDrop object
                    CleanUpDragDropObject();
                    return;
                }

                WorldSnapshotReaderWriter.Node node = WorldSnapshotImpl.CreateNode(objectFilename, new Transform { Position = lastDragPosition });

                if (node != null)
                {
                    ObjectHistory.AddRecent(objectFilename);
                    editorPlugin.AddUndoCommand(this, new AddUndoCommandEventArgs(new SnapshotNodeAddRemoveCommand(node, true)));
                }

                // Cleanup the temporary DragDrop object
                CleanUpDragDropObject();
            });
        }

        private void OnDragDrop(object sender, DragEventArgs e)
        {
            if (dragDropObject != null || lastDragPosition != null)
            {
                ConvertDragDropObjectToWorldSnapshotNode((string)e.Data.GetData(DataFormats.Text));
            }

            GroundSceneCallbacks.AddUpdateLoopCall(() =>
            {
                UtinniCore.Utinni.Graphics.ShowMouseCursor(true);
            });
        }

        private static bool IsObjectFilename(string text)
        {
            return text != null && text.StartsWith("object/") && text.EndsWith(".iff");
        }

        private void OnDragEnter(object sender, DragEventArgs e)
        {
            // Text can be dragged in from anywhere
            if (GroundScene.Get() != null && IsObjectFilename(e.Data.GetData(DataFormats.Text) as string)) // ToDo custom format
            {
                this.Focus();
                this.BringToFront();
                if (dragDropObject == null)
                {
                    e.Effect = DragDropEffects.Copy;
                    string dragData = (string)e.Data.GetData(DataFormats.Text); // ToDo custom format 

                    hasValidDragLocation = false;
                    GameCallbacks.AddPreMainLoopCall(() =>
                    {
                        CreateDragDropObject(dragData);
                    });
                }
                else
                {
                    CleanUpDragDropObject();
                    e.Effect = DragDropEffects.None;
                }
            }
            else
            {
                e.Effect = DragDropEffects.None;
            }
        }

        private void OnDragOver(object sender, DragEventArgs e)
        {
            if (dragDropObject == null)
            {
                return;
            }

            GroundSceneCallbacks.AddUpdateLoopCall(() =>
            {
                if (GetLiveDragDropObject() == null)
                {
                    return;
                }

                Panel pnl = (Panel)sender;
                var point = pnl.PointToClient(Cursor.Position);
                using (Vector pos = new Vector())
                {
                    if (cui_hud.CollideCursorWithWorld(point.X, point.Y, pos, dragDropObject))
                    {
                        hasValidDragLocation = true;
                        UpdateDragDropObjectPosition(pos);
                    }
                }
            });
        }

        private void lbFiles_QueryContinueDrag(object sender, QueryContinueDragEventArgs e)
        {
            if (e.EscapePressed)
            {
                CleanUpDragDropObject();
                e.Action = DragAction.Cancel;
            }
        }

        private void CleanUpDragDropObject()
        {
            GameCallbacks.AddMainLoopCall(() =>
            {
                GetLiveDragDropObject()?.Remove();
                dragDropObject = null;
                ClearLastDragPosition();
            });
        }

        private void CreateSnapshotNodeAtPlayer()
        {
            string filename = GetSelectedObjectFilename();

            GroundSceneCallbacks.AddUpdateLoopCall(() =>
            {
                var player = Game.Player;
                if (player == null || IsAppearanceMissing(filename))
                {
                    return;
                }

                WorldSnapshotReaderWriter.Node node = WorldSnapshotImpl.CreateNode(filename, player.TransformO2w);

                if (node != null)
                {
                    ObjectHistory.AddRecent(filename);
                    editorPlugin.AddUndoCommand(this, new AddUndoCommandEventArgs(new SnapshotNodeAddRemoveCommand(node, true)));
                }
            });
        }

        private void btnCreateSnapshotNodesAtPlayer_Click(object sender, EventArgs e)
        {
            // ToDo SelectChanged events for listbox are broken with manual add, implement enable/disable of the controls down the road instead of this check
            if (lbFiles.SelectedIndex == -1 || GroundScene.Get() == null)
            {
                return;
            }

            for (int i = 0; i < nudSnapshotNodeCount.Value; i++)
            {
                CreateSnapshotNodeAtPlayer();
            }
        }

        private void tsmiCreateSnapshotNodeAtPlayer_Click(object sender, EventArgs e)
        {
            CreateSnapshotNodeAtPlayer();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            foreach (Hotkey hotkey in new[] { keepOnTopHotkey, toggleFavoriteHotkey })
            {
                if (hotkey.Enabled && hotkey.ModifierKeys == (keyData & Keys.Modifiers) && hotkey.Key == (keyData & Keys.KeyCode))
                {
                    hotkey.OnDownCallback();
                    return true;
                }
            }

            return base.ProcessCmdKey(ref msg, keyData);
        }

        // Only acts while the browser has focus, so the binding doesn't steal the key from the game
        private void ToggleSelectedFavorite()
        {
            if (!ContainsFocus || lbFiles.SelectedItem == null)
            {
                return;
            }

            ObjectHistory.ToggleFavorite(GetSelectedObjectFilename());
        }

        private void ToggleKeepOnTop()
        {
            chkKeepOnTop.Checked = !chkKeepOnTop.Checked;
        }

        private void chkKeepOnTop_CheckedChanged(object sender, EventArgs e)
        {
            TopMost = chkKeepOnTop.Checked;
        }

        private void chkPreview_CheckedChanged(object sender, EventArgs e)
        {
            UpdatePreviewObject();
        }

        private void lbFiles_KeyUp(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Up || e.KeyCode == Keys.Down || e.KeyCode == Keys.PageUp || e.KeyCode == Keys.PageDown || e.KeyCode == Keys.Home || e.KeyCode == Keys.End)
            {
                UpdatePreviewObject();
            }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            ObjectHistory.Changed -= OnObjectHistoryChanged;
            RemovePreviewObject();
            base.OnFormClosed(e);
        }
    }
}

