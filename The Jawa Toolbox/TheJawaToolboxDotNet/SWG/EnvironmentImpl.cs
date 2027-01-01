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
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using UtinniCore.Delegates;
using UtinniCore.Utinni;
using UtinniCoreDotNet.Callbacks;
using UtinniCoreDotNet.Utility;

namespace TJT.SWG
{
    public class WeatherInfo
    {
        public int Index;
        public string EffectName; // What falls or blows around the camera, null when there's nothing

        public override string ToString()
        {
            return Index + " " + GetDescription();
        }

        // The game has no names for its weathers
        private string GetDescription()
        {
            if (EffectName == null)
            {
                return Index == 0 ? "Clear" : "Overcast";
            }

            switch (EffectName)
            {
                case "pt_rain_sheet_verylight": return "Light rain";
                case "pt_rain_sheet_light": return "Rain";
                case "pt_rain_sheet_heavy": return "Heavy rain";
                case "pt_dust_storm_light": return "Light dust";
                case "pt_dust_storm": return "Dust storm";
                case "pt_dust_storm_heavy":
                case "pt_dust_storm_heavy_a1": return "Heavy dust";
                case "pt_falling_leaf": return "Falling leaves";
            }
            return EffectName.StartsWith("pt_fog") ? "Fog" : EffectName;
        }
    }

    // The weathers of the area the camera is in, empty when it has none of its own
    public class AreaWeather
    {
        public string AreaName;
        public int SelectedIndex;
        public List<WeatherInfo> Weathers = new List<WeatherInfo>();
    }

    // Fog, light and sky colors, wind, weather, the clock and parts of the sky. Applied before every draw while in use, so it survives scene changes and
    // terrain reloads. Everything is put back when its control is turned off
    public class EnvironmentImpl
    {
        private const int terrainPtr = 0x01947194;
        private const int groundTerrainVtable = 0x015E66B4;
        private const int worldCellPtr = 0x01946874;

        private const int weatherIndexPtr = 0x01924B6C;
        private const int getAppearanceFilenameAddress = 0x00B243E0;

        private const int gradientSkyVtable = 0x015E6C64;
        private const int hasTextureFactorAddress = 0x0076B170;
        private const int setTextureFactorAddress = 0x0076AB70;
        private const int mainTag = 0x4D41494E; // "MAIN"

        private const int windDirectionPtr = 0x01924B0C; // Three floats, where it blows to
        private const int windSpeedPtr = 0x01924B18;
        private const int notifyWindChangedAddress = 0x00844B10;

        private const int panelUpdateInterval = 250;

        // Called on the game thread with the density and color in use
        private readonly Action<float, Color> onFogChanged;

        // Called on the game thread when Top Down starts or stops keeping the fog off
        private readonly Action<bool> onTopDownChanged;

        // Called on the game thread with the sun, ambient and sky colors in use
        private readonly Action<Color, Color, Color> onColorsChanged;

        // Called on the game thread with the speed and heading of the wind in use
        private readonly Action<float, int> onWindChanged;

        // Called on the game thread when the area or its weather changes, null outside of a ground scene
        private readonly Action<AreaWeather> onWeatherChanged;

        [UnmanagedFunctionPointer(CallingConvention.ThisCall)]
        private delegate IntPtr GetAppearanceFilename(IntPtr obj);

        [UnmanagedFunctionPointer(CallingConvention.ThisCall)]
        private delegate IntPtr GetStaticShader(IntPtr shader);

        [UnmanagedFunctionPointer(CallingConvention.ThisCall)]
        [return: MarshalAs(UnmanagedType.I1)]
        private delegate bool HasTextureFactor(IntPtr staticShader, int tag);

        [UnmanagedFunctionPointer(CallingConvention.ThisCall)]
        private delegate void SetTextureFactor(IntPtr staticShader, int tag, int color);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void NotifyWindChanged();

        // The client keeps calling this one, so it can't be collected
        private readonly Action_IntPtr_C preDrawCallback;

        // Game thread only from here
        private bool isFogHidden;
        private bool isTopDown;
        private float? fogDensity;
        private Color? fogColor;
        private Color? sunColor;
        private Color? ambientColor;
        private Color? skyColor;
        private float? windSpeed;
        private int? windHeading;
        private int[] normalWindDirection; // Null while the heading isn't changed
        private bool isTimeFrozen;
        private bool hasFailed;

