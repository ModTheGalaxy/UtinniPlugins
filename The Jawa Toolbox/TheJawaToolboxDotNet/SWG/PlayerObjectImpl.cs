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
using TJT.UI.SubPanels;
using UtinniCore.Utinni;
using UtinniCoreDotNet.Callbacks;
using UtinniCoreDotNet.Hotkeys;

namespace TJT.SWG
{
    public class PlayerObjectImpl // ToDo have a check on cam and add it to funcs, enable/disable, esp for hotkeys
    {
        private const float MaxSpeed = 1000; // The most the speed box and slider can show

        private float defaultSpeed;
        private bool isSpeedShown;
        //private float modifiedSpeed;
        private readonly IPlayerPanel playerPanel;
        private readonly ScenePoll scenePoll;

        public PlayerObjectImpl(IPlayerPanel sceneAvailability, HotkeyManager hotkeyManager)
        {
            this.playerPanel = sceneAvailability;
            scenePoll = new ScenePoll("Player", Poll);
            GameCallbacks.AddSetupSceneCall(OnSetupSceneCallback);
            GameCallbacks.AddCleanupSceneCall(OnCleanupCallback);
            GroundSceneCallbacks.AddCameraChangeCallback(OnCameraChangeCallback);

            hotkeyManager.Add(new Hotkey("PlayerHalfSpeed", "Half the Player speed", "F4", HalfSpeed, true, true, true));
            hotkeyManager.Add(new Hotkey("PlayerDoubleSpeed", "Double the Player speed", "F5", DoubleSpeed, true, true, true));
            // hotkeyManager.Add(new Hotkey("ToggleDefaultSpeed", "Shift, Control + F6", ToggleFreeCam, false)); ToDo
        }

        private void OnSetupSceneCallback()
        {
            playerPanel.UpdateSceneAvailability(true);
            isSpeedShown = false;
        }

        private void OnCleanupCallback()
        {
            playerPanel.UpdateSceneAvailability(false);
            playerPanel.UpdateSpeed(0);
            playerPanel.UpdateCellName("");
        }

        private void OnCameraChangeCallback()
        {
            playerPanel.UpdateTeleportToCamera(GroundScene.Get().IsFreeCameraActive);
        }

        public void Teleport(float x, float y, float z)
        {
            GroundSceneCallbacks.AddUpdateLoopCall(() =>
            {
                if (Game.Player == null)
                {
                    return;
                }

                if (GroundScene.Get().IsFreeCameraActive)
                {
                    GroundScene.Get().ToggleFreeCamera();
                }

                UtinniCore.Utinni.PlayerObject.player_object.Teleport(x, y, z);
            });
        }

        public void TeleportToCamera()
        {
            GroundSceneCallbacks.AddUpdateLoopCall(() =>
            {
                var camera = Game.Camera;
                if (camera == null || Game.Player == null)
                {
                    return;
                }

                // World position, Transform is relative to the room inside a building
                var pos = camera.TransformO2w.Position;
                UtinniCore.Utinni.PlayerObject.player_object.Teleport(pos.X, pos.Y, pos.Z);
            });
        }

        public void SetSpeed(float value)
        {
            GroundSceneCallbacks.AddUpdateLoopCall(() =>
            {
                //modifiedSpeed = value;
                UtinniCore.Utinni.PlayerObject.player_object.SetSpeed(value);
            });
        }

        public float GetSpeed()
        {
            return UtinniCore.Utinni.PlayerObject.player_object.GetSpeed();
        }

        public void ResetSpeed()
        {
            GroundSceneCallbacks.AddUpdateLoopCall(() =>
            {
                UtinniCore.Utinni.PlayerObject.player_object.SetSpeed(defaultSpeed);
            });

            playerPanel.UpdateSpeed(defaultSpeed);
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
            if (scene == null || Game.Player == null || scene.IsFreeCameraActive)
            {
                return;
            }

            float value = Math.Min(GetSpeed() * factor, MaxSpeed);
            SetSpeed(value);
            playerPanel.UpdateSpeed(value);
        }

        public void ToggleDefaultSpeed()
        {
            // ToDo
        }

        private void Poll()
        {
            var player = Game.Player;
            if (player == null)
            {
                return;
            }

            // It isn't known yet when the scene is set up
            float speed = isSpeedShown ? 0 : GetSpeed();
            if (speed > 0)
            {
                defaultSpeed = speed;
                isSpeedShown = true;
                playerPanel.UpdateSpeed(speed);
            }

            var cell = player.ParentCell;
            if (cell != null)
            {
                playerPanel.UpdateCellName(cell.Name + ": " + cell.Index + " (" + 0 + ")"); // ToDo get network id
            }
        }
    }
}
