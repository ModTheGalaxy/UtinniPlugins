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
using UtinniCore.Utinni;
using UtinniCoreDotNet.Hotkeys;
using UtinniCoreDotNet.PluginFramework;
using UtinniCoreDotNet.UI.Controls;

namespace TJT.UI.SubPanels
{
    public interface IScenePanel : ISceneAvailability
    {
        void SetCmbScenes(List<string> scenes);
        void UpdateTimeOfDay(int timeOfDay, int hours, int minutes);
    }

    public partial class ScenePanel : SubPanel, IScenePanel
    {
        private readonly GroundSceneImpl groundScene;
        private readonly EnvironmentImpl environment;

        private readonly UtINI ini;

        private static readonly RecentFavorites sceneHistory = new RecentFavorites("Scene", "Scenes", 10,
            name => name.StartsWith("terrain/") && name.EndsWith(".trn"));
        private static readonly RecentFavorites avatarHistory = new RecentFavorites("Scene", "Avatars", 10,
            name => name.StartsWith("object/") && name.EndsWith(".iff"));

        // Every terrain file the client knows about
        private readonly List<string> allScenes = new List<string>();
        private readonly UtinniButton btnFavoriteScene;
        private readonly ToolTip toolTip = new ToolTip();

        private volatile AreaWeather areaWeather;
        private UtinniComboBox cmbWeather;
        private UtinniToggle chkKeepWeather;
        private volatile bool isTopDown;
        private UtinniToggle chkFog;
        private UtinniNumericUpDown nudFogDensity;
        private Panel pnlFogColor;
        private UtinniButton btnResetFog;
        private Panel pnlSunColor;
        private Panel pnlAmbientColor;
        private Panel pnlSkyColor;
        private UtinniButton btnResetColors;
        private UtinniNumericUpDown nudWindSpeed;
        private UtinniNumericUpDown nudWindHeading;
        private UtinniButton btnResetWind;
        private UtinniToggle chkFreezeTime;
        private UtinniToggle chkHideSkyBox;
        private UtinniToggle chkHideStars;
        private UtinniToggle chkHideClouds;
        private UtinniToggle chkHideSunAndMoons;

        // A dropdown entry, favorites are shown with a star
        private class SceneItem
        {
            public string Name;

            public override string ToString()
            {
                return sceneHistory.IsFavorite(Name) ? "\u2605 " + Name : Name;
            }
        }

        // Picked in another area or sent by the server
        private class MissingWeather : WeatherInfo
        {
            public override string ToString()
            {
                return Index + " (not here)";
            }
        }

        public ScenePanel(IEditorPlugin editorPlugin, HotkeyManager hotkeyManager, UtINI ini) : base("Scene", false)
        {
            InitializeComponent();

            CreateEnvironmentControls();

            groundScene = new GroundSceneImpl(this, hotkeyManager);
            environment = new EnvironmentImpl(UpdateFog, UpdateTopDown, UpdateColors, UpdateWind, UpdateWeather);

            this.ini = ini;

            CreateSettings();
            ini.Load();

            txtAvatarObjectFilename.Text = avatarHistory.Recent.FirstOrDefault() ?? ini.GetString("Scene", "defaultAvatarFilename");
            new HistoryButtons(txtAvatarObjectFilename, avatarHistory);

            cmbScenes.Width = 214;
            btnFavoriteScene = HistoryButtons.CreateButton("\u2606", 220, cmbScenes.Top, 20, 21);
            btnFavoriteScene.Enabled = false;
            btnFavoriteScene.Click += (s, e) => ToggleFavoriteScene();
            Controls.Add(btnFavoriteScene);

            cmbScenes.SelectedIndexChanged += (s, e) => UpdateFavoriteButton();
            sceneHistory.Changed += () => PopulateScenes(GetSelectedScene());
            HandleCreated += (s, e) => HistoryList.CaptureUiThread();

            // It may have changed before the panel was ready, and it won't be sent again
            HandleCreated += (s, e) => ShowWeather();

            // The same goes for Top Down
            HandleCreated += (s, e) => UpdateFogAvailability();
        }