        private IntPtr frozenEnvironment;
        private int lastFogUpdate;
        private float shownDensity = -1;
        private int shownColor;
        private int lastColorsUpdate;
        private int[] shownColors = new int[3];
        private int lastWindUpdate;
        private float shownWindSpeed = -1;
        private int shownWindHeading = -1;
        private IntPtr shownWeatherBlock;
        private int shownWeatherIndex = -1;

        // The client copies the ground scene's fog to the world every frame unless this is 0
        private readonly ClientFlag copyFog = new ClientFlag(0x01898458, 0);
        private readonly ClientFlag hideSkyBox = new ClientFlag(0x01924AFC, 1);
        private readonly ClientFlag hideStars = new ClientFlag(0x01924BD5, 1);
        private readonly ClientFlag hideClouds = new ClientFlag(0x01924B24, 1);

        // For what the client has no switch for: two of its three kinds of sky, the sun and the moons. Their entry in the
        // class's function table points to a function that does nothing instead
        private const int emptyFunction = 0x0084ACA0;
        private readonly ClientPatch hideGradientSky = new ClientPatch(0x015E6CC0, 0x00853B10, emptyFunction);
        private readonly ClientPatch hideSixSidedSky = new ClientPatch(0x015E7970, 0x00868F50, emptyFunction);
        private readonly ClientPatch hideSunAndMoons = new ClientPatch(0x015E7140, 0x0085D510, emptyFunction);

        // Makes the function that sets the weather return right away. Only the server's weather messages use it
        private readonly ClientPatch ignoreServerWeather = new ClientPatch(0x00845C90, unchecked((int)0x8BEC8B55), unchecked((int)0x8BEC8BC3));

        // The same for the wind. The client sets the speed every frame, and the direction with the server's weather messages
        private readonly ClientPatch keepWindSpeed = new ClientPatch(0x00844A80, unchecked((int)0x8BEC8B55), unchecked((int)0x8BEC8BC3));
        private readonly ClientPatch keepWindDirection = new ClientPatch(0x00844AA0, unchecked((int)0x8BEC8B55), unchecked((int)0x8BEC8BC3));

        public EnvironmentImpl(Action<float, Color> onFogChanged, Action<bool> onTopDownChanged, Action<Color, Color, Color> onColorsChanged,
            Action<float, int> onWindChanged, Action<AreaWeather> onWeatherChanged)
        {
            this.onFogChanged = onFogChanged;
            this.onTopDownChanged = onTopDownChanged;
            this.onColorsChanged = onColorsChanged;
            this.onWindChanged = onWindChanged;
            this.onWeatherChanged = onWeatherChanged;
            preDrawCallback = OnPreDraw;
            GroundScene.AddPreDrawLoopCallback(preDrawCallback);
        }

        public void SetFogVisible(bool value)
        {
            GroundSceneCallbacks.AddUpdateLoopCall(() => isFogHidden = !value);
        }

        public void SetFogDensity(float value)
        {
            GroundSceneCallbacks.AddUpdateLoopCall(() => fogDensity = value);
        }

        public void SetFogColor(Color value)
        {
            GroundSceneCallbacks.AddUpdateLoopCall(() => fogColor = value);
        }

        // Back to the density and color of the planet, weather and time of day
        public void ResetFog()
        {
            GroundSceneCallbacks.AddUpdateLoopCall(() =>
            {
                fogDensity = null;
                fogColor = null;
            });
        }

        // The moon uses the same light at night
        public void SetSunColor(Color value)
        {
            GroundSceneCallbacks.AddUpdateLoopCall(() => sunColor = value);
        }

        public void SetAmbientColor(Color value)
        {
            GroundSceneCallbacks.AddUpdateLoopCall(() => ambientColor = value);
        }

        // Tints the sky, white is the normal sky
        public void SetSkyColor(Color value)
        {
            GroundSceneCallbacks.AddUpdateLoopCall(() => skyColor = value);
        }

        public void ResetColors()
        {
            GroundSceneCallbacks.AddUpdateLoopCall(() =>
            {
                sunColor = null;
                ambientColor = null;
                skyColor = null;
            });
        }

        public void SetWindSpeed(float value)
        {
            GroundSceneCallbacks.AddUpdateLoopCall(() => windSpeed = value);
        }

        // Where it blows to in degrees, 0 is north and 90 is east
        public void SetWindHeading(int value)
        {
            GroundSceneCallbacks.AddUpdateLoopCall(() => windHeading = value);
        }

