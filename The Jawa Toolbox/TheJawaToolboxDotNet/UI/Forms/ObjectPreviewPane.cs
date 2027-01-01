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
using UtinniCoreDotNet.UI.Controls;

namespace TJT.UI.Forms
{
    // Pane in the Object Browser the selected object is rendered into
    public class ObjectPreviewPane : UserControl
    {
        private const float RotateSpeed = 0.01f; // Radians per pixel dragged
        private const float ZoomStep = 1.1f;
        private const string ControlsHint = "Drag to rotate, wheel to zoom, double-click to reset";

        // Selectable so it can take focus and receive the mouse wheel
        private class ViewPanel : Panel
        {
            public ViewPanel()
            {
                SetStyle(ControlStyles.Selectable, true);
                TabStop = true;
            }
        }

        private readonly Panel pnlView;
        private readonly UtinniLabel lblStatus;
        private readonly CustomizationEditor customizationEditor;
        private readonly Timer statusTimer;
        private Point lastMousePosition;
        private TjtPreview.Status lastStatus = TjtPreview.Status.Idle;
        private volatile string objectName;
        private volatile string problem;

        public ObjectPreviewPane()
        {
            BackColor = Color.FromArgb(40, 40, 40);

            pnlView = new ViewPanel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.FromArgb(40, 40, 40)
            };

            lblStatus = new UtinniLabel
            {
                Dock = DockStyle.Bottom,
                Height = 34,
                AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(4, 0, 0, 0)
            };

            // Fill first so it gets what the status line leaves over
            Controls.Add(pnlView);
            Controls.Add(lblStatus);

            // Only there for objects that have colors or shapes to change
            customizationEditor = new CustomizationEditor("") { Dock = DockStyle.Bottom, Visible = false };
            customizationEditor.TargetChanged += () => customizationEditor.Visible = customizationEditor.HasOptions;
            Controls.Add(customizationEditor);

            pnlView.HandleCreated += (s, e) => UpdateTarget();
            pnlView.SizeChanged += (s, e) => UpdateTarget();
            pnlView.MouseEnter += (s, e) => pnlView.Focus();
            pnlView.MouseDown += OnViewMouseDown;
            pnlView.MouseMove += OnViewMouseMove;
            pnlView.MouseWheel += (s, e) => TjtPreview.Zoom(e.Delta > 0 ? 1.0f / ZoomStep : ZoomStep);
            pnlView.DoubleClick += (s, e) => TjtPreview.ResetView();

            statusTimer = new Timer { Interval = 250 };
            statusTimer.Tick += (s, e) => UpdateStatus();
            VisibleChanged += (s, e) => statusTimer.Enabled = Visible;

            UpdateStatus();
        }

        // UI thread. The file name of the object being previewed, null when nothing is selected
        public void SetObjectName(string name)
        {
            objectName = name;
            problem = null;
            UpdateStatus();
        }

        // Any thread. Shown instead of the native status until the next SetObjectName, ignored if the selection moved on
        public void SetProblem(string forObjectName, string text)
        {
            if (forObjectName == objectName)
            {
                problem = text;
            }
        }

        // Any thread. Null when the previewed object has nothing to change
        public void SetCustomization(CustomizationTarget target)
        {
            customizationEditor.SetTarget(target, "Colors and shapes");
        }

        private void UpdateStatus()
        {
            TjtPreview.Status status = TjtPreview.GetStatus();
            string currentProblem = problem;

            string text;
            if (currentProblem != null)
            {
                text = currentProblem;
            }
            else if (objectName == null)
            {
                text = "Select an object to preview";
            }
            else
            {
                switch (status)
                {
                    case TjtPreview.Status.Rendering:
                        text = ControlsHint;
                        break;
                    case TjtPreview.Status.NoAppearance:
                        text = "Nothing to draw for this object";
                        break;
                    case TjtPreview.Status.Faulted:
                        text = "This object couldn't be drawn";
                        break;
                    default:
                        text = "Loading...";
                        break;
                }
            }

            if (objectName != null)
            {
                text = objectName + Environment.NewLine + text;
            }

            if (lblStatus.Text != text)
            {
                lblStatus.Text = text;
            }

            // Nothing is drawn over the panel unless it's rendering, so wipe whatever the last object left
            if (status != lastStatus || currentProblem != null)
            {
                if (status != TjtPreview.Status.Rendering && status != TjtPreview.Status.NoAppearance)
                {
                    pnlView.Invalidate();
                }
                lastStatus = status;
            }
        }

        private void OnViewMouseDown(object sender, MouseEventArgs e)
        {
            pnlView.Focus();
            lastMousePosition = e.Location;
        }

        private void OnViewMouseMove(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left)
            {
                return;
            }

            int dx = e.X - lastMousePosition.X;
            int dy = e.Y - lastMousePosition.Y;
            lastMousePosition = e.Location;

            if (dx != 0 || dy != 0)
            {
                TjtPreview.Rotate(dx * RotateSpeed, dy * RotateSpeed);
            }
        }

        private void UpdateTarget()
        {
            if (pnlView.IsHandleCreated)
            {
                TjtPreview.SetWindow(pnlView.Handle, pnlView.ClientSize.Width, pnlView.ClientSize.Height);
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);

            // It's hidden, so it wouldn't get a handle by itself, and without one it can't be told what to show
            IntPtr unused = customizationEditor.Handle;
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            TjtPreview.SetWindow(IntPtr.Zero, 0, 0);
            base.OnHandleDestroyed(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                statusTimer.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
