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
using System.Windows.Forms;
using TJT.SWG;
using TJT.UI.Forms;
using UtinniCore.Swg.Math;
using UtinniCore.Utinni;
using UtinniCoreDotNet.Hotkeys;
using UtinniCoreDotNet.PluginFramework;
using UtinniCoreDotNet.UI.Controls;
using UtinniCoreDotNet.UI.Theme;

namespace TJT.UI.SubPanels
{
    public interface ISnapshotPanel : ISceneAvailability
    {
        void SetCmbSnapshots(List<string> snapshots);
        void UpdateNodeEditingMode(bool enable);
        void UpdateSelectedNodeControls(WorldSnapshotReaderWriter.Node node, string cellName = "", string typeText = "");
        void UpdateSelectedNodeControlsPosition(Vector position);
        void UpdateSelectedNodeControlsRadius(float radius);
        void UpdateGizmoModeControls(bool value);
        void UpdateGizmoOperationControls(bool value);
        void UpdateGizmoSnapControl(bool value);
        void SetClipboardText(string text);
        void SetMessage(string text);
        void OnSavedAs(string name);
    }

    public partial class SnapshotPanel : SubPanel, ISnapshotPanel
    {
        private readonly WorldSnapshotImpl worldSnapshot;

        private readonly UtINI ini;

        // Every snapshot file the client knows about, plus ones saved this session
        private readonly List<string> allSnapshots = new List<string>();
        private readonly UtinniButton btnFavoriteSnapshot;
        private readonly UtinniLabel lblMessage;
        private readonly ToolTip toolTip = new ToolTip();

        // A dropdown entry, favorites are shown with a star
        private class SnapshotItem
        {
            public string Name;

            public override string ToString()
            {
                return SnapshotHistory.IsFavorite(Name) ? "\u2605 " + Name : Name;
            }
        }

        public SnapshotPanel(IEditorPlugin editorPlugin, HotkeyManager hotkeyManager, UtINI ini) : base("Snapshot")
        {
            InitializeComponent();

            worldSnapshot = new WorldSnapshotImpl(this, editorPlugin, hotkeyManager);

            this.ini = ini;

            CreateSettings();
            ini.Load();

            txtNewNodeFilename.Text = ini.GetString("Snapshot", "defaultNodeObjectFilename");
            chkEnableNodeEditing.Checked = ini.GetBool("Snapshot", "autoEnableSnapshotEditing");
            chkAllowTargetEverything.Checked = ini.GetBool("Snapshot", "autoAllowTargetEverything");

            int locationFormat = ini.GetInt("Snapshot", "locationExportFormat");
            cmbLocationFormat.SelectedIndex = locationFormat >= 0 && locationFormat < cmbLocationFormat.Items.Count ? locationFormat : 0;

            btnFavoriteSnapshot = new UtinniButton
            {
                Text = "\u2606",
                Location = new System.Drawing.Point(220, 3),
                Size = new System.Drawing.Size(20, 21),
                FlatStyle = FlatStyle.Popup,
                BackColor = System.Drawing.Color.FromArgb(0, 122, 204),
                ForeColor = System.Drawing.Color.WhiteSmoke,
                UseVisualStyleBackColor = false,
                TabStop = false
            };
            btnFavoriteSnapshot.Click += (s, e) => ToggleFavoriteSnapshot();
            Controls.Add(btnFavoriteSnapshot);

            lblMessage = new UtinniLabel
            {
                Location = new System.Drawing.Point(0, 118),
                Size = new System.Drawing.Size(235, 15),
                ForeColor = Colors.Font()
            };
            Controls.Add(lblMessage);

            cmbSnapshots.SelectedIndexChanged += (s, e) => UpdateFavoriteButton();
            SnapshotHistory.Changed += () => PopulateSnapshots(GetSelectedSnapshot());
            HandleCreated += (s, e) => HistoryList.CaptureUiThread();
        }

        private string GetSelectedSnapshot()
        {
            return (cmbSnapshots.SelectedItem as SnapshotItem)?.Name;
        }

