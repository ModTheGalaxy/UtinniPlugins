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

using UtinniCore.Swg.Math;
using UtinniCore.Utinni;
using UtinniCoreDotNet.UndoRedo;

namespace TJT.SWG
{
    // Undo step for a snapshot node's position or rotation
    public class SnapshotNodeMoveCommand : IUndoCommand
    {
        private readonly int generation = SnapshotNodes.Generation;
        private readonly int nodeId;
        private readonly bool isRotation;
        private readonly Transform originalTransform;
        private readonly Transform newTransform;
        private readonly string text;

        // Game thread, before the node's own transform is changed
        public SnapshotNodeMoveCommand(WorldSnapshotReaderWriter.Node node, Transform newTransform, bool isRotation)
        {
            nodeId = node.Id;
            this.isRotation = isRotation;
            originalTransform = new Transform(node.Transform);
            this.newTransform = new Transform(newTransform);
            text = "Changed Node " + (isRotation ? "rotation" : "position") + ": (" + nodeId + ") " + node.ObjectTemplateName;
        }

        public string GetText()
        {
            return text;
        }

        public void Execute()
        {
            Apply(newTransform);
        }

        public void Undo()
        {
            Apply(originalTransform);
        }

        public bool AllowMerge()
        {
            return false;
        }

        public bool Merge(IUndoCommand newCommand)
        {
            return false;
        }

        private void Apply(Transform transform)
        {
            SnapshotNodes.RunForUndo(generation, () =>
            {
                var node = SnapshotNodes.Find(nodeId);
                if (node == null)
                {
                    return;
                }

                // Only there while it's loaded
                var obj = Network.GetObjectById(nodeId);
                if (obj != null)
                {
                    Set(obj.Transform, transform);
                    obj.PositionAndRotationChanged(false, node.Transform.Position);
                }

                Set(node.Transform, transform);
                WorldSnapshot.DetailLevelChanged();
            });
        }

        private void Set(Transform target, Transform source)
        {
            if (isRotation)
            {
                target.CopyRotation(source);
            }
            else
            {
                target.Position = source.Position;
            }
        }
    }
}
