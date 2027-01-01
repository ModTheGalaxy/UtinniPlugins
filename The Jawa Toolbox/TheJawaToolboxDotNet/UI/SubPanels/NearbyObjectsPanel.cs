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
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using TJT.SWG;
using UtinniCore.Utinni;
using UtinniCoreDotNet.Callbacks;
using UtinniCoreDotNet.UI.Controls;
using UtinniCoreDotNet.UI.Theme;
using UtinniCoreDotNet.Utility;
using Transform = UtinniCore.Swg.Math.Transform;

namespace TJT.UI.SubPanels
{
    // Lists the snapshot's objects around the player, including sounds, particles and flora that can't be clicked in the world
    public class NearbyObjectsPanel : SubPanel
    {
        private const string Sound = "Sound";
        private const string Particle = "Particle";
        private const string Flora = "Flora";
        private const string Other = "Object";

        private class Entry
        {
            public int Id;
            public string Type;
            public string Template;
            public float X, Y, Z; // Client axes, Y is height
            public float Distance;
            public bool IsLoaded;
            public bool IsInCell;
            public float Range; // Sounds: full volume distance, 0 for none
        }

        private readonly UtINI ini;

        private readonly UtinniToggle chkMarkers;
        private readonly UtinniToggle chkSounds;
        private readonly UtinniToggle chkParticles;
        private readonly UtinniToggle chkFlora;
        private readonly UtinniToggle chkOther;
        private readonly UtinniToggle chkClickToSelect;
        private readonly UtinniToggle chkSoundRanges;
        private readonly UtinniNumericUpDown nudRadius;
        private readonly UtinniButton btnRefresh;
        private readonly UtinniTextbox txtFilter;
        private readonly ListView lvObjects;
        private readonly UtinniButton btnSelect;
        private readonly UtinniLabel lblStatus;
        private readonly ContextMenuStrip cmsObject = new ContextMenuStrip();
        private readonly ToolStripMenuItem tsmiToggleFavorite = new ToolStripMenuItem("Add to favorites");
        private readonly ToolStripMenuItem tsmiCopyServerTemplate = new ToolStripMenuItem("Copy server template path");
        private readonly ToolStripMenuItem tsmiSelect = new ToolStripMenuItem("Select in world");

        private List<Entry> entries = new List<Entry>();
        private readonly Timer markerTimer;
        private long lastHoveredMarker;

        // Auto refresh, so objects placed or deleted get their markers without pressing Refresh
        private const string idleStatus = "Refresh to list the snapshot's objects around you";

        private const int autoRefreshTicks = 10; // Of the marker timer, about once a second
        private const float autoRefreshDistance = 15.0f;
        private const int autoRefreshMaxAgeMs = 10000;
        private int autoRefreshTick;
        private volatile bool isRefreshing;
        private int lastNodeCountTotal = -1; // Game thread only, like the two below
        private float lastRefreshX, lastRefreshZ;
        private int lastRefreshTime;

