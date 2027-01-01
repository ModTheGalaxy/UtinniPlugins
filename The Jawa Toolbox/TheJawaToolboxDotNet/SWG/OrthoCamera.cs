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
using UtinniCore.Swg.Math;
using UtinniCore.Utinni;
using UtinniCoreDotNet.Utility;

namespace TJT.SWG
{
    // Draws the free camera without perspective. The client has the projection built in but never uses it for the world,
    // and its culling and mouse targeting are wrong for it, so four spots in the client are patched while it's on
    public class OrthoCamera
    {
        public const float MinWidth = 1;
        public const float MaxWidth = 4000;

        // Whether the view is looking straight down right now. Game thread only
        public static bool IsTopDownActive { get; private set; }

        // Called on the game thread when it had to turn itself off
        private readonly Action onFailed;

        // Called on the game thread when the mouse wheel changed the width
        private readonly Action<float> onWidthChanged;

        // The client keeps calling this one, so it can't be collected
        private readonly Action_IntPtr_C preDrawCallback;

        private volatile bool isEnabled;
        private volatile float width = 100;
        private volatile bool isTopDownRequested;

        // Game thread only from here
        private Camera appliedCamera;
        private float appliedHalfWidth;
        private float appliedHalfHeight;
        private readonly TopDownView topDownView = new TopDownView();

        public OrthoCamera(Action onFailed, Action<float> onWidthChanged)
        {
            this.onFailed = onFailed;
            this.onWidthChanged = onWidthChanged;
            preDrawCallback = OnPreDraw;
            GroundScene.AddPreDrawLoopCallback(preDrawCallback);
        }

        public void SetEnabled(bool value)
        {
            isEnabled = value;
            if (!value)
            {
                isTopDownRequested = false;
            }
        }

        // Looks straight down with north at the top until it's turned off
        public void StartTopDown()
        {
            isTopDownRequested = true;
        }

        // Call on the game thread after placing the camera somewhere, otherwise it counts as flying there
        public void OnTeleported()
        {
            topDownView.OnTeleported();
        }

        // Meters from the left to the right edge of the screen
        public void SetWidth(float value)
        {
            width = value;
        }

        // The scene is going away and takes its cameras with it, so the camera isn't touched
        public void Reset()
        {
            isEnabled = false;
            isTopDownRequested = false;
            topDownView.Stop();
            appliedCamera = null;
            ClientPatch.Remove();
        }

        private void OnPreDraw(IntPtr groundScene)
        {
            // An exception can't be allowed to reach the client
            try
            {
                Update();
            }
            catch (Exception e)
            {
                isEnabled = false;
                Log.Error("Orthographic camera: " + e.Message);
                onFailed();
            }
            finally
            {
                IsTopDownActive = isEnabled && topDownView.IsActive;
            }
        }

        private void Update()
        {
            if (!isEnabled && appliedCamera == null)
            {
                return;
            }

            var scene = GroundScene.Get();
            var camera = isEnabled && scene != null && scene.IsFreeCameraActive ? scene.CurrentCamera : null;

            if (appliedCamera != null && (camera == null || camera.__Instance != appliedCamera.__Instance))
            {
                Restore();
            }

            if (camera == null || camera.ViewportWidth < 1 || camera.ViewportHeight < 1)
            {
                return;
            }

            if (!ClientPatch.Apply())
            {
                isEnabled = false;
                onFailed();
                return;
            }

            if (isTopDownRequested)
            {
                isTopDownRequested = false;
                topDownView.Start();
            }

            if (topDownView.Update(camera, width, out float newWidth))
            {
                width = newWidth;
                onWidthChanged(newWidth);
            }

            float halfWidth = width / 2;
            float halfHeight = halfWidth * camera.ViewportHeight / camera.ViewportWidth;
            if (appliedCamera != null && halfWidth == appliedHalfWidth && halfHeight == appliedHalfHeight)
            {
                return;
            }

            // Set first, so that a failure below still gets restored
            appliedCamera = camera;
            appliedHalfWidth = halfWidth;
            appliedHalfHeight = halfHeight;

            camera.Left = -halfWidth;
            camera.Top = halfHeight;
            camera.Right = halfWidth;
            camera.Bottom = -halfHeight;
            camera.ProjectionMode = Camera.ProjectionModes.PmParallel;
            Rebuild(camera);
        }

