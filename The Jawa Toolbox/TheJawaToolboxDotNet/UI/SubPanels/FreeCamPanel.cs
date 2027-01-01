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
using System.Drawing;
using System.Windows.Forms;
using TJT.SWG;
using Vector = UtinniCore.Swg.Math.Vector;
using UtinniCore.Utinni;
using UtinniCoreDotNet.Hotkeys;
using UtinniCoreDotNet.UI.Controls;

namespace TJT.UI.SubPanels
{
    public interface IFreeCamPanel : ISceneAvailability
    {
        void UpdateSpeed(float value);
        void UpdateCellName(string name);
        void UpdateFreecamAvailability(bool isFreeCamActive);
        void OnOrthographicFailed();
        void UpdateOrthographicWidth(float value);
    }

    public partial class FreeCamPanel : SubPanel, IFreeCamPanel
    {
        private readonly FreeCamImpl freeCamImpl;
        private readonly TeleportSpotsRow spotsRow;
        private readonly UtinniToggle chkOrthographic;
        private readonly UtinniNumericUpDown nudOrthoWidth;
        private readonly UtinniButton btnTopDown;
        private bool isSceneActive;

        public FreeCamPanel(HotkeyManager hotkeyManager) : base("FreeCam")
        {
            InitializeComponent();

            freeCamImpl = new FreeCamImpl(this, hotkeyManager);

            chkOrthographic = new UtinniToggle
            {
                Text = "Orthographic",
                Location = new Point(134, 93),
                Size = new Size(115, 20),
                DrawOutline = false,
                Enabled = false
            };
            var lblOrthoWidth = new UtinniLabel
            {
                Text = "Width (m)",
                AutoSize = true,
                ForeColor = Color.WhiteSmoke,
                Location = new Point(272, 97)
            };
            nudOrthoWidth = new UtinniNumericUpDown
            {
                BackColor = Color.FromArgb(64, 64, 64),
                ForeColor = Color.WhiteSmoke,
                BorderStyle = BorderStyle.FixedSingle,
                DrawOutline = false,
                Enabled = false,
                TabStop = false,
                TextAlign = HorizontalAlignment.Right,
                Location = new Point(336, 93),
                Size = new Size(75, 20),
                Minimum = (decimal)OrthoCamera.MinWidth,
                Maximum = (decimal)OrthoCamera.MaxWidth,
                Increment = 5,
                Value = 100
            };
            btnTopDown = new UtinniButton
            {
                Text = "Top Down",
                BackColor = Color.FromArgb(0, 122, 204),
                ForeColor = Color.WhiteSmoke,
                FlatStyle = FlatStyle.Popup,
                DrawOutline = false,
                UseDisableColor = true,
                UseVisualStyleBackColor = false,
                Enabled = false,
                TabStop = false,
                Location = new Point(134, 123),
                Size = new Size(115, 20)
            };

            var toolTip = new ToolTip();
            toolTip.SetToolTip(chkOrthographic, "Draw the free camera without perspective");
            toolTip.SetToolTip(nudOrthoWidth, "Meters from the left to the right edge of the screen");
            toolTip.SetToolTip(btnTopDown, "Look straight down with north at the top. W/A/S/D pans, the mouse wheel zooms, Space/C raises and lowers the camera. Untick Orthographic to leave");

            Controls.Add(chkOrthographic);
            Controls.Add(lblOrthoWidth);
            Controls.Add(nudOrthoWidth);
            Controls.Add(btnTopDown);

            chkOrthographic.CheckedChanged += (s, e) => freeCamImpl.EnableOrthographic(chkOrthographic.Checked);
            nudOrthoWidth.ValueChanged += nudOrthoWidth_ValueChanged;
            btnTopDown.Click += (s, e) =>
            {
                chkOrthographic.Checked = true;
                freeCamImpl.StartTopDown();
            };
            freeCamImpl.SetOrthographicWidth((float)nudOrthoWidth.Value);

            Height = 179;
            spotsRow = new TeleportSpotsRow(this, 153, "camera", ReadCameraPosition, spot =>
            {
                TeleportSpotsRow.ShowPosition(spot, nudX, nudY, nudZ);
                freeCamImpl.TeleportToWorld(spot.X, spot.Y, spot.Z);
            });
        }

        // Game thread. World position, also inside a building
        private static Vector ReadCameraPosition()
        {
            var camera = Game.Camera;
            return camera == null ? null : new Vector(camera.TransformO2w.Position);
        }

        private void btnTeleport_Click(object sender, EventArgs e)
        {
            freeCamImpl.Teleport((float)nudX.Value, (float)nudY.Value, (float)nudZ.Value);
        }

        private void sldSpeed_ValueChanged(object sender, EventArgs e)
        {
            nudSpeed.Value = (decimal) sldSpeed.Value;
        }