        public NearbyObjectsPanel(UtINI ini) : base("Nearby Objects")
        {
            this.ini = ini;

            ini.AddSetting("NearbyObjects", "showMarkers", "true", UtINI.Value.Types.VtBool);
            ini.AddSetting("NearbyObjects", "showSounds", "true", UtINI.Value.Types.VtBool);
            ini.AddSetting("NearbyObjects", "showParticles", "true", UtINI.Value.Types.VtBool);
            ini.AddSetting("NearbyObjects", "showFlora", "true", UtINI.Value.Types.VtBool);
            ini.AddSetting("NearbyObjects", "showObjects", "true", UtINI.Value.Types.VtBool);
            ini.AddSetting("NearbyObjects", "radius", "100", UtINI.Value.Types.VtInt);
            ini.AddSetting("NearbyObjects", "clickToSelect", "true", UtINI.Value.Types.VtBool);
            ini.AddSetting("NearbyObjects", "showSoundRanges", "true", UtINI.Value.Types.VtBool);
            ini.Load();

            SuspendLayout();
            Name = "NearbyObjectsPanel";
            AutoScaleDimensions = new SizeF(6F, 13F);
            AutoScaleMode = AutoScaleMode.Font;
            Height = 408;

            // Toggles size themselves to fit their text
            chkOther = CreateToggle("Objects", 3, 3);
            chkSounds = CreateToggle("Sounds", 105, 3);
            chkParticles = CreateToggle("Particles", 207, 3);
            chkFlora = CreateToggle("Flora", 314, 3);
            chkOther.Checked = ini.GetBool("NearbyObjects", "showObjects");
            chkSounds.Checked = ini.GetBool("NearbyObjects", "showSounds");
            chkParticles.Checked = ini.GetBool("NearbyObjects", "showParticles");
            chkFlora.Checked = ini.GetBool("NearbyObjects", "showFlora");
            foreach (var chk in new[] { chkOther, chkSounds, chkParticles, chkFlora })
            {
                chk.CheckedChanged += (s, e) => { SaveSettings(); RefreshList(); };
            }

            chkMarkers = CreateToggle("Show markers", 3, 29);
            chkMarkers.Checked = ini.GetBool("NearbyObjects", "showMarkers");
            chkMarkers.CheckedChanged += (s, e) => { SaveSettings(); SendMarkers(); };

            var lblRadius = new UtinniLabel { Text = "Radius (0 = all)", AutoSize = true, ForeColor = Colors.Font(), Location = new Point(165, 32) };
            nudRadius = new UtinniNumericUpDown
            {
                Location = new Point(255, 29),
                Size = new Size(60, 20),
                Minimum = 0,
                Maximum = 16000,
                Increment = 25,
                BackColor = Colors.PrimaryHighlight(),
                ForeColor = Colors.Font(),
                BorderStyle = BorderStyle.FixedSingle,
                DrawOutline = false,
                TextAlign = HorizontalAlignment.Right
            };
            nudRadius.Value = Math.Max(0, Math.Min(16000, ini.GetInt("NearbyObjects", "radius")));
            nudRadius.ValueChanged += (s, e) => SaveSettings();

            btnRefresh = CreateButton("Refresh", 330, 29, 84);
            btnRefresh.Click += (s, e) => RefreshList();

            // Clicking sounds, particles and flora in the world, which the game itself ignores
            chkClickToSelect = CreateToggle("Click to select", 3, 55);
            chkClickToSelect.Size = new Size(150, 20);
            chkClickToSelect.Checked = ini.GetBool("NearbyObjects", "clickToSelect");
            chkSoundRanges = CreateToggle("Sound ranges", 165, 55);
            chkSoundRanges.Size = new Size(150, 20);
            chkSoundRanges.Checked = ini.GetBool("NearbyObjects", "showSoundRanges");
            foreach (var chk in new[] { chkClickToSelect, chkSoundRanges })
            {
                chk.CheckedChanged += (s, e) => { SaveSettings(); SendMarkers(); };
            }

            var lblFilter = new UtinniLabel { Text = "Filter", AutoSize = true, ForeColor = Colors.Font(), Location = new Point(1, 84) };
            txtFilter = new UtinniTextbox
            {
                Location = new Point(40, 81),
                Size = new Size(374, 20),
                BackColor = Colors.PrimaryHighlight(),
                ForeColor = Colors.Font(),
                BorderStyle = BorderStyle.FixedSingle
            };
            txtFilter.TextChanged += (s, e) => PopulateList();

            lvObjects = new ListView
            {
                Location = new Point(3, 107),
                Size = new Size(411, 240),
                View = View.Details,
                FullRowSelect = true,
                MultiSelect = false,
                HideSelection = false,
                BorderStyle = BorderStyle.None,
                BackColor = Colors.PrimaryHighlight(),
                ForeColor = Colors.Font(),
                HeaderStyle = ColumnHeaderStyle.Nonclickable,
                OwnerDraw = true
            };
            lvObjects.Columns.Add("Type", 52);
            lvObjects.Columns.Add("Template", 150);
            lvObjects.Columns.Add("Dist", 38, HorizontalAlignment.Right);
            lvObjects.Columns.Add("X", 52, HorizontalAlignment.Right);
            lvObjects.Columns.Add("Y", 52, HorizontalAlignment.Right);
            lvObjects.Columns.Add("Height", 48, HorizontalAlignment.Right);
            lvObjects.DrawColumnHeader += lvObjects_DrawColumnHeader;
            lvObjects.DrawItem += (s, e) => { };
            lvObjects.DrawSubItem += (s, e) => e.DrawDefault = true;
            lvObjects.MouseDoubleClick += (s, e) => SelectInWorld();
            lvObjects.SelectedIndexChanged += (s, e) => UpdateButtons();
            lvObjects.MouseUp += lvObjects_MouseUp;

            tsmiToggleFavorite.Click += (s, e) => ToggleFavorite();
            tsmiCopyServerTemplate.Click += (s, e) => CopyServerTemplate();
            tsmiSelect.Click += (s, e) => SelectInWorld();
            cmsObject.Items.AddRange(new ToolStripItem[] { tsmiToggleFavorite, tsmiCopyServerTemplate, tsmiSelect });
            cmsObject.Opening += cmsObject_Opening;

            // Copying goes through the Snapshot panel's Copy Location, which works on the selected object
            btnSelect = CreateButton("Select", 3, 353, 90);
            btnSelect.Click += (s, e) => SelectInWorld();

            lblStatus = new UtinniLabel
            {
                Location = new Point(3, 377),
                Size = new Size(411, 28),
                AutoEllipsis = true,
                ForeColor = Colors.Font(),
                TextAlign = ContentAlignment.MiddleLeft,
                Text = idleStatus
            };

            Controls.AddRange(new Control[] { chkMarkers, chkOther, chkSounds, chkParticles, chkFlora, lblRadius, nudRadius, btnRefresh, chkClickToSelect, chkSoundRanges, lblFilter, txtFilter, lvObjects, btnSelect, lblStatus });
            ResumeLayout(false);
            PerformLayout();

            UpdateButtons();

            markerTimer = new Timer { Interval = 100 };
            markerTimer.Tick += (s, e) => PollMarkers();
            markerTimer.Start();

            GameCallbacks.AddCleanupSceneCall(OnCleanupScene);
            // Traveling to another planet replaces the scene without the cleanup call
            GameCallbacks.AddSetupSceneCall(OnCleanupScene);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            HistoryList.CaptureUiThread();
        }

