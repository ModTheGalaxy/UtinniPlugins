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
using UtinniCore.Delegates;
using UtinniCore.Utinni;
using UtinniCoreDotNet.Utility;

namespace TJT.SWG
{
    // Runs something ten times a second on the game thread while a scene is shown. Create it once, not per scene
    public class ScenePoll
    {
        private const int Interval = 100;

        private readonly string name;
        private readonly Action poll;
        private readonly Action_IntPtr_C preDrawCallback; // The client keeps calling it, so it can't be collected
        private int lastTick = Environment.TickCount;
        private bool hasFailed;

        public ScenePoll(string name, Action poll)
        {
            this.name = name;
            this.poll = poll;
            preDrawCallback = OnPreDraw;
            GroundScene.AddPreDrawLoopCallback(preDrawCallback);
        }

        private void OnPreDraw(IntPtr groundScene)
        {
            int tick = Environment.TickCount;
            if (hasFailed || unchecked(tick - lastTick) < Interval)
            {
                return;
            }
            lastTick = tick;

            // An exception can't be allowed to reach the client
            try
            {
                poll();
            }
            catch (Exception e)
            {
                hasFailed = true;
                Log.Error(name + ": " + e.Message);
            }
        }
    }
}
