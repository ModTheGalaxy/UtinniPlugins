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
using UtinniCore.Utinni;

namespace TJT.SWG
{
    // A recent list and a favorite list for one kind of name, saved in settings.ini
    public class RecentFavorites
    {
        private readonly HistoryList recent;
        private readonly HistoryList favorites;
        private readonly Func<string, bool> isValid;

        // Raised on the UI thread
        public event Action Changed;

        public RecentFavorites(string section, string keyPrefix, int maxRecent, Func<string, bool> isValid)
        {
            this.isValid = isValid;
            recent = new HistoryList(section, "recent" + keyPrefix, maxRecent, false, isValid);
            favorites = new HistoryList(section, "favorite" + keyPrefix, 0, true, isValid);
            recent.Changed += () => Changed?.Invoke();
            favorites.Changed += () => Changed?.Invoke();
        }

        // Call before the ini is loaded
        public void Init(UtINI config, string path)
        {
            recent.Init(config, path);
            favorites.Init(config, path);
        }

        // Call from the UI thread, after the ini is loaded
        public void Load()
        {
            recent.Load();
            favorites.Load();
        }

        public List<string> Recent => recent.Items;
        public List<string> Favorites => favorites.Items;

        // Whether the name can go in the lists
        public bool IsValid(string name)
        {
            return !string.IsNullOrEmpty(name) && name.IndexOf(HistoryList.Separator) < 0 && isValid(name);
        }

        public bool IsFavorite(string name)
        {
            return favorites.Contains(name);
        }

        // Safe to call from the game thread
        public void AddRecent(string name)
        {
            recent.AddToTop(name);
        }

        public void ToggleFavorite(string name)
        {
            favorites.Toggle(name);
        }

        public void ClearRecent()
        {
            recent.Clear();
        }
    }
}
