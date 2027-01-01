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
using System.Linq;
using System.Windows.Forms;
using TJT.SWG;
using TJT.UI.Forms;
using Vector = UtinniCore.Swg.Math.Vector;
using UtinniCore.Utinni;
using UtinniCoreDotNet.Callbacks;
using UtinniCoreDotNet.UI.Controls;

namespace TJT.UI
{
    // Saved spots dropdown with Delete, Go and Save, as one row of a panel. Spots are per planet
    public class TeleportSpotsRow
    {
        private readonly Control parent;
        private readonly string positionOf;
        private readonly Func<Vector> readPosition;
        private readonly Action<TeleportSpots.Spot> goTo;
        private readonly UtinniComboBox cmbSpots;
        private readonly UtinniButton btnDelete;
        private readonly UtinniButton btnGo;
        private readonly UtinniButton btnSave;
        private readonly ToolTip toolTip = new ToolTip();

        private string planet;
        private bool canGo;
        private bool canSave;

        // readPosition runs on the game thread. goTo runs on the UI thread
        public TeleportSpotsRow(Control parent, int y, string positionOf, Func<Vector> readPosition, Action<TeleportSpots.Spot> goTo)
        {
            this.parent = parent;
            this.positionOf = positionOf;
            this.readPosition = readPosition;
            this.goTo = goTo;

            cmbSpots = new UtinniComboBox
            {
                Location = new Point(6, y),
                Size = new Size(160, 21),
                FlatStyle = FlatStyle.Flat,
                TabStop = false
            };
            btnDelete = HistoryButtons.CreateButton("Delete", 172, y, 77);
            btnGo = HistoryButtons.CreateButton("Go", 255, y, 75);
            btnSave = HistoryButtons.CreateButton("Save Spot", 336, y, 75);

            toolTip.SetToolTip(cmbSpots, "Saved spots on this planet");
            toolTip.SetToolTip(btnGo, "Go to the saved spot");
            toolTip.SetToolTip(btnSave, "Save the " + positionOf + " position as a named spot");
            toolTip.SetToolTip(btnDelete, "Delete the saved spot");

            parent.Controls.Add(cmbSpots);
            parent.Controls.Add(btnDelete);
            parent.Controls.Add(btnGo);
            parent.Controls.Add(btnSave);

            btnGo.Click += (s, e) => GoToSelected();
            btnSave.Click += (s, e) => SaveCurrent();
            btnDelete.Click += (s, e) => DeleteSelected();
            cmbSpots.SelectedIndexChanged += (s, e) => UpdateButtons();
            TeleportSpots.Changed += () => Populate(SelectedSpot()?.Name);
            parent.HandleCreated += (s, e) => HistoryList.CaptureUiThread();

            UpdateButtons();
        }

        // Saving needs a scene, going may need more (FreeCam only moves the camera while it's on). Any thread
        public void SetAvailability(bool canSave, bool canGo)
        {
            string current = canSave ? TeleportSpots.CurrentPlanet() : null;
            RunOnUiThread(() =>
            {
                this.canSave = canSave;
                this.canGo = canGo;
                if (current != planet)
                {
                    planet = current;
                    Populate(null);
                }

                UpdateButtons();
            });
        }

        // Fills the X, Y and Z boxes of a panel, clamped to their range
        public static void ShowPosition(TeleportSpots.Spot spot, NumericUpDown x, NumericUpDown y, NumericUpDown z)
        {
            SetClamped(x, spot.X);
            SetClamped(y, spot.Y);
            SetClamped(z, spot.Z);
        }

        private static void SetClamped(NumericUpDown box, float value)
        {
            box.Value = Math.Max(box.Minimum, Math.Min(box.Maximum, (decimal)value));
        }

        private void RunOnUiThread(Action action)
        {
            if (parent.IsHandleCreated && parent.InvokeRequired)
            {
                parent.BeginInvoke(action);
            }
            else
            {
                action();
            }
        }

        private TeleportSpots.Spot SelectedSpot()
        {
            return cmbSpots.SelectedItem as TeleportSpots.Spot;
        }

        private void Populate(string selectName)
        {
            var spots = planet != null ? TeleportSpots.On(planet) : new System.Collections.Generic.List<TeleportSpots.Spot>();

            cmbSpots.BeginUpdate();
            cmbSpots.Items.Clear();
            cmbSpots.Items.AddRange(spots.Cast<object>().ToArray());
            int index = selectName != null ? spots.FindIndex(spot => string.Equals(spot.Name, selectName, StringComparison.OrdinalIgnoreCase)) : -1;
            cmbSpots.SelectedIndex = index >= 0 ? index : (spots.Count > 0 ? 0 : -1);
            cmbSpots.EndUpdate();
            UpdateButtons();
        }

        private void UpdateButtons()
        {
            bool hasSpot = SelectedSpot() != null;
            cmbSpots.Enabled = canSave;
            btnSave.Enabled = canSave && planet != null;
            btnDelete.Enabled = canSave && hasSpot;
            btnGo.Enabled = canGo && hasSpot;
        }

        private void GoToSelected()
        {
            var spot = SelectedSpot();
            if (spot != null)
            {
                goTo(spot);
            }
        }

        private void SaveCurrent()
        {
            string savePlanet = planet;
            if (savePlanet == null)
            {
                return;
            }

            var form = new FormSnapshotSaveAsDialog(SelectedSpot()?.Name ?? "", "Save " + positionOf + " spot as...")
            {
                Location = new Point(Control.MousePosition.X - 200, Control.MousePosition.Y - 40)
            };
            if (form.ShowDialog(parent) != DialogResult.OK)
            {
                return;
            }

            string name = (form.SaveAsName ?? "").Trim();
            if (!TeleportSpots.IsValidName(name))
            {
                MessageBox.Show(parent, "Spot names can't be empty or contain , | ; or #.", "Save Spot", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (TeleportSpots.Find(savePlanet, name) != null
                && MessageBox.Show(parent, "Replace the saved spot \"" + name + "\"?", "Save Spot", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            {
                return;
            }

            // The position is read on the game thread, then saved back on the UI thread
            GroundSceneCallbacks.AddUpdateLoopCall(() =>
            {
                Vector position = readPosition();
                if (position == null)
                {
                    return;
                }

                var spot = new TeleportSpots.Spot { Name = name, Planet = savePlanet, X = position.X, Y = position.Y, Z = position.Z };
                parent.BeginInvoke((Action)(() =>
                {
                    TeleportSpots.Save(spot);
                    Populate(name);
                }));
            });
        }

        private void DeleteSelected()
        {
            var spot = SelectedSpot();
            if (spot != null
                && MessageBox.Show(parent, "Delete the saved spot \"" + spot.Name + "\"?", "Delete Spot", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
            {
                TeleportSpots.Delete(spot.Planet, spot.Name);
            }
        }
    }
}
