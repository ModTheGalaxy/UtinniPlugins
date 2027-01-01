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
using System.Runtime.InteropServices;
using UtinniCore.Delegates;
using UtinniCore.Utinni;
using UtinniCoreDotNet.Callbacks;
using UtinniCoreDotNet.Utility;
using TJT.UI;

namespace TJT.SWG
{
    public enum ViewDetail
    {
        ViewDistance,
        TerrainDetail,
        ObjectDetail,
        FloraDistance,
        GrassDistance
    }

    // How far and how detailed the client draws, beyond the limits of its own options window. The client keeps saving the
    // user's own options while these are changed, and gets them back on a reset
    public class ViewDetailImpl
    {
        // Called on the game thread when a value changes, also when the options window did it
        private readonly Action<ViewDetail, float> onChanged;

        // The client keeps calling this one, so it can't be collected
        private readonly Action_IntPtr_C preDrawCallback;

        // By ViewDetail. Game thread only from here
        private readonly DetailOverride[] details =
        {
            new DetailOverride(0x01875728, 0x00518D20, 512, () => 2048),
            // The client uses 12 while a structure is being placed and then goes back to the previous value
            new DetailOverride(0x01924C18, 0x00B5CCA0, 1, () => ReadFloat((IntPtr)0x01924BA4), 12),
            new DetailOverride(0x0188F7B4, 0x00787320, 0.5f, () => 2),
            new DetailOverride(0x01924B94, 0x00849300, 32, () => 128),
            new DetailOverride(0x01924B9C, 0x008492A0, 16, () => 64)
        };
        private readonly float[] shownValues = { float.NaN, float.NaN, float.NaN, float.NaN, float.NaN };
        private bool hasFailed;

        public ViewDetailImpl(ISceneAvailability panel, Action<ViewDetail, float> onChanged)
        {
            this.onChanged = onChanged;
            preDrawCallback = OnPreDraw;
            GroundScene.AddPreDrawLoopCallback(preDrawCallback);

            GameCallbacks.AddSetupSceneCall(() => panel.UpdateSceneAvailability(true));
            GameCallbacks.AddCleanupSceneCall(() => panel.UpdateSceneAvailability(false));
        }

        public void Set(ViewDetail detail, float value)
        {
            GroundSceneCallbacks.AddUpdateLoopCall(() => details[(int)detail].RequestedValue = value);
        }

        // Back to the user's own options
        public void Reset()
        {
            GroundSceneCallbacks.AddUpdateLoopCall(() =>
            {
                foreach (var detail in details)
                {
                    detail.RequestedValue = null;
                }
            });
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
                // The terrain has to be there to change its detail
                if (EnvironmentImpl.GetGroundEnvironment() == IntPtr.Zero)
                {
                    return;
                }

                for (int i = 0; i < details.Length; i++)
                {
                    float value = details[i].Update();
                    if (value != shownValues[i])
                    {
                        shownValues[i] = value;
                        onChanged((ViewDetail)i, value);
                    }
                }
            }
            catch (Exception e)
            {
                hasFailed = true;
                Log.Error("View detail: " + e.Message);
            }
        }

        private static float ReadFloat(IntPtr address)
        {
            return EnvironmentImpl.ReadFloat(address, 0);
        }

        // One of the client's options with another value than the user's own
        private class DetailOverride
        {
            // The client's list of the options it saves: name, section, address of the value, type
            private const int savedOptionsPtr = 0x0194727C;
            private const int savedOptionSize = 0x10;
            private const int savedOptionValuePtr = 0x8;

            [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
            private delegate void SetValue(float value);

            private readonly IntPtr address;
            private readonly int setterAddress;
            private readonly float optionsMinimum;
            private readonly Func<float> getOptionsMaximum;
            private readonly float? temporaryValue;

            // Holds the user's own value while it's overridden. Never freed, the client still reads it when it exits
            private IntPtr userValue;
            private bool isActive;
            private float activeValue;

            // Null for the user's own value
            public float? RequestedValue;

            public DetailOverride(int address, int setterAddress, float optionsMinimum, Func<float> getOptionsMaximum, float? temporaryValue = null)
            {
                this.address = (IntPtr)address;
                this.setterAddress = setterAddress;
                this.optionsMinimum = optionsMinimum;
                this.getOptionsMaximum = getOptionsMaximum;
                this.temporaryValue = temporaryValue;
            }

            // Returns the value in use
            public float Update()
            {
                float value = ReadFloat(address);
                if (isActive && value != activeValue)
                {
                    if (value == temporaryValue)
                    {
                        return value;
                    }

                    // The options window can only show its own range. Anything else is a new choice of the user
                    float maximum = getOptionsMaximum();
                    bool isLimited = (value == maximum && activeValue > maximum) || (value == optionsMinimum && activeValue < optionsMinimum);
                    if (isLimited)
                    {
                        Apply(activeValue);
                    }
                    else
                    {
                        if (RequestedValue == activeValue)
                        {
                            RequestedValue = null;
                        }
                        Marshal.WriteInt32(userValue, Marshal.ReadInt32(address));
                    }
                }

                if (RequestedValue.HasValue)
                {
                    if (!isActive || RequestedValue.Value != activeValue)
                    {
                        Override(RequestedValue.Value);
                    }
                }
                else if (isActive)
                {
                    Apply(ReadFloat(userValue));
                    RedirectSaving(userValue, address);
                    isActive = false;
                }

                return ReadFloat(address);
            }

            private void Override(float value)
            {
                if (!isActive)
                {
                    if (userValue == IntPtr.Zero)
                    {
                        userValue = Marshal.AllocHGlobal(4);
                    }
                    Marshal.WriteInt32(userValue, Marshal.ReadInt32(address));

                    // Without this the client would save it over the user's own value
                    if (!RedirectSaving(address, userValue))
                    {
                        RequestedValue = null;
                        Log.Error("View detail: no saved option at 0x" + address.ToString("X8"));
                        return;
                    }
                    isActive = true;
                }

                activeValue = value;
                Apply(value);
            }

            private void Apply(float value)
            {
                Marshal.GetDelegateForFunctionPointer<SetValue>((IntPtr)setterAddress)(value);
            }

            // Makes the client save the value at another address
            private static bool RedirectSaving(IntPtr from, IntPtr to)
            {
                IntPtr options = Marshal.ReadIntPtr((IntPtr)savedOptionsPtr);
                IntPtr list = options != IntPtr.Zero ? Marshal.ReadIntPtr(options) : IntPtr.Zero;
                if (list == IntPtr.Zero)
                {
                    return false;
                }

                IntPtr end = Marshal.ReadIntPtr(list, 0x4);
                for (IntPtr option = Marshal.ReadIntPtr(list); option != end; option += savedOptionSize)
                {
                    if (Marshal.ReadIntPtr(option, savedOptionValuePtr) == from)
                    {
                        Marshal.WriteIntPtr(option, savedOptionValuePtr, to);
                        return true;
                    }
                }
                return false;
            }
        }
    }
}
