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
using System.Globalization;
using System.Linq;
using UtinniCore.Utinni;

namespace TJT.SWG
{
    // Named world positions per planet, shared by the Player and FreeCam panels
    public static class TeleportSpots
    {
        // Saved as "name,planet,x,y,z" (planet like naboo), so names can't contain a comma
        private const char FieldSeparator = ',';

        public class Spot
        {
            public string Name;
            public string Planet;
            public float X;
            public float Y;
            public float Z;

            public override string ToString()
            {
                return Name;
            }

            public string ToEntry()
            {
                return string.Join(FieldSeparator.ToString(), Name, Planet,
                    X.ToString("0.###", CultureInfo.InvariantCulture),
                    Y.ToString("0.###", CultureInfo.InvariantCulture),
                    Z.ToString("0.###", CultureInfo.InvariantCulture));
            }
        }

        private static readonly HistoryList spots = new HistoryList("Teleport", "savedSpots", 0, true, entry => Parse(entry) != null);

        // Raised on the UI thread
        public static event Action Changed
        {
            add { spots.Changed += value; }
            remove { spots.Changed -= value; }
        }

        // Call before the ini is loaded
        public static void Init(UtINI config, string path)
        {
            spots.Init(config, path);
        }

        public static bool IsValidName(string name)
        {
            return !string.IsNullOrEmpty(name) && name.Trim() == name
                && name.IndexOfAny(new[] { FieldSeparator, HistoryList.Separator, ';', '#' }) < 0;
        }

        // Spots on one planet, by name
        public static List<Spot> On(string planet)
        {
            return spots.Items.Select(Parse)
                .Where(spot => spot != null && string.Equals(spot.Planet, planet, StringComparison.OrdinalIgnoreCase))
                .ToList();
        }

        public static Spot Find(string planet, string name)
        {
            return On(planet).FirstOrDefault(spot => string.Equals(spot.Name, name, StringComparison.OrdinalIgnoreCase));
        }

        // Replaces a spot with the same name on the same planet. UI thread
        public static void Save(Spot spot)
        {
            Delete(spot.Planet, spot.Name);
            spots.Toggle(spot.ToEntry());
        }

        // UI thread
        public static void Delete(string planet, string name)
        {
            foreach (string entry in spots.Items.Where(entry =>
            {
                Spot spot = Parse(entry);
                return spot != null && string.Equals(spot.Planet, planet, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(spot.Name, name, StringComparison.OrdinalIgnoreCase);
            }))
            {
                spots.Toggle(entry);
            }
        }

        // The loaded planet, like naboo, or null without a scene. Same name the snapshot files use
        public static string CurrentPlanet()
        {
            var scene = GroundScene.Get();
            string name = scene?.Name;
            return string.IsNullOrEmpty(name) ? null : name;
        }

        private static Spot Parse(string entry)
        {
            string[] fields = entry.Split(FieldSeparator);
            if (fields.Length != 5 || !IsValidName(fields[0]) || fields[1].Length == 0)
            {
                return null;
            }

            if (!float.TryParse(fields[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float x)
                || !float.TryParse(fields[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float y)
                || !float.TryParse(fields[4], NumberStyles.Float, CultureInfo.InvariantCulture, out float z))
            {
                return null;
            }

            return new Spot { Name = fields[0], Planet = fields[1], X = x, Y = y, Z = z };
        }
    }
}
