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
using System.Text;
using System.Windows.Forms;
using TJT.SWG;
using UtinniCoreDotNet.UI.Controls;
using UtinniCoreDotNet.UI.Theme;

namespace TJT.UI
{
    // Sets its own height, so it only takes the space the object's options need.
    // Lists an object's customization options and changes them, with a pop-up palette for colors and a slider for the rest
    public class CustomizationEditor : UserControl
    {
        // The colors of a palette in a grid
        private class PaletteGrid : Control
        {
            private const int CellSize = 24;
            private const int MaxColumns = 16;

            private int[] colors = new int[0];
            private int selectedIndex = -1;

            public event Action<int> ColorPicked;

            public PaletteGrid()
            {
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
            }

            public void SetColors(int[] newColors, int index)
            {
                colors = newColors;
                selectedIndex = index;
                Size = new Size(Columns * CellSize, (colors.Length + Columns - 1) / Columns * CellSize);
                Invalidate();
            }

            private int Columns => Math.Max(1, Math.Min(MaxColumns, colors.Length));

            protected override void OnPaint(PaintEventArgs e)
            {
                e.Graphics.Clear(BackColor);

                const int size = CellSize;
                int columns = Columns;
                for (int i = 0; i < colors.Length; i++)
                {
                    using (var brush = new SolidBrush(ToOpaque(colors[i])))
                    {
                        e.Graphics.FillRectangle(brush, i % columns * size, i / columns * size, size - 1, size - 1);
                    }
                }

                if (selectedIndex >= 0 && selectedIndex < colors.Length)
                {
                    // Two colors so it shows on any swatch
                    int x = selectedIndex % columns * size;
                    int y = selectedIndex / columns * size;
                    e.Graphics.DrawRectangle(Pens.White, x, y, size - 2, size - 2);
                    e.Graphics.DrawRectangle(Pens.Black, x + 1, y + 1, size - 4, size - 4);
                }
            }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                base.OnMouseDown(e);
                PickAt(e);
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                base.OnMouseMove(e);
                PickAt(e);
            }

            private void PickAt(MouseEventArgs e)
            {
                const int size = CellSize;
                int columns = Columns;
                if (e.Button != MouseButtons.Left || e.X < 0 || e.Y < 0 || e.X >= columns * size)
                {
                    return;
                }

                int index = e.Y / size * columns + e.X / size;
                if (index < colors.Length && index != selectedIndex)
                {
                    selectedIndex = index;
                    Invalidate();
                    ColorPicked?.Invoke(index);
                }
            }
        }

        private const int ValueColumnWidth = 100;
        private const int MaxVisibleRows = 8; // More than this scrolls
        private const int ListPadding = 6; // Without some space left over the list shows scroll bars

        private readonly ListView lvOptions;
        private readonly UtinniLabel lblStatus;
        private readonly Panel pnlEdit;
        private readonly PaletteGrid paletteGrid;
        private readonly ToolStripDropDown palettePopup;
        private readonly Panel pnlButtons;
        private readonly UtinniButton btnPickColor;
        private readonly UtinniSlider slider;
        private readonly UtinniNumericUpDown nudValue;
        private readonly UtinniButton btnReset;
        private readonly UtinniButton btnResetAll;
        private readonly UtinniButton btnCopy;

        private CustomizationTarget target; // UI thread only
        private ListViewItem selectedItem; // Stays when clicking below the list clears its own selection
        private string selectedName; // Kept so the next object opens on the same option
        private bool isUpdating;

        // Set from the game thread, picked up by the UI thread
        private readonly object nextLock = new object();
        private CustomizationTarget nextTarget;
        private string nextMessage;

        // UI thread. After it switched to another object, or to none
        public event Action TargetChanged;

        public bool HasOptions => target != null;

