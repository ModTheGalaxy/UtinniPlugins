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
    // Recent and favorite snapshot files, by name without the .ws extension
    public static class SnapshotHistory
    {
        private const int MaxRecent = 10;

        private static readonly HistoryList recent = new HistoryList("Snapshot", "recentSnapshots", MaxRecent, false, IsSnapshotName);
        private static readonly HistoryList favorites = new HistoryList("Snapshot", "favoriteSnapshots", 0, true, IsSnapshotName);

        // Raised on the UI thread
        public static event Action Changed;

        static SnapshotHistory()
        {
            recent.Changed += () => Changed?.Invoke();
            favorites.Changed += () => Changed?.Invoke();
        }

        // Call before the ini is loaded
        public static void Init(UtINI config, string path)
        {
            recent.Init(config, path);
            favorites.Init(config, path);
        }

        public static List<string> Recent => recent.Items;
        public static List<string> Favorites => favorites.Items;

        public static bool IsFavorite(string name)
        {
            return favorites.Contains(name);
        }

        // Safe to call from the game thread
        public static void AddRecent(string name)
        {
            recent.AddToTop(name);
        }

        public static void ToggleFavorite(string name)
        {
            favorites.Toggle(name);
        }

        private static bool IsSnapshotName(string name)
        {
            return name.Trim() == name && name.IndexOfAny(new[] { '/', '\\', ';', '#' }) < 0;
        }
    }
}
