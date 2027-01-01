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
using TJT.SWG;
using UtinniCore.Swg.Math;
using UtinniCore.Utinni;
using UtinniCoreDotNet.Hotkeys;
using UtinniCoreDotNet.UI.Controls;

namespace TJT.UI.SubPanels
{
    public interface IPlayerPanel : ISceneAvailability
    {
        void UpdateSpeed(float value);
        void UpdateCellName(string name);
        void UpdateTeleportToCamera(bool value);
    }

    public partial class PlayerPanel : SubPanel, IPlayerPanel
    {
        private readonly PlayerObjectImpl playerObject;
        private readonly TeleportSpotsRow spotsRow;

        public PlayerPanel(HotkeyManager hotkeyManager) : base("Player")
        {
            InitializeComponent();

            playerObject = new PlayerObjectImpl(this, hotkeyManager);

            Height = 118;
            spotsRow = new TeleportSpotsRow(this, 93, "player", ReadPlayerPosition, spot =>
            {
                TeleportSpotsRow.ShowPosition(spot, nudX, nudY, nudZ);
                playerObject.Teleport(spot.X, spot.Y, spot.Z);
            });
        }

        // Game thread. World position, also inside a building
        private static Vector ReadPlayerPosition()
        {
            var player = Game.Player;
            return player == null ? null : new Vector(player.TransformO2w.Position);
        }

        private void btnTeleport_Click(object sender, EventArgs e)
        {
            playerObject.Teleport((float)nudX.Value, (float)nudY.Value, (float)nudZ.Value);
        }

        private void sldSpeed_ValueChanged(object sender, EventArgs e)
        {
            nudSpeed.Value = (decimal) sldSpeed.Value;
        }

        private void nudSpeed_ValueChanged(object sender, EventArgs e)
        {
            sldSpeed.Value = (int) nudSpeed.Value;
            playerObject.SetSpeed((float)nudSpeed.Value);
        }

        private void btnResetSpeed_Click(object sender, EventArgs e)
        {
            playerObject.ResetSpeed();
        }

        private bool previousIsSceneActive;
        public void UpdateSceneAvailability(bool isSceneActive)
        {
            // Before the check, traveling sets up the new planet without a cleanup first
            spotsRow.SetAvailability(isSceneActive, isSceneActive);

            if (previousIsSceneActive == isSceneActive)
            {
                return;
            }

            btnTeleport.Enabled = isSceneActive;

            nudX.Enabled = isSceneActive;
            nudY.Enabled = isSceneActive;
            nudZ.Enabled = isSceneActive;
            nudSpeed.Enabled = isSceneActive;
            sldSpeed.Enabled = isSceneActive;
            btnResetSpeed.Enabled = isSceneActive;
            btnToCamera.Enabled = isSceneActive;
            txtCell.Enabled = isSceneActive;

            previousIsSceneActive = isSceneActive;
        }

        private void btnToCamera_Click(object sender, EventArgs e)
        {
            playerObject.TeleportToCamera();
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

            txtCell.Text = name;
        }

        public void UpdateTeleportToCamera(bool value)
        {
            btnToCamera.Enabled = value;
        }

    }
}
