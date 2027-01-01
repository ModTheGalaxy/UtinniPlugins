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
using UtinniCoreDotNet.UI.Controls;

namespace TJT.UI
{
    // A favorite star and a history dropdown, placed to the right of a text box
    public class HistoryButtons
    {
        private const int ButtonWidth = 20;
        private const int Gap = 3;

        private readonly TextBox textBox;
        private readonly RecentFavorites lists;
        private readonly UtinniButton btnFavorite;
        private readonly UtinniButton btnHistory;
        private readonly ContextMenuStrip menu = new ContextMenuStrip();
        private readonly ToolTip toolTip = new ToolTip();

        // Call after the text box is placed in its parent. It's made narrower to fit the buttons
        public HistoryButtons(TextBox textBox, RecentFavorites lists)
        {
            this.textBox = textBox;
            this.lists = lists;

            textBox.Width -= 2 * (ButtonWidth + Gap);
            btnFavorite = CreateButton("\u2606", textBox.Right + Gap, textBox.Top, ButtonWidth, textBox.Height);
            btnHistory = CreateButton("\u25BE", textBox.Right + 2 * Gap + ButtonWidth, textBox.Top, ButtonWidth, textBox.Height);
            toolTip.SetToolTip(btnHistory, "Favorites and recent");
            textBox.Parent.Controls.Add(btnFavorite);
            textBox.Parent.Controls.Add(btnHistory);

            btnFavorite.Click += (s, e) => lists.ToggleFavorite(textBox.Text.Trim());
            btnHistory.Click += (s, e) => ShowMenu();
            textBox.TextChanged += (s, e) => UpdateFavoriteButton();
            textBox.EnabledChanged += (s, e) => UpdateFavoriteButton();
            textBox.HandleCreated += (s, e) => HistoryList.CaptureUiThread();
            lists.Changed += UpdateFavoriteButton;

            UpdateFavoriteButton();
        }

        public static UtinniButton CreateButton(string text, int x, int y, int width, int height = 20)
        {
            return new UtinniButton
            {
                Text = text,
                Location = new Point(x, y),
                Size = new Size(width, height),
                FlatStyle = FlatStyle.Popup,
                BackColor = Color.FromArgb(0, 122, 204),
                ForeColor = Color.WhiteSmoke,
                UseVisualStyleBackColor = false,
                TabStop = false
            };
        }

        private void UpdateFavoriteButton()
        {
            string name = textBox.Text.Trim();
            bool isFavorite = lists.IsFavorite(name);
            btnFavorite.Text = isFavorite ? "\u2605" : "\u2606";
            btnFavorite.Enabled = textBox.Enabled && lists.IsValid(name);
            btnHistory.Enabled = textBox.Enabled;
            toolTip.SetToolTip(btnFavorite, isFavorite ? "Remove from favorites" : "Add to favorites");
        }

        // Favorites first, then recent ones that aren't favorites
        private void ShowMenu()
        {
            var favorites = lists.Favorites;
            var recent = lists.Recent.Where(name => !favorites.Contains(name)).ToList();

            menu.Items.Clear();
            foreach (string name in favorites)
            {
                menu.Items.Add(CreateItem("\u2605 " + name, name));
            }

            if (favorites.Count > 0 && recent.Count > 0)
            {
                menu.Items.Add(new ToolStripSeparator());
            }

            foreach (string name in recent)
            {
                menu.Items.Add(CreateItem(name, name));
            }

            if (menu.Items.Count == 0)
            {
                menu.Items.Add(new ToolStripMenuItem("No favorites or recent yet") { Enabled = false });
            }

            menu.Items.Add(new ToolStripSeparator());
            var clearRecent = new ToolStripMenuItem("Clear recent list") { Enabled = lists.Recent.Count > 0 };
            clearRecent.Click += (s, e) => lists.ClearRecent();
            menu.Items.Add(clearRecent);

            menu.Show(btnHistory, new Point(0, btnHistory.Height));
        }

        private ToolStripMenuItem CreateItem(string text, string name)
        {
            var item = new ToolStripMenuItem(text);
            item.Click += (s, e) =>
            {
                textBox.Text = name;
                textBox.SelectionStart = textBox.Text.Length;
            };
            return item;
        }
    }
}