        public void ResetWind()
        {
            GroundSceneCallbacks.AddUpdateLoopCall(() =>
            {
                windSpeed = null;
                windHeading = null;
            });
        }

        public void SetWeather(int index)
        {
            GroundSceneCallbacks.AddUpdateLoopCall(() => Marshal.WriteInt32((IntPtr)weatherIndexPtr, index));
        }

        public void SetWeatherKept(bool value)
        {
            GroundSceneCallbacks.AddUpdateLoopCall(() => ignoreServerWeather.Set(value));
        }

        public void SetTimeFrozen(bool value)
        {
            GroundSceneCallbacks.AddUpdateLoopCall(() => isTimeFrozen = value);
        }

        public void SetSkyBoxHidden(bool value)
        {
            GroundSceneCallbacks.AddUpdateLoopCall(() =>
            {
                hideSkyBox.Set(value);
                hideGradientSky.Set(value);
                hideSixSidedSky.Set(value);
            });
        }

        public void SetSunAndMoonsHidden(bool value)
        {
            GroundSceneCallbacks.AddUpdateLoopCall(() => hideSunAndMoons.Set(value));
        }

        public void SetStarsHidden(bool value)
        {
            GroundSceneCallbacks.AddUpdateLoopCall(() => hideStars.Set(value));
        }

        public void SetCloudsHidden(bool value)
        {
            GroundSceneCallbacks.AddUpdateLoopCall(() => hideClouds.Set(value));
        }

        private void OnPreDraw(IntPtr groundScene)
        {
            if (hasFailed)
            {
                return;
            }

            // An exception can't be allowed to reach the client
            try
            {
                var environment = GetGroundEnvironment();
                UpdateFog(environment);
                UpdateColors(environment);
                UpdateWind(environment);
                UpdateFrozenTime(environment);
                UpdateWeather(environment);
            }
            catch (Exception e)
            {
                hasFailed = true;
                copyFog.Set(false);
                keepWindSpeed.Set(false);
                keepWindDirection.Set(false);
                Log.Error("Environment: " + e.Message);
            }
        }

        // Null in space, and while a scene is still loading
        internal static IntPtr GetGroundEnvironment()
        {
            IntPtr terrain = Marshal.ReadIntPtr((IntPtr)terrainPtr);
            IntPtr appearance = terrain != IntPtr.Zero ? Marshal.ReadIntPtr(terrain, 0x28) : IntPtr.Zero;
            if (appearance == IntPtr.Zero || Marshal.ReadInt32(appearance) != groundTerrainVtable)
            {
                return IntPtr.Zero;
            }

            return Marshal.ReadIntPtr(appearance, 0x1D0);
        }

        private void UpdateFog(IntPtr environment)
        {
            if (isTopDown != OrthoCamera.IsTopDownActive)
            {
                isTopDown = !isTopDown;
                onTopDownChanged(isTopDown);
            }

            IntPtr worldCell = Marshal.ReadIntPtr((IntPtr)worldCellPtr);
            if (environment == IntPtr.Zero || worldCell == IntPtr.Zero)
            {
                copyFog.Set(false);
                return;
            }

            float density = fogDensity ?? ReadFloat(environment, 0x6C);
            int color = (fogColor ?? ReadColor(environment, 0x5C)).ToArgb();

            bool isCustom = fogDensity.HasValue || fogColor.HasValue;
            // Top Down is so high up that the fog would cover the ground
            bool isHidden = isFogHidden || isTopDown;
            copyFog.Set(isHidden || isCustom);
            if (isHidden || isCustom)
            {
                bool isOn = !isHidden && (fogDensity.HasValue ? density > 0 : Marshal.ReadByte(environment, 0x58) != 0);
                Marshal.WriteByte(worldCell, 0x44, (byte)(isOn ? 1 : 0));
                Marshal.WriteInt32(worldCell, 0x48, color);
                WriteFloat(worldCell, 0x4C, density);
            }

            // The normal fog changes all day long, the panel doesn't need every step
            int now = Environment.TickCount;
            if ((density != shownDensity || color != shownColor) && now - lastFogUpdate >= panelUpdateInterval)
            {
                lastFogUpdate = now;
                shownDensity = density;
                shownColor = color;
                onFogChanged(density, Color.FromArgb(color));
            }
        }

