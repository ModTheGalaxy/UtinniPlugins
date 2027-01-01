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
using UtinniCore.Utinni;
using UtinniCoreDotNet.UI.Controls;

namespace TJT.UI.SubPanels
{
    public partial class GraphicsPanel : SubPanel, ISceneAvailability
    {
        private readonly GraphicsImpl graphics;
        private readonly ViewDetailImpl viewDetail;

        private readonly ToolTip toolTip = new ToolTip();

        // By ViewDetail, the values are the ones the game uses
        private readonly UtinniNumericUpDown[] nudViewDetails = new UtinniNumericUpDown[5];
        private readonly float[] viewDetailValues = new float[5];
        private UtinniButton btnResetViewDetail;

        private UtinniToggle chkShowExtent;
        private UtinniToggle chkShowCollision;

        public GraphicsPanel(UtINI ini) : base("Graphics")
        {
            InitializeComponent();

            CreateViewDetailControls();
            chkShowExtent = CreateShapeToggle("Show extent", 3,
                "Outlines the selected object's extent in yellow, the game uses it to tell if the object is in view and where it can be clicked");
            chkShowCollision = CreateShapeToggle("Show collision", 26,
                "Outlines what blocks you on the selected object in orange, and its floor in blue with red edges where you can't walk off.\nInside a building it shows the room you're in, with the building or nothing selected");

            graphics = new GraphicsImpl();
            viewDetail = new ViewDetailImpl(this, UpdateViewDetail);

            // They may have changed before the panel was ready, and they won't be sent again
            HandleCreated += (s, e) =>
            {
                foreach (ViewDetail detail in Enum.GetValues(typeof(ViewDetail)))
                {
                    ShowViewDetail(detail);
                }
            };

            CreateSettings(ini);
            ini.Load();

            chkWireframe.Checked = ini.GetBool("Graphics", "autoEnableWireframe");
        }

        private void CreateSettings(UtINI ini)
        {
            ini.AddSetting("Graphics", "autoEnableWireframe", "false", UtINI.Value.Types.VtBool);
        }

        private UtinniToggle CreateShapeToggle(string text, int y, string tip)
        {
            var toggle = new UtinniToggle
            {
                Text = text,
                DrawOutline = false,
                TabStop = false,
                Location = new Point(170, y),
                Size = new Size(130, 17)
            };
            toggle.CheckedChanged += chkShowShapes_CheckedChanged;
            toolTip.SetToolTip(toggle, tip);
            Controls.Add(toggle);
            return toggle;
        }

        private void chkShowShapes_CheckedChanged(object sender, EventArgs e)
        {
            var options = (chkShowExtent.Checked ? TjtPreview.ShapeOptions.Extent : TjtPreview.ShapeOptions.None)
                | (chkShowCollision.Checked ? TjtPreview.ShapeOptions.Collision : TjtPreview.ShapeOptions.None);
            graphics.ShowShapes(options, isShown =>
            {
                if (!isShown && options != TjtPreview.ShapeOptions.None && IsHandleCreated)
                {
                    BeginInvoke((Action)(() =>
                    {
                        chkShowExtent.Checked = false;
                        chkShowCollision.Checked = false;
                    }));
                }
            });
        }

