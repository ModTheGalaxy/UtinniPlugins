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
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using UtinniCore.Utinni;

namespace TJT.SWG
{
    // A list of names saved in settings.ini, used for recent and favorite lists
    public class HistoryList
    {
        // ';' and '#' start a comment in Utinni's ini parser, so they can't be used here
        public const char Separator = '|';
        private const char OldSeparator = ';';

        private static SynchronizationContext uiContext;

        private readonly List<string> items = new List<string>();
        private readonly string section;
        private readonly string key;
        private readonly int maxCount;
        private readonly bool isSorted;
        private readonly Func<string, bool> isValid;
        private UtINI ini;
        private string iniPath;
        private bool isLoaded;

        // Raised on the UI thread
        public event Action Changed;

        public HistoryList(string section, string key, int maxCount, bool isSorted, Func<string, bool> isValid)
        {
            this.section = section;
            this.key = key;
            this.maxCount = maxCount;
            this.isSorted = isSorted;
            this.isValid = name => !string.IsNullOrEmpty(name) && name.IndexOf(Separator) < 0 && isValid(name);
        }

        // Call before the ini is loaded
        public void Init(UtINI config, string path)
        {
            ini = config;
            iniPath = path;
            ini.AddSetting(section, key, "", UtINI.Value.Types.VtString);
        }

        // Call from the UI thread so changes made from the game thread can be posted back to it
        public static void CaptureUiThread()
        {
            if (SynchronizationContext.Current is WindowsFormsSynchronizationContext)
            {
                uiContext = SynchronizationContext.Current;
            }
        }

        public List<string> Items
        {
            get
            {
                EnsureLoaded();
                return items.ToList();
            }
        }

        public bool Contains(string name)
        {
            EnsureLoaded();
            return items.Contains(name);
        }

        // Rereads the ini, after the ini is loaded
        public void Load()
        {
            CaptureUiThread();
            items.Clear();
            string value = ini?.GetString(section, key) ?? "";
            bool isOldFormat = value.IndexOf(Separator) < 0 && ReadOldFormatValue(ref value);
            foreach (string name in value.Split(new[] { Separator, OldSeparator }, StringSplitOptions.RemoveEmptyEntries))
            {
                string trimmed = name.Trim();
                if (isValid(trimmed) && !items.Contains(trimmed))
                {
                    items.Add(trimmed);
                }
            }

            isLoaded = true;
            if (isOldFormat)
            {
                Save();
            }
        }

        // Safe to call from the game thread. Moves the name to the top
        public void AddToTop(string name)
        {
            RunOnUiThread(() =>
            {
                if (!isValid(name))
                {
                    return;
                }

                EnsureLoaded();
                items.Remove(name);
                items.Insert(0, name);
                if (maxCount > 0 && items.Count > maxCount)
                {
                    items.RemoveRange(maxCount, items.Count - maxCount);
                }

                Save();
            });
        }

        public void Toggle(string name)
        {
            RunOnUiThread(() =>
            {
                if (!isValid(name))
                {
                    return;
                }

                EnsureLoaded();
                if (!items.Remove(name))
                {
                    items.Add(name);
                    if (isSorted)
                    {
                        items.Sort(StringComparer.OrdinalIgnoreCase);
                    }
                }

                Save();
            });
        }

        public void Clear()
        {
            RunOnUiThread(() =>
            {
                EnsureLoaded();
                items.Clear();
                Save();
            });
        }

        // Without this, a change made before the list was read would save over the stored list
        private void EnsureLoaded()
        {
            if (!isLoaded)
            {
                Load();
            }
        }

        // Lists saved with ';' were cut at the first entry by the ini parser, so read the raw line instead
        private bool ReadOldFormatValue(ref string value)
        {
            try
            {
                if (string.IsNullOrEmpty(iniPath) || !File.Exists(iniPath))
                {
                    return false;
                }

                foreach (string line in File.ReadAllLines(iniPath))
                {
                    string trimmed = line.Trim();
                    if (!trimmed.StartsWith(key) || trimmed.IndexOf(OldSeparator) < 0)
                    {
                        continue;
                    }

                    int equals = trimmed.IndexOf('=');
                    if (equals < 0 || trimmed.Substring(0, equals).Trim() != key)
                    {
                        continue;
                    }

                    value = trimmed.Substring(equals + 1);
                    return true;
                }
            }
            catch (IOException)
            {
            }

            return false;
        }

        private void Save()
        {
            if (ini != null)
            {
                // Saved right away so a client crash doesn't lose the list
                ini.SetString(section, key, string.Join(Separator.ToString(), items));
                ini.Save();
            }

            Changed?.Invoke();
        }

        private static void RunOnUiThread(Action action)
        {
            if (uiContext == null || SynchronizationContext.Current == uiContext)
            {
                action();
            }
            else
            {
                uiContext.Post(_ => action(), null);
            }
        }
    }
}