        // Favorites first, then recent ones, then the rest alphabetically
        private void PopulateSnapshots(string selectName)
        {
            var favorites = SnapshotHistory.Favorites;
            var recent = SnapshotHistory.Recent;
            var names = new List<string>();
            foreach (string name in favorites.Concat(recent).Concat(allSnapshots.OrderBy(n => n, StringComparer.OrdinalIgnoreCase)))
            {
                // Only list files that exist, or were saved this session
                if (allSnapshots.Contains(name, StringComparer.OrdinalIgnoreCase) && !names.Contains(name, StringComparer.OrdinalIgnoreCase))
                {
                    names.Add(name);
                }
            }

            cmbSnapshots.BeginUpdate();
            cmbSnapshots.Items.Clear();
            cmbSnapshots.Items.AddRange(names.Select(n => (object)new SnapshotItem { Name = n }).ToArray());
            int index = selectName != null ? names.FindIndex(n => string.Equals(n, selectName, StringComparison.OrdinalIgnoreCase)) : -1;
            cmbSnapshots.SelectedIndex = index >= 0 ? index : (names.Count > 0 ? 0 : -1);
            cmbSnapshots.EndUpdate();
            UpdateFavoriteButton();
        }

        private void UpdateFavoriteButton()
        {
            string name = GetSelectedSnapshot();
            bool isFavorite = name != null && SnapshotHistory.IsFavorite(name);
            btnFavoriteSnapshot.Text = isFavorite ? "\u2605" : "\u2606";
            btnFavoriteSnapshot.Enabled = cmbSnapshots.Enabled && name != null;
            toolTip.SetToolTip(btnFavoriteSnapshot, isFavorite ? "Remove from favorites" : "Add to favorites");
        }

        private void ToggleFavoriteSnapshot()
        {
            string name = GetSelectedSnapshot();
            if (name != null)
            {
                SnapshotHistory.ToggleFavorite(name);
            }
        }

        private void CreateSettings()
        {
            ini.AddSetting("Snapshot", "defaultSnapshotName", "naboo", UtINI.Value.Types.VtString);
            ini.AddSetting("Snapshot", "defaultNodeObjectFilename", "object/tangible/furniture/cheap/shared_armoire_s01.iff", UtINI.Value.Types.VtString);
            ini.AddSetting("Snapshot", "autoEnableSnapshotEditing", "false", UtINI.Value.Types.VtBool);
            ini.AddSetting("Snapshot", "autoAllowTargetEverything", "false", UtINI.Value.Types.VtBool);
            ini.AddSetting("Snapshot", "locationExportFormat", "1", UtINI.Value.Types.VtInt);
        }

        private void btnLoad_Click(object sender, EventArgs e)
        {
            string name = GetSelectedSnapshot();
            if (name == null)
            {
                return;
            }

            worldSnapshot.Load(name);
            SnapshotHistory.AddRecent(name);
        }

        private void btnUnload_Click(object sender, EventArgs e)
        {
            worldSnapshot.Unload();
        }

        private void btnReload_Click(object sender, EventArgs e)
        {
            worldSnapshot.Reload();
        }

        private void btnSave_Click(object sender, EventArgs e)
        {
            worldSnapshot.Save();
        }