        private void CreateEnvironmentControls()
        {
            chkHideSkyBox = CreateToggle("Hide sky", 255, 29, "Hide the sky behind the stars and clouds");
            chkHideStars = CreateToggle("Hide stars", 255, 56, "Hide the stars at night");
            chkHideClouds = CreateToggle("Hide clouds", 255, 85, "Hide the cloud layers");
            chkFreezeTime = CreateToggle("Freeze time", 255, 114, "Stop the time of day. The slider still works. On a server its time messages can still move it");

            chkHideSunAndMoons = CreateToggle("Hide sun/moon", 255, 143, "Hide the sun and the moons");

            // Lined up on the right, a toggle is as wide as its text needs
            foreach (var toggle in new[] { chkHideSkyBox, chkHideStars, chkHideClouds, chkFreezeTime, chkHideSunAndMoons })
            {
                toggle.Left = 411 - toggle.Width;
            }

            chkKeepWeather = CreateToggle("Keep", 0, 85, "Keep this weather and ignore the server's. Turns on when you pick a weather, turn it off to go back to the server's");
            chkKeepWeather.Left = 240 - chkKeepWeather.Width;
            cmbWeather = new UtinniComboBox
            {
                Enabled = false,
                TabStop = false,
                Location = new Point(3, 85),
                Size = new Size(chkKeepWeather.Left - 9, 21)
            };
            Controls.Add(cmbWeather);

            chkFog = CreateToggle("Fog", 3, 172, "Show the fog outdoors. Always off in the free camera's Top Down view. Buildings and space have their own fog, which doesn't change");
            chkFog.Checked = true;

            CreateLabel("Density", 113, 176);
            nudFogDensity = CreateNumberBox(161, 172, 79, 5, 0.0001m, 1, "How thick the fog is. Follows the planet, weather and time of day until it's changed");
            pnlFogColor = CreateColorBox(255, 172, "Fog color, click to change it. Follows the planet, weather and time of day until it's changed", color => environment.SetFogColor(color));
            btnResetFog = CreateButton("Normal fog", 323, 172, "Go back to the planet's own density and color");

            CreateLabel("Sun", 3, 205);
            pnlSunColor = CreateColorBox(35, 201, "Color of the sunlight and moonlight, click to change it. Follows the planet, weather and time of day until it's changed", color => environment.SetSunColor(color));
            CreateLabel("Ambient", 103, 205);
            pnlAmbientColor = CreateColorBox(155, 201, "Color of the light that comes from all sides, click to change it. Follows the planet, weather and time of day until it's changed", color => environment.SetAmbientColor(color));
            CreateLabel("Sky", 226, 205);
            pnlSkyColor = CreateColorBox(255, 201, "Tint of the sky, click to change it. White is the normal sky. Doesn't change the clouds, stars, sun or moons", color => environment.SetSkyColor(color));
            btnResetColors = CreateButton("Normal colors", 323, 201, "Go back to the planet's own light and sky colors");

            CreateLabel("Wind", 3, 234);
            nudWindSpeed = CreateNumberBox(35, 230, 60, 2, 0.5m, 50, "How hard the wind blows. The planets use 0.1 to 20. Follows the planet and weather until it's changed. Only moves flags, banners and some particle effects, not the plants or the speed of the clouds");
            CreateLabel("Heading", 103, 234);
            nudWindHeading = CreateNumberBox(155, 230, 60, 0, 15, 359, "Where the wind blows to in degrees: 0 is north, 90 is east. Follows the server until it's changed");
            btnResetWind = CreateButton("Normal wind", 323, 230, "Go back to the planet's own wind");
            Height = 256;

            // Only when the user picks one, not when the panel follows the game. A server would replace it within seconds
            cmbWeather.SelectionChangeCommitted += (s, e) =>
            {
                int index = ((WeatherInfo)cmbWeather.SelectedItem).Index;
                chkKeepWeather.Checked = true;
                environment.SetWeather(index);
            };
            chkKeepWeather.CheckedChanged += (s, e) => environment.SetWeatherKept(chkKeepWeather.Checked);
            chkHideSkyBox.CheckedChanged += (s, e) => environment.SetSkyBoxHidden(chkHideSkyBox.Checked);
            chkHideStars.CheckedChanged += (s, e) => environment.SetStarsHidden(chkHideStars.Checked);
            chkHideClouds.CheckedChanged += (s, e) => environment.SetCloudsHidden(chkHideClouds.Checked);
            chkHideSunAndMoons.CheckedChanged += (s, e) => environment.SetSunAndMoonsHidden(chkHideSunAndMoons.Checked);
            chkFreezeTime.CheckedChanged += (s, e) => environment.SetTimeFrozen(chkFreezeTime.Checked);
            chkFog.CheckedChanged += (s, e) => environment.SetFogVisible(chkFog.Checked);
            nudFogDensity.ValueChanged += nudFogDensity_ValueChanged;
            btnResetFog.Click += (s, e) => environment.ResetFog();
            btnResetColors.Click += (s, e) => environment.ResetColors();
            nudWindSpeed.ValueChanged += nudWindSpeed_ValueChanged;
            nudWindHeading.ValueChanged += nudWindHeading_ValueChanged;
            btnResetWind.Click += (s, e) => environment.ResetWind();
        }