        private void nudSpeed_ValueChanged(object sender, EventArgs e)
        {
            sldSpeed.Value = (int) nudSpeed.Value;
            freeCamImpl.SetSpeed((float)nudSpeed.Value);
        }

        private void btnResetSpeed_Click(object sender, EventArgs e)
        {
            freeCamImpl.ResetSpeed();
        }

        private bool previousIsSceneActive;
        public void UpdateSceneAvailability(bool isSceneActive)
        {
            if (previousIsSceneActive == isSceneActive)
            {
                return;
            }

            chkFreeCam.Enabled = isSceneActive;
            txtCellName.Enabled = isSceneActive;
            this.isSceneActive = isSceneActive;
            spotsRow.SetAvailability(isSceneActive, false);

            previousIsSceneActive = isSceneActive;
        }

        public void UpdateSpeed(float value)
        {
            // The game thread shouldn't wait for the window
            if (IsHandleCreated && InvokeRequired)
            {
                BeginInvoke((Action)(() => UpdateSpeed(value)));
                return;
            }

            nudSpeed.ValueChanged -= nudSpeed_ValueChanged;
            sldSpeed.ValueChanged -= sldSpeed_ValueChanged;

            nudSpeed.Value = Math.Max(nudSpeed.Minimum, Math.Min(nudSpeed.Maximum, (decimal)value));
            sldSpeed.Value = value;

            nudSpeed.ValueChanged += nudSpeed_ValueChanged;
            sldSpeed.ValueChanged += sldSpeed_ValueChanged;
        }

        public void UpdateCellName(string name)
        {
            // The game thread shouldn't wait for the window
            if (IsHandleCreated && InvokeRequired)
            {
                BeginInvoke((Action)(() => UpdateCellName(name)));
                return;
            }

            txtCellName.Text = name;
        }

        public void UpdateFreecamAvailability(bool isFreeCamActive)
        {
            nudX.Enabled = isFreeCamActive;
            nudY.Enabled = isFreeCamActive;
            nudZ.Enabled = isFreeCamActive;
            nudSpeed.Enabled = isFreeCamActive;
            sldSpeed.Enabled = isFreeCamActive;
            btnResetSpeed.Enabled = isFreeCamActive;
            btnTeleport.Enabled = isFreeCamActive;
            spotsRow.SetAvailability(isSceneActive, isSceneActive && isFreeCamActive);

            chkPlayerModel.Enabled = isFreeCamActive;
            chkDragPlayer.Enabled = isFreeCamActive;
            chkOrthographic.Enabled = isFreeCamActive;
            nudOrthoWidth.Enabled = isFreeCamActive;
            btnTopDown.Enabled = isFreeCamActive;

            if (isFreeCamActive && !chkDragPlayer.Checked)
            {
                btnToPlayer.Enabled = true;
            }
            else
            {
                btnToPlayer.Enabled = false;
            }

            if (!isFreeCamActive)
            {
                chkFreeCam.CheckedChanged -= chkFreeCam_CheckedChanged;
                chkPlayerModel.CheckedChanged -= chkPlayerModel_CheckedChanged;

                chkFreeCam.Checked = false;
                chkPlayerModel.Checked = true;
                chkOrthographic.Checked = false;

                chkFreeCam.CheckedChanged += chkFreeCam_CheckedChanged;
                chkPlayerModel.CheckedChanged += chkPlayerModel_CheckedChanged;
            }
        }

        public void OnOrthographicFailed()
        {
            chkOrthographic.Checked = false;
        }

        private void nudOrthoWidth_ValueChanged(object sender, EventArgs e)
        {
            freeCamImpl.SetOrthographicWidth((float)nudOrthoWidth.Value);
        }

        public void UpdateOrthographicWidth(float value)
        {
            // The mouse wheel is read on the game thread, which shouldn't wait for the window
            if (IsHandleCreated && InvokeRequired)
            {
                BeginInvoke((Action)(() => UpdateOrthographicWidth(value)));
                return;
            }

            nudOrthoWidth.ValueChanged -= nudOrthoWidth_ValueChanged;
            nudOrthoWidth.Value = Math.Max(nudOrthoWidth.Minimum, Math.Min(nudOrthoWidth.Maximum, (decimal)value));
            nudOrthoWidth.ValueChanged += nudOrthoWidth_ValueChanged;
        }

        private void chkFreeCam_CheckedChanged(object sender, EventArgs e)
        {
            freeCamImpl.ToggleFreeCam();
        }

        private void chkPlayerModel_CheckedChanged(object sender, EventArgs e)
        {
            freeCamImpl.ToggleModel();
        }

        private void chkDragPlayer_CheckedChanged(object sender, EventArgs e)
        {
            freeCamImpl.EnableDragPlayer(chkDragPlayer.Checked);
            btnToPlayer.Enabled = !chkDragPlayer.Checked;
        }

        private void btnToPlayer_Click(object sender, EventArgs e)
        {
            freeCamImpl.TeleportToPlayer();
        }
    }
}