        private void Restore()
        {
            var camera = appliedCamera;
            appliedCamera = null;
            topDownView.Stop();

            camera.ProjectionMode = Camera.ProjectionModes.PmPerspective;
            Rebuild(camera);
            ClientPatch.Remove();
        }

        // Setting the field of view makes the client recalculate the projection and the culling volume
        private static void Rebuild(Camera camera)
        {
            camera.SetHorizontalFieldOfView(camera.HorizontalFieldOfView);
        }

        // Keeps the free camera pointed straight down. Utinni has already moved it for this frame, along the direction it
        // looks in, so this takes that movement and puts it on the map instead. Game thread only
        private class TopDownView
        {
            // Meters above the position the camera had, to clear the rooftops
            private const float lift = 150;

            // The camera speed is meant for flying. At this width it's used as is, wider views pan faster
            private const float normalSpeedWidth = 50;

            private const float zoomStep = 1.1f;

            private const int messageQueueOffset = 0x248;
            private const int mouseWheelMessage = 167;

            private const int worldCellAddress = 0x01946874;
            private const int setParentCellAddress = 0x00B22C30;

            [UnmanagedFunctionPointer(CallingConvention.ThisCall)]
            private delegate void SetParentCell(IntPtr obj, IntPtr cell);

            // Three rows of four, the columns are the right, up and forward direction and the position
            private readonly float[] current = new float[12];
            private readonly float[] wanted =
            {
                1, 0, 0, 0,
                0, 0, -1, 0,
                0, 1, 0, 0
            };

            private Transform transform;
            private bool needsPlacing;

            public bool IsActive { get; private set; }

            public void Start()
            {
                if (!IsActive)
                {
                    IsActive = true;
                    needsPlacing = true;
                }
            }

            public void Stop()
            {
                IsActive = false;
                needsPlacing = false;
            }

            public void OnTeleported()
            {
                needsPlacing = IsActive;
            }

            // Returns true if the mouse wheel changed the width
            public bool Update(Camera camera, float width, out float newWidth)
            {
                newWidth = width;
                if (!IsActive)
                {
                    return false;
                }

                Marshal.Copy(camera.TransformO2w.__Instance, current, 0, current.Length);

                if (needsPlacing)
                {
                    needsPlacing = false;
                    Place(camera);
                    return false;
                }

                float x = current[3] - wanted[3];
                float y = current[7] - wanted[7];
                float z = current[11] - wanted[11];
                bool isMoved = x != 0 || y != 0 || z != 0;
                if (!isMoved && IsRotationWanted())
                {
                    return false;
                }

                // Back to the keys that were pressed. The mouse may have turned the camera first, so use its own directions
                float right = current[0] * x + current[4] * y + current[8] * z;
                float up = current[1] * x + current[5] * y + current[9] * z;
                float forward = current[2] * x + current[6] * y + current[10] * z;

                // The wheel also moves it forward, that part becomes the zoom. Without movement the messages are old ones
                int wheelSteps = isMoved ? ReadWheelSteps(camera) : 0;
                if (wheelSteps != 0)
                {
                    forward = 0;
                    newWidth = width / (float)Math.Pow(zoomStep, wheelSteps);
                    newWidth = Math.Max(MinWidth, Math.Min(MaxWidth, newWidth));
                }

                float panSpeed = width / normalSpeedWidth;
                wanted[3] += right * panSpeed;
                wanted[7] += up;
                wanted[11] += forward * panSpeed;
                Apply(camera);

                return newWidth != width;
            }

            private void Place(Camera camera)
            {
                // Inside a building it would only draw that building's rooms
                IntPtr worldCell = Marshal.ReadIntPtr((IntPtr)worldCellAddress);
                if (camera.ParentObject != null && worldCell != IntPtr.Zero)
                {
                    var setParentCell = Marshal.GetDelegateForFunctionPointer<SetParentCell>((IntPtr)setParentCellAddress);
                    setParentCell(camera.__Instance, worldCell);
                }

                wanted[3] = current[3];
                wanted[7] = current[7] + lift;
                wanted[11] = current[11];
                Apply(camera);
            }

            private void Apply(Camera camera)
            {
                if (transform == null)
                {
                    transform = new Transform();
                }

                Marshal.Copy(wanted, 0, transform.__Instance, wanted.Length);
                camera.TransformO2w = transform;
            }