        private UtinniToggle CreateToggle(string text, int x, int y, string tip)
        {
            var toggle = new UtinniToggle
            {
                Text = text,
                Location = new Point(x, y),
                DrawOutline = false,
                Enabled = false
            };
            toolTip.SetToolTip(toggle, tip);
            Controls.Add(toggle);
            return toggle;
        }

        private void CreateLabel(string text, int x, int y)
        {
            Controls.Add(new UtinniLabel
            {
                Text = text,
                AutoSize = true,
                ForeColor = Color.WhiteSmoke,
                Location = new Point(x, y)
            });
        }

        private UtinniNumericUpDown CreateNumberBox(int x, int y, int width, int decimals, decimal increment, decimal maximum, string tip)
        {
            var box = new UtinniNumericUpDown
            {
                BackColor = Color.FromArgb(64, 64, 64),
                ForeColor = Color.WhiteSmoke,
                BorderStyle = BorderStyle.FixedSingle,
                DrawOutline = false,
                Enabled = false,
                TabStop = false,
                TextAlign = HorizontalAlignment.Right,
                Location = new Point(x, y),
                Size = new Size(width, 20),
                DecimalPlaces = decimals,
                Increment = increment,
                Maximum = maximum
            };
            toolTip.SetToolTip(box, tip);
            Controls.Add(box);
            return box;
        }

        private UtinniButton CreateButton(string text, int x, int y, string tip)
        {
            var button = new UtinniButton
            {
                Text = text,
                BackColor = Color.FromArgb(0, 122, 204),
                ForeColor = Color.WhiteSmoke,
                FlatStyle = FlatStyle.Popup,
                DrawOutline = false,
                UseDisableColor = true,
                UseVisualStyleBackColor = false,
                Enabled = false,
                TabStop = false,
                Location = new Point(x, y),
                Size = new Size(88, 20)
            };
            toolTip.SetToolTip(button, tip);
            Controls.Add(button);
            return button;
        }

        // Shows a color and lets the user pick another one
        private Panel CreateColorBox(int x, int y, string tip, Action<Color> onPicked)
        {
            var box = new Panel
            {
                BorderStyle = BorderStyle.FixedSingle,
                Cursor = Cursors.Hand,
                Enabled = false,
                Location = new Point(x, y),
                Size = new Size(60, 20)
            };
            box.Click += (s, e) =>
            {
                using (var dialog = new ColorDialog { Color = box.BackColor, FullOpen = true })
                {
                    if (dialog.ShowDialog(this) == DialogResult.OK)
                    {
                        onPicked(dialog.Color);
                    }
                }
            };
            toolTip.SetToolTip(box, tip);
            Controls.Add(box);
            return box;
        }

        private void nudFogDensity_ValueChanged(object sender, EventArgs e)
        {
            environment.SetFogDensity((float)nudFogDensity.Value);
        }

        private void nudWindSpeed_ValueChanged(object sender, EventArgs e)
        {
            environment.SetWindSpeed((float)nudWindSpeed.Value);
        }

        private void nudWindHeading_ValueChanged(object sender, EventArgs e)
        {
            environment.SetWindHeading((int)nudWindHeading.Value);
        }