        // Game thread. The markers and the list belong to the scene being left
        private void OnCleanupScene()
        {
            TjtPreview.SetMarkers(null);
            lastNodeCountTotal = -1;
            if (!IsHandleCreated || IsDisposed)
            {
                return;
            }

            BeginInvoke((MethodInvoker)(() =>
            {
                entries = new List<Entry>();
                lvObjects.Items.Clear();
                lastHoveredMarker = 0;
                UpdateButtons();
                lblStatus.Text = idleStatus;
            }));
        }

        private UtinniToggle CreateToggle(string text, int x, int y)
        {
            return new UtinniToggle { Text = text, Location = new Point(x, y), Size = new Size(100, 20), DrawOutline = false, UseVisualStyleBackColor = true };
        }

        private UtinniButton CreateButton(string text, int x, int y, int width)
        {
            return new UtinniButton
            {
                Text = text,
                Location = new Point(x, y),
                Size = new Size(width, 20),
                BackColor = Colors.Secondary(),
                ForeColor = Colors.Font(),
                FlatStyle = FlatStyle.Popup,
                DrawOutline = false,
                UseDisableColor = true,
                UseVisualStyleBackColor = false
            };
        }

        private void SaveSettings()
        {
            ini.SetBool("NearbyObjects", "showMarkers", chkMarkers.Checked);
            ini.SetBool("NearbyObjects", "showSounds", chkSounds.Checked);
            ini.SetBool("NearbyObjects", "showParticles", chkParticles.Checked);
            ini.SetBool("NearbyObjects", "showFlora", chkFlora.Checked);
            ini.SetBool("NearbyObjects", "showObjects", chkOther.Checked);
            ini.SetInt("NearbyObjects", "radius", (int)nudRadius.Value);
            ini.SetBool("NearbyObjects", "clickToSelect", chkClickToSelect.Checked);
            ini.SetBool("NearbyObjects", "showSoundRanges", chkSoundRanges.Checked);
            ini.Save();
        }

