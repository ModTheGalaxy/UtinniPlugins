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
using System.Windows.Forms;
using UtinniCoreDotNet.UI.Controls;

namespace TJT.UI
{
    // The arrows of Utinni's number boxes step past the minimum and maximum, which throws. This makes the last step shorter
    public static class NumberBoxLimits
    {
        // Every number box in the control, call it when all of them are there
        public static void Apply(Control control)
        {
            if (control is UtinniNumericUpDown box)
            {
                Apply(box);
                return;
            }

            foreach (Control child in control.Controls)
            {
                Apply(child);
            }
        }

        private static void Apply(UtinniNumericUpDown box)
        {
            decimal step = box.Increment;
            foreach (Control button in box.Controls)
            {
                // The classes are internal to Utinni. They raise MouseDown before they change the value
                switch (button.GetType().Name)
                {
                    case "UtinniUpButton":
                        button.MouseDown += (s, e) => box.Increment = Math.Min(step, box.Maximum - box.Value);
                        break;
                    case "UtinniDownButton":
                        button.MouseDown += (s, e) => box.Increment = Math.Min(step, box.Value - box.Minimum);
                        break;
                    default:
                        continue;
                }
                button.MouseUp += (s, e) => box.Increment = step;
            }
        }
    }
}