            private bool IsRotationWanted()
            {
                for (int i = 0; i < wanted.Length; i++)
                {
                    if (i % 4 != 3 && current[i] != wanted[i])
                    {
                        return false;
                    }
                }

                return true;
            }

            // Notches in this frame, up is positive
            private static int ReadWheelSteps(Camera camera)
            {
                IntPtr queue = Marshal.ReadIntPtr(camera.__Instance, messageQueueOffset);
                IntPtr messages = queue == IntPtr.Zero ? IntPtr.Zero : Marshal.ReadIntPtr(queue, 8);
                if (messages == IntPtr.Zero)
                {
                    return 0;
                }

                // Each message is 16 bytes and starts with its id and a float value
                int steps = 0;
                int end = Marshal.ReadInt32(messages, 4);
                for (int message = Marshal.ReadInt32(messages); message < end; message += 16)
                {
                    if (Marshal.ReadInt32((IntPtr)message) == mouseWheelMessage)
                    {
                        // Read as an integer, a float has its sign in the same place
                        steps += Marshal.ReadInt32((IntPtr)message, 4) > 0 ? 1 : -1;
                    }
                }

                return steps;
            }
        }

        private static class ClientPatch
        {
            private class Site
            {
                public int Address;
                public byte[] Original;
                public byte[] Patched;
            }

            private const uint memCommitReserve = 0x3000;
            private const uint pageExecuteReadWrite = 0x40;

            private const int frustumTypeAddress = 0x00766F00;
            private const int cursorRayAddress = 0x00BD58A7;

            // How far the mouse reaches from the camera, set by the client when its HUD first updates.
            // On the ground that's 160 m, which Top Down is too high for. This is what the client uses in space
            private const int cursorRangeAddress = 0x019488C8;
            private const int cursorRangeSetAddress = 0x019488CC;
            private const float cursorRange = 2048;

            private static Site[] sites;
            private static bool isApplied;
            private static float? originalCursorRange;

            public static bool Apply()
            {
                if (isApplied)
                {
                    return true;
                }

                if (sites == null)
                {
                    sites = CreateSites();
                }

                // Check all of them first, so a different client is never half patched
                foreach (var site in sites)
                {
                    if (!Matches(site.Address, site.Original))
                    {
                        Log.Error("Orthographic camera: unexpected client code at 0x" + site.Address.ToString("X8"));
                        return false;
                    }
                }

                isApplied = true;
                foreach (var site in sites)
                {
                    if (!Write(site.Address, site.Patched))
                    {
                        Log.Error("Orthographic camera: can't write to 0x" + site.Address.ToString("X8"));
                        Remove();
                        return false;
                    }
                }

                if ((Marshal.ReadByte((IntPtr)cursorRangeSetAddress) & 1) != 0)
                {
                    float range = ReadFloat(cursorRangeAddress);
                    if (range < cursorRange)
                    {
                        originalCursorRange = range;
                        WriteFloat(cursorRangeAddress, cursorRange);
                    }
                }

                return true;
            }

            public static void Remove()
            {
                if (!isApplied)
                {
                    return;
                }

                isApplied = false;
                foreach (var site in sites)
                {
                    if (Matches(site.Address, site.Patched))
                    {
                        Write(site.Address, site.Original);
                    }
                }

                if (originalCursorRange != null)
                {
                    // Leave it alone if something else changed it in the meantime
                    if (ReadFloat(cursorRangeAddress) == cursorRange)
                    {
                        WriteFloat(cursorRangeAddress, originalCursorRange.Value);
                    }
                    originalCursorRange = null;
                }
            }

            private static float ReadFloat(int address)
            {
                return BitConverter.ToSingle(BitConverter.GetBytes(Marshal.ReadInt32((IntPtr)address)), 0);
            }

            private static void WriteFloat(int address, float value)
            {
                Marshal.WriteInt32((IntPtr)address, BitConverter.ToInt32(BitConverter.GetBytes(value), 0));
            }

