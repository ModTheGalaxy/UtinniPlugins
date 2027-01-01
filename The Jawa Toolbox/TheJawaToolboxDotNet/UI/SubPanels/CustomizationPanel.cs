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
using System.Windows.Forms;
using TJT.SWG;
using UtinniCore.Utinni;
using UtinniCoreDotNet.Callbacks;
using UtinniCoreDotNet.UI.Controls;
using UtinniCoreDotNet.Utility;

namespace TJT.UI.SubPanels
{
    // Tries out the colors, shapes and textures of the selected object. Only this client sees them
    public class CustomizationPanel : SubPanel
    {
        private const string NothingSelected = "Select an object in the world to change its colors";

        private readonly CustomizationEditor editor;

        // Game thread only. The values changed objects had before, so Reset still works after selecting something else
        private readonly Dictionary<long, Dictionary<string, int>> originalValues = new Dictionary<long, Dictionary<string, int>>();

        public CustomizationPanel() : base("Customization")
        {
            SuspendLayout();
            Name = "CustomizationPanel";
            AutoScaleDimensions = new SizeF(6F, 13F);
            AutoScaleMode = AutoScaleMode.Font;

            editor = new CustomizationEditor(NothingSelected) { Location = new Point(3, 0), Width = 411 };
            editor.SizeChanged += (s, e) => FitHeight();
            Controls.Add(editor);
            FitHeight();
            ResumeLayout(false);
            PerformLayout();

            ObjectCallbacks.AddOnTargetCallback(OnTarget);
            GameCallbacks.AddCleanupSceneCall(OnCleanupScene);
            // Traveling to another planet replaces the scene without the cleanup call
            GameCallbacks.AddSetupSceneCall(OnCleanupScene);
        }

        private void FitHeight()
        {
            Height = editor.Height + 3;

            // Only looks at this panel's height when it's opened, so it has to be told about later changes
            if (Parent is CollapsiblePanel collapsiblePanel)
            {
                collapsiblePanel.Height = Height + 30;
            }
        }

        // Game thread
        private void OnTarget()
        {
            try
            {
                var target = Game.PlayerLookAtTargetObject;
                if (target == null)
                {
                    editor.SetTarget(null, NothingSelected);
                    return;
                }

                var options = TjtPreview.GetCustomization(target.__Instance);
                if (options == null)
                {
                    editor.SetTarget(null, "Colors can't be changed on this client");
                    return;
                }

                if (options.Count == 0)
                {
                    editor.SetTarget(null, "This object has no colors or shapes to change");
                    return;
                }

                long networkId = target.NetworkId;
                originalValues.TryGetValue(networkId, out var earlierValues);

                CustomizationTarget customization = null;
                customization = new CustomizationTarget(options, earlierValues, () =>
                {
                    var current = Game.PlayerLookAtTargetObject;
                    if (current == null || current.NetworkId != networkId)
                    {
                        return IntPtr.Zero;
                    }

                    originalValues[networkId] = customization.OriginalValues;
                    return current.__Instance;
                });

                string templateName = target.TemplateFilename ?? "";
                editor.SetTarget(customization, templateName.Substring(templateName.LastIndexOf('/') + 1));
            }
            catch (Exception ex)
            {
                // Never let a problem here take the game thread down
                Log.Warning("Reading an object's customization failed: " + ex.Message);
                editor.SetTarget(null, "This object couldn't be read");
            }
        }

        // Game thread
        private void OnCleanupScene()
        {
            originalValues.Clear();
            editor.SetTarget(null, NothingSelected);
        }
    }
}
