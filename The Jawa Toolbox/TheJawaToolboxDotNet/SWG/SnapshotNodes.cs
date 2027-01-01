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
using UtinniCore.Swg.Math;
using UtinniCore.Utinni;
using UtinniCoreDotNet.Callbacks;
using UtinniCoreDotNet.Utility;

namespace TJT.SWG
{
    // Removes, restores and copies snapshot nodes with everything in them. Utinni's own functions only handle a node
    // and its direct children, which loses the contents of a building's rooms. Game thread only, except RunForUndo
    public static class SnapshotNodes
    {
        // Client function that Utinni uses too: creates the object of a node, and of the nodes in it
        private const int createObjectAddress = 0x0059BBA0;
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate IntPtr CreateObject(IntPtr reader, IntPtr node, out int error);

        // The snapshot's table of nodes by id is a binary tree
        private const int idTablePtr = 0xC;
        private const int entryRootPtr = 0x4;
        private const int entryLowerPtr = 0x8;
        private const int entryHigherPtr = 0xC;
        private const int entryId = 0x10;
        private const int entryNodePtr = 0x14;

        // Client function that starts tracking a node by distance, returns its handle
        private const int trackNodeAddress = 0x005A0B80;
        private const int trackedNodesAddress = 0x01913E4C;
        [UnmanagedFunctionPointer(CallingConvention.ThisCall)]
        private delegate IntPtr TrackNode(IntPtr trackedNodes, IntPtr node);

        private const int nodeChildrenPtr = 0x50;
        private const int nodeTrackHandlePtr = 0x54;

        // Goes up when the nodes are freed. Nodes from before that can't be used anymore. Removed ones aren't freed until then
        public static int Generation { get; private set; }

        // A node was removed, restored or changed by an undo or redo, or all of them are gone
        public static event Action Changed;

        public static void OnSnapshotChanged()
        {
            Generation++;
        }

        // Runs an undo or redo, unless the snapshot was unloaded since the change it's for
        public static void RunForUndo(int generation, Action action)
        {
            GroundSceneCallbacks.AddUpdateLoopCall(() =>
            {
                if (generation != Generation)
                {
                    return;
                }

                // An exception can't be allowed to reach the client
                try
                {
                    action();
                    Changed?.Invoke();
                }
                catch (Exception e)
                {
                    Log.Error("Snapshot undo: " + e);
                }
            });
        }

        // Makes the client load every top level node by distance again. WorldSnapshot.DetailLevelChanged doesn't do it for
        // nodes that aren't tracked, it only repeats as many as already were
        public static void TrackAll()
        {
            try
            {
                var reader = WorldSnapshotReaderWriter.Get();
                var trackNode = Marshal.GetDelegateForFunctionPointer<TrackNode>((IntPtr)trackNodeAddress);
                for (int i = 0; i < reader.NodeCount; i++)
                {
                    var node = reader.GetNodeAt(i).__Instance;
                    if (Marshal.ReadIntPtr(node, nodeTrackHandlePtr) == IntPtr.Zero)
                    {
                        Marshal.WriteIntPtr(node, nodeTrackHandlePtr, trackNode((IntPtr)trackedNodesAddress, node));
                    }
                }
            }
            catch (Exception e)
            {
                Log.Error("Snapshot tracking: " + e);
            }
        }

        // Null if there's no node with this id, or it was removed
        public static WorldSnapshotReaderWriter.Node Find(int id)
        {
            return WorldSnapshotReaderWriter.Get().GetNodeByNetworkId(id);
        }

        // Node::getChildCount reads the node's child list without checking it, and nodes added in the editor don't have one
        public static int GetChildCount(WorldSnapshotReaderWriter.Node node)
        {
            return Marshal.ReadIntPtr(node.__Instance, nodeChildrenPtr) != IntPtr.Zero ? node.ChildCount : 0;
        }