            private static Site[] CreateSites()
            {
                return new[]
                {
                    // The left and right culling planes have the wrong sign, which hides everything.
                    // The view is symmetrical, so reading the opposite edge gives the right one
                    new Site
                    {
                        Address = 0x00767D65,
                        Original = new byte[] { 0xD9, 0x86, 0xEC, 0x01, 0x00, 0x00 }, // fld [esi+1ECh] (right)
                        Patched = new byte[] { 0xD9, 0x86, 0xE4, 0x01, 0x00, 0x00 }   // fld [esi+1E4h] (left)
                    },
                    new Site
                    {
                        Address = 0x00767D87,
                        Original = new byte[] { 0xD9, 0x86, 0xE4, 0x01, 0x00, 0x00 }, // fld [esi+1E4h] (left)
                        Patched = new byte[] { 0xD9, 0x86, 0xEC, 0x01, 0x00, 0x00 }   // fld [esi+1ECh] (right)
                    },
                    CreateFrustumTypeSite(),
                    CreateCursorRaySite()
                };
            }

            // The client always tells the occlusion culling (dpvs.dll) that the view has perspective.
            // This passes on the projection mode of the camera that's being drawn, dpvs uses the same values
            private static Site CreateFrustumTypeSite()
            {
                var original = new byte[]
                {
                    0x33, 0xDB,      // xor ebx, ebx
                    0x50,            // push eax
                    0x89, 0x5D, 0xD8 // mov [ebp-28h], ebx
                };

                var code = new byte[]
                {
                    0x8B, 0x9B, 0xE0, 0x01, 0x00, 0x00, // mov ebx, [ebx+1E0h] (camera projection mode)
                    0x89, 0x5D, 0xD8,                   // mov [ebp-28h], ebx
                    0x33, 0xDB,                         // xor ebx, ebx
                    0x50,                               // push eax
                    0xE9, 0x00, 0x00, 0x00, 0x00        // jmp back
                };

                int codeAddress = AllocateCode(code.Length);
                WriteJumpTarget(code, code.Length - 4, codeAddress + code.Length, frustumTypeAddress + original.Length);
                Marshal.Copy(code, 0, (IntPtr)codeAddress, code.Length);

                var jump = new byte[] { 0xE9, 0x00, 0x00, 0x00, 0x00, 0x90 };
                WriteJumpTarget(jump, 1, frustumTypeAddress + 5, codeAddress);

                return new Site { Address = frustumTypeAddress, Original = original, Patched = jump };
            }

            // The HUD finds the object under the mouse with a ray that starts at the camera and spreads out from there.
            // Without perspective the rays run side by side, so this moves the start and points the ray straight ahead
            private static Site CreateCursorRaySite()
            {
                const int reverseProject = 0x007682B0;
                const int getTransform = 0x00B22C80;
                const int rotate = 0x004361F0;

                // Replaces the call to reverseProject and works on the caller's variables: ebp-30h is the start of the ray,
                // ebp-48h the result (the direction) and ebp-3Ch is free at this point. edi is the camera
                var code = new byte[]
                {
                    0x83, 0xB9, 0xE0, 0x01, 0x00, 0x00, 0x01, // cmp dword ptr [ecx+1E0h], 1 (camera projection mode)
                    0x0F, 0x85, 0x00, 0x00, 0x00, 0x00,       // jne reverseProject
                    0xFF, 0x74, 0x24, 0x0C,                   // push [esp+0Ch] (y)
                    0xFF, 0x74, 0x24, 0x0C,                   // push [esp+0Ch] (x)
                    0xFF, 0x74, 0x24, 0x0C,                   // push [esp+0Ch] (result)
                    0xE8, 0x00, 0x00, 0x00, 0x00,             // call reverseProject, gives the point on the near plane
                    0x8B, 0xCF,                               // mov ecx, edi
                    0xE8, 0x00, 0x00, 0x00, 0x00,             // call getTransform
                    0x8D, 0x4D, 0xB8,                         // lea ecx, [ebp-48h]
                    0x51,                                     // push ecx
                    0x8D, 0x55, 0xC4,                         // lea edx, [ebp-3Ch]
                    0x52,                                     // push edx
                    0x8B, 0xC8,                               // mov ecx, eax
                    0xE8, 0x00, 0x00, 0x00, 0x00,             // call rotate
                    0xD9, 0x45, 0xD0,                         // fld [ebp-30h]
                    0xD8, 0x45, 0xC4,                         // fadd [ebp-3Ch]
                    0xD9, 0x5D, 0xD0,                         // fstp [ebp-30h]
                    0xD9, 0x45, 0xD4,                         // fld [ebp-2Ch]
                    0xD8, 0x45, 0xC8,                         // fadd [ebp-38h]
                    0xD9, 0x5D, 0xD4,                         // fstp [ebp-2Ch]
                    0xD9, 0x45, 0xD8,                         // fld [ebp-28h]
                    0xD8, 0x45, 0xCC,                         // fadd [ebp-34h]
                    0xD9, 0x5D, 0xD8,                         // fstp [ebp-28h]
                    0x33, 0xC0,                               // xor eax, eax
                    0x89, 0x45, 0xB8,                         // mov [ebp-48h], eax
                    0x89, 0x45, 0xBC,                         // mov [ebp-44h], eax
                    0xC7, 0x45, 0xC0, 0x00, 0x00, 0x80, 0x3F, // mov [ebp-40h], 1.0f
                    0xC2, 0x0C, 0x00                          // ret 0Ch
                };

                int codeAddress = AllocateCode(code.Length);
                WriteJumpTarget(code, 9, codeAddress + 13, reverseProject);
                WriteJumpTarget(code, 26, codeAddress + 30, reverseProject);
                WriteJumpTarget(code, 33, codeAddress + 37, getTransform);
                WriteJumpTarget(code, 48, codeAddress + 52, rotate);
                Marshal.Copy(code, 0, (IntPtr)codeAddress, code.Length);

                var original = new byte[] { 0xE8, 0x04, 0x2A, 0xB9, 0xFF }; // call reverseProject
                var call = new byte[] { 0xE8, 0x00, 0x00, 0x00, 0x00 };
                WriteJumpTarget(call, 1, cursorRayAddress + 5, codeAddress);

                return new Site { Address = cursorRayAddress, Original = original, Patched = call };
            }