        private static string Classify(string templateName)
        {
            if (string.IsNullOrEmpty(templateName))
            {
                return null;
            }

            string path = templateName.ToLowerInvariant();
            string name = path.Substring(path.LastIndexOf('/') + 1);

            if (path.Contains("/soundobject/"))
            {
                return Sound;
            }

            if (path.Contains("/particle/") || name.StartsWith("shared_pt_"))
            {
                return Particle;
            }

            if (path.Contains("/flora/") || name.Contains("flora_") || name.Contains("_tree_") || name.StartsWith("shared_tree") || name.EndsWith("_tree.iff") || name.Contains("foliage"))
            {
                return Flora;
            }

            // Cells are just rooms of their building
            if (path.StartsWith("object/cell/"))
            {
                return null;
            }

            return Other;
        }

        private void SetStatus(string text)
        {
            if (IsDisposed)
            {
                return;
            }

            if (InvokeRequired)
            {
                BeginInvoke((MethodInvoker)(() => SetStatus(text)));
                return;
            }

            lblStatus.Text = text;
        }

        private static readonly float[] transformBuffer = new float[12];

        // Game thread only. Changes a position in the transform to one in its parent, 0, 0, 0 gives the transform's own position.
        // Utinni's vectors are never freed unless they're disposed, and the search needs thousands of them every few seconds
        private static void ToParent(Transform transform, ref float x, ref float y, ref float z)
        {
            // 3 rows of 4 floats, the last of each row is the position
            var m = transformBuffer;
            Marshal.Copy(transform.__Instance, m, 0, m.Length);
            float px = x, py = y, pz = z;
            x = m[0] * px + m[1] * py + m[2] * pz + m[3];
            y = m[4] * px + m[5] * py + m[6] * pz + m[7];
            z = m[8] * px + m[9] * py + m[10] * pz + m[11];
        }