        // Shows a value from the game without setting it in the game again
        private static void ShowValue(UtinniNumericUpDown box, EventHandler valueChanged, float value)
        {
            // Not while someone is typing in it
            if (box.ContainsFocus)
            {
                return;
            }
            box.ValueChanged -= valueChanged;
            box.Value = Math.Max(box.Minimum, Math.Min(box.Maximum, (decimal)value));
            box.ValueChanged += valueChanged;
        }

        // Called on the game thread
        private void UpdateTopDown(bool value)
        {
            isTopDown = value;
            if (IsHandleCreated)
            {
                BeginInvoke((Action)UpdateFogAvailability);
            }
        }

        // Top Down keeps the fog off, so none of these would do anything in it
        private void UpdateFogAvailability()
        {
            bool isAvailable = previousIsSceneActive && !isTopDown;
            chkFog.Enabled = isAvailable;
            nudFogDensity.Enabled = isAvailable;
            pnlFogColor.Enabled = isAvailable;
            btnResetFog.Enabled = isAvailable;
        }

        // Called on the game thread
        private void UpdateWind(float speed, int heading)
        {
            if (!IsHandleCreated)
            {
                return;
            }

            BeginInvoke((Action)(() =>
            {
                ShowValue(nudWindSpeed, nudWindSpeed_ValueChanged, speed);
                ShowValue(nudWindHeading, nudWindHeading_ValueChanged, heading);
            }));
        }

        // Called on the game thread
        private void UpdateColors(Color sun, Color ambient, Color sky)
        {
            if (!IsHandleCreated)
            {
                return;
            }

            BeginInvoke((Action)(() =>
            {
                pnlSunColor.BackColor = Color.FromArgb(sun.R, sun.G, sun.B);
                pnlAmbientColor.BackColor = Color.FromArgb(ambient.R, ambient.G, ambient.B);
                pnlSkyColor.BackColor = Color.FromArgb(sky.R, sky.G, sky.B);
            }));
        }

        // Called on the game thread
        private void UpdateFog(float density, Color color)
        {
            if (!IsHandleCreated)
            {
                return;
            }

            BeginInvoke((Action)(() =>
            {
                pnlFogColor.BackColor = Color.FromArgb(color.R, color.G, color.B);
                ShowValue(nudFogDensity, nudFogDensity_ValueChanged, density);
            }));
        }

        // Called on the game thread
        private void UpdateWeather(AreaWeather weather)
        {
            areaWeather = weather;
            if (IsHandleCreated)
            {
                BeginInvoke((Action)ShowWeather);
            }
        }

        private void ShowWeather()
        {
            var weather = areaWeather;

            cmbWeather.BeginUpdate();
            cmbWeather.Items.Clear();
            if (weather != null)
            {
                cmbWeather.Items.AddRange(weather.Weathers.ToArray());
                int selected = weather.Weathers.FindIndex(w => w.Index == weather.SelectedIndex);
                if (selected < 0)
                {
                    // The game shows the area's weather 0 instead
                    selected = cmbWeather.Items.Add(new MissingWeather { Index = weather.SelectedIndex });
                }
                cmbWeather.SelectedIndex = selected;
            }
            cmbWeather.EndUpdate();
            cmbWeather.Invalidate();
            toolTip.SetToolTip(cmbWeather, weather != null ? "The weathers this area has (" + weather.AreaName + ")" : null);
        }

        private string GetSelectedScene()
        {
            return (cmbScenes.SelectedItem as SceneItem)?.Name;
        }

        // Favorites first, then recent ones, then the rest alphabetically
        private void PopulateScenes(string selectName)
        {
            var names = new List<string>();
            foreach (string name in sceneHistory.Favorites.Concat(sceneHistory.Recent).Concat(allScenes.OrderBy(n => n, StringComparer.OrdinalIgnoreCase)))
            {
                if (allScenes.Contains(name) && !names.Contains(name))
                {
                    names.Add(name);
                }
            }

            cmbScenes.BeginUpdate();
            cmbScenes.Items.Clear();
            cmbScenes.Items.AddRange(names.Select(n => (object)new SceneItem { Name = n }).ToArray());
            int index = selectName != null ? names.IndexOf(selectName) : -1;
            cmbScenes.SelectedIndex = index >= 0 ? index : (names.Count > 0 ? 0 : -1);
            cmbScenes.EndUpdate();
            UpdateFavoriteButton();
        }