        public CustomizationEditor(string message)
        {
            nextMessage = message;
            BackColor = Colors.Primary();
            ForeColor = Colors.Font();

            lvOptions = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                MultiSelect = false,
                HideSelection = false,
                BorderStyle = BorderStyle.None,
                BackColor = Colors.PrimaryHighlight(),
                ForeColor = Colors.Font(),
                HeaderStyle = ColumnHeaderStyle.None,
                OwnerDraw = true
            };
            lvOptions.Columns.Add("Option", 200);
            lvOptions.Columns.Add("Value", ValueColumnWidth);
            lvOptions.DrawItem += (s, e) => { };
            lvOptions.DrawSubItem += lvOptions_DrawSubItem;
            lvOptions.SelectedIndexChanged += (s, e) => OnOptionSelected();
            lvOptions.ClientSizeChanged += (s, e) => FitColumns();

            lblStatus = new UtinniLabel
            {
                Dock = DockStyle.Top,
                Height = 20,
                AutoEllipsis = true,
                ForeColor = Colors.Font(),
                TextAlign = ContentAlignment.MiddleLeft,
                Text = message
            };

            pnlEdit = new Panel { Dock = DockStyle.Bottom, Height = 28, BackColor = Colors.Primary(), Visible = false };
            btnPickColor = CreateButton("Pick color...", 0);
            btnPickColor.Click += (s, e) => ShowPalette();

            // Stays open while trying out colors, and closes when clicking anywhere else
            paletteGrid = new PaletteGrid { BackColor = Colors.Primary() };
            paletteGrid.ColorPicked += SetSelectedValue;
            palettePopup = new ToolStripDropDown { BackColor = Colors.Primary(), Padding = new Padding(4) };
            palettePopup.Items.Add(new ToolStripControlHost(paletteGrid) { Margin = Padding.Empty, Padding = Padding.Empty, AutoSize = false });

            slider = new UtinniSlider();
            slider.ValueChanged += (s, e) => OnSliderChanged();
            nudValue = new UtinniNumericUpDown
            {
                Size = new Size(60, 20),
                BackColor = Colors.PrimaryHighlight(),
                ForeColor = Colors.Font()
            };
            nudValue.ValueChanged += (s, e) =>
            {
                if (!isUpdating)
                {
                    SetSelectedValue((int)nudValue.Value);
                }
            };
            pnlEdit.Controls.AddRange(new Control[] { slider, nudValue });
            pnlEdit.Layout += (s, e) => LayoutEditControls();

            pnlButtons = new Panel { Dock = DockStyle.Bottom, Height = 26, BackColor = Colors.Primary(), Visible = false };
            btnReset = CreateButton("Reset", 76);
            btnReset.Click += (s, e) => ResetSelected();
            btnResetAll = CreateButton("Reset all", 152);
            btnResetAll.Click += (s, e) => ResetAll();
            btnCopy = CreateButton("Copy values", 228);
            btnCopy.Click += (s, e) => CopyValues();
            pnlButtons.Controls.AddRange(new Control[] { btnPickColor, btnReset, btnResetAll, btnCopy });