        private void btnSaveAs_Click(object sender, EventArgs e)
        {
            FormSnapshotSaveAsDialog form = new FormSnapshotSaveAsDialog(SnapshotFile.CurrentName)
            {
                Location = new System.Drawing.Point(MousePosition.X - 200, MousePosition.Y - 40)
            };

            if (form.ShowDialog(this) != DialogResult.OK)
            {
                return;
            }

            string name = SnapshotFile.CleanName(form.SaveAsName);
            if (name == null)
            {
                MessageBox.Show(this, "Snapshot names can't be empty, and can't contain special characters.", "Save Snapshot", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            bool exists = SnapshotFile.Exists(name) || allSnapshots.Contains(name, StringComparer.OrdinalIgnoreCase);
            if (exists && MessageBox.Show(this, "Replace the snapshot \"" + name + "\"?", "Save Snapshot", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            {
                return;
            }

            worldSnapshot.SaveAs(name);
        }

        public void OnSavedAs(string name)
        {
            BeginInvoke((MethodInvoker)(() =>
            {
                if (!allSnapshots.Contains(name, StringComparer.OrdinalIgnoreCase))
                {
                    allSnapshots.Add(name);
                }

                SnapshotHistory.AddRecent(name);
                PopulateSnapshots(name);
            }));
        }

        private void btnAddNode_Click(object sender, EventArgs e)
        {
            worldSnapshot.AddNode(txtNewNodeFilename.Text.Trim());
        }

        private void btnRemoveNode_Click(object sender, EventArgs e)
        {
            worldSnapshot.RemoveNode();
        }

        private void chkEnableNodeEditing_CheckedChanged(object sender, EventArgs e)
        {
            worldSnapshot.UpdateNodeEditingMode(chkEnableNodeEditing.Checked);
        }

        private void nudNodePos_ValueChanged(object sender, EventArgs e)
        {
            worldSnapshot.SetSelectedNodePosition((float)nudNodePosX.Value, (float)nudNodePosY.Value, (float)nudNodePosZ.Value);
        }

        private void nudNodeRadius_ValueChanged(object sender, EventArgs e)
        {
            worldSnapshot.SetRadius((float)nudNodeRadius.Value);
        }

        public void UpdateNodeEditingMode(bool enable)
        {
            chkEnableNodeEditing.CheckedChanged -= chkEnableNodeEditing_CheckedChanged;
            chkEnableNodeEditing.Checked = enable;
            chkEnableNodeEditing.CheckedChanged += chkEnableNodeEditing_CheckedChanged;
        }

        public void SetCmbSnapshots(List<string> snapshots)
        {
            allSnapshots.Clear();
            allSnapshots.AddRange(snapshots);

            // The last loaded or saved snapshot, otherwise the configured default
            var recent = SnapshotHistory.Recent;
            string selectName = recent.FirstOrDefault(n => allSnapshots.Contains(n, StringComparer.OrdinalIgnoreCase)) ?? ini.GetString("Snapshot", "defaultSnapshotName");
            PopulateSnapshots(selectName);
        }

        private bool previousIsSceneActive;
        public void UpdateSceneAvailability(bool isSceneActive)
        {
            if (previousIsSceneActive == isSceneActive)
            {
                return;
            }

            cmbSnapshots.Enabled = isSceneActive;
            UpdateFavoriteButton();
            btnLoad.Enabled = isSceneActive;
            btnSave.Enabled = isSceneActive;
            btnSaveAs.Enabled = isSceneActive;
            btnReload.Enabled = isSceneActive;
            btnUnload.Enabled = isSceneActive;

            btnAddNode.Enabled = isSceneActive;

            previousIsSceneActive = isSceneActive;
        }

        public void EnableSelectedNodeControls(bool value)
        {
            nudNodePosX.Enabled = value;
            nudNodePosY.Enabled = value;
            nudNodePosZ.Enabled = value;

            btnRotationPitchawAdd45.Enabled = value;
            btnRotationPitchawAdd1.Enabled = value;
            btnRotationPitchawSub1.Enabled = value;
            btnRotationPitchawSub45.Enabled = value;

            btnRotationPitchAdd45.Enabled = value;
            btnRotationPitchAdd1.Enabled = value;
            btnRotationPitchSub1.Enabled = value;
            btnRotationPitchSub45.Enabled = value;

            btnRotationRollAdd45.Enabled = value;
            btnRotationRollAdd1.Enabled = value;
            btnRotationRollSub1.Enabled = value;
            btnRotationRollSub45.Enabled = value;

            btnRotationYawRandom.Enabled = value;
            btnRotationPitchRandom.Enabled = value;
            btnRotationRollRandom.Enabled = value;

            btnRotationReset.Enabled = value;

            nudNodeRadius.Enabled = value;
            btnRemoveSelectedNode.Enabled = value;

            //chkSnap.Checked = IsSnap
            chkSnap.Enabled = value;
            nudSnapScale.Enabled = value;

            chkbtnOperation.Enabled = value;
            chkbtnMode.Enabled = value;
        }

        public void UpdateSelectedNodeControls(WorldSnapshotReaderWriter.Node node, string cellName, string typeText)
        {
            btnCopyLocation.Enabled = node != null;

            if (node == null)
            {
                EnableSelectedNodeControls(false);

                UpdateSelectedNodeControlsPosition(new Vector(0, 0, 0));

                txtNodeId.Text = "";
                txtNodeParentId.Text = "";
                txtNodeCellName.Text = "";
                txtNodeFilename.Text = "";
                txtNodeType.Text = "";
                return;
            }

            EnableSelectedNodeControls(chkEnableNodeEditing.Checked);

            UpdateSelectedNodeControlsRadius(node.Radius);

            txtNodeId.Text = node.Id.ToString();
            txtNodeParentId.Text = node.ParentId.ToString();
            txtNodeCellName.Text = cellName;
            txtNodeFilename.Text = node.ObjectTemplateName;

            txtNodeType.Text = typeText;

            UpdateSelectedNodeControlsPosition(node.Transform.Position);
        }

        // Empty clears it
        public void SetMessage(string text)
        {
            if (IsDisposed)
            {
                return;
            }

            if (InvokeRequired)
            {
                BeginInvoke((MethodInvoker)(() => SetMessage(text)));
                return;
            }

            lblMessage.Text = text;
        }

        public void SetClipboardText(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return;
            }

            BeginInvoke((MethodInvoker)(() => Clipboard.SetText(text)));
        }

        private void cmbLocationFormat_SelectedIndexChanged(object sender, EventArgs e)
        {
            worldSnapshot.LocationFormat = (WorldSnapshotImpl.LocationFormats)cmbLocationFormat.SelectedIndex;
            ini.SetInt("Snapshot", "locationExportFormat", cmbLocationFormat.SelectedIndex);
        }

        private void btnCopyLocation_Click(object sender, EventArgs e)
        {
            worldSnapshot.CopyLocation();
        }

        public void UpdateSelectedNodeControlsRadius(float radius)
        {
            // Showing a node's radius isn't a change to it
            nudNodeRadius.ValueChanged -= nudNodeRadius_ValueChanged;
            nudNodeRadius.Value = (decimal)radius;
            nudNodeRadius.ValueChanged += nudNodeRadius_ValueChanged;
        }

        public void UpdateSelectedNodeControlsPosition(Vector position)
        {
            nudNodePosX.ValueChanged -= nudNodePos_ValueChanged;
            nudNodePosY.ValueChanged -= nudNodePos_ValueChanged;
            nudNodePosZ.ValueChanged -= nudNodePos_ValueChanged;

            nudNodePosX.Value = (decimal)position.X;
            nudNodePosY.Value = (decimal)position.Y;
            nudNodePosZ.Value = (decimal)position.Z;

            nudNodePosX.ValueChanged += nudNodePos_ValueChanged;
            nudNodePosY.ValueChanged += nudNodePos_ValueChanged;
            nudNodePosZ.ValueChanged += nudNodePos_ValueChanged;
        }

        private void btnRotationPitchawAdd45_Click(object sender, EventArgs e)
        {
            worldSnapshot.RotateYaw(45);
        }

        private void btnRotationPitchawSub45_Click(object sender, EventArgs e)
        {
            worldSnapshot.RotateYaw(-45);
        }

        private void btnRotationPitchawAdd1_Click(object sender, EventArgs e)
        {
            worldSnapshot.RotateYaw(1);
        }

        private void btnRotationPitchawSub1_Click(object sender, EventArgs e)
        {
            worldSnapshot.RotateYaw(-1);
        }

        private void btnRotationPitchAdd45_Click(object sender, EventArgs e)
        {
            worldSnapshot.RotatePitch(45);
        }

        private void btnRotationPitchSub45_Click(object sender, EventArgs e)
        {
            worldSnapshot.RotatePitch(-45);
        }

        private void btnRotationPitchAdd1_Click(object sender, EventArgs e)
        {
            worldSnapshot.RotatePitch(1);
        }

        private void btnRotationPitchSub1_Click(object sender, EventArgs e)
        {
            worldSnapshot.RotatePitch(-1);
        }

        private void btnRotationRollAdd45_Click(object sender, EventArgs e)
        {
            worldSnapshot.RotateRoll(45);
        }

        private void btnRotationRollSub45_Click(object sender, EventArgs e)
        {
            worldSnapshot.RotateRoll(-45);
        }

        private void btnRotationRollAdd1_Click(object sender, EventArgs e)
        {
            worldSnapshot.RotateRoll(1);
        }

        private void btnRotationRollSub1_Click(object sender, EventArgs e)
        {
            worldSnapshot.RotateRoll(-1);
        }

        private void btnRotationYawRandom_Click(object sender, EventArgs e)
        {
            Random rnd = new Random();
            worldSnapshot.RotateYaw(rnd.Next(-180, 180));
        }

        private void btnRotationPitchRandom_Click(object sender, EventArgs e)
        {
            Random rnd = new Random();
            worldSnapshot.RotatePitch(rnd.Next(-180, 180));
        }

        private void btnRotationRollRandom_Click(object sender, EventArgs e)
        {
            Random rnd = new Random();
            worldSnapshot.RotateRoll(rnd.Next(-180, 180));
        }

        private void btnRotationReset_Click(object sender, EventArgs e)
        {
            worldSnapshot.ResetRotation();
        }

        private void chkSnap_CheckedChanged(object sender, EventArgs e)
        {
            worldSnapshot.SetGizmoSnap(chkSnap.Checked);
        }

        private void nudSnapScale_ValueChanged(object sender, EventArgs e)
        {
            worldSnapshot.SetSnapScale((float) nudSnapScale.Value);
        }

        private void chkbtnMode_CheckedChanged(object sender, EventArgs e)
        {
            if (chkbtnMode.Checked)
            {
                chkbtnMode.Text = "Local";
                worldSnapshot.SetGizmoToLocal();
            }
            else
            {
                chkbtnMode.Text = "World";
                worldSnapshot.SetGizmoToWorld();
            }
        }

        private void chkbtnOperation_CheckedChanged(object sender, EventArgs e)
        {
            if (chkbtnOperation.Checked)
            {
                chkbtnOperation.Text = "Translate";
                worldSnapshot.SetOperationModeToTranslate();
            }
            else
            {

                chkbtnOperation.Text = "Rotation";
                worldSnapshot.SetOperationModeToRotation();
            }
        }

        public void UpdateGizmoModeControls(bool value)
        {
            chkbtnMode.CheckedChanged -= chkbtnMode_CheckedChanged;
            chkbtnMode.Checked = value;
            chkbtnMode.CheckedChanged += chkbtnMode_CheckedChanged;

            if (value)
            {
                chkbtnMode.Text = "Local";
            }
            else
            {

                chkbtnMode.Text = "World";
            }
        }

        public void UpdateGizmoOperationControls(bool value)
        {

            chkbtnOperation.CheckedChanged -= chkbtnOperation_CheckedChanged;
            chkbtnOperation.Checked = value;
            chkbtnOperation.CheckedChanged += chkbtnOperation_CheckedChanged;

            if (value)
            {
                chkbtnOperation.Text = "Translate";
            }
            else
            {

                chkbtnOperation.Text = "Rotation";
            }
        } 

        public void UpdateGizmoSnapControl(bool value)
        {
            chkSnap.CheckedChanged -= chkSnap_CheckedChanged;
            chkSnap.Checked = value;
            chkSnap.CheckedChanged += chkSnap_CheckedChanged;
        }

        private void chkAllowTargetEverything_CheckedChanged(object sender, EventArgs e)
        {
            worldSnapshot.AllowTargetEverything(chkAllowTargetEverything.Checked);
        }
    }

}
