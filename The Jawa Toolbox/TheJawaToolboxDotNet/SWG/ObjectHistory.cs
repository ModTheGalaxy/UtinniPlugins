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
    // Recent and favorite object templates, shared by the Object Browser, Snapshot and Nearby Objects panels
    public static class ObjectHistory
    {
        private const int MaxRecent = 30;

        // Shared with the Misc panel's Create Object box
        public static readonly RecentFavorites Lists = new RecentFavorites("ObjectBrowser", "Objects", MaxRecent, IsObjectFilename);

        // Raised on the UI thread
        public static event Action Changed
        {
            add { Lists.Changed += value; }
            remove { Lists.Changed -= value; }
        }

        // Call before the ini is loaded
        public static void Init(UtINI config, string path)
        {
            Lists.Init(config, path);
        }

        // Call from the UI thread, after the ini is loaded
        public static void Load()
        {
            Lists.Load();
        }

        public static List<string> Recent => Lists.Recent;
        public static List<string> Favorites => Lists.Favorites;

        public static bool IsFavorite(string filename)
        {
            return Lists.IsFavorite(filename);
        }

        // Safe to call from the game thread
        public static void AddRecent(string filename)
        {
            Lists.AddRecent(filename);
        }

        public static void ToggleFavorite(string filename)
        {
            Lists.ToggleFavorite(filename);
        }

        public static void ClearRecent()
        {
            Lists.ClearRecent();
        }

        // Server side templates drop the shared_ prefix
        public static string ToServerTemplate(string filename)
        {
            return filename.Replace("/shared_", "/");
        }

        public static bool IsObjectFilename(string filename)
        {
            return filename.StartsWith("object/") && filename.EndsWith(".iff");
        }
    }
}
