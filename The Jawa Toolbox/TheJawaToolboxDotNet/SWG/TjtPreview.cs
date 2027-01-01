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
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace TJT.SWG
{
    // Bindings for TjtPreview.dll, which renders a single object into its own window
    public static class TjtPreview
    {
        public enum InstallResult
        {
            Ok = 0,
            MissingCoreExports = 1,
            UnsupportedClient = 2,
            MissingDll = 3 // Never returned by the dll itself
        }

        public enum Status
        {
            Idle = 0,
            Rendering = 1,
            NoAppearance = 2,
            Faulted = 3
        }

        private const string DllName = "TjtPreview.dll";

        private static readonly bool isLoaded; // Everything still works without the dll, except what needs it

        static TjtPreview()
        {
            // Make sure the DllImports resolve to the copy next to this plugin
            string dir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
            if (dir != null)
            {
                isLoaded = LoadLibrary(Path.Combine(dir, DllName)) != IntPtr.Zero;
            }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Ansi)]
        private static extern IntPtr LoadLibrary(string fileName);

        [DllImport(DllName, EntryPoint = "tjtPreviewInstall", CallingConvention = CallingConvention.Cdecl)]
        private static extern InstallResult InstallNative();

        // Game thread only. Safe to call again
        public static InstallResult Install()
        {
            return isLoaded ? InstallNative() : InstallResult.MissingDll;
        }

        [DllImport(DllName, EntryPoint = "tjtPreviewGetStatus", CallingConvention = CallingConvention.Cdecl)]
        private static extern Status GetStatusNative();

        public static Status GetStatus()
        {
            return isLoaded ? GetStatusNative() : Status.Idle;
        }

        [DllImport(DllName, EntryPoint = "tjtPreviewSetWindow", CallingConvention = CallingConvention.Cdecl)]
        private static extern void SetWindowNative(IntPtr hwnd, int width, int height);

        public static void SetWindow(IntPtr hwnd, int width, int height)
        {
            if (isLoaded)
            {
                SetWindowNative(hwnd, width, height);
            }
        }

        // Game thread only. Clear it (IntPtr.Zero) before removing the object
        [DllImport(DllName, EntryPoint = "tjtPreviewSetObject", CallingConvention = CallingConvention.Cdecl)]
        private static extern void SetObjectNative(IntPtr obj);

        public static void SetObject(IntPtr obj)
        {
            if (isLoaded)
            {
                SetObjectNative(obj);
            }
        }

        // Radians. Stops the auto spin
        [DllImport(DllName, EntryPoint = "tjtPreviewRotate", CallingConvention = CallingConvention.Cdecl)]
        private static extern void RotateNative(float deltaYaw, float deltaPitch);

        public static void Rotate(float deltaYaw, float deltaPitch)
        {
            if (isLoaded)
            {
                RotateNative(deltaYaw, deltaPitch);
            }
        }

        // Above 1 moves the camera further away
        [DllImport(DllName, EntryPoint = "tjtPreviewZoom", CallingConvention = CallingConvention.Cdecl)]
        private static extern void ZoomNative(float factor);

        public static void Zoom(float factor)
        {
            if (isLoaded)
            {
                ZoomNative(factor);
            }
        }

        [DllImport(DllName, EntryPoint = "tjtPreviewFileExists", CallingConvention = CallingConvention.Cdecl)]
        private static extern int FileExistsNative([MarshalAs(UnmanagedType.LPStr)] string filename);

        // Game thread only. Unknown (unsupported client or no TjtPreview.dll) counts as found, the client decides as before
        public static bool FileExists(string filename)
        {
            try
            {
                return FileExistsNative(filename) != 0;
            }
            catch (Exception)
            {
                return true;
            }
        }

        // Fitted view with auto spin
        [DllImport(DllName, EntryPoint = "tjtPreviewResetView", CallingConvention = CallingConvention.Cdecl)]
        private static extern void ResetViewNative();

        public static void ResetView()
        {
            if (isLoaded)
            {
                ResetViewNative();
            }
        }

        public enum SelectResult
        {
            Unsupported = -1,
            Failed = 0,
            Ok = 1
        }

        [DllImport(DllName, EntryPoint = "tjtPreviewSelectObject", CallingConvention = CallingConvention.Cdecl)]
        private static extern int SelectObjectNative(IntPtr obj);

        // Game thread only. Targets the object like clicking it does, null clears the target
        public static SelectResult SelectObject(UtinniCore.Utinni.Object obj)
        {
            try
            {
                return (SelectResult)SelectObjectNative(obj != null ? obj.__Instance : IntPtr.Zero);
            }
            catch (Exception)
            {
                return SelectResult.Unsupported;
            }
        }

        public enum MarkerType
        {
            Sound = 0,
            Particle = 1,
            Flora = 2,
            Object = 3
        }

        // Must match MarkerData in tjt_preview.cpp
        [StructLayout(LayoutKind.Sequential, Pack = 4)]
        public struct MarkerData
        {
            public long NetworkId;
            public float X, Y, Z; // Snapshot position, used while the object isn't loaded
            public MarkerType Type;
            public float Range; // Sounds: full volume distance in meters, 0 for none
            public int Reserved; // Padding, matches the native struct
        }

        [Flags]
        public enum MarkerOptions
        {
            None = 0,
            DrawMarkers = 1,
            ClickToSelect = 2, // Clicking a hidden object in the world targets it
            SoundRanges = 4
        }

        [DllImport(DllName, EntryPoint = "tjtPreviewSetMarkerOptions", CallingConvention = CallingConvention.Cdecl)]
        private static extern void SetMarkerOptionsNative(int options);

        // Game thread only
        public static void SetMarkerOptions(MarkerOptions options)
        {
            try
            {
                SetMarkerOptionsNative((int)options);
            }
            catch (Exception)
            {
            }
        }

        [Flags]
        public enum ShapeOptions
        {
            None = 0,
            Extent = 1,
            Collision = 2
        }

        [DllImport(DllName, EntryPoint = "tjtPreviewSetShapeOptions", CallingConvention = CallingConvention.Cdecl)]
        private static extern int SetShapeOptionsNative(int options);

        // Game thread only. Outlines the selected object's shapes, false when that isn't possible on this client
        public static bool SetShapeOptions(ShapeOptions options)
        {
            try
            {
                return Install() == InstallResult.Ok && SetShapeOptionsNative((int)options) != 0;
            }
            catch (Exception)
            {
                return false;
            }
        }

        [DllImport(DllName, EntryPoint = "tjtPreviewReadFile", CallingConvention = CallingConvention.Cdecl)]
        private static extern int ReadFileNative([MarshalAs(UnmanagedType.LPStr)] string filename, byte[] buffer, int capacity);

        // Game thread only. A file from the game's trees, null when it's missing or the client isn't supported
        public static byte[] ReadFile(string filename)
        {
            try
            {
                var buffer = new byte[16 * 1024];
                int length = ReadFileNative(filename, buffer, buffer.Length);
                if (length > buffer.Length)
                {
                    buffer = new byte[length];
                    length = ReadFileNative(filename, buffer, buffer.Length);
                }

                if (length < 0 || length > buffer.Length)
                {
                    return null;
                }

                Array.Resize(ref buffer, length);
                return buffer;
            }
            catch (Exception)
            {
                return null;
            }
        }

        [DllImport(DllName, EntryPoint = "tjtPreviewSetMarkers", CallingConvention = CallingConvention.Cdecl)]
        private static extern void SetMarkersNative(MarkerData[] markers, int count);

        [DllImport(DllName, EntryPoint = "tjtPreviewGetHoveredMarker", CallingConvention = CallingConvention.Cdecl)]
        private static extern long GetHoveredMarkerNative();

        [DllImport(DllName, EntryPoint = "tjtPreviewTakeClickedMarker", CallingConvention = CallingConvention.Cdecl)]
        private static extern long TakeClickedMarkerNative();

        // Game thread only. Replaces the on-screen markers, null or empty hides them
        public static bool SetMarkers(MarkerData[] markers)
        {
            try
            {
                if (markers != null && markers.Length > 0 && Install() != InstallResult.Ok)
                {
                    return false;
                }

                SetMarkersNative(markers, markers != null ? markers.Length : 0);
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private const int MaxCustomizationOptions = 128; // The game's files have at most 46 on one object
        private const int MaxPaletteColors = 256;

        // The game keeps how a vehicle drives in the same place, but it isn't part of how it looks
        private static readonly HashSet<string> vehicleHandlingNames = new HashSet<string>
        {
            "/private/index_speed_max",
            "/private/index_turn_rate_min",
            "/private/index_turn_rate_max",
            "/private/index_accel_min",
            "/private/index_accel_max",
            "/private/index_decel",
            "/private/index_slope_mod",
            "/private/index_damp_roll",
            "/private/index_damp_pitch",
            "/private/index_damp_height",
            "/private/index_glide",
            "/private/index_banking",
            "/private/index_hover_height",
            "/private/index_auto_level"
        };

        // Must match CustomizationOption in tjt_preview.cpp
        [StructLayout(LayoutKind.Sequential, Pack = 4, CharSet = CharSet.Ansi)]
        private struct CustomizationData
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 96)]
            public string Name;
            public int IsColor;
            public int Value;
            public int Minimum;
            public int Maximum;
        }

        [DllImport(DllName, EntryPoint = "tjtPreviewGetCustomization", CallingConvention = CallingConvention.Cdecl)]
        private static extern int GetCustomizationNative(IntPtr obj, [In, Out] CustomizationData[] options, int capacity);

        [DllImport(DllName, EntryPoint = "tjtPreviewGetCustomizationColors", CallingConvention = CallingConvention.Cdecl)]
        private static extern int GetCustomizationColorsNative(IntPtr obj, [MarshalAs(UnmanagedType.LPStr)] string name, int[] colors, int capacity);

        [DllImport(DllName, EntryPoint = "tjtPreviewSetCustomization", CallingConvention = CallingConvention.Cdecl)]
        private static extern int SetCustomizationNative(IntPtr obj, [MarshalAs(UnmanagedType.LPStr)] string name, int value);

        [DllImport(DllName, EntryPoint = "tjtPreviewAddCustomization", CallingConvention = CallingConvention.Cdecl)]
        private static extern int AddCustomizationNative(IntPtr obj, IntPtr objectTemplate);

        // Game thread only. The colors, shapes and textures an object can be changed to, null when they can't be read on this client
        public static List<CustomizationOption> GetCustomization(IntPtr obj)
        {
            try
            {
                var data = new CustomizationData[MaxCustomizationOptions];
                int count = GetCustomizationNative(obj, data, data.Length);
                if (count < 0)
                {
                    return null;
                }

                var options = new List<CustomizationOption>();
                var colors = new int[MaxPaletteColors];
                for (int i = 0; i < count; i++)
                {
                    if (vehicleHandlingNames.Contains(data[i].Name))
                    {
                        continue;
                    }

                    int[] palette = null;
                    if (data[i].IsColor != 0)
                    {
                        palette = new int[GetCustomizationColorsNative(obj, data[i].Name, colors, colors.Length)];
                        Array.Copy(colors, palette, palette.Length);
                    }
                    options.Add(new CustomizationOption(data[i].Name, data[i].Value, data[i].Minimum, data[i].Maximum, palette));
                }
                // Colors first, and color_2 before color_10
                return options.OrderBy(o => o.Colors == null)
                    .ThenBy(o => Regex.Replace(o.Name, "[0-9]+", number => number.Value.PadLeft(4, '0')), StringComparer.Ordinal).ToList();
            }
            catch (Exception)
            {
                return null;
            }
        }

        // Game thread only. Only changes the object in this client
        public static bool SetCustomization(IntPtr obj, string name, int value)
        {
            try
            {
                return SetCustomizationNative(obj, name, value) != 0;
            }
            catch (Exception)
            {
                return false;
            }
        }

        // Game thread only. Gives a new plain object its template's options, call it once before setting the appearance
        public static void AddCustomization(IntPtr obj, IntPtr objectTemplate)
        {
            try
            {
                AddCustomizationNative(obj, objectTemplate);
            }
            catch (Exception)
            {
            }
        }

        // Any thread. Network id of the marker under the cursor, 0 for none
        public static long GetHoveredMarker()
        {
            try
            {
                return GetHoveredMarkerNative();
            }
            catch (Exception)
            {
                return 0;
            }
        }

        // Any thread. Network id of the marker clicked since the last call, 0 for none
        public static long TakeClickedMarker()
        {
            try
            {
                return TakeClickedMarkerNative();
            }
            catch (Exception)
            {
                return 0;
            }
        }
    }
}