        private void CreateViewDetailControls()
        {
            CreateViewDetail(ViewDetail.ViewDistance, "View distance (m)", 3, 240, 55, 100, 8192, 0, 256,
                "How far the game draws, its own options stop at 2048. Things that aren't loaded still don't show, and fog can hide the rest");
            CreateViewDetail(ViewDetail.FloraDistance, "Flora distance (m)", 3, 240, 84, 32, 256, 0, 16,
                "How far bushes and other small plants are drawn, the game's own options stop at 128");
            CreateViewDetail(ViewDetail.GrassDistance, "Grass distance (m)", 3, 240, 113, 16, 128, 0, 8,
                "How far grass is drawn, the game's own options stop at 64");
            CreateViewDetail(ViewDetail.TerrainDetail, "Terrain detail", 255, 411, 55, 1, 20, 1, 1,
                "How far away the ground keeps its detail. High values cost a lot of speed");
            CreateViewDetail(ViewDetail.ObjectDetail, "Object detail", 255, 411, 84, 0.1m, 10, 1, 0.5m,
                "How far away objects keep their detail, the game's own options stop at 2");

            btnResetViewDetail = new UtinniButton
            {
                Text = "Normal view",
                BackColor = Color.FromArgb(0, 122, 204),
                ForeColor = Color.WhiteSmoke,
                FlatStyle = FlatStyle.Popup,
                DrawOutline = false,
                UseDisableColor = true,
                UseVisualStyleBackColor = false,
                Enabled = false,
                TabStop = false,
                Location = new Point(323, 113),
                Size = new Size(88, 20)
            };
            btnResetViewDetail.Click += (s, e) => viewDetail.Reset();
            toolTip.SetToolTip(btnResetViewDetail, "Go back to the distances and detail from the game's own options");
            Controls.Add(btnResetViewDetail);
            Height = 139;
        }

        private void CreateViewDetail(ViewDetail detail, string text, int x, int right, int y, decimal minimum, decimal maximum, int decimals, decimal increment, string tip)
        {
            Controls.Add(new UtinniLabel
            {
                Text = text,
                AutoSize = true,
                ForeColor = Color.WhiteSmoke,
                Location = new Point(x, y + 4)
            });

            var nud = new UtinniNumericUpDown
            {
                BackColor = Color.FromArgb(64, 64, 64),
                ForeColor = Color.WhiteSmoke,
                BorderStyle = BorderStyle.FixedSingle,
                DrawOutline = false,
                Enabled = false,
                TabStop = false,
                TextAlign = HorizontalAlignment.Right,
                Location = new Point(right - 79, y),
                Size = new Size(79, 20),
                DecimalPlaces = decimals,
                Increment = increment,
                Minimum = minimum,
                Maximum = maximum
            };
            nudViewDetails[(int)detail] = nud;
            nud.ValueChanged += nudViewDetail_ValueChanged;
            nud.Validated += (s, e) => ShowViewDetail(detail);
            toolTip.SetToolTip(nud, tip);
            Controls.Add(nud);
        }

        private void nudViewDetail_ValueChanged(object sender, EventArgs e)
        {
            var nud = (UtinniNumericUpDown)sender;
            viewDetail.Set((ViewDetail)Array.IndexOf(nudViewDetails, nud), (float)nud.Value);
        }

        // Called on the game thread
        private void UpdateViewDetail(ViewDetail detail, float value)
        {
            viewDetailValues[(int)detail] = value;
            if (IsHandleCreated)
            {
                BeginInvoke((Action)(() =>
                {
                    // Not while someone is typing in it, it's shown when they're done
                    if (!nudViewDetails[(int)detail].ContainsFocus)
                    {
                        ShowViewDetail(detail);
                    }
                }));
            }
        }

        private void ShowViewDetail(ViewDetail detail)
        {
            var nud = nudViewDetails[(int)detail];
            nud.ValueChanged -= nudViewDetail_ValueChanged;
            nud.Value = Math.Max(nud.Minimum, Math.Min(nud.Maximum, (decimal)viewDetailValues[(int)detail]));
            nud.ValueChanged += nudViewDetail_ValueChanged;
        }

        public void UpdateSceneAvailability(bool isSceneActive)
        {
            foreach (var nud in nudViewDetails)
            {
                nud.Enabled = isSceneActive;
            }
            btnResetViewDetail.Enabled = isSceneActive;
        }

        private void chkWireframe_CheckedChanged(object sender, EventArgs e)
        {
            graphics.EnableWireframe(chkWireframe.Checked);
        }

        private void chkRenderSkeletons_CheckedChanged(object sender, EventArgs e)
        {
            graphics.RenderSkeletons(chkRenderSkeletons.Checked);
        }

        private void btnReloadTextures_Click(object sender, EventArgs e)
        {
            graphics.ReloadTextures();
        }
    }
}
