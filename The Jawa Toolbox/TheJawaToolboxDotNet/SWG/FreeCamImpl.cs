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
using TJT.UI.SubPanels;
using UtinniCore.Swg.Math;
using UtinniCore.Utinni;
using UtinniCoreDotNet.Callbacks;
using UtinniCoreDotNet.Hotkeys;

namespace TJT.SWG
{
    public class FreeCamImpl // ToDo have a check on cam and add it to funcs, enable/disable, esp for hotkeys
    {
        private const float MaxSpeed = 1000; // The most the speed box and slider can show
        private const float MinSpeed = 0.1f; // The least the hotkey goes down to

        // Utinni gives the mouse wheel its own speed, 120 at the normal speed of 7
        private const float WheelSpeedRatio = 120f / 7;
        private const float MinWheelSpeed = 20; // Top Down only sees the wheel when it moves the camera

        private float defaultSpeed;
        private bool isSpeedShown;
        //private float modifiedSpeed;
        private readonly IFreeCamPanel freeCamPanel;
        private readonly OrthoCamera orthoCamera;
        private readonly ScenePoll scenePoll;

        public FreeCamImpl(IFreeCamPanel sceneAvailability, HotkeyManager hotkeyManager)
        {
            this.freeCamPanel = sceneAvailability;
            orthoCamera = new OrthoCamera(freeCamPanel.OnOrthographicFailed, freeCamPanel.UpdateOrthographicWidth);
            scenePoll = new ScenePoll("FreeCam", Poll);
            GameCallbacks.AddSetupSceneCall(OnSetupSceneCallback);
            GameCallbacks.AddCleanupSceneCall(OnCleanupCallback);
            GroundSceneCallbacks.AddCameraChangeCallback(OnCameraChangeCallback);

            hotkeyManager.Add(new Hotkey("ToggleFreeCam", "Toggle FreeCam", "Shift + Tab", ToggleFreeCam, true, true, true));
            hotkeyManager.Add(new Hotkey("CameraHalfSpeed", "Half the Camera speed", "F4", HalfSpeed, true, true, true));
            hotkeyManager.Add(new Hotkey("CameraDoubleSpeed", "Double the Camera speed", "F5", DoubleSpeed, true, true, true));
            // hotkeyManager.Add(new Hotkey("ToggleDefaultSpeed", "Shift, Control + F6", ToggleFreeCam, false)); ToDo
        }

        private void OnSetupSceneCallback()
        {
            // Traveling to another planet replaces the scene without the cleanup call, and the old cameras are gone by now
            orthoCamera.Reset();
            freeCamPanel.UpdateFreecamAvailability(false);

            freeCamPanel.UpdateSceneAvailability(true);
            isSpeedShown = false;
        }

        private void OnCleanupCallback()
        {
            orthoCamera.Reset();
            freeCamPanel.UpdateSceneAvailability(false); 
            freeCamPanel.UpdateFreecamAvailability(false);
            freeCamPanel.UpdateSpeed(0);
            freeCamPanel.UpdateCellName("");

        }

        private void OnCameraChangeCallback()
        {
            freeCamPanel.UpdateFreecamAvailability(GroundScene.Get().IsFreeCameraActive);
        }

        public void Teleport(float x, float y, float z)
        {
            GroundSceneCallbacks.AddUpdateLoopCall(() =>
            {
                var camera = Game.Camera;
                if (camera != null)
                {
                    camera.Transform.SetPosition(x, y, z);
                    orthoCamera.OnTeleported();
                }
            });
        }

        // Takes a world position. Inside a building Transform is relative to the cell, so it can't be set directly there
        public void TeleportToWorld(float x, float y, float z)
        {
            GroundSceneCallbacks.AddUpdateLoopCall(() => SetWorldPosition(x, y, z));
        }

        private void SetWorldPosition(float x, float y, float z)
        {
            var camera = Game.Camera;
            if (camera == null)
            {
                return;
            }

            orthoCamera.OnTeleported();

            if (camera.ParentObject == null)
            {
                camera.Transform.SetPosition(x, y, z);
                return;
            }

            // A copy, so the camera keeps its rotation
            var transform = new Transform(camera.TransformO2w);
            transform.SetPosition(x, y, z);
            camera.TransformO2w = transform;
        }

        public void TeleportToPlayer()
        {
            GroundSceneCallbacks.AddUpdateLoopCall(() =>
            {
                var player = Game.Player;
                if (player != null)
                {
                    var pos = player.TransformO2w.Position;
                    SetWorldPosition(pos.X, pos.Y + 10, pos.Z);
                }
            });
        }

