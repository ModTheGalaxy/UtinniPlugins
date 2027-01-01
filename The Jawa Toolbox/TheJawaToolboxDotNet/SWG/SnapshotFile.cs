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
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using UtinniCore.Utinni;
using UtinniCoreDotNet.Utility;

namespace TJT.SWG
{
    // Loads and saves the snapshot file, and keeps track of which one is being edited. Game thread only, except
    // CurrentName, Exists and CleanName
    public static class SnapshotFile
    {
        // The client's own name of the loaded snapshot. It's loaded again on entering a scene only if the name is different
        private const int loadedNamePtr = 0x01913E88;

        // The jump that skips loading it again. Utinni removes it to load any snapshot, and leaves it like that
        private const int skipLoadAddress = 0x0059C3F3;
        private static readonly byte[] skipLoadBytes = { 0x0F, 0x84, 0x55, 0x0B, 0x00, 0x00 };

        private const uint pageExecuteReadWrite = 0x40;

        [DllImport("kernel32.dll")]
        private static extern bool VirtualProtect(IntPtr address, UIntPtr size, uint newProtect, out uint oldProtect);

        // The one that Save writes to
        public static string CurrentName { get; private set; } = "";

        private static string clientName;
        private static bool isUnloaded;

        // Relative, like in the client's own save function
        private static string GetPath(string name)
        {
            return "snapshot/" + name + ".ws";
        }

        public static bool Exists(string name)
        {
            return File.Exists(GetPath(name));
        }

        // The name without extension, null if a file can't be named that
        public static string CleanName(string name)
        {
            name = (name ?? "").Trim();
            while (name.EndsWith(".ws", StringComparison.OrdinalIgnoreCase))
            {
                name = name.Substring(0, name.Length - 3).Trim();
            }

            // The client only handles plain characters, and | ; and # can't be stored in the settings
            bool isValid = name.Length > 0 && name.Length <= 64 && !name.EndsWith(".")
                && name.All(c => c >= ' ' && c < 127 && "\\/:*?\"<>|;#%".IndexOf(c) == -1);
            return isValid ? name : null;
        }

        // Call after entering a scene, the client loads the snapshot of another planet by itself
        public static void Update()
        {
            IntPtr namePtr = Marshal.ReadIntPtr((IntPtr)loadedNamePtr);
            string name = namePtr != IntPtr.Zero ? Marshal.PtrToStringAnsi(namePtr) : "";
            if (name != clientName)
            {
                clientName = name;
                CurrentName = name;
                isUnloaded = false;
            }
        }

        public static void Load(string name)
        {
            // Loading frees the old nodes but leaves their objects in the world
            WorldSnapshot.Unload();
            WorldSnapshot.Load(name);
            RestoreSkipLoad();

            Update();
            CurrentName = name;
            isUnloaded = false;
        }

        public static void Unload()
        {
            Update();
            WorldSnapshot.Unload();
            isUnloaded = true;
        }

        // Unlike Utinni's, which always loads the planet's own snapshot
        public static void Reload()
        {
            Update();
            Load(CurrentName.Length > 0 ? CurrentName : GroundScene.Get().Name);
        }

        // Null name for the current one. Returns true if it was saved, the message is for the user
        public static bool Save(string name, out string message)
        {
            Update();
            if (WorldSnapshotReaderWriter.Get().NodeCount == 0)
            {
                message = "Not saved, the snapshot is empty";
                return false;
            }

            if (name == null)
            {
                if (isUnloaded)
                {
                    message = "Not saved, use Save As after Unload";
                    return false;
                }

                name = CurrentName.Length > 0 ? CurrentName : GroundScene.Get().Name;
            }

            try
            {
                string path = GetPath(name);
                if (File.Exists(path))
                {
                    File.Copy(path, path + ".bak", true);
                }
            }
            catch (Exception e)
            {
                Log.Error("Snapshot backup: " + e);
                message = "Not saved, the backup failed";
                return false;
            }

            // The client doesn't say if it worked, so check that the file was written. File times aren't exact everywhere
            DateTime start = DateTime.UtcNow.AddSeconds(-3);
            WorldSnapshotReaderWriter.Get().SaveFile(name);
            if (!Exists(name) || File.GetLastWriteTimeUtc(GetPath(name)) < start)
            {
                message = "The snapshot couldn't be saved";
                return false;
            }

            CurrentName = name;
            isUnloaded = false;
            message = "Saved " + name + ".ws";
            return true;
        }

        // Without this, traveling would load the file again and lose everything that isn't saved
        private static void RestoreSkipLoad()
        {
            var address = (IntPtr)skipLoadAddress;
            var current = new byte[skipLoadBytes.Length];
            Marshal.Copy(address, current, 0, current.Length);

            var size = (UIntPtr)(uint)skipLoadBytes.Length;
            if (current.All(b => b == 0x90) && VirtualProtect(address, size, pageExecuteReadWrite, out uint oldProtect))
            {
                Marshal.Copy(skipLoadBytes, 0, address, skipLoadBytes.Length);
                VirtualProtect(address, size, oldProtect, out _);
            }
        }
    }
}
