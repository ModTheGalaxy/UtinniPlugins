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

using TJT.UI;
using TJT.UI.Forms;
using UtinniCore.Utinni;
using UtinniCoreDotNet.Callbacks;
using UtinniCoreDotNet.Utility;

namespace TJT.SWG
{
    public class MiscImpl
    {
        private readonly ISceneAvailability sceneAvailability;
        public MiscImpl(ISceneAvailability sceneAvailability)
        {
            this.sceneAvailability = sceneAvailability;
            GameCallbacks.AddSetupSceneCall(OnSetupSceneCallback);
            GameCallbacks.AddCleanupSceneCall(OnCleanupCallback);

        }

        private void OnSetupSceneCallback()
        {
            sceneAvailability.UpdateSceneAvailability(true);
        }

        private void OnCleanupCallback()
        {
            sceneAvailability.UpdateSceneAvailability(false);
        }

        // Missing files can crash the client, and so can names too short for an extension
        private static bool CanCreate(string filename)
        {
            if (filename.Length >= 4 && TjtPreview.FileExists(filename))
            {
                return true;
            }

            Log.Warning("Create: file not found: " + filename);
            return false;
        }

        public void CreateObject(string filename, RecentFavorites history)
        {
            GroundSceneCallbacks.AddUpdateLoopCall(() =>
            {
                if (CanCreate(filename) && !FormObjectBrowser.IsAppearanceMissing(filename))
                {
                    GroundScene.Get().CreateObjectAtPlayer(filename);
                    history.AddRecent(filename);
                }
            });
        }

        public void CreateAppearance(string filename, RecentFavorites history)
        {
            GroundSceneCallbacks.AddUpdateLoopCall(() =>
            {
                if (CanCreate(filename))
                {
                    GroundScene.Get().CreateAppearanceAtPlayer(filename);
                    history.AddRecent(filename);
                }
            });
        }
    }
}