        public void SetSpeed(float value)
        {
            GroundSceneCallbacks.AddUpdateLoopCall(() =>
            {
                //modifiedSpeed = value;
                UtinniCore.Utinni.DebugCamera.debug_camera.SetSpeed(value);
                UtinniCore.Utinni.DebugCamera.debug_camera.SetMouseWheelSpeed(Math.Max(value * WheelSpeedRatio, MinWheelSpeed));
                ClientSpeed.Set(value);
            });
        }

        public float GetSpeed() 
        {
            return UtinniCore.Utinni.DebugCamera.debug_camera.GetSpeed();
        }

        public void ResetSpeed()  // ToDo
        {
            SetSpeed(defaultSpeed);
            freeCamPanel.UpdateSpeed(defaultSpeed);
        }

        public void HalfSpeed()
        {
            ScaleSpeed(0.5f);
        }

        public void DoubleSpeed()
        {
            ScaleSpeed(2);
        }

        // The hotkeys also fire while no scene is loaded
        private void ScaleSpeed(float factor)
        {
            var scene = GroundScene.Get();
            if (scene == null || Game.Camera == null || !scene.IsFreeCameraActive)
            {
                return;
            }

            float value = Math.Max(MinSpeed, Math.Min(GetSpeed() * factor, MaxSpeed));
            SetSpeed(value);
            freeCamPanel.UpdateSpeed(value);
        }

        public void ToggleDefaultSpeed()
        {
            // ToDo
        }

        public void ToggleFreeCam()
        {
            GroundSceneCallbacks.AddUpdateLoopCall(() =>
            {
                GroundScene.Get().ToggleFreeCamera();
            });
        }

        public void ToggleModel()
        {
            GroundSceneCallbacks.AddUpdateLoopCall(() =>
            {
                UtinniCore.Utinni.PlayerObject.player_object.TogglePlayerAppearance();
            });
        }

        public void EnableDragPlayer(bool value)
        {
            GroundSceneCallbacks.AddUpdateLoopCall(() =>
            {
                UtinniCore.Utinni.DebugCamera.debug_camera.EnableDragPlayer(value);
            });
        }

        public void EnableOrthographic(bool value)
        {
            orthoCamera.SetEnabled(value);
        }

        public void StartTopDown()
        {
            orthoCamera.StartTopDown();
        }

        public void SetOrthographicWidth(float value)
        {
            orthoCamera.SetWidth(value);
        }

        private void Poll()
        {
            var camera = Game.Camera;
            if (camera == null)
            {
                return;
            }

            // It isn't known yet when the scene is set up
            float speed = isSpeedShown ? 0 : GetSpeed();
            if (speed > 0)
            {
                // A changed speed is kept when traveling, so only the first one is the default
                if (defaultSpeed == 0)
                {
                    defaultSpeed = speed;
                }
                isSpeedShown = true;
                freeCamPanel.UpdateSpeed(speed);
            }

            var cell = camera.ParentCell;
            if (cell != null)
            {
                freeCamPanel.UpdateCellName(cell.Name + ": " + cell.Index + " (" + 0 + ")"); // ToDo get network id
            }
        }

        // Autorun also moves the free camera. The client does that itself, at a fixed speed that only the free camera reads
        private static class ClientSpeed
        {
            private const uint pageExecuteReadWrite = 0x40;
            private const int speedAddress = 0x015E1898;
            private const int readerAddress = 0x006DA778;

            private static readonly byte[] reader = { 0xD9, 0x05, 0x98, 0x18, 0x5E, 0x01 }; // fld [speedAddress]

            private static float current = 7;

            // Game thread only. Does nothing if it isn't the expected client or something else changed the speed
            public static void Set(float value)
            {
                for (int i = 0; i < reader.Length; i++)
                {
                    if (Marshal.ReadByte((IntPtr)readerAddress, i) != reader[i])
                    {
                        return;
                    }
                }

                var address = (IntPtr)speedAddress;
                var size = (UIntPtr)4;
                if (Marshal.ReadInt32(address) != ToBits(current) || !VirtualProtect(address, size, pageExecuteReadWrite, out uint oldProtect))
                {
                    return;
                }

                Marshal.WriteInt32(address, ToBits(value));
                VirtualProtect(address, size, oldProtect, out _);
                current = value;
            }

            private static int ToBits(float value)
            {
                return BitConverter.ToInt32(BitConverter.GetBytes(value), 0);
            }

            [DllImport("kernel32.dll")]
            private static extern bool VirtualProtect(IntPtr address, UIntPtr size, uint newProtect, out uint oldProtect);
        }
    }
}
