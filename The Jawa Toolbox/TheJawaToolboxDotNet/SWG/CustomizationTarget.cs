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
using UtinniCoreDotNet.Callbacks;

namespace TJT.SWG
{
    // A color, shape or texture an object can be changed to
    public class CustomizationOption
    {
        public string Name { get; } // Full path, for example /private/index_color_1
        public int Minimum { get; }
        public int Maximum { get; }
        public int[] Colors { get; } // The palette the value is an index of, null when it isn't a color
        public int Value; // UI thread only once it's shown

        public CustomizationOption(string name, int value, int minimum, int maximum, int[] colors)
        {
            Name = name;
            Value = value;
            Minimum = minimum;
            Maximum = maximum;
            Colors = colors != null && colors.Length > 0 ? colors : null;
        }
    }

    // The options of one object in the client. Changes are only visible here, and gone when the object reloads
    public class CustomizationTarget
    {
        private readonly Func<IntPtr> getObject;
        private readonly Dictionary<string, int> pendingValues = new Dictionary<string, int>();

        public List<CustomizationOption> Options { get; }
        public Dictionary<string, int> OriginalValues { get; } // Read only

        // Raised on the game thread when a change didn't work because the object is gone
        public event Action Lost;

        // getObject runs on the game thread, and returns zero when the object is gone.
        // originalValues are the ones from before an earlier change, null when there wasn't one
        public CustomizationTarget(List<CustomizationOption> options, Dictionary<string, int> originalValues, Func<IntPtr> getObject)
        {
            Options = options;
            this.getObject = getObject;

            OriginalValues = originalValues;
            if (OriginalValues == null)
            {
                OriginalValues = new Dictionary<string, int>();
                foreach (var option in options)
                {
                    OriginalValues[option.Name] = option.Value;
                }
            }
        }

        public int GetOriginalValue(CustomizationOption option)
        {
            return OriginalValues.TryGetValue(option.Name, out int value) ? value : option.Value;
        }

        // UI thread. Dragging a slider sends many values, only the last one before the next frame is used
        public void SetValue(CustomizationOption option, int value)
        {
            option.Value = value;

            lock (pendingValues)
            {
                bool isQueued = pendingValues.Count > 0;
                pendingValues[option.Name] = value;
                if (isQueued)
                {
                    return;
                }
            }

            GameCallbacks.AddPreMainLoopCall(ApplyPendingValues);
        }

        private void ApplyPendingValues()
        {
            KeyValuePair<string, int>[] values;
            lock (pendingValues)
            {
                values = new KeyValuePair<string, int>[pendingValues.Count];
                ((ICollection<KeyValuePair<string, int>>)pendingValues).CopyTo(values, 0);
                pendingValues.Clear();
            }

            if (values.Length == 0)
            {
                return;
            }

            try
            {
                IntPtr obj = getObject();
                if (obj == IntPtr.Zero)
                {
                    Lost?.Invoke();
                    return;
                }

                foreach (var value in values)
                {
                    TjtPreview.SetCustomization(obj, value.Key, value.Value);
                }
            }
            catch (Exception ex)
            {
                // Never let a problem here take the game thread down
                UtinniCoreDotNet.Utility.Log.Warning("Changing an object's customization failed: " + ex.Message);
            }
        }
    }
}