        private void RefreshList(bool isAuto = false)
        {
            if (GroundScene.Get() == null)
            {
                if (!isAuto)
                {
                    SetStatus("Load into a scene first");
                }
                return;
            }

            if (isRefreshing)
            {
                return;
            }
            isRefreshing = true;

            bool showSounds = chkSounds.Checked;
            bool showParticles = chkParticles.Checked;
            bool showFlora = chkFlora.Checked;
            bool showOther = chkOther.Checked;
            float radius = (float)nudRadius.Value;

            if (!isAuto)
            {
                btnRefresh.Enabled = false;
                SetStatus("Searching...");
            }

            GroundSceneCallbacks.AddUpdateLoopCall(() =>
            {
                if (isAuto && !IsAutoRefreshDue())
                {
                    isRefreshing = false;
                    return;
                }

                var found = new List<Entry>();
                int total = 0;
                string problem = null;
                if (!isAuto)
                {
                    SoundRanges.Clear(); // Picks up edited sound files
                }

                try
                {
                    var snapshot = WorldSnapshotReaderWriter.Get();
                    var player = Game.Player;
                    if (snapshot == null || player == null)
                    {
                        problem = "No snapshot or player loaded";
                    }
                    else
                    {
                        float px = 0, py = 0, pz = 0;
                        ToParent(player.TransformO2w, ref px, ref py, ref pz);

                        var stack = new Stack<KeyValuePair<WorldSnapshotReaderWriter.Node, bool>>();
                        for (int i = snapshot.NodeCount - 1; i >= 0; i--)
                        {
                            stack.Push(new KeyValuePair<WorldSnapshotReaderWriter.Node, bool>(snapshot.GetNodeAt(i), false));
                        }

                        while (stack.Count > 0)
                        {
                            var pair = stack.Pop();
                            var node = pair.Key;
                            if (node == null || node.IsDeleted)
                            {
                                continue;
                            }

                            bool isChild = pair.Value;
                            string type = Classify(node.ObjectTemplateName);
                            bool wanted = (type == Sound && showSounds) || (type == Particle && showParticles) || (type == Flora && showFlora) || (type == Other && showOther);
                            if (type != null)
                            {
                                total++;
                            }

                            if (wanted)
                            {
                                var entry = new Entry { Id = node.Id, Type = type, Template = node.ObjectTemplateName, IsInCell = isChild };
                                var obj = Network.GetObjectById(node.Id);
                                if (obj != null)
                                {
                                    ToParent(obj.TransformO2w, ref entry.X, ref entry.Y, ref entry.Z);
                                    entry.IsLoaded = true;
                                }
                                else
                                {
                                    // Things in buildings are placed relative to their room, and the room to its building
                                    for (var part = node; part != null; part = part.ParentNode)
                                    {
                                        ToParent(part.Transform, ref entry.X, ref entry.Y, ref entry.Z);
                                    }
                                }

                                float dx = entry.X - px, dy = entry.Y - py, dz = entry.Z - pz;
                                entry.Distance = (float)Math.Sqrt(dx * dx + dy * dy + dz * dz);
                                if (radius <= 0 || entry.Distance <= radius)
                                {
                                    if (type == Sound)
                                    {
                                        entry.Range = SoundRanges.Get(entry.Template);
                                    }
                                    found.Add(entry);
                                }
                            }

                            for (int i = SnapshotNodes.GetChildCount(node) - 1; i >= 0; i--)
                            {
                                stack.Push(new KeyValuePair<WorldSnapshotReaderWriter.Node, bool>(node.GetChildAt(i), true));
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    problem = "Search failed: " + ex.Message;
                    Log.Error("Nearby objects search failed: " + ex);
                }

                found.Sort((a, b) => a.Distance.CompareTo(b.Distance));
                RememberRefresh();

                if (IsDisposed || !IsHandleCreated)
                {
                    isRefreshing = false;
                    return;
                }

                BeginInvoke((MethodInvoker)(() =>
                {
                    isRefreshing = false;
                    btnRefresh.Enabled = true;
                    if (problem != null)
                    {
                        if (!isAuto)
                        {
                            SetStatus(problem);
                        }
                        return;
                    }

                    bool isSame = IsSameList(entries, found);
                    entries = found;
                    if (isAuto && isSame)
                    {
                        return; // Leave the list alone so it doesn't jump around while it's being used
                    }

                    PopulateList();
                    string range = radius > 0 ? " within " + radius.ToString(CultureInfo.InvariantCulture) + " m" : "";
                    SetStatus(found.Count + " found" + range + " (" + total + " in the snapshot). Double-click to select, then Copy Location in the Snapshot panel");
                }));
            });
        }

        // Game thread
        private bool IsAutoRefreshDue()
        {
            var snapshot = WorldSnapshotReaderWriter.Get();
            var player = Game.Player;
            if (snapshot == null || player == null)
            {
                return false;
            }

            // Deleting a node doesn't change the count, but its object leaves the world
            var listed = entries;
            if (listed.Any(entry => entry.IsLoaded && Network.GetObjectById(entry.Id) == null))
            {
                return true;
            }

            float x = 0, y = 0, z = 0;
            ToParent(player.TransformO2w, ref x, ref y, ref z);
            float dx = x - lastRefreshX, dz = z - lastRefreshZ;
            return snapshot.NodeCountTotal != lastNodeCountTotal || dx * dx + dz * dz > autoRefreshDistance * autoRefreshDistance || unchecked(Environment.TickCount - lastRefreshTime) > autoRefreshMaxAgeMs;
        }

        // Game thread
        private void RememberRefresh()
        {
            var snapshot = WorldSnapshotReaderWriter.Get();
            var player = Game.Player;
            lastNodeCountTotal = snapshot != null ? snapshot.NodeCountTotal : -1;
            if (player != null)
            {
                float x = 0, y = 0, z = 0;
                ToParent(player.TransformO2w, ref x, ref y, ref z);
                lastRefreshX = x;
                lastRefreshZ = z;
            }
            lastRefreshTime = Environment.TickCount;
        }

        private static bool IsSameList(List<Entry> a, List<Entry> b)
        {
            if (a.Count != b.Count)
            {
                return false;
            }

            var known = new HashSet<long>(a.Select(entry => ((long)entry.Id << 1) | (entry.IsLoaded ? 1L : 0L)));
            return b.All(entry => known.Contains(((long)entry.Id << 1) | (entry.IsLoaded ? 1L : 0L)));
        }

        private void PopulateList()
        {
            string filter = txtFilter.Text.Trim().ToLowerInvariant();
            var selected = GetSelectedEntry();
            var topItem = lvObjects.Items.Count > 0 ? lvObjects.TopItem : null;
            var topEntry = topItem != null ? (Entry)topItem.Tag : null;

            lvObjects.BeginUpdate();
            lvObjects.Items.Clear();
            foreach (var entry in entries)
            {
                if (filter.Length > 0 && !entry.Template.ToLowerInvariant().Contains(filter))
                {
                    continue;
                }

                string name = entry.Template.Substring(entry.Template.LastIndexOf('/') + 1);
                // Shown as Core3 coordinates: x, y = client Z, height = client Y
                var item = new ListViewItem(new[]
                {
                    entry.Type,
                    name,
                    entry.Distance.ToString("0", CultureInfo.InvariantCulture),
                    entry.X.ToString("0.#", CultureInfo.InvariantCulture),
                    entry.Z.ToString("0.#", CultureInfo.InvariantCulture),
                    entry.Y.ToString("0.#", CultureInfo.InvariantCulture)
                });
                item.Tag = entry;
                item.ToolTipText = entry.Template;
                if (!entry.IsLoaded)
                {
                    item.ForeColor = Colors.FontDisabled(); // Too far away to be in the world, can't be selected
                }
                lvObjects.Items.Add(item);
                if (selected != null && entry.Id == selected.Id)
                {
                    item.Selected = true;
                }
            }

            // Keep the place in the list across refreshes
            var top = topEntry != null ? FindItem(topEntry.Id) : null;
            if (top != null)
            {
                lvObjects.TopItem = top;
            }
            lvObjects.EndUpdate();

            UpdateButtons();
            SendMarkers();
        }

        // Marks what the list shows, so the filter and type toggles apply to the markers too
        private void SendMarkers()
        {
            if (GroundScene.Get() == null)
            {
                return;
            }

            // Click to select and the sound ranges use the list too, so it's sent even with the markers hidden
            var options = GetMarkerOptions();
            TjtPreview.MarkerData[] markers = null;
            if (options != TjtPreview.MarkerOptions.None)
            {
                markers = lvObjects.Items.Cast<ListViewItem>().Select(item =>
                {
                    var entry = (Entry)item.Tag;
                    var type = entry.Type == Sound ? TjtPreview.MarkerType.Sound : entry.Type == Particle ? TjtPreview.MarkerType.Particle : entry.Type == Flora ? TjtPreview.MarkerType.Flora : TjtPreview.MarkerType.Object;
                    return new TjtPreview.MarkerData { NetworkId = entry.Id, X = entry.X, Y = entry.Y, Z = entry.Z, Type = type, Range = entry.Range };
                }).ToArray();
            }

            GroundSceneCallbacks.AddUpdateLoopCall(() =>
            {
                TjtPreview.SetMarkerOptions(options);
                if (!TjtPreview.SetMarkers(markers))
                {
                    SetStatus("Markers aren't supported on this client");
                }
            });
        }

        private ListViewItem FindItem(long networkId)
        {
            return lvObjects.Items.Cast<ListViewItem>().FirstOrDefault(item => ((Entry)item.Tag).Id == networkId);
        }

        private TjtPreview.MarkerOptions GetMarkerOptions()
        {
            var options = TjtPreview.MarkerOptions.None;
            if (chkMarkers.Checked)
            {
                options |= TjtPreview.MarkerOptions.DrawMarkers;
            }
            if (chkClickToSelect.Checked)
            {
                options |= TjtPreview.MarkerOptions.ClickToSelect;
            }
            if (chkSoundRanges.Checked)
            {
                options |= TjtPreview.MarkerOptions.SoundRanges;
            }
            return options;
        }

        // Shows what's under the cursor and follows clicks on markers and hidden objects in the world
        private void PollMarkers()
        {
            bool isInUse = GetMarkerOptions() != TjtPreview.MarkerOptions.None;
            if (isInUse && ++autoRefreshTick >= autoRefreshTicks)
            {
                autoRefreshTick = 0;
                RefreshList(true);
            }

            if (!isInUse || lvObjects.Items.Count == 0)
            {
                return;
            }

            long clicked = TjtPreview.TakeClickedMarker();
            if (clicked != 0)
            {
                var item = FindItem(clicked);
                if (item != null)
                {
                    lvObjects.SelectedItems.Clear();
                    item.Selected = true;
                    item.EnsureVisible();
                    SetStatus("Selected " + ((Entry)item.Tag).Template + ". Copy Location in the Snapshot panel, or turn on node editing to move it");
                }
                lastHoveredMarker = 0;
                return;
            }

            long hovered = TjtPreview.GetHoveredMarker();
            if (hovered == lastHoveredMarker)
            {
                return;
            }

            lastHoveredMarker = hovered;
            var hoveredItem = hovered != 0 ? FindItem(hovered) : null;
            if (hoveredItem != null)
            {
                var entry = (Entry)hoveredItem.Tag;
                string range = entry.Range > 0 ? ", full volume within " + entry.Range.ToString("0.#", CultureInfo.InvariantCulture) + " m" : "";
                SetStatus(entry.Type + ": " + entry.Template + " (click to select" + range + ")");
            }
        }

        private Entry GetSelectedEntry()
        {
            return lvObjects.SelectedItems.Count > 0 ? (Entry)lvObjects.SelectedItems[0].Tag : null;
        }

        private void UpdateButtons()
        {
            bool hasSelection = GetSelectedEntry() != null;
            btnSelect.Enabled = hasSelection;
        }

        private void SelectInWorld()
        {
            var entry = GetSelectedEntry();
            if (entry == null || GroundScene.Get() == null)
            {
                return;
            }

            GroundSceneCallbacks.AddUpdateLoopCall(() =>
            {
                var obj = Network.GetObjectById(entry.Id);
                if (obj == null)
                {
                    SetStatus("Not loaded, move closer and Refresh");
                    return;
                }

                switch (TjtPreview.SelectObject(obj))
                {
                    case TjtPreview.SelectResult.Ok:
                        SetStatus("Selected " + entry.Template.Substring(entry.Template.LastIndexOf('/') + 1) + ". Copy Location in the Snapshot panel, or turn on node editing to move it");
                        break;
                    case TjtPreview.SelectResult.Unsupported:
                        SetStatus("Selecting isn't supported on this client");
                        break;
                    default:
                        SetStatus("Selecting failed, see TjtPreview.log");
                        break;
                }
            });
        }

        private void lvObjects_MouseUp(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Right)
            {
                return;
            }

            var item = lvObjects.GetItemAt(e.X, e.Y);
            if (item == null)
            {
                return;
            }

            lvObjects.SelectedItems.Clear();
            item.Selected = true;
            cmsObject.Show(lvObjects, e.Location);
        }

        private void cmsObject_Opening(object sender, System.ComponentModel.CancelEventArgs e)
        {
            var entry = GetSelectedEntry();
            if (entry == null)
            {
                e.Cancel = true;
                return;
            }

            // Shared with the Object Browser's favorites
            tsmiToggleFavorite.Text = ObjectHistory.IsFavorite(entry.Template) ? "Remove from favorites" : "Add to favorites";
            tsmiSelect.Enabled = entry.IsLoaded;
        }

        private void ToggleFavorite()
        {
            var entry = GetSelectedEntry();
            if (entry == null)
            {
                return;
            }

            bool wasFavorite = ObjectHistory.IsFavorite(entry.Template);
            ObjectHistory.ToggleFavorite(entry.Template);
            SetStatus((wasFavorite ? "Removed from favorites: " : "Added to favorites: ") + entry.Template);
        }

        private void CopyServerTemplate()
        {
            var entry = GetSelectedEntry();
            if (entry == null)
            {
                return;
            }

            string serverTemplate = ObjectHistory.ToServerTemplate(entry.Template);
            Clipboard.SetText(serverTemplate);
            SetStatus("Copied " + serverTemplate);
        }

        private void lvObjects_DrawColumnHeader(object sender, DrawListViewColumnHeaderEventArgs e)
        {
            using (var background = new SolidBrush(Colors.Primary()))
            {
                e.Graphics.FillRectangle(background, e.Bounds);
            }

            var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | (e.Header.TextAlign == HorizontalAlignment.Right ? TextFormatFlags.Right : TextFormatFlags.Left);
            var bounds = new Rectangle(e.Bounds.X + 4, e.Bounds.Y, e.Bounds.Width - 8, e.Bounds.Height);
            TextRenderer.DrawText(e.Graphics, e.Header.Text, lvObjects.Font, bounds, Colors.Font(), flags);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.F5)
            {
                RefreshList();
                return true;
            }

            return base.ProcessCmdKey(ref msg, keyData);
        }
    }
}