        // The client sets all of these again every frame, so they go back to normal by themselves
        private void UpdateColors(IntPtr environment)
        {
            if (environment == IntPtr.Zero)
            {
                return;
            }

            IntPtr ambient = Marshal.ReadIntPtr(environment, 0x3C);
            IntPtr sun = Marshal.ReadIntPtr(environment, 0x40);
            if (ambient == IntPtr.Zero || sun == IntPtr.Zero)
            {
                return;
            }

            if (sunColor.HasValue)
            {
                SetLightColor(sun, 0xA4, sunColor.Value);
                SetLightColor(sun, 0xD0, sunColor.Value); // Its shine on surfaces
            }
            if (ambientColor.HasValue)
            {
                SetLightColor(ambient, 0xA4, ambientColor.Value);
            }
            if (skyColor.HasValue)
            {
                // The previous sky fades out while the current one fades in
                float blend = GetSkyBlend(environment);
                TintSky(Marshal.ReadIntPtr(environment, 0x20), skyColor.Value, 1 - blend);
                TintSky(Marshal.ReadIntPtr(environment, 0x24), skyColor.Value, blend);
            }

            var colors = new[] { ReadColor(sun, 0xA4), ReadColor(ambient, 0xA4), skyColor ?? Color.White };
            int now = Environment.TickCount;
            if (now - lastColorsUpdate >= panelUpdateInterval &&
                (colors[0].ToArgb() != shownColors[0] || colors[1].ToArgb() != shownColors[1] || colors[2].ToArgb() != shownColors[2]))
            {
                lastColorsUpdate = now;
                shownColors = new[] { colors[0].ToArgb(), colors[1].ToArgb(), colors[2].ToArgb() };
                onColorsChanged(colors[0], colors[1], colors[2]);
            }
        }

        // A light has its color (4 floats), brightness, strength, then color times strength and the brightness of that.
        // The strength stays the game's, so nights still get dark
        private static void SetLightColor(IntPtr light, int offset, Color color)
        {
            float strength = ReadFloat(light, offset + 0x14);
            WriteLightColor(light, offset, color, 1);
            WriteLightColor(light, offset + 0x18, color, strength);
        }

        private static void WriteLightColor(IntPtr light, int offset, Color color, float strength)
        {
            float red = color.R / 255f * strength;
            float green = color.G / 255f * strength;
            float blue = color.B / 255f * strength;
            WriteFloat(light, offset + 0x4, red);
            WriteFloat(light, offset + 0x8, green);
            WriteFloat(light, offset + 0xC, blue);

            // The renderer picks the brightest lights with this
            WriteFloat(light, offset + 0x10, Math.Abs(red) * 0.3f + Math.Abs(green) * 0.59f + Math.Abs(blue) * 0.11f);
        }

        // How far the current sky has faded in
        private static float GetSkyBlend(IntPtr environment)
        {
            if (Marshal.ReadByte(environment, 0x1C) == 0)
            {
                return 1;
            }

            float duration = ReadFloat(environment, 0x14);
            return duration > 0 ? Math.Max(0f, Math.Min(1f, ReadFloat(environment, 0x18) / duration)) : 0;
        }

        // The same thing the client does to fade a sky, but with a color. Only gradient skies can be tinted
        private static void TintSky(IntPtr sky, Color color, float alpha)
        {
            IntPtr appearance = sky != IntPtr.Zero ? Marshal.ReadIntPtr(sky, 0x28) : IntPtr.Zero;
            if (appearance == IntPtr.Zero || Marshal.ReadInt32(appearance) != gradientSkyVtable)
            {
                return;
            }

            IntPtr primitive = Marshal.ReadIntPtr(appearance, 0x54);
            IntPtr shader = primitive != IntPtr.Zero ? Marshal.ReadIntPtr(primitive, 0x4) : IntPtr.Zero;
            if (shader == IntPtr.Zero)
            {
                return;
            }

            IntPtr getStaticShader = Marshal.ReadIntPtr(Marshal.ReadIntPtr(shader), 0x1C);
            IntPtr staticShader = Marshal.GetDelegateForFunctionPointer<GetStaticShader>(getStaticShader)(shader);
            if (staticShader != IntPtr.Zero &&
                Marshal.GetDelegateForFunctionPointer<HasTextureFactor>((IntPtr)hasTextureFactorAddress)(staticShader, mainTag))
            {
                Marshal.GetDelegateForFunctionPointer<SetTextureFactor>((IntPtr)setTextureFactorAddress)(staticShader, mainTag,
                    Color.FromArgb((int)(alpha * 255), color).ToArgb());
            }
        }