        // Adds a removed node and everything in it again, with the same ids
        public static void Restore(WorldSnapshotReaderWriter.Node removed)
        {
            var parent = removed.ParentId != 0 ? Find(removed.ParentId) : null;
            if (Find(removed.Id) != null || (removed.ParentId != 0 && parent == null))
            {
                return;
            }

            var node = AddAgain(removed, parent);

            // Contents of a building that isn't loaded are created with the building
            if (parent == null || Network.GetObjectById(parent.Id) != null)
            {
                var createObject = Marshal.GetDelegateForFunctionPointer<CreateObject>((IntPtr)createObjectAddress);
                if (createObject(WorldSnapshotReaderWriter.Get().__Instance, node.__Instance, out _) != IntPtr.Zero)
                {
                    Network.GetObjectById(node.Id)?.AddToWorld();
                }
            }
        }

        private static WorldSnapshotReaderWriter.Node AddAgain(WorldSnapshotReaderWriter.Node removed, WorldSnapshotReaderWriter.Node parent)
        {
            var reader = WorldSnapshotReaderWriter.Get();
            reader.AddNode(removed.Id, removed.ParentId, removed.ObjectTemplateName, removed.CellIndex, removed.Transform, removed.Radius, unchecked((uint)removed.PobCRC));

            // The pointer AddNode returns can't be used
            var node = parent == null ? reader.LastNode : parent.LastChild;
            ReplaceInIdTable(reader, node);

            for (int i = 0; i < GetChildCount(removed); i++)
            {
                AddAgain(removed.GetChildAt(i), node);
            }

            return node;
        }

        // The client keeps the removed node in the table when one with the same id is added. Contents are added to the node
        // that's in the table, so without this they'd go into the removed one, and be missing from the saved file
        private static void ReplaceInIdTable(WorldSnapshotReaderWriter reader, WorldSnapshotReaderWriter.Node node)
        {
            int id = node.Id;
            IntPtr table = Marshal.ReadIntPtr(reader.__Instance, idTablePtr);
            IntPtr entry = Marshal.ReadIntPtr(Marshal.ReadIntPtr(table), entryRootPtr);
            while (entry != IntPtr.Zero)
            {
                int otherId = Marshal.ReadInt32(entry, entryId);
                if (otherId == id)
                {
                    Marshal.WriteIntPtr(entry, entryNodePtr, node.__Instance);
                    return;
                }

                entry = Marshal.ReadIntPtr(entry, id < otherId ? entryLowerPtr : entryHigherPtr);
            }
        }

        // Copies a node and everything in it, with new ids. roomId is 0 for outside, the transform is relative to the room.
        // Null if the room is gone, isn't loaded or isn't in the snapshot
        public static WorldSnapshotReaderWriter.Node Copy(WorldSnapshotReaderWriter.Node source, int roomId, Transform transform)
        {
            var parent = roomId != 0 ? Find(roomId) : null;
            if (roomId != 0 && (parent == null || Network.GetObjectById(roomId) == null))
            {
                return null;
            }

            return CopyInto(source, parent, transform);
        }

        private static WorldSnapshotReaderWriter.Node CopyInto(WorldSnapshotReaderWriter.Node source, WorldSnapshotReaderWriter.Node parent, Transform transform)
        {
            WorldSnapshotReaderWriter.Node copy;
            using (var original = new WorldSnapshotReaderWriter.Node(source))
            {
                original.ParentId = parent != null ? parent.Id : 0;
                original.ParentNode = parent;

                // Includes the direct children, so a building comes with its rooms, but they're empty
                copy = WorldSnapshot.CreateNodeCopy(original, transform);
            }

            for (int i = 0; copy != null && i < GetChildCount(source); i++)
            {
                var child = source.GetChildAt(i);
                for (int j = 0; j < GetChildCount(child); j++)
                {
                    var content = child.GetChildAt(j);
                    CopyInto(content, copy.GetChildAt(i), content.Transform);
                }
            }

            return copy;
        }
    }
}