            // Fill first so it gets what the others leave over
            Controls.AddRange(new Control[] { lvOptions, lblStatus, pnlEdit, pnlButtons });
            UpdateButtons();
            FitHeight();
        }

        // Any thread. The object to show, or null and the reason there's nothing to change
        public void SetTarget(CustomizationTarget newTarget, string message)
        {
            if (newTarget != null)
            {
                newTarget.Lost += () => OnTargetLost(newTarget);
            }

            lock (nextLock)
            {
                nextTarget = newTarget;
                nextMessage = message;
            }

            PostShowNextTarget();
        }

        // Game thread
        private void OnTargetLost(CustomizationTarget lostTarget)
        {
            lock (nextLock)
            {
                if (nextTarget != lostTarget)
                {
                    return;
                }
                nextTarget = null;
                nextMessage = "This object isn't loaded anymore";
            }

            PostShowNextTarget();
        }

        private void PostShowNextTarget()
        {
            // Without a handle it's never been shown, OnHandleCreated catches up
            if (IsHandleCreated && !IsDisposed)
            {
                BeginInvoke((MethodInvoker)ShowNextTarget);
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            BeginInvoke((MethodInvoker)ShowNextTarget);
        }

        private void ShowNextTarget()
        {
            CustomizationTarget newTarget;
            string message;
            lock (nextLock)
            {
                newTarget = nextTarget;
                message = nextMessage;
            }

            lblStatus.Text = message;
            if (newTarget == target)
            {
                return;
            }
            target = newTarget;
            selectedItem = null;
            palettePopup.Close(); // Its colors are from the previous object
            TargetChanged?.Invoke(); // Before filling the list, it only keeps track of the selection while it's shown

            lvOptions.BeginUpdate();
            lvOptions.Items.Clear();
            if (target != null)
            {
                foreach (var option in target.Options)
                {
                    var item = new ListViewItem(new[] { option.Name, GetValueText(option) }) { Tag = option };
                    lvOptions.Items.Add(item);
                    if (option.Name == selectedName || selectedItem == null)
                    {
                        selectedItem = item;
                    }
                }
            }
            lvOptions.EndUpdate();
            pnlButtons.Visible = target != null;
            ShowSelectedOption();
            FitColumns();
            selectedItem?.EnsureVisible();
        }

        private static Color ToOpaque(int argb)
        {
            return Color.FromArgb(255, Color.FromArgb(argb));
        }

        private UtinniButton CreateButton(string text, int x)
        {
            return new UtinniButton
            {
                Text = text,
                Location = new Point(x, 4),
                Size = new Size(72, 20),
                BackColor = Colors.Secondary(),
                ForeColor = Colors.Font(),
                FlatStyle = FlatStyle.Popup,
                DrawOutline = false,
                UseDisableColor = true,
                UseVisualStyleBackColor = false
            };
        }

        private void LayoutEditControls()
        {
            Size size = pnlEdit.ClientSize;
            nudValue.Location = new Point(Math.Max(0, size.Width - nudValue.Width), 4);
            slider.Bounds = new Rectangle(0, 4, Math.Max(20, nudValue.Left - 6), 20);
        }

        private void ShowPalette()
        {
            var option = GetSelectedOption();
            if (option?.Colors == null)
            {
                return;
            }

            paletteGrid.SetColors(option.Colors, option.Value);
            palettePopup.Items[0].Size = paletteGrid.Size;
            palettePopup.Show(btnPickColor, new Point(0, btnPickColor.Height));
        }

        private void FitHeight()
        {
            int height = lblStatus.Height;
            if (target != null)
            {
                height += Math.Min(lvOptions.Items.Count, MaxVisibleRows) * lvOptions.GetItemRect(0).Height + ListPadding + pnlButtons.Height;

                var option = GetSelectedOption();
                if (option != null && option.Colors == null)
                {
                    height += pnlEdit.Height;
                }
            }
            Height = height;
        }

        private void FitColumns()
        {
            int width = Math.Max(50, lvOptions.ClientSize.Width - ValueColumnWidth);
            if (lvOptions.Columns.Count > 0 && lvOptions.Columns[0].Width != width)
            {
                lvOptions.Columns[0].Width = width;
            }
        }

        private string GetValueText(CustomizationOption option)
        {
            int originalValue = target.GetOriginalValue(option);
            return option.Value == originalValue ? option.Value.ToString() : option.Value + " (was " + originalValue + ")";
        }

        private void lvOptions_DrawSubItem(object sender, DrawListViewSubItemEventArgs e)
        {
            using (var background = new SolidBrush(e.Item == selectedItem ? Colors.Secondary() : Colors.PrimaryHighlight()))
            {
                e.Graphics.FillRectangle(background, e.Bounds);
            }

            var bounds = new Rectangle(e.Bounds.X + 4, e.Bounds.Y, e.Bounds.Width - 4, e.Bounds.Height);
            if (e.ColumnIndex == 1 && e.Item.Tag is CustomizationOption option && option.Colors != null && option.Value >= 0 && option.Value < option.Colors.Length)
            {
                using (var brush = new SolidBrush(ToOpaque(option.Colors[option.Value])))
                {
                    e.Graphics.FillRectangle(brush, bounds.X, bounds.Y + 2, 14, bounds.Height - 4);
                }
                bounds.X += 18;
                bounds.Width -= 18;
            }

            TextRenderer.DrawText(e.Graphics, e.SubItem.Text, lvOptions.Font, bounds, Colors.Font(),
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }

        private CustomizationOption GetSelectedOption()
        {
            return selectedItem?.Tag as CustomizationOption;
        }

        private void OnOptionSelected()
        {
            if (lvOptions.SelectedItems.Count == 0 || lvOptions.SelectedItems[0] == selectedItem)
            {
                return;
            }

            selectedItem = lvOptions.SelectedItems[0];
            selectedName = GetSelectedOption().Name;
            lvOptions.Invalidate();
            ShowSelectedOption();
        }

        private void ShowSelectedOption()
        {
            var option = GetSelectedOption();
            bool isColor = option?.Colors != null;

            isUpdating = true;
            try
            {
                if (option != null && !isColor)
                {
                    // The slider counts from 0, so its limits can't get in each other's way
                    slider.Maximum = option.Maximum - option.Minimum;
                    slider.Value = option.Value - option.Minimum;

                    nudValue.Minimum = option.Minimum;
                    nudValue.Maximum = option.Maximum;
                    nudValue.Value = Math.Min(Math.Max(option.Value, option.Minimum), option.Maximum);
                }
            }
            finally
            {
                isUpdating = false;
            }

            pnlEdit.Visible = option != null && !isColor;
            FitHeight();
            UpdateButtons();
        }

        private void OnSliderChanged()
        {
            var option = GetSelectedOption();
            if (!isUpdating && option != null)
            {
                SetSelectedValue(option.Minimum + (int)Math.Round(slider.Value));
            }
        }

        private void SetSelectedValue(int value)
        {
            var option = GetSelectedOption();
            if (option == null || option.Value == value)
            {
                return;
            }

            target.SetValue(option, value);
            UpdateValueText(selectedItem);

            if (option.Colors != null)
            {
                UpdateButtons();
            }
            else
            {
                ShowSelectedOption(); // Keeps the slider and the number box the same
            }
        }

        private void UpdateValueText(ListViewItem item)
        {
            item.SubItems[1].Text = GetValueText((CustomizationOption)item.Tag);
        }

        private void ResetSelected()
        {
            if (GetSelectedOption() != null)
            {
                ResetItem(selectedItem);
                ShowSelectedOption();
            }
        }

        private void ResetAll()
        {
            if (target == null)
            {
                return;
            }

            foreach (ListViewItem item in lvOptions.Items)
            {
                ResetItem(item);
            }
            ShowSelectedOption();
        }

        private void ResetItem(ListViewItem item)
        {
            var option = (CustomizationOption)item.Tag;
            int originalValue = target.GetOriginalValue(option);
            if (option.Value != originalValue)
            {
                target.SetValue(option, originalValue);
                UpdateValueText(item);
            }
        }

        private void CopyValues()
        {
            if (target == null)
            {
                return;
            }

            var text = new StringBuilder();
            foreach (var option in target.Options)
            {
                text.AppendLine(option.Name + " = " + option.Value);
            }
            Clipboard.SetText(text.ToString());
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                palettePopup.Dispose(); // Not a child control, so it isn't disposed by itself
            }
            base.Dispose(disposing);
        }

        private void UpdateButtons()
        {
            var option = GetSelectedOption();
            btnPickColor.Enabled = option?.Colors != null;
            btnReset.Enabled = option != null && option.Value != target.GetOriginalValue(option);
            btnResetAll.Enabled = target != null && target.Options.Exists(o => o.Value != target.GetOriginalValue(o));
            btnCopy.Enabled = target != null;
        }
    }
}
