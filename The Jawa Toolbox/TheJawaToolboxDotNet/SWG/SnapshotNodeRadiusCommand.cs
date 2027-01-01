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
using UtinniCore.Utinni;
using UtinniCoreDotNet.UndoRedo;

namespace TJT.SWG
{
    // Undo step for a snapshot node's radius. Changes made right after each other, like clicking the arrows, are one step
    public class SnapshotNodeRadiusCommand : IUndoCommand
    {
        private const int MergeWindowMs = 1000;

        private readonly int generation = SnapshotNodes.Generation;
        private readonly int nodeId;
        private readonly string objectTemplateName;
        private readonly float originalRadius;
        private float newRadius;
        private int lastChangeTick = Environment.TickCount;

        // Game thread
        public SnapshotNodeRadiusCommand(WorldSnapshotReaderWriter.Node node, float newRadius)
        {
            nodeId = node.Id;
            objectTemplateName = node.ObjectTemplateName;
            originalRadius = node.Radius;
            this.newRadius = newRadius;
        }

        public string GetText()
        {
            return "Changed Node radius: (" + nodeId + ") " + objectTemplateName;
        }

        public void Execute()
        {
            Apply(newRadius);
        }

        public void Undo()
        {
            Apply(originalRadius);
        }

        public bool AllowMerge()
        {
            return true;
        }

        public bool Merge(IUndoCommand newCommand)
        {
            if (!(newCommand is SnapshotNodeRadiusCommand other) || other.nodeId != nodeId || other.generation != generation || unchecked(other.lastChangeTick - lastChangeTick) > MergeWindowMs)
            {
                return false;
            }

            newRadius = other.newRadius;
            lastChangeTick = other.lastChangeTick;
            return true;
        }

        private void Apply(float radius)
        {
            SnapshotNodes.RunForUndo(generation, () =>
            {
                var node = SnapshotNodes.Find(nodeId);
                if (node != null)
                {
                    node.Radius = radius;
                }
            });
        }
    }
}