        private void UpdateWind(IntPtr environment)
        {
            if (environment == IntPtr.Zero)
            {
                return;
            }

            // The client sets the normal speed again by itself, but not the direction
            keepWindSpeed.Set(windSpeed.HasValue);
            keepWindDirection.Set(windHeading.HasValue);

            var direction = (IntPtr)windDirectionPtr;
            bool hasChanged = false;
            if (windHeading.HasValue)
            {
                if (normalWindDirection == null)
                {
                    normalWindDirection = new int[3];
                    Marshal.Copy(direction, normalWindDirection, 0, 3);
                }

                double angle = windHeading.Value * Math.PI / 180;
                float x = (float)Math.Sin(angle);
                float z = (float)Math.Cos(angle);
                if (ReadFloat(direction, 0) != x || ReadFloat(direction, 8) != z)
                {
                    WriteFloat(direction, 0, x);
                    WriteFloat(direction, 4, 0);
                    WriteFloat(direction, 8, z);
                    hasChanged = true;
                }
            }
            else if (normalWindDirection != null)
            {
                Marshal.Copy(normalWindDirection, 0, direction, 3);
                normalWindDirection = null;
                hasChanged = true;
            }

            if (windSpeed.HasValue && ReadFloat((IntPtr)windSpeedPtr, 0) != windSpeed.Value)
            {
                WriteFloat((IntPtr)windSpeedPtr, 0, windSpeed.Value);
                hasChanged = true;
            }

            if (hasChanged)
            {
                Marshal.GetDelegateForFunctionPointer<NotifyWindChanged>((IntPtr)notifyWindChangedAddress)();
            }

            float speed = ReadFloat((IntPtr)windSpeedPtr, 0);
            int heading = ((int)Math.Round(Math.Atan2(ReadFloat(direction, 0), ReadFloat(direction, 8)) * 180 / Math.PI) + 360) % 360;
            int now = Environment.TickCount;
            if ((speed != shownWindSpeed || heading != shownWindHeading) && now - lastWindUpdate >= panelUpdateInterval)
            {
                lastWindUpdate = now;
                shownWindSpeed = speed;
                shownWindHeading = heading;
                onWindChanged(speed, heading);
            }
        }

        // The clock can still be set while it's frozen
        private void UpdateFrozenTime(IntPtr environment)
        {
            if (environment == IntPtr.Zero)
            {
                frozenEnvironment = IntPtr.Zero;
                return;
            }

            if (isTimeFrozen)
            {
                Marshal.WriteByte(environment, 0x70, 1);
                frozenEnvironment = environment;
            }
            else if (frozenEnvironment != IntPtr.Zero)
            {
                if (frozenEnvironment == environment)
                {
                    Marshal.WriteByte(environment, 0x70, 0);
                }
                frozenEnvironment = IntPtr.Zero;
            }
        }

        private void UpdateWeather(IntPtr environment)
        {
            IntPtr manager = environment != IntPtr.Zero ? Marshal.ReadIntPtr(environment, 0x8) : IntPtr.Zero;
            IntPtr block = environment != IntPtr.Zero ? Marshal.ReadIntPtr(environment, 0xC) : IntPtr.Zero;
            if (manager == IntPtr.Zero || block == IntPtr.Zero)
            {
                if (shownWeatherBlock != IntPtr.Zero)
                {
                    shownWeatherBlock = IntPtr.Zero;
                    onWeatherChanged(null);
                }
                return;
            }

            int index = Marshal.ReadInt32((IntPtr)weatherIndexPtr);
            if (block == shownWeatherBlock && index == shownWeatherIndex)
            {
                return;
            }
            shownWeatherBlock = block;
            shownWeatherIndex = index;

            var weather = new AreaWeather
            {
                AreaName = Marshal.PtrToStringAnsi(Marshal.ReadIntPtr(block)),
                SelectedIndex = index
            };

            // The client uses this one where an area has no weathers
            IntPtr defaultBlock = Marshal.ReadIntPtr(manager, 0x8);
            if (block != defaultBlock)
            {
                // A sorted tree of the whole planet's weathers, the first node only holds the root
                IntPtr tree = Marshal.ReadIntPtr(Marshal.ReadIntPtr(manager, 0x4));
                AddWeathers(Marshal.ReadIntPtr(tree, 0x4), Marshal.ReadInt32(block, 0x4), weather.Weathers);
            }
            onWeatherChanged(weather);
        }

