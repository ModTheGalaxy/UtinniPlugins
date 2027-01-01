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
using System.Text;
using UtinniCoreDotNet.Utility;

namespace TJT.SWG
{
    // Full volume distance of sound objects, read from the client's sound files:
    // object template -> clientdata .cdf (ASND chunk) -> .snd (SD2D 0003 chunk, last float)
    public static class SoundRanges
    {
        // Game thread only
        private static readonly Dictionary<string, float> cache = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);

        // Game thread only. 0 when the sound has no range or it couldn't be read
        public static float Get(string objectTemplate)
        {
            if (string.IsNullOrEmpty(objectTemplate))
            {
                return 0.0f;
            }

            if (cache.TryGetValue(objectTemplate, out float range))
            {
                return range;
            }

            range = Read(objectTemplate);
            cache[objectTemplate] = range;
            return range;
        }

        // Game thread only. Sound files can be edited while the client runs
        public static void Clear()
        {
            cache.Clear();
        }

        private static float Read(string objectTemplate)
        {
            string soundFile = null;
            string clientDataFile = FindClientDataFile(objectTemplate);
            if (clientDataFile != null)
            {
                byte[] clientData = TjtPreview.ReadFile(clientDataFile);
                if (clientData != null)
                {
                    var chunk = FindChunk(clientData, 0, clientData.Length, "ASND", null);
                    if (chunk != null)
                    {
                        soundFile = FindString(clientData, chunk.Item1, chunk.Item2, "sound/", ".snd");
                    }
                }
            }

            if (soundFile == null)
            {
                Log.Info("Nearby Objects: no sound file found for " + objectTemplate);
                return 0.0f;
            }

            byte[] sound = TjtPreview.ReadFile(soundFile);
            var settings = sound != null ? FindChunk(sound, 0, sound.Length, "0003", "SD2D") : null;
            if (settings == null || settings.Item2 < 4)
            {
                Log.Info("Nearby Objects: unknown sound file format in " + soundFile);
                return 0.0f;
            }

            float range = BitConverter.ToSingle(sound, settings.Item1 + settings.Item2 - 4);
            return !float.IsNaN(range) && range > 0.0f && range < 16000.0f ? range : 0.0f;
        }

        // The template's clientDataFile, or the usual name for it when it's set in a base template
        private static string FindClientDataFile(string objectTemplate)
        {
            byte[] template = TjtPreview.ReadFile(objectTemplate);
            string found = template != null ? FindString(template, 0, template.Length, "clientdata/", ".cdf") : null;
            if (found != null)
            {
                return found;
            }

            int slash = objectTemplate.LastIndexOf('/');
            string name = objectTemplate.Substring(slash + 1);
            if (!name.StartsWith("shared_") || !name.EndsWith(".iff"))
            {
                return null;
            }

            return "clientdata/soundobject/client_" + name.Substring(0, name.Length - 4) + ".cdf";
        }

        // First null terminated string that starts with prefix and ends with suffix
        private static string FindString(byte[] data, int start, int length, string prefix, string suffix)
        {
            byte[] prefixBytes = Encoding.ASCII.GetBytes(prefix);
            int end = start + length;
            for (int i = start; i + prefixBytes.Length <= end; i++)
            {
                int matched = 0;
                while (matched < prefixBytes.Length && char.ToLowerInvariant((char)data[i + matched]) == prefixBytes[matched])
                {
                    matched++;
                }

                if (matched < prefixBytes.Length)
                {
                    continue;
                }

                int stringEnd = i;
                while (stringEnd < end && data[stringEnd] != 0)
                {
                    stringEnd++;
                }

                string value = Encoding.ASCII.GetString(data, i, stringEnd - i);
                if (value.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                {
                    return value;
                }
            }

            return null;
        }

        // Data offset and length of the first chunk with the tag, optionally only inside a FORM of the given type.
        // IFF tags and lengths are big endian
        private static Tuple<int, int> FindChunk(byte[] data, int start, int length, string tag, string insideForm, bool isInsideForm = false)
        {
            int position = start;
            int end = start + length;
            while (position + 8 <= end)
            {
                string chunkTag = Encoding.ASCII.GetString(data, position, 4);
                int chunkLength = (data[position + 4] << 24) | (data[position + 5] << 16) | (data[position + 6] << 8) | data[position + 7];
                int dataStart = position + 8;
                if (chunkLength < 0 || dataStart + chunkLength > end)
                {
                    return null;
                }

                if (chunkTag == "FORM" && chunkLength >= 4)
                {
                    string formType = Encoding.ASCII.GetString(data, dataStart, 4);
                    bool isWanted = isInsideForm || insideForm == null || formType == insideForm;
                    var found = FindChunk(data, dataStart + 4, chunkLength - 4, tag, insideForm, isWanted);
                    if (found != null)
                    {
                        return found;
                    }
                }
                else if (chunkTag == tag && (isInsideForm || insideForm == null))
                {
                    return Tuple.Create(dataStart, chunkLength);
                }

                position = dataStart + chunkLength;
            }

            return null;
        }
    }
}