        private void UpdateFavoriteButton()
        {
            string name = GetSelectedScene();
            bool isFavorite = name != null && sceneHistory.IsFavorite(name);
            btnFavoriteScene.Text = isFavorite ? "\u2605" : "\u2606";
            btnFavoriteScene.Enabled = name != null;
            toolTip.SetToolTip(btnFavoriteScene, isFavorite ? "Remove from favorites" : "Add to favorites");
        }

        private void ToggleFavoriteScene()
        {
            string name = GetSelectedScene();
            if (name != null)
            {
                sceneHistory.ToggleFavorite(name);
            }
        }

        private void CreateSettings()
        {
            ini.AddSetting("Scene", "defaultAvatarFilename", "object/creature/player/shared_human_male.iff", UtINI.Value.Types.VtString);
            ini.AddSetting("Scene", "defaultTerrainFilename", "terrain/naboo.trn", UtINI.Value.Types.VtString);
            ini.AddSetting("Scene", "forceModalChat", "true", UtINI.Value.Types.VtBool);
            sceneHistory.Init(ini, null);
            avatarHistory.Init(ini, null);
        }

        private void btnLoadScene_Click(object sender, EventArgs e)
        {
            string scene = GetSelectedScene();
            if (scene == null)
            {
                return;
            }

            groundScene.Load(scene, txtAvatarObjectFilename.Text.Trim(), sceneHistory, avatarHistory);
        }

        private void btnUnloadScene_Click(object sender, EventArgs e)
        {
            groundScene.Unload();;
        }

        private void btnReloadScene_Click(object sender, EventArgs e)
        {
            groundScene.Reload();
        }

        private void sldTimeOfDay_ValueChanged(object sender, EventArgs e)
        {
            groundScene.SetTimeOfDay(sldTimeOfDay.Value);

        }

        public void SetCmbScenes(List<string> scenes)
        {
            allScenes.Clear();
            allScenes.AddRange(scenes);

            // The last loaded scene, else the default one
            string selectName = sceneHistory.Recent.FirstOrDefault(name => allScenes.Contains(name)) ?? ini.GetString("Scene", "defaultTerrainFilename");
            PopulateScenes(selectName);

            btnLoadScene.Enabled = true;
        }

        private bool previousIsSceneActive;
        public void UpdateSceneAvailability(bool isSceneActive)
        {
            if (previousIsSceneActive == isSceneActive)
            {
                return;
            }

            btnUnloadScene.Enabled = isSceneActive;
            btnReloadScene.Enabled = isSceneActive;

            cmbWeather.Enabled = isSceneActive;
            chkKeepWeather.Enabled = isSceneActive;
            sldTimeOfDay.Enabled = isSceneActive;

            pnlSunColor.Enabled = isSceneActive;
            pnlAmbientColor.Enabled = isSceneActive;
            pnlSkyColor.Enabled = isSceneActive;
            btnResetColors.Enabled = isSceneActive;
            nudWindSpeed.Enabled = isSceneActive;
            nudWindHeading.Enabled = isSceneActive;
            btnResetWind.Enabled = isSceneActive;
            chkFreezeTime.Enabled = isSceneActive;
            chkHideSkyBox.Enabled = isSceneActive;
            chkHideStars.Enabled = isSceneActive;
            chkHideClouds.Enabled = isSceneActive;
            chkHideSunAndMoons.Enabled = isSceneActive;

            if (!isSceneActive)
            {
                lblHoursAndMinute.Text = "00:00";
            }

            previousIsSceneActive = isSceneActive;
            UpdateFogAvailability();

            if (ini.GetBool("Scene", "forceModalChat"))
            {
                groundScene.ForceModalChat(); // ToDo move this elsewhere
            }
        }

        // Called on the game thread
        public void UpdateTimeOfDay(int timeOfDay, int hours, int minutes)
        {
            if (sldTimeOfDay.Created)
            {
                BeginInvoke((Action)(() =>
                {
                    sldTimeOfDay.ValueChanged -= sldTimeOfDay_ValueChanged;
                    sldTimeOfDay.Value = timeOfDay;
                    lblHoursAndMinute.Text = hours.ToString("00") + ":" + minutes.ToString("00");
                    sldTimeOfDay.ValueChanged += sldTimeOfDay_ValueChanged;
                }));
            }
        }

    }
}