        private static void AddWeathers(IntPtr node, int area, List<WeatherInfo> weathers)
        {
            if (node == IntPtr.Zero)
            {
                return;
            }

            AddWeathers(Marshal.ReadIntPtr(node, 0x8), area, weathers);

            // The area in the high half, the weather in the low half
            int key = Marshal.ReadInt32(node, 0x10);
            if (key >> 16 == area)
            {
                weathers.Add(new WeatherInfo { Index = key & 0xFFFF, EffectName = GetEffectName(Marshal.ReadIntPtr(node, 0x14)) });
            }

            AddWeathers(Marshal.ReadIntPtr(node, 0xC), area, weathers);
        }

        private static string GetEffectName(IntPtr block)
        {
            IntPtr effect = Marshal.ReadIntPtr(block, 0x413C);
            if (effect == IntPtr.Zero)
            {
                return null;
            }

            var getFilename = Marshal.GetDelegateForFunctionPointer<GetAppearanceFilename>((IntPtr)getAppearanceFilenameAddress);
            string name = Path.GetFileNameWithoutExtension(Marshal.PtrToStringAnsi(getFilename(effect)));
            return string.IsNullOrEmpty(name) ? null : name;
        }

        internal static float ReadFloat(IntPtr address, int offset)
        {
            return BitConverter.ToSingle(BitConverter.GetBytes(Marshal.ReadInt32(address, offset)), 0);
        }

        private static void WriteFloat(IntPtr address, int offset, float value)
        {
            Marshal.WriteInt32(address, offset, BitConverter.ToInt32(BitConverter.GetBytes(value), 0));
        }

        // Four floats: alpha, red, green, blue
        private static Color ReadColor(IntPtr address, int offset)
        {
            return Color.FromArgb(ReadChannel(address, offset), ReadChannel(address, offset + 4),
                ReadChannel(address, offset + 8), ReadChannel(address, offset + 12));
        }

        private static int ReadChannel(IntPtr address, int offset)
        {
            return (int)(Math.Max(0f, Math.Min(1f, ReadFloat(address, offset))) * 255);
        }

        // A byte in the client that gets its previous value back when it's turned off
        private class ClientFlag
        {
            private readonly IntPtr address;
            private readonly byte value;
            private byte previousValue;
            private bool isSet;

            public ClientFlag(int address, byte value)
            {
                this.address = (IntPtr)address;
                this.value = value;
            }

            public void Set(bool enable)
            {
                if (enable == isSet)
                {
                    return;
                }

                if (enable)
                {
                    previousValue = Marshal.ReadByte(address);
                }
                Marshal.WriteByte(address, enable ? value : previousValue);
                isSet = enable;
            }
        }

        // Four bytes of the client's code or function tables, swapped for others while it's on. Leaves them alone if
        // something else has changed them
        private class ClientPatch
        {
            private const uint pageExecuteReadWrite = 0x40;

            private readonly IntPtr address;
            private readonly int originalValue;
            private readonly int patchedValue;
            private bool isEnabled;
            private bool isApplied; // Only what was changed here is changed back

            public ClientPatch(int address, int originalValue, int patchedValue)
            {
                this.address = (IntPtr)address;
                this.originalValue = originalValue;
                this.patchedValue = patchedValue;
            }

            public void Set(bool enable)
            {
                if (enable == isEnabled)
                {
                    return;
                }
                isEnabled = enable;

                int currentValue = Marshal.ReadInt32(address);
                int newValue = enable ? patchedValue : originalValue;
                if (currentValue == newValue || (!enable && !isApplied))
                {
                    isApplied = false;
                    return;
                }

                var size = (UIntPtr)4;
                if (currentValue != (enable ? originalValue : patchedValue) || !VirtualProtect(address, size, pageExecuteReadWrite, out uint oldProtect))
                {
                    Log.Error("Environment: could not change the client at 0x" + address.ToString("X8"));
                    return;
                }
                Marshal.WriteInt32(address, newValue);
                VirtualProtect(address, size, oldProtect, out _);
                isApplied = enable;
            }

            [DllImport("kernel32.dll", SetLastError = true)]
            private static extern bool VirtualProtect(IntPtr address, UIntPtr size, uint newProtect, out uint oldProtect);
        }
    }
}