            // Never freed, it's made once per session
            private static int AllocateCode(int size)
            {
                IntPtr memory = VirtualAlloc(IntPtr.Zero, (UIntPtr)size, memCommitReserve, pageExecuteReadWrite);
                if (memory == IntPtr.Zero)
                {
                    throw new InvalidOperationException("can't allocate memory");
                }

                return memory.ToInt32();
            }

            private static void WriteJumpTarget(byte[] code, int offset, int nextInstruction, int target)
            {
                BitConverter.GetBytes(unchecked(target - nextInstruction)).CopyTo(code, offset);
            }

            private static bool Matches(int address, byte[] expected)
            {
                // Unlike Marshal.Copy this fails instead of crashing if there's nothing at the address
                var bytes = new byte[expected.Length];
                if (!ReadProcessMemory(GetCurrentProcess(), (IntPtr)address, bytes, (UIntPtr)bytes.Length, IntPtr.Zero))
                {
                    return false;
                }

                for (int i = 0; i < bytes.Length; i++)
                {
                    if (bytes[i] != expected[i])
                    {
                        return false;
                    }
                }

                return true;
            }

            private static bool Write(int address, byte[] bytes)
            {
                var pointer = (IntPtr)address;
                var size = (UIntPtr)bytes.Length;
                if (!VirtualProtect(pointer, size, pageExecuteReadWrite, out uint oldProtect))
                {
                    return false;
                }

                Marshal.Copy(bytes, 0, pointer, bytes.Length);
                VirtualProtect(pointer, size, oldProtect, out _);
                FlushInstructionCache(GetCurrentProcess(), pointer, size);
                return true;
            }

            [DllImport("kernel32.dll")]
            private static extern IntPtr GetCurrentProcess();

            [DllImport("kernel32.dll")]
            private static extern bool ReadProcessMemory(IntPtr process, IntPtr address, byte[] buffer, UIntPtr size, IntPtr bytesRead);

            [DllImport("kernel32.dll")]
            private static extern IntPtr VirtualAlloc(IntPtr address, UIntPtr size, uint allocationType, uint protect);

            [DllImport("kernel32.dll")]
            private static extern bool VirtualProtect(IntPtr address, UIntPtr size, uint newProtect, out uint oldProtect);

            [DllImport("kernel32.dll")]
            private static extern bool FlushInstructionCache(IntPtr process, IntPtr address, UIntPtr size);
        }
    }
}
