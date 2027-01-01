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

using UtinniCore.Utinni;
using UtinniCoreDotNet.UndoRedo;

namespace TJT.SWG
{
    // Undo step for adding or removing a snapshot node, with everything in it
    public class SnapshotNodeAddRemoveCommand : IUndoCommand
    {
        private readonly int generation = SnapshotNodes.Generation;
        private readonly bool isAdd;
        private readonly int nodeId;
        private readonly string text;
        private WorldSnapshotReaderWriter.Node node;

        // Game thread, with a node that's in the snapshot: after adding it, or before removing it
        public SnapshotNodeAddRemoveCommand(WorldSnapshotReaderWriter.Node node, bool isAdd)
        {
            this.node = node;
            this.isAdd = isAdd;
            nodeId = node.Id;
            text = (isAdd ? "Added" : "Removed") + " Node: (" + nodeId + ") " + node.ObjectTemplateName;
        }

        public string GetText()
        {
            return text;
        }

        public void Execute()
        {
            Apply(isAdd);
        }

        public void Undo()
        {
            Apply(!isAdd);
        }

        public bool AllowMerge()
        {
            return false;
        }

        public bool Merge(IUndoCommand newCommand)
        {
            return false;
        }

        private void Apply(bool add)
        {
            SnapshotNodes.RunForUndo(generation, () =>
            {
                if (add)
                {
                    SnapshotNodes.Restore(node);
                    return;
                }

                // Restoring makes a new node, so it's looked up every time
                var current = SnapshotNodes.Find(nodeId);
                if (current != null)
                {
                    node = current;
                    WorldSnapshot.RemoveNode(current);
                }
            });
        }
    }
}
