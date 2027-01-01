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

// Renders a single client object into a separate window, using the same camera/light setup as the
// client's own CuiWidget3dObjectViewer. Standalone DLL (no UtinniCore.lib), so it works with any core build.
// All addresses are for the stock SWGEmu.exe (see preview-viewer-research.md), other clients are refused at install.

#include <windows.h>
#include <d3d9.h>
#include <cfloat>
#include <cmath>
#include <cstdint>
#include <cstdio>
#include <cstring>
#include <mutex>

extern "C" IMAGE_DOS_HEADER __ImageBase;

namespace
{
using pNew = void* (__cdecl*)(size_t size);
using pObjectListCameraCtor = void* (__thiscall*)(void* mem, int maxObjectLists);
using pObjectListCameraAddList = void(__thiscall*)(void* camera, void* objectList);
using pCameraSetViewport = void(__thiscall*)(void* camera, int x, int y, int width, int height);
using pCameraSetFloat = void(__thiscall*)(void* camera, float value);
using pCameraRenderScene = void(__thiscall*)(const void* camera);
using pObjectListCtor = void* (__thiscall*)(void* mem, int initialSize);
using pObjectListAdd = void(__thiscall*)(void* objectList, void* object);
using pObjectListRemove = void(__thiscall*)(void* objectList, const void* object);
using pLightCtor = void* (__thiscall*)(void* mem, int type, const float* argb);
using pObjectSetTransform = void(__thiscall*)(void* object, const float* transform);
using pClearViewport = void(__cdecl*)(bool clearColor, uint32_t argb, bool clearDepth, float depth, bool clearStencil, uint32_t stencil);
using pBeginScene = void(__cdecl*)(); // UtinniCore's hook returns nothing, so there's no usable result
using pEndScene = void(__cdecl*)();
using pPresentWindow = bool(__cdecl*)(HWND hwnd, int width, int height);
using pGetInt = int(__cdecl*)();
using pGetExtent = const uint8_t* (__thiscall*)(const void* appearance);
using pAlter = float(__thiscall*)(void* appearance, float elapsedSeconds); // Returns a float on the x87 stack, it must be popped
using pAddCallback = void(__cdecl*)(void (*func)());
using pTreeFileExists = bool(__cdecl*)(const char* filename);
using pFetchAppearanceTemplate = const void*(__cdecl*)(const char* filename);
using pGetName = const char*(__cdecl*)();
using pGetPlayerCreature = void*(__cdecl*)();
using pSetLookAtTarget = void(__thiscall*)(void* creature, const int64_t& networkId);
using pTreeFileOpen = void* (__cdecl*)(const char* filename, int priorityType, bool allowFail);
using pArrayDelete = void(__cdecl*)(void* memory);
using pFileLength = int(__thiscall*)(void* file);
using pFileReadEntireAndClose = uint8_t* (__thiscall*)(void* file);
using pFileDestroy = void(__thiscall*)(void* file, int shouldFree);

// The game's own std::string
struct GameString
{
    const char* begin;
    const char* end;
    const char* capacity;
};
using pCustomizationCallback = void(__cdecl*)(const GameString& name, void* variable, void* context);
using pFetchCustomizationData = void* (__thiscall*)(void* object);
using pReleaseCustomizationData = void(__thiscall*)(void* customizationData);
using pIterateCustomization = void(__thiscall*)(const void* customizationData, pCustomizationCallback callback, void* context, bool includeMounted);
using pVariableGetValue = int(__thiscall*)(const void* variable);
using pVariableSetValue = void(__thiscall*)(void* variable, int value);
using pVariableGetRange = void(__thiscall*)(const void* variable, int& minimum, int& maximumExclusive);
using pTemplateAddCustomization = void(__thiscall*)(const void* objectTemplate, void* object, bool isSkeletal); // None of the functions below use the bool

const pNew allocate = (pNew)0x00AC15C0;
const pObjectListCameraCtor objectListCameraCtor = (pObjectListCameraCtor)0x0078FED0;
const pObjectListCameraAddList objectListCameraAddList = (pObjectListCameraAddList)0x00790040;
const pCameraSetViewport cameraSetViewport = (pCameraSetViewport)0x00767E90;
const pCameraSetFloat cameraSetNearPlane = (pCameraSetFloat)0x00767EC0;
const pCameraSetFloat cameraSetFarPlane = (pCameraSetFloat)0x00767EE0;
const pCameraSetFloat cameraSetHorizontalFov = (pCameraSetFloat)0x00767F00;
const pCameraRenderScene cameraRenderScene = (pCameraRenderScene)0x007685F0;
const pObjectListCtor objectListCtor = (pObjectListCtor)0x00B3EE90;
const pObjectListAdd objectListAdd = (pObjectListAdd)0x00B3F0D0;
const pObjectListRemove objectListRemove = (pObjectListRemove)0x00B3F1C0;
const pLightCtor lightCtor = (pLightCtor)0x0076D500;
const pObjectSetTransform objectSetTransform = (pObjectSetTransform)0x00B22CC0;
const pClearViewport clearViewport = (pClearViewport)0x007558C0;
const pBeginScene beginScene = (pBeginScene)0x00755730;
const pEndScene endScene = (pEndScene)0x00755740;
const pGetInt getRenderTargetWidth = (pGetInt)0x00754DB0;
const pGetInt getRenderTargetHeight = (pGetInt)0x00754DC0;
const pTreeFileExists treeFileExists = (pTreeFileExists)0x00A93030;
const pGetName getDefaultAppearanceTemplateName = (pGetName)0x00B262D0;
const pGetPlayerCreature getPlayerCreature = (pGetPlayerCreature)0x00425200;
const pSetLookAtTarget setLookAtTarget = (pSetLookAtTarget)0x00434AB0; // UtinniCore hooks it to fire its target callbacks
const pTreeFileOpen treeFileOpen = (pTreeFileOpen)0x00A931E0;
const pArrayDelete gameArrayDelete = (pArrayDelete)0x00AC1660; // The game's operator delete[], its buffers come from its own heap

// Customization, the colors, shapes and textures an object can be changed to
const pFetchCustomizationData fetchCustomizationData = (pFetchCustomizationData)0x0063F8D0; // Null when the object has none, release it otherwise
const pReleaseCustomizationData releaseCustomizationData = (pReleaseCustomizationData)0x00B33780;
const pIterateCustomization iterateCustomization = (pIterateCustomization)0x00B32990;
const uintptr_t paletteVariableVtbl = 0x015EC920;
const uintptr_t rangedIntVariableVtbl = 0x015EC8C4;
const int variableGetValueVtblIndex = 7;
const int variableSetValueVtblIndex = 8;
const int variableGetRangeVtblIndex = 9;
const int paletteVariablePaletteOffset = 0x10;
const int paletteColorsOffset = 0x14; // Pointer to a vector of colors

// SharedTangibleObjectTemplate and everything below it has this virtual function, other templates have unrelated data there
const int templateAddCustomizationVtblIndex = 17;
const uintptr_t templateAddCustomizationFunctions[] =
{
    0x01226080, // Tangible objects, also buildings, installations, weapons and vehicles
    0x011AD410, // Creatures
    0x011CF790  // Ships
};

// AbstractFile virtual functions
const int fileDestroyVtblIndex = 0;
const int fileLengthVtblIndex = 2;
const int fileReadEntireAndCloseVtblIndex = 9;

// AppearanceTemplateList's internal fetch. Its public wrapper swaps a missing file for the default appearance,
// but .apt redirectors call this directly with their target, and a missing target is fatal. Hooked to do the same swap
const uintptr_t fetchAppearanceTemplateAddress = 0x00B263C0;
const int fetchAppearanceTemplatePrologueSize = 5; // push ebp; mov ebp, esp; push -1
const uint8_t fetchAppearanceTemplatePrologue[fetchAppearanceTemplatePrologueSize] = { 0x55, 0x8B, 0xEC, 0x6A, 0xFF };

// Graphics::presentWindow (0x00755810) only forwards to this Gl_api slot. UtinniCore's 5 byte detour on it
// splits an instruction, so its trampoline crashes; call the slot directly instead
void* const* const* const glApi = (void* const* const*)0x01922E6C;
const int glApiPresentWindowOffset = 0x90;

const float* const solidWhite = (const float*)0x019459FC;
const int* const frameNumber = (const int*)0x019468B0;
const float ambientColor[4] = { 1.0f, 0.35f, 0.35f, 0.35f }; // a, r, g, b

// Start of functions UtinniCore doesn't hook, taken from the stock SWGEmu.exe. Any other build won't match
struct CodeSignature
{
    uintptr_t address;
    uint8_t bytes[12];
};

const CodeSignature clientSignatures[] =
{
    { 0x0078FED0, { 0x55, 0x8B, 0xEC, 0x6A, 0xFF, 0x68, 0x90, 0x40, 0x46, 0x01, 0x64, 0xA1 } }, // ObjectListCamera ctor
    { 0x0076D500, { 0x55, 0x8B, 0xEC, 0x6A, 0xFF, 0x68, 0x58, 0x21, 0x46, 0x01, 0x64, 0xA1 } }, // Light ctor
    { 0x007685F0, { 0x56, 0x8B, 0xF1, 0xE8, 0xD8, 0x9C, 0x3B, 0x00, 0x84, 0xC0, 0x74, 0x16 } }, // Camera::renderScene
    { 0x00B3F0D0, { 0x55, 0x8B, 0xEC, 0x83, 0xEC, 0x08, 0x56, 0x8B, 0x71, 0x04, 0x8B, 0x46 } }, // ObjectList::addObject
    { 0x00B3F1C0, { 0x55, 0x8B, 0xEC, 0x51, 0x56, 0x57, 0x8B, 0x7D, 0x08, 0x8D, 0x45, 0xFC } }, // ObjectList::removeObject
    { 0x00B22CC0, { 0x55, 0x8B, 0xEC, 0x83, 0xEC, 0x6C, 0x53, 0x56, 0x57, 0x8B, 0xD9, 0xE8 } }, // Object::setTransform_o2p
    { 0x00754DB0, { 0xA1, 0x64, 0x2E, 0x92, 0x01, 0xC3, 0x90, 0x90, 0x90, 0x90, 0x90, 0x90 } }, // Graphics::getCurrentRenderTargetWidth
    { 0x007C8AD0, { 0x55, 0x8B, 0xEC, 0x56, 0x57, 0x8B, 0x7D, 0x08, 0x8B, 0xF1, 0x8B, 0x4E } }, // SkeletalAppearance2::alter
    { 0x00B2C270, { 0xE8, 0xAB, 0x02, 0x00, 0x00, 0x84, 0xC0, 0x74, 0x09, 0xD9, 0x05, 0xC0 } }, // Appearance::alter
    { 0x00A93030, { 0x55, 0x8B, 0xEC, 0x81, 0xEC, 0x00, 0x02, 0x00, 0x00, 0x8B, 0x45, 0x08 } }, // TreeFile::exists
    { 0x00B263C0, { 0x55, 0x8B, 0xEC, 0x6A, 0xFF, 0x68, 0x21, 0xE1, 0x4C, 0x01, 0x64, 0xA1 } }, // AppearanceTemplateList internal fetch
    { 0x00B262D0, { 0xA1, 0xD4, 0xC2, 0x5E, 0x01, 0xC3, 0x90, 0x90, 0x90, 0x90, 0x90, 0x90 } }, // AppearanceTemplateList::getDefaultAppearanceTemplateName
    { 0x00425200, { 0xA1, 0x5C, 0x88, 0x90, 0x01, 0x56, 0x6A, 0x00, 0x68, 0x2C, 0x91, 0x86 } }, // Game::getPlayerCreature
    { 0x00434ADF, { 0x56, 0x57, 0x8B, 0xF1, 0xE8, 0x58, 0x06, 0xFF, 0xFF, 0x3B, 0xC6, 0x8B } }, // CreatureObject::setLookAtTarget, past the prologue UtinniCore hooks
    { 0x00A931E0, { 0x55, 0x8B, 0xEC, 0x81, 0xEC, 0x04, 0x02, 0x00, 0x00, 0x8B, 0x45, 0x08 } }, // TreeFile::open
    { 0x00AC1660, { 0x55, 0x8B, 0xEC, 0x8B, 0x45, 0x08, 0x85, 0xC0, 0x74, 0x0B, 0x6A, 0x01 } }, // operator delete[]
};

// Checked on their own, so a mismatch only turns customization off
const CodeSignature customizationSignatures[] =
{
    { 0x0063F8D0, { 0x55, 0x8B, 0xEC, 0x51, 0x56, 0x8B, 0xF1, 0xE8, 0x94, 0x9F, 0x4F, 0x00 } }, // fetchCustomizationData
    { 0x00B33780, { 0x56, 0x8B, 0xF1, 0x8B, 0x0E, 0x49, 0x8B, 0xC1, 0x83, 0xF8, 0x01, 0x89 } }, // CustomizationData::release
    { 0x00B32990, { 0x55, 0x8B, 0xEC, 0x6A, 0xFF, 0x68, 0xD0, 0xEC, 0x4C, 0x01, 0x64, 0xA1 } }, // CustomizationData::iterateOverVariables
};

// Checked on their own, so a mismatch only turns the extent and collision display off
const CodeSignature shapeSignatures[] =
{
    { 0x01260E40, { 0x55, 0x8B, 0xEC, 0x6A, 0xFF, 0x68, 0x5B, 0x11, 0x5C, 0x01, 0x64, 0xA1 } }, // CollisionProperty::updateExtents
    { 0x012723A0, { 0x55, 0x8B, 0xEC, 0x56, 0x8B, 0x71, 0x34, 0x8B, 0x16, 0x8B, 0x4E, 0x04 } }, // FloorMesh triangle getter
    { 0x00ABCA50, { 0x8B, 0x41, 0x08, 0xC3, 0x90, 0x90, 0x90, 0x90, 0x90, 0x90, 0x90, 0x90 } }, // IndexedTriangleList::getVertices
    { 0x00B2B9D0, { 0x8B, 0xC1, 0x8B, 0x48, 0x20, 0x85, 0xC9, 0x74, 0x17, 0x8B, 0x40, 0x24 } }, // CellProperty::getCollisionExtent
    { 0x00B2BA00, { 0x8B, 0x41, 0x34, 0x85, 0xC0, 0x74, 0x0E, 0x8B, 0x40, 0x14, 0x85, 0xC0 } }, // CellProperty floor's path graph getter
    { 0x00B47C00, { 0x55, 0x8B, 0xEC, 0x8B, 0x41, 0x2C, 0x8B, 0x08, 0x8B, 0x55, 0x08, 0x8B } }, // PortalPropertyTemplate::getCell
};

const int objectAppearanceOffset = 0x28;
const int objectNetworkIdOffset = 0x20;
const int extentSphereCenterOffset = 0x08;
const int extentSphereRadiusOffset = 0x14;
const int appearanceGetExtentVtblIndex = 5;
const int appearanceAlterVtblIndex = 8;
const float maxAlterSeconds = 0.1f;

// Some particle effects hand parts of themselves to the world, where the main camera draws them around the
// preview object. The preview lives far below the world to keep that out of sight
const float previewOffset[3] = { 0.0f, -10000.0f, 0.0f };

const float horizontalFov = 0.8f;
const float spinSpeed = 0.6f; // radians per second
const uint32_t backgroundColor = 0xFF282828;
const float maxPitch = 1.5f;
const float minZoom = 0.2f;
const float maxZoom = 5.0f;
const float minRadius = 0.01f;
const float maxRadius = 16000.0f; // About the size of a planet's terrain, anything bigger is bad extent data

// Results of tjtPreviewFileExists
enum FileExistsResult
{
    fileMissing = 0,
    fileFound = 1,
    fileUnknown = -1 // Unsupported client, nothing was checked
};

// Results of tjtPreviewReadFile below 0, otherwise it returns the file's length
enum ReadFileResult
{
    readFileMissing = -1,
    readFileUnsupported = -2 // Unsupported client, nothing was read
};

// Results of tjtPreviewSelectObject
enum SelectResult
{
    selectFailed = 0,
    selectOk = 1,
    selectUnsupported = -1 // Unsupported client, nothing was done
};

// Results of tjtPreviewGetCustomization below 0, otherwise it returns the number of options
enum CustomizationResult
{
    customizationFailed = -1,
    customizationUnsupported = -2 // Unsupported client, nothing was read
};

// Results of tjtPreviewInstall
enum InstallResult
{
    installOk = 0,
    installMissingCoreExports = 1,
    installUnsupportedClient = 2
};

// Read by the UI through tjtPreviewGetStatus
enum Status
{
    statusIdle = 0,         // Nothing to show
    statusRendering = 1,
    statusNoAppearance = 2, // The object has nothing to draw
    statusFaulted = 3       // Drawing the object crashed, it's skipped until a new one is set
};

std::mutex viewMutex; // Guards the window target and view state, both are set from the UI thread
HWND targetHwnd = nullptr;
int targetWidth = 0;
int targetHeight = 0;
float yaw = 0.0f;
float pitch = 0.0f;
float zoom = 1.0f;
bool autoSpin = true;
ULONGLONG lastTick = 0;

// Game thread only
void* camera = nullptr;
void* objectList = nullptr;
void* previewObject = nullptr;
bool isRendering = false;
bool isInstalled = false;
int sceneDepth = 0; // Graphics::beginScene/endScene pairs currently open
int lastRenderedFrame = -1;
volatile LONG status = statusIdle;

// Steps of the render pass that have to be undone if it faults part way through
bool isSceneOpen = false;
bool isObjectInList = false;

int loggedErrors = 0;
const int maxLoggedErrors = 50;

// Problems only, written to TjtPreview.log next to the DLL. The appearance guard calls it from loader threads too
std::mutex logMutex;
void logError(const char* text, uintptr_t value = 0)
{
    std::lock_guard<std::mutex> lock(logMutex);
    if (loggedErrors >= maxLoggedErrors)
    {
        return;
    }

    char path[MAX_PATH];
    const DWORD length = GetModuleFileNameA((HMODULE)&__ImageBase, path, MAX_PATH);
    if (length < 4 || length >= MAX_PATH - 1)
    {
        return;
    }
    strcpy_s(path + length - 4, 5, ".log");

    FILE* file = nullptr;
    if (fopen_s(&file, path, loggedErrors == 0 ? "w" : "a") != 0 || file == nullptr)
    {
        return;
    }

    ++loggedErrors;
    SYSTEMTIME time;
    GetLocalTime(&time);
    fprintf(file, "%02d:%02d:%02d  %s 0x%08X\n", time.wHour, time.wMinute, time.wSecond, text, (unsigned)value);
    fclose(file);
}

int faultFilter(DWORD code)
{
    switch (code)
    {
    case EXCEPTION_ACCESS_VIOLATION:
    case EXCEPTION_ARRAY_BOUNDS_EXCEEDED:
    case EXCEPTION_DATATYPE_MISALIGNMENT:
    case EXCEPTION_FLT_DIVIDE_BY_ZERO:
    case EXCEPTION_FLT_INVALID_OPERATION:
    case EXCEPTION_ILLEGAL_INSTRUCTION:
    case EXCEPTION_IN_PAGE_ERROR:
    case EXCEPTION_INT_DIVIDE_BY_ZERO:
    case EXCEPTION_PRIV_INSTRUCTION:
        return EXCEPTION_EXECUTE_HANDLER;
    default:
        return EXCEPTION_CONTINUE_SEARCH;
    }
}

// Another plugin (or TJT itself) may have already put a 5 byte jump over the start of a function.
// The rest of the signature still has to match, so a different client build is still caught
bool isHookedSignature(const CodeSignature& signature)
{
    const uint8_t* code = (const uint8_t*)signature.address;
    return code[0] == 0xE9 && memcmp(code + 5, signature.bytes + 5, sizeof(signature.bytes) - 5) == 0;
}

bool matchesSignature(const CodeSignature& signature)
{
    __try
    {
        if (memcmp((const void*)signature.address, signature.bytes, sizeof(signature.bytes)) != 0 && !isHookedSignature(signature))
        {
            logError("unsupported client, code differs at", signature.address);
            return false;
        }
    }
    __except (EXCEPTION_EXECUTE_HANDLER)
    {
        logError("unsupported client, unreadable code at", signature.address);
        return false;
    }

    return true;
}

bool isClientSupported()
{
    for (const CodeSignature& signature : clientSignatures)
    {
        if (!matchesSignature(signature))
        {
            return false;
        }
    }

    return true;
}

void createCamera()
{
    camera = objectListCameraCtor(allocate(0x210), 1);
    cameraSetNearPlane(camera, 0.01f);

    objectList = objectListCtor(allocate(0xC), 10);
    objectListCameraAddList(camera, objectList);

    // Lights are switched on/off by the camera itself while it draws, they never need to be in the world
    objectListAdd(objectList, lightCtor(allocate(0x128), 1, solidWhite)); // parallel
    objectListAdd(objectList, lightCtor(allocate(0x128), 0, ambientColor)); // ambient
}

// Pitch (around X) applied after yaw (around Y), positioned so the given local point ends up at previewOffset
void setTransform(void* object, float yawRadians, float pitchRadians, float centerX, float centerY, float centerZ)
{
    const float cy = cosf(yawRadians);
    const float sy = sinf(yawRadians);
    const float cp = cosf(pitchRadians);
    const float sp = sinf(pitchRadians);

    const float r[3][3] =
    {
        { cy,       0.0f, sy       },
        { sp * sy,  cp,   -sp * cy },
        { -cp * sy, sp,   cp * cy  }
    };

    float transform[3][4];
    for (int i = 0; i < 3; ++i)
    {
        transform[i][0] = r[i][0];
        transform[i][1] = r[i][1];
        transform[i][2] = r[i][2];
        transform[i][3] = previewOffset[i] - (r[i][0] * centerX + r[i][1] * centerY + r[i][2] * centerZ);
    }

    objectSetTransform(object, &transform[0][0]);
}

bool isSane(float value, float limit)
{
    return std::isfinite(value) && fabsf(value) <= limit;
}

struct RenderJob
{
    HWND hwnd;
    int width;
    int height;
    float yaw;
    float pitch;
    float zoom;
    float elapsedSeconds;
};

void renderPass(const RenderJob& job)
{
    if (camera == nullptr)
    {
        createCamera();
    }

    float centerX = 0.0f;
    float centerY = 0.0f;
    float centerZ = 0.0f;
    float radius = 1.0f;

    uint8_t* appearance = *(uint8_t**)((uint8_t*)previewObject + objectAppearanceOffset);
    if (appearance != nullptr)
    {
        // The object is never in the world, so nothing else alters it. Skeletal appearances (creatures)
        // only build their skeleton and mesh while being altered, without this they draw nothing
        const auto alter = (pAlter)(*(void***)appearance)[appearanceAlterVtblIndex];
        alter(appearance, job.elapsedSeconds);

        const auto getExtent = (pGetExtent)(*(void***)appearance)[appearanceGetExtentVtblIndex];
        const uint8_t* extent = getExtent(appearance);
        if (extent != nullptr)
        {
            centerX = *(const float*)(extent + extentSphereCenterOffset);
            centerY = *(const float*)(extent + extentSphereCenterOffset + 4);
            centerZ = *(const float*)(extent + extentSphereCenterOffset + 8);
            radius = *(const float*)(extent + extentSphereRadiusOffset);
        }
    }

    // Some templates carry empty or garbage extents, fall back to a 1 m sphere around the origin
    if (!isSane(centerX, maxRadius) || !isSane(centerY, maxRadius) || !isSane(centerZ, maxRadius) || !isSane(radius, maxRadius) || radius < minRadius)
    {
        centerX = 0.0f;
        centerY = 0.0f;
        centerZ = 0.0f;
        radius = 1.0f;
    }

    // Spin the object around its own extent center, which stays at previewOffset
    setTransform(previewObject, job.yaw, job.pitch, centerX, centerY, centerZ);

    // Back the camera off along -Z until the extent sphere fits both ways
    const float verticalFov = 2.0f * atanf(tanf(horizontalFov / 2.0f) * (float)job.height / (float)job.width);
    const float fitFov = min(horizontalFov, verticalFov);
    const float distance = radius / sinf(fitFov / 2.0f) * 1.05f * job.zoom;

    setTransform(camera, 0.0f, 0.0f, 0.0f, 0.0f, distance);
    cameraSetViewport(camera, 0, 0, job.width, job.height);
    cameraSetHorizontalFov(camera, horizontalFov);
    cameraSetNearPlane(camera, max(0.01f, (distance - radius) * 0.5f));
    cameraSetFarPlane(camera, distance + radius * 2.0f + 1.0f);

    // The client fatals on its own if beginScene fails, so the scene is always open here and must be ended
    beginScene();
    isSceneOpen = true;
    clearViewport(true, backgroundColor, true, 1.0f, true, 0);

    if (appearance != nullptr)
    {
        objectListAdd(objectList, previewObject);
        isObjectInList = true;
        cameraRenderScene(camera);
        objectListRemove(objectList, previewObject);
        isObjectInList = false;
    }

    isSceneOpen = false;
    endScene();

    // Gl_api::presentWindow
    const auto present = (pPresentWindow)(*glApi)[glApiPresentWindowOffset / sizeof(void*)];
    present(job.hwnd, job.width, job.height);

    InterlockedExchange(&status, appearance != nullptr ? statusRendering : statusNoAppearance);
}

// Puts the renderer back the way the game expects it after renderPass faulted part way through
void recoverFromFault()
{
    if (isObjectInList)
    {
        isObjectInList = false;
        __try
        {
            objectListRemove(objectList, previewObject);
        }
        __except (EXCEPTION_EXECUTE_HANDLER)
        {
            // The list can't be trusted any more, start over with a new camera next time (the old one is leaked)
            logError("failed to remove the object from the preview list");
            camera = nullptr;
            objectList = nullptr;
        }
    }

    if (isSceneOpen)
    {
        isSceneOpen = false;
        __try
        {
            endScene();
        }
        __except (EXCEPTION_EXECUTE_HANDLER)
        {
            logError("failed to end the preview scene");
        }
    }
}

// Returns false if the pass faulted, the object is then skipped until a new one is set
bool guardedRenderPass(const RenderJob& job)
{
    __try
    {
        renderPass(job);
        return true;
    }
    __except (faultFilter(GetExceptionCode()))
    {
        logError("render faulted, exception", GetExceptionCode());
        recoverFromFault();
        return false;
    }
}

void render()
{
    if (isRendering || previewObject == nullptr || status == statusFaulted)
    {
        return;
    }

    RenderJob job;
    {
        std::lock_guard<std::mutex> lock(viewMutex);
        job.hwnd = targetHwnd;
        job.width = targetWidth;
        job.height = targetHeight;

        // Capped so a long hitch doesn't make it jump
        const ULONGLONG tick = GetTickCount64();
        job.elapsedSeconds = lastTick != 0 ? min((float)(tick - lastTick) / 1000.0f, maxAlterSeconds) : 0.0f;
        lastTick = tick;

        if (autoSpin)
        {
            yaw += job.elapsedSeconds * spinSpeed;
            yaw = fmodf(yaw, 6.2831853f);
        }

        job.yaw = yaw;
        job.pitch = pitch;
        job.zoom = zoom;
    }

    if (job.hwnd == nullptr || !IsWindow(job.hwnd) || !IsWindowVisible(job.hwnd) || IsIconic(GetAncestor(job.hwnd, GA_ROOT)))
    {
        return;
    }

    // The preview is copied out of the game's back buffer, so it can't be bigger than it
    job.width = min(job.width, getRenderTargetWidth());
    job.height = min(job.height, getRenderTargetHeight());
    if (job.width <= 0 || job.height <= 0)
    {
        return;
    }

    // Once per frame, the game can begin more than one scene
    if (sceneDepth != 0 || *frameNumber == lastRenderedFrame)
    {
        return;
    }
    lastRenderedFrame = *frameNumber;

    isRendering = true;
    if (!guardedRenderPass(job))
    {
        InterlockedExchange(&status, statusFaulted);
    }
    isRendering = false;
}

// Right before the game starts its frame is the one point the device is known to be outside a scene
void onPreBeginScene()
{
    render();
}

void onPostBeginScene()
{
    ++sceneDepth;
}

void onPostEndScene()
{
    // Can start at -1 if we were installed in the middle of a frame
    sceneDepth = max(0, sceneDepth - 1);
}
}

int guardedFileExists(const char* filename)
{
    __try
    {
        return treeFileExists(filename) ? fileFound : fileMissing;
    }
    __except (faultFilter(GetExceptionCode()))
    {
        logError("checking a file faulted, exception", GetExceptionCode());
        return fileUnknown;
    }
}

pFetchAppearanceTemplate originalFetchAppearanceTemplate = nullptr;
int loggedMissingAppearances = 0;

const void* __cdecl hkFetchAppearanceTemplate(const char* filename)
{
    if (filename != nullptr && filename[0] != '\0' && guardedFileExists(filename) == fileMissing)
    {
        if (loggedMissingAppearances < 10)
        {
            ++loggedMissingAppearances;
            char text[600];
            sprintf_s(text, "missing appearance file %s, using the default one", filename);
            logError(text);
        }
        filename = getDefaultAppearanceTemplateName();
    }

    return originalFetchAppearanceTemplate(filename);
}

// Game thread only, the client must already be checked. Safe to call again
void installAppearanceGuard()
{
    if (originalFetchAppearanceTemplate != nullptr)
    {
        return;
    }

    // Only one plugin may patch this function. If anything already has, copying its jump into the
    // trampoline would crash, so go without the guard
    if (memcmp((const void*)fetchAppearanceTemplateAddress, fetchAppearanceTemplatePrologue, fetchAppearanceTemplatePrologueSize) != 0)
    {
        logError("appearance fetch is already patched by something else, missing appearance guard is off");
        return;
    }

    // Trampoline: the replaced prologue, then a jump back to the rest of the function
    uint8_t* trampoline = (uint8_t*)VirtualAlloc(nullptr, 16, MEM_COMMIT | MEM_RESERVE, PAGE_EXECUTE_READWRITE);
    if (trampoline == nullptr)
    {
        logError("couldn't allocate the appearance guard");
        return;
    }
    memcpy(trampoline, (const void*)fetchAppearanceTemplateAddress, fetchAppearanceTemplatePrologueSize);
    trampoline[fetchAppearanceTemplatePrologueSize] = 0xE9;
    *(int32_t*)(trampoline + fetchAppearanceTemplatePrologueSize + 1) = (int32_t)((fetchAppearanceTemplateAddress + fetchAppearanceTemplatePrologueSize) - ((uintptr_t)trampoline + fetchAppearanceTemplatePrologueSize + 5));

    DWORD oldProtect;
    if (!VirtualProtect((void*)fetchAppearanceTemplateAddress, 8, PAGE_EXECUTE_READWRITE, &oldProtect))
    {
        logError("couldn't unprotect the appearance fetch");
        VirtualFree(trampoline, 0, MEM_RELEASE);
        return;
    }

    originalFetchAppearanceTemplate = (pFetchAppearanceTemplate)trampoline;

    // Loader threads may be inside this function, so swap the first 8 bytes (16 byte aligned) in one write
    volatile LONG64* target = (volatile LONG64*)fetchAppearanceTemplateAddress;
    LONG64 original = *target;
    LONG64 patched = original;
    uint8_t* patchedBytes = (uint8_t*)&patched;
    patchedBytes[0] = 0xE9;
    *(int32_t*)(patchedBytes + 1) = (int32_t)((uintptr_t)&hkFetchAppearanceTemplate - (fetchAppearanceTemplateAddress + 5));
    if (InterlockedCompareExchange64(target, patched, original) != original)
    {
        logError("appearance fetch changed while patching it, missing appearance guard is off");
    }

    VirtualProtect((void*)fetchAppearanceTemplateAddress, 8, oldProtect, &oldProtect);
    FlushInstructionCache(GetCurrentProcess(), (void*)fetchAppearanceTemplateAddress, 8);
}

int guardedSelectObject(const void* object)
{
    __try
    {
        void* player = getPlayerCreature();
        if (player == nullptr)
        {
            return selectFailed;
        }

        const int64_t noTarget = 0;
        setLookAtTarget(player, object != nullptr ? *(const int64_t*)((const uint8_t*)object + objectNetworkIdOffset) : noTarget);
        return selectOk;
    }
    __except (faultFilter(GetExceptionCode()))
    {
        logError("selecting an object faulted, exception", GetExceptionCode());
        return selectFailed;
    }
}

// Reads a file through the game's own file system, so its search order and patches apply
int guardedReadFile(const char* filename, uint8_t* buffer, int capacity)
{
    __try
    {
        void* file = treeFileOpen(filename, 1, true);
        if (file == nullptr)
        {
            return readFileMissing;
        }

        void* const* vtbl = *(void* const* const*)file;
        const int length = ((pFileLength)vtbl[fileLengthVtblIndex])(file);
        uint8_t* data = ((pFileReadEntireAndClose)vtbl[fileReadEntireAndCloseVtblIndex])(file);
        if (data != nullptr)
        {
            if (buffer != nullptr && length > 0)
            {
                memcpy(buffer, data, min(length, capacity));
            }
            gameArrayDelete(data);
        }
        ((pFileDestroy)vtbl[fileDestroyVtblIndex])(file, 1);

        return data != nullptr ? max(0, length) : readFileMissing;
    }
    __except (faultFilter(GetExceptionCode()))
    {
        logError("reading a file faulted, exception", GetExceptionCode());
        return readFileMissing;
    }
}

// Must match TjtPreview.CustomizationData in C#
struct CustomizationOption
{
    char name[96]; // Full path, for example /private/index_color_1
    int isColor;   // The value is an index into a palette
    int value;
    int minimum;
    int maximum; // Included
};
static_assert(sizeof(CustomizationOption) == 112, "Must match TjtPreview.CustomizationData in C#");

bool isPaletteVariable(const void* variable)
{
    return *(const uintptr_t*)variable == paletteVariableVtbl;
}

// There are other kinds of variables, which don't hold a plain number
bool isKnownVariable(const void* variable)
{
    return isPaletteVariable(variable) || *(const uintptr_t*)variable == rangedIntVariableVtbl;
}

struct CustomizationList
{
    CustomizationOption* options;
    int capacity;
    int count;
};

void __cdecl onListVariable(const GameString& name, void* variable, void* context)
{
    CustomizationList& list = *(CustomizationList*)context;
    const size_t length = name.end - name.begin;
    if (list.count >= list.capacity || length >= sizeof(CustomizationOption::name) || !isKnownVariable(variable))
    {
        return;
    }

    void* const* vtbl = *(void* const* const*)variable;
    int minimum = 0;
    int maximumExclusive = 0;
    ((pVariableGetRange)vtbl[variableGetRangeVtblIndex])(variable, minimum, maximumExclusive);
    if (maximumExclusive - 1 <= minimum)
    {
        return; // Only one value, so nothing to change
    }

    CustomizationOption& option = list.options[list.count++];
    memcpy(option.name, name.begin, length);
    option.name[length] = '\0';
    option.isColor = isPaletteVariable(variable) ? 1 : 0;
    option.value = ((pVariableGetValue)vtbl[variableGetValueVtblIndex])(variable);
    option.minimum = minimum;
    option.maximum = maximumExclusive - 1;
}

struct CustomizationSearch
{
    const char* name;
    size_t length;
    void* variable;
};

void __cdecl onFindVariable(const GameString& name, void* variable, void* context)
{
    CustomizationSearch& search = *(CustomizationSearch*)context;
    if ((size_t)(name.end - name.begin) == search.length && memcmp(name.begin, search.name, search.length) == 0 && isKnownVariable(variable))
    {
        search.variable = variable;
    }
}

// The object's own options only, not the ones a worn item borrows from its wearer
int guardedGetCustomization(void* object, CustomizationOption* options, int capacity)
{
    __try
    {
        void* data = fetchCustomizationData(object);
        if (data == nullptr)
        {
            return 0;
        }

        CustomizationList list = { options, capacity, 0 };
        iterateCustomization(data, &onListVariable, &list, false);
        releaseCustomizationData(data);
        return list.count;
    }
    __except (faultFilter(GetExceptionCode()))
    {
        logError("reading customization faulted, exception", GetExceptionCode());
        return customizationFailed;
    }
}

int guardedGetCustomizationColors(void* object, const char* name, uint32_t* colors, int capacity)
{
    __try
    {
        void* data = fetchCustomizationData(object);
        if (data == nullptr)
        {
            return 0;
        }

        int count = 0;
        CustomizationSearch search = { name, strlen(name), nullptr };
        iterateCustomization(data, &onFindVariable, &search, false);
        if (search.variable != nullptr && isPaletteVariable(search.variable))
        {
            const uint8_t* palette = *(const uint8_t* const*)((const uint8_t*)search.variable + paletteVariablePaletteOffset);
            const uint32_t* const* entries = palette != nullptr ? *(const uint32_t* const* const*)(palette + paletteColorsOffset) : nullptr;
            if (entries != nullptr)
            {
                count = max(0, min((int)(entries[1] - entries[0]), capacity));
                memcpy(colors, entries[0], count * sizeof(uint32_t));
            }
        }
        releaseCustomizationData(data);
        return count;
    }
    __except (faultFilter(GetExceptionCode()))
    {
        logError("reading a palette faulted, exception", GetExceptionCode());
        return 0;
    }
}

bool guardedSetCustomization(void* object, const char* name, int value)
{
    __try
    {
        void* data = fetchCustomizationData(object);
        if (data == nullptr)
        {
            return false;
        }

        CustomizationSearch search = { name, strlen(name), nullptr };
        iterateCustomization(data, &onFindVariable, &search, false);
        if (search.variable != nullptr)
        {
            // Ignores values out of range, and tells the object's appearance about the change
            void* const* vtbl = *(void* const* const*)search.variable;
            ((pVariableSetValue)vtbl[variableSetValueVtblIndex])(search.variable, value);
        }
        releaseCustomizationData(data);
        return search.variable != nullptr;
    }
    __except (faultFilter(GetExceptionCode()))
    {
        logError("changing customization faulted, exception", GetExceptionCode());
        return false;
    }
}

bool guardedAddCustomization(void* object, const void* objectTemplate)
{
    __try
    {
        void* const* vtbl = *(void* const* const*)objectTemplate;
        for (const uintptr_t function : templateAddCustomizationFunctions)
        {
            if ((uintptr_t)vtbl[templateAddCustomizationVtblIndex] == function)
            {
                ((pTemplateAddCustomization)function)(objectTemplate, object, false);
                return true;
            }
        }
        return false;
    }
    __except (faultFilter(GetExceptionCode()))
    {
        logError("adding customization faulted, exception", GetExceptionCode());
        return false;
    }
}

// Hidden object markers, drawn over the frame right before the game presents it.
// Game thread only, apart from the hovered/clicked ids the UI reads
struct MarkerData
{
    int64_t networkId;
    float x, y, z; // Snapshot position, used while the object isn't loaded
    int type;
    float range; // Sounds: full volume distance in meters, 0 for none
    int reserved;
};
static_assert(sizeof(MarkerData) == 32, "Must match TjtPreview.MarkerData in C#");

// tjtPreviewSetMarkerOptions flags
enum MarkerOption
{
    optionDrawMarkers = 1,
    optionClickToSelect = 2,
    optionSoundRanges = 4
};

enum MarkerType
{
    markerSound = 0,
    markerParticle = 1,
    markerFlora = 2,
    markerObject = 3
};

using pGetStatic = void* (__cdecl*)();
using pGetCurrentCamera = void* (__thiscall*)(void* groundScene);
using pGetObjectById = void* (__cdecl*)(const int64_t& networkId);
using pGetTransform = const float* (__thiscall*)(void* object); // Transform is float[3][4], position in the last column
using pGetDevice = IDirect3DDevice9* (__cdecl*)();
using pGetHwnd = HWND(__cdecl*)();
using pHasMouseHover = bool(__cdecl*)();
using pGlPresent = uint32_t(__cdecl*)();

pGetStatic getGroundScene = nullptr;
pGetCurrentCamera getCurrentCamera = nullptr;
pGetObjectById getObjectById = nullptr;
pGetTransform getTransformO2w = nullptr;
pGetDevice getDevice = nullptr;
pGetHwnd getClientHwnd = nullptr;
pHasMouseHover gizmoHasMouseHover = nullptr;
pGetStatic getPlayerLookAtTarget = nullptr;
pGlPresent originalGlPresent = nullptr;
pPresentWindow originalGlPresentWindow = nullptr;

// The frame ends in Graphics::present (0x00755800), or Graphics::presentWindow (0x00755810) when the game is
// hosted in another window like the editor's, both jumping straight through these
const int glApiPresentOffset = 0x8C;
const int cameraViewportOffset = 0xE0; // x, y, width, height, set by Camera::setViewport
const int cameraHorizontalFovOffset = 0x100; // Set by Camera::setHorizontalFieldOfView
const int cameraProjectionModeOffset = 0x1E0; // 1 is parallel, set by TJT's orthographic camera
const int cameraTopOffset = 0x1E8; // Meters from the center to the edges, only used by the parallel projection
const int cameraRightOffset = 0x1EC;

const int maxMarkers = 4096;
MarkerData markers[maxMarkers];
bool markerWasLoaded[maxMarkers]; // An object that leaves the world after it was in it was deleted, or went out of range
int markerCount = 0;
int markerOptions = optionDrawMarkers;

// World position of each marker this frame
struct MarkerWorld
{
    float x, y, z;
    bool isLoaded;
    bool isPresent; // False once a loaded object left the world
};
MarkerWorld markerWorld[maxMarkers];

struct CameraView
{
    float transform[12];
    int viewport[4]; // x, y, width, height
    bool isParallel;
    float halfX; // Half the view's size, at 1 m from the camera with perspective and at any distance without
    float halfY;
};

// This frame's camera
CameraView frameView;
bool hasFrameView = false;

struct ScreenMarker
{
    float x, y;
    int index;
    bool isLoaded;
};
ScreenMarker screenMarkers[maxMarkers];
int screenMarkerCount = 0;

const float markerSize = 6.0f; // Half width in pixels
const float markerHoverSize = 9.0f;
const float markerPickRadius = 10.0f;
const float clickSlop = 4.0f; // A press and release further apart than this is a drag
const int reselectFrames = 6; // The game's own click handling can run after ours and retarget, so hold it for a few frames

volatile LONG64 hoveredMarker = 0;
volatile LONG64 clickedMarker = 0;

bool wasButtonDown = false;
bool pressWasOnGizmo = false;
float pressX = 0.0f;
float pressY = 0.0f;
int64_t pendingSelect = 0;
int pendingSelectFrames = 0;
bool overlayFaulted = false;

// Clicking a hidden object in the world, when the game's own click didn't target anything
const int pickDelayFrames = 3; // Lets the game handle the click first
const float pickFallbackRadius = 1.0f; // Sounds and objects without a usable extent
const float pickMinRadius = 0.5f; // Keeps tiny particles clickable
const float pickMaxRadius = 64.0f; // Bad extent data shouldn't cover the screen
int64_t pressTargetId = 0;
int pickFramesLeft = 0;
float pickOrigin[3];
float pickDirection[3];

struct OverlayVertex
{
    float x, y, z, rhw;
    D3DCOLOR color;
};
const DWORD overlayFvf = D3DFVF_XYZRHW | D3DFVF_DIFFUSE;

// Up to 3 triangles per shape, an outline and the fill
const int maxShapeVertices = 9;
OverlayVertex overlayVertices[maxMarkers * maxShapeVertices * 2];

// Sound range rings, as a line list
const int ringSegments = 48;
const int maxRings = 256;
const float ringMaxNdc = 20.0f; // Rings reach well past the screen edge, but not to infinity
OverlayVertex ringVertices[maxRings * ringSegments * 2];

int addShape(OverlayVertex* out, int type, float cx, float cy, float size, D3DCOLOR color)
{
    auto v = [&](int i, float x, float y) { out[i] = { cx + x, cy + y, 0.0f, 1.0f, color }; };
    switch (type)
    {
    case markerSound: // Diamond
        v(0, 0, -size); v(1, size, 0); v(2, 0, size);
        v(3, 0, -size); v(4, 0, size); v(5, -size, 0);
        return 6;
    case markerParticle: // Square
        size *= 0.8f;
        v(0, -size, -size); v(1, size, -size); v(2, size, size);
        v(3, -size, -size); v(4, size, size); v(5, -size, size);
        return 6;
    case markerObject: // Triangle pointing down, like a map pin
        v(0, -size, -size * 0.8f); v(1, size, -size * 0.8f); v(2, 0, size * 1.1f);
        return 3;
    default: // Triangle pointing up, like a tree
        v(0, 0, -size * 1.1f); v(1, size, size * 0.8f); v(2, -size, size * 0.8f);
        return 3;
    }
}

D3DCOLOR markerColor(int type, bool isLoaded)
{
    const DWORD alpha = isLoaded ? 0xFF : 0x70; // Unloaded ones are too far away to be picked
    switch (type)
    {
    case markerSound: return D3DCOLOR_ARGB(alpha, 0x40, 0xA0, 0xFF);
    case markerParticle: return D3DCOLOR_ARGB(alpha, 0xFF, 0x90, 0x20);
    case markerObject: return D3DCOLOR_ARGB(alpha, 0xC0, 0x80, 0xFF);
    default: return D3DCOLOR_ARGB(alpha, 0x50, 0xE0, 0x50);
    }
}

// Camera space to render target pixels, false when it's behind the camera or further off screen than maxNdc
bool projectToScreen(const CameraView& view, float wx, float wy, float wz, float& sx, float& sy, float maxNdc = 1.05f)
{
    const float* t = view.transform;
    const float dx = wx - t[3];
    const float dy = wy - t[7];
    const float dz = wz - t[11];

    // The inverse of the camera's rotation is its transpose
    const float cx = t[0] * dx + t[4] * dy + t[8] * dz;
    const float cy = t[1] * dx + t[5] * dy + t[9] * dz;
    const float cz = t[2] * dx + t[6] * dy + t[10] * dz;
    if (cz < 0.1f)
    {
        return false;
    }

    const float depth = view.isParallel ? 1.0f : cz;
    const float ndcX = cx / (depth * view.halfX);
    const float ndcY = cy / (depth * view.halfY);
    if (fabsf(ndcX) > maxNdc || fabsf(ndcY) > maxNdc)
    {
        return false;
    }

    sx = (float)view.viewport[0] + (ndcX * 0.5f + 0.5f) * (float)view.viewport[2];
    sy = (float)view.viewport[1] + (0.5f - ndcY * 0.5f) * (float)view.viewport[3];
    return true;
}

// The ray through a render target pixel, the inverse of projectToScreen
void screenToRay(const CameraView& view, float sx, float sy, float* origin, float* direction)
{
    const float* t = view.transform;
    const float x = ((sx - (float)view.viewport[0]) / (float)view.viewport[2] * 2.0f - 1.0f) * view.halfX;
    const float y = (1.0f - (sy - (float)view.viewport[1]) / (float)view.viewport[3] * 2.0f) * view.halfY;

    // With perspective the rays spread out from the camera, without it they start side by side
    float length = 0.0f;
    for (int i = 0; i < 3; ++i)
    {
        const float* row = t + i * 4;
        const float offset = row[0] * x + row[1] * y;
        origin[i] = view.isParallel ? row[3] + offset : row[3];
        direction[i] = view.isParallel ? row[2] : row[2] + offset;
        length += direction[i] * direction[i];
    }

    length = sqrtf(length);
    for (int i = 0; i < 3; ++i)
    {
        direction[i] /= length;
    }
}

// False when the camera has nothing usable
bool readCameraView(void* camera, CameraView& view)
{
    const uint8_t* data = (const uint8_t*)camera;
    const float* transform = getTransformO2w(camera);
    if (transform == nullptr)
    {
        return false;
    }

    memcpy(view.transform, transform, sizeof(view.transform));
    memcpy(view.viewport, data + cameraViewportOffset, sizeof(view.viewport));
    if (view.viewport[2] <= 0 || view.viewport[3] <= 0)
    {
        return false;
    }

    view.isParallel = *(const int*)(data + cameraProjectionModeOffset) == 1;
    if (view.isParallel)
    {
        view.halfX = *(const float*)(data + cameraRightOffset);
        view.halfY = *(const float*)(data + cameraTopOffset);
        return view.halfX > 0.01f && view.halfX < maxRadius && view.halfY > 0.01f && view.halfY < maxRadius;
    }

    const float horizontalFov = *(const float*)(data + cameraHorizontalFovOffset);
    if (!(horizontalFov > 0.01f && horizontalFov < 3.1f))
    {
        return false;
    }

    view.halfX = tanf(horizontalFov * 0.5f);
    view.halfY = view.halfX * (float)view.viewport[3] / (float)view.viewport[2];
    return true;
}

// Cursor in render target pixels, false when it isn't over the game window
bool getGameCursor(float& x, float& y)
{
    const HWND hwnd = getClientHwnd();
    POINT cursor;
    RECT client;
    if (hwnd == nullptr || !GetCursorPos(&cursor) || !GetClientRect(hwnd, &client) || client.right <= 0 || client.bottom <= 0)
    {
        return false;
    }

    // Something else on top, like one of the editor's own windows
    const HWND under = WindowFromPoint(cursor);
    if (under != hwnd && !IsChild(hwnd, under))
    {
        return false;
    }

    ScreenToClient(hwnd, &cursor);
    x = (float)cursor.x * (float)getRenderTargetWidth() / (float)client.right;
    y = (float)cursor.y * (float)getRenderTargetHeight() / (float)client.bottom;
    return true;
}

int64_t getTargetId()
{
    void* target = getPlayerLookAtTarget();
    return target != nullptr ? *(const int64_t*)((const uint8_t*)target + objectNetworkIdOffset) : 0;
}

void selectMarkerObject(int64_t networkId)
{
    void* player = getPlayerCreature();
    if (player != nullptr)
    {
        setLookAtTarget(player, networkId);
    }
}

// World space bounding sphere (x, y, z, radius) to click an object by, false when it has no transform
bool getPickSphere(void* object, float* sphere)
{
    const float* transform = getTransformO2w(object);
    if (transform == nullptr)
    {
        return false;
    }

    float centerX = 0.0f, centerY = 0.0f, centerZ = 0.0f, radius = 0.0f;
    __try
    {
        const uint8_t* appearance = *(const uint8_t* const*)((const uint8_t*)object + objectAppearanceOffset);
        if (appearance != nullptr)
        {
            const auto getExtent = (pGetExtent)(*(void* const* const*)appearance)[appearanceGetExtentVtblIndex];
            const uint8_t* extent = getExtent(appearance);
            if (extent != nullptr)
            {
                centerX = *(const float*)(extent + extentSphereCenterOffset);
                centerY = *(const float*)(extent + extentSphereCenterOffset + 4);
                centerZ = *(const float*)(extent + extentSphereCenterOffset + 8);
                radius = *(const float*)(extent + extentSphereRadiusOffset);
            }
        }
    }
    __except (faultFilter(GetExceptionCode()))
    {
        logError("reading an object's extent faulted, exception", GetExceptionCode());
        radius = 0.0f;
    }

    if (!isSane(centerX, maxRadius) || !isSane(centerY, maxRadius) || !isSane(centerZ, maxRadius) || !isSane(radius, maxRadius) || radius < minRadius)
    {
        centerX = 0.0f;
        centerY = 0.0f;
        centerZ = 0.0f;
        radius = pickFallbackRadius;
    }

    float scale = sqrtf(transform[0] * transform[0] + transform[4] * transform[4] + transform[8] * transform[8]);
    if (!(scale > 0.001f && scale < 1000.0f))
    {
        scale = 1.0f;
    }

    sphere[0] = transform[0] * centerX + transform[1] * centerY + transform[2] * centerZ + transform[3];
    sphere[1] = transform[4] * centerX + transform[5] * centerY + transform[6] * centerZ + transform[7];
    sphere[2] = transform[8] * centerX + transform[9] * centerY + transform[10] * centerZ + transform[11];
    sphere[3] = min(pickMaxRadius, max(pickMinRadius, radius * scale));
    return true;
}

// Distance along the ray to where it enters the sphere, or leaves it when the ray starts inside. Below 0 for a miss
float raySphere(const float* origin, const float* direction, const float* sphere)
{
    const float ox = sphere[0] - origin[0];
    const float oy = sphere[1] - origin[1];
    const float oz = sphere[2] - origin[2];
    const float along = ox * direction[0] + oy * direction[1] + oz * direction[2];
    const float offAxis = ox * ox + oy * oy + oz * oz - along * along;
    const float radiusSquared = sphere[3] * sphere[3];
    if (offAxis > radiusSquared)
    {
        return -1.0f;
    }

    const float halfChord = sqrtf(radiusSquared - offAxis);
    const float enter = along - halfChord;
    return enter >= 0.0f ? enter : along + halfChord;
}

// Runs a few frames after a click the markers didn't take. Only hidden kinds are candidates, the game picks the rest itself
void runPick()
{
    const int64_t current = getTargetId();
    if (current != 0 && current != pressTargetId)
    {
        return; // The game's own click targeted something
    }

    int64_t best = 0;
    float bestDistance = FLT_MAX;
    for (int i = 0; i < markerCount; ++i)
    {
        if (!markerWorld[i].isLoaded || markers[i].type == markerObject)
        {
            continue;
        }

        void* object = getObjectById(markers[i].networkId);
        float sphere[4];
        if (object == nullptr || !getPickSphere(object, sphere))
        {
            continue;
        }

        const float distance = raySphere(pickOrigin, pickDirection, sphere);
        if (distance >= 0.0f && distance < bestDistance)
        {
            bestDistance = distance;
            best = markers[i].networkId;
        }
    }

    if (best == 0)
    {
        return;
    }

    // Clicking the current target again keeps it, even with a hidden object behind it
    if (current != 0 && current != best)
    {
        void* target = getPlayerLookAtTarget();
        float sphere[4];
        if (target != nullptr && getPickSphere(target, sphere))
        {
            const float distance = raySphere(pickOrigin, pickDirection, sphere);
            if (distance >= 0.0f && distance <= bestDistance)
            {
                return;
            }
        }
    }

    if (best != current)
    {
        pendingSelect = best;
        pendingSelectFrames = reselectFrames;
    }
    InterlockedExchange64(&clickedMarker, best);
}

// Projects the markers and handles the mouse, no drawing
void updateMarkers()
{
    screenMarkerCount = 0;
    hasFrameView = false;

    void* scene = getGroundScene();
    void* camera = scene != nullptr ? getCurrentCamera(scene) : nullptr;
    if (camera == nullptr)
    {
        InterlockedExchange64(&hoveredMarker, 0);
        return;
    }

    CameraView view;
    if (!readCameraView(camera, view))
    {
        return;
    }
    frameView = view;
    hasFrameView = true;

    const bool isDrawing = (markerOptions & optionDrawMarkers) != 0;
    for (int i = 0; i < markerCount; ++i)
    {
        const MarkerData& marker = markers[i];
        MarkerWorld& world = markerWorld[i];
        world.x = marker.x;
        world.y = marker.y;
        world.z = marker.z;
        world.isLoaded = false;
        world.isPresent = false;

        // Loaded objects follow the gizmo, unloaded ones stay at their snapshot position
        void* object = getObjectById(marker.networkId);
        const float* transform = object != nullptr ? getTransformO2w(object) : nullptr;
        if (transform == nullptr && markerWasLoaded[i])
        {
            continue; // Gone until the next list refresh says otherwise
        }

        world.isPresent = true;
        if (transform != nullptr)
        {
            markerWasLoaded[i] = true;
            world.isLoaded = true;
            world.x = transform[3];
            world.y = transform[7];
            world.z = transform[11];
        }

        ScreenMarker& screen = screenMarkers[screenMarkerCount];
        if (isDrawing && projectToScreen(view, world.x, world.y, world.z, screen.x, screen.y))
        {
            screen.index = i;
            screen.isLoaded = world.isLoaded;
            ++screenMarkerCount;
        }
    }

    // Closest loaded marker under the cursor
    float mouseX = 0.0f, mouseY = 0.0f;
    const bool hasCursor = getGameCursor(mouseX, mouseY);
    int64_t hovered = 0;
    if (hasCursor && isDrawing)
    {
        float best = markerPickRadius * markerPickRadius;
        for (int i = 0; i < screenMarkerCount; ++i)
        {
            const float dx = screenMarkers[i].x - mouseX;
            const float dy = screenMarkers[i].y - mouseY;
            const float distance = dx * dx + dy * dy;
            if (screenMarkers[i].isLoaded && distance <= best)
            {
                best = distance;
                hovered = markers[screenMarkers[i].index].networkId;
            }
        }
    }
    InterlockedExchange64(&hoveredMarker, hovered);

    // A click is a press and release in place, so dragging the camera or the gizmo doesn't pick
    const bool isButtonDown = (GetAsyncKeyState(VK_LBUTTON) & 0x8000) != 0;
    if (isButtonDown && !wasButtonDown)
    {
        pressX = mouseX;
        pressY = mouseY;
        pressWasOnGizmo = !hasCursor || (gizmoHasMouseHover != nullptr && gizmoHasMouseHover());
        pressTargetId = getTargetId();
        pickFramesLeft = 0;
    }
    else if (!isButtonDown && wasButtonDown && hasCursor && !pressWasOnGizmo && fabsf(mouseX - pressX) <= clickSlop && fabsf(mouseY - pressY) <= clickSlop)
    {
        if (hovered != 0)
        {
            pendingSelect = hovered;
            pendingSelectFrames = reselectFrames;
            InterlockedExchange64(&clickedMarker, hovered);
        }
        else if ((markerOptions & optionClickToSelect) != 0)
        {
            screenToRay(view, mouseX, mouseY, pickOrigin, pickDirection);
            pickFramesLeft = pickDelayFrames;
        }
    }
    wasButtonDown = isButtonDown;

    if (pickFramesLeft > 0 && --pickFramesLeft == 0)
    {
        runPick();
    }

    if (pendingSelectFrames > 0)
    {
        --pendingSelectFrames;
        if (getTargetId() != pendingSelect)
        {
            selectMarkerObject(pendingSelect);
        }
    }
}

// Horizontal circles at each sound's full volume distance
int addSoundRings()
{
    if ((markerOptions & optionSoundRanges) == 0 || !hasFrameView)
    {
        return 0;
    }

    int vertexCount = 0;
    int rings = 0;
    for (int i = 0; i < markerCount && rings < maxRings; ++i)
    {
        const MarkerData& marker = markers[i];
        const MarkerWorld& world = markerWorld[i];
        if (marker.type != markerSound || !world.isPresent || !(marker.range > 0.0f && marker.range < maxRadius))
        {
            continue;
        }
        ++rings;

        const D3DCOLOR color = world.isLoaded ? D3DCOLOR_ARGB(0xC0, 0x40, 0xA0, 0xFF) : D3DCOLOR_ARGB(0x50, 0x40, 0xA0, 0xFF);
        float lastX = 0.0f, lastY = 0.0f;
        bool hasLast = false;
        for (int s = 0; s <= ringSegments; ++s)
        {
            const float angle = 6.2831853f * (float)s / (float)ringSegments;
            float sx, sy;
            const bool isOnScreen = projectToScreen(frameView, world.x + cosf(angle) * marker.range, world.y, world.z + sinf(angle) * marker.range, sx, sy, ringMaxNdc);
            if (isOnScreen && hasLast)
            {
                ringVertices[vertexCount++] = { lastX, lastY, 0.0f, 1.0f, color };
                ringVertices[vertexCount++] = { sx, sy, 0.0f, 1.0f, color };
            }
            lastX = sx;
            lastY = sy;
            hasLast = isOnScreen;
        }
    }

    return vertexCount;
}

// Extent and collision display, wireframes of the selected object's shapes. Game thread only
enum ShapeOption
{
    optionShowExtent = 1, // What the game uses to cull and click the object
    optionShowCollision = 2 // What blocks the player, and the floor they walk on
};
int shapeOptions = 0;

const uintptr_t sphereExtentVtbl = 0x015FFC5C;
const uintptr_t boxExtentVtbl = 0x015FFAB4;
const uintptr_t cylinderExtentVtbl = 0x01600244;
const uintptr_t meshExtentVtbl = 0x01600314;
const uintptr_t componentExtentVtbl = 0x01600184;
const uintptr_t detailExtentVtbl = 0x016001E4;
const uintptr_t compositeExtentVtbl = 0x0160040C;
const uintptr_t collisionMeshVtbl = 0x01600474;
const uintptr_t floorMeshVtbl = 0x015FFCCC;
const uintptr_t portalPropertyVtbl = 0x015EC474; // Buildings
const uintptr_t cellPropertyVtbl = 0x015EC30C; // Rooms

const int objectParentOffset = 0x34;
const int objectScaleOffset = 0x44;
const int objectContainerPropertyOffset = 0x88;
const int objectCollisionPropertyOffset = 0x8C;
const int appearanceTemplateOffset = 0x04;
const int appearanceTemplateCollisionOffset = 0x10;
const int portalPropertyTemplateOffset = 0x20;
const int cellPortalPropertyOffset = 0x20;
const int cellIndexOffset = 0x24;
const int cellFloorOffset = 0x34;
const int portalTemplateCellsOffset = 0x2C; // Pointer to a vector of cell templates, the first is the outside
const int cellTemplateCollisionOffset = 0x1C;
const int collisionPropertyFloorOffset = 0xE0;
const int floorMeshOffset = 0x14;
const int floorMeshVerticesOffset = 0x30; // Pointer to a vector
const int floorMeshTrianglesOffset = 0x34; // Pointer to a vector
const int extentShapeOffset = 0x1C; // Box: min, max. Cylinder: base, radius, height. Mesh: the mesh. Groups: pointer to a vector of extents
const int collisionMeshTrianglesOffset = 0x18;
const int triangleListVerticesOffset = 0x08; // Pointer to a vector
const int triangleListIndicesOffset = 0x0C; // Pointer to a vector

struct FloorTriangle
{
    int corners[3];
    int index;
    int neighbors[3];
    float normal[3];
    int edgeTypes[3]; // Edge i goes from corner i to the next one
    uint8_t unused[0x64 - 0x34];
};
static_assert(sizeof(FloorTriangle) == 0x64, "Must match the game's FloorTri");
const int floorEdgeCrossable = 1; // Any other type stops the player

const D3DCOLOR extentColor = D3DCOLOR_ARGB(0xE0, 0xFF, 0xE0, 0x40);
const D3DCOLOR collisionColor = D3DCOLOR_ARGB(0xE0, 0xFF, 0x80, 0x20);
const D3DCOLOR floorColor = D3DCOLOR_ARGB(0x60, 0x40, 0xC0, 0xFF);
const D3DCOLOR floorBlockedColor = D3DCOLOR_ARGB(0xFF, 0xFF, 0x30, 0x30);

const int maxShapeLineVertices = 128 * 1024;
const int maxShapeElements = 1 << 20; // More than any real shape has, so it's bad data
const int maxExtentDepth = 8;
const int shapeSegments = 32;
OverlayVertex shapeVertices[maxShapeLineVertices];
int shapeVertexCount = 0;

// Places a shape in the world, extents and floors are stored without the object's scale
struct ShapePlacement
{
    const float* transform;
    const float* scale;
};

template <typename T>
T readField(const void* data, int offset)
{
    return *(const T*)((const uint8_t*)data + offset);
}

// The elements of one of the game's vectors, 0 when it's missing or bad
template <typename T>
int readVector(const void* vector, const T*& elements)
{
    if (vector == nullptr)
    {
        return 0;
    }

    elements = readField<const T*>(vector, 0);
    const ptrdiff_t count = readField<const T*>(vector, 4) - elements;
    return elements != nullptr && count > 0 && count <= maxShapeElements ? (int)count : 0;
}

// A line between two points of the shape, cut off at the edges of the view
void addShapeLine(const ShapePlacement& placement, const float* from, const float* to, D3DCOLOR color)
{
    if (shapeVertexCount + 2 > maxShapeLineVertices)
    {
        return;
    }

    const float* camera = frameView.transform;
    const float* points[2] = { from, to };
    float view[2][3];
    for (int i = 0; i < 2; ++i)
    {
        float offset[3];
        for (int row = 0; row < 3; ++row)
        {
            const float* o2w = placement.transform + row * 4;
            offset[row] = o2w[0] * points[i][0] * placement.scale[0] + o2w[1] * points[i][1] * placement.scale[1] + o2w[2] * points[i][2] * placement.scale[2] + o2w[3] - camera[row * 4 + 3];
        }
        for (int axis = 0; axis < 3; ++axis)
        {
            // The inverse of the camera's rotation is its transpose
            view[i][axis] = camera[axis] * offset[0] + camera[axis + 4] * offset[1] + camera[axis + 8] * offset[2];
            if (!std::isfinite(view[i][axis]))
            {
                return;
            }
        }
    }

    // Near plane, then the four sides
    float start = 0.0f, end = 1.0f;
    for (int plane = 0; plane < 5; ++plane)
    {
        float distance[2];
        for (int i = 0; i < 2; ++i)
        {
            const float depth = frameView.isParallel ? 1.0f : view[i][2];
            switch (plane)
            {
            case 0: distance[i] = view[i][2] - 0.1f; break;
            case 1: distance[i] = depth * frameView.halfX - view[i][0]; break;
            case 2: distance[i] = depth * frameView.halfX + view[i][0]; break;
            case 3: distance[i] = depth * frameView.halfY - view[i][1]; break;
            default: distance[i] = depth * frameView.halfY + view[i][1]; break;
            }
        }

        if (distance[0] < 0.0f && distance[1] < 0.0f)
        {
            return;
        }
        if (distance[0] < 0.0f)
        {
            start = max(start, distance[0] / (distance[0] - distance[1]));
        }
        else if (distance[1] < 0.0f)
        {
            end = min(end, distance[0] / (distance[0] - distance[1]));
        }
    }
    if (start >= end)
    {
        return;
    }

    for (const float t : { start, end })
    {
        const float x = view[0][0] + (view[1][0] - view[0][0]) * t;
        const float y = view[0][1] + (view[1][1] - view[0][1]) * t;
        const float depth = frameView.isParallel ? 1.0f : view[0][2] + (view[1][2] - view[0][2]) * t;
        const float sx = (float)frameView.viewport[0] + (x / (depth * frameView.halfX) * 0.5f + 0.5f) * (float)frameView.viewport[2];
        const float sy = (float)frameView.viewport[1] + (0.5f - y / (depth * frameView.halfY) * 0.5f) * (float)frameView.viewport[3];
        shapeVertices[shapeVertexCount++] = { sx, sy, 0.0f, 1.0f, color };
    }
}

// A circle around the center, flat across the two axes
void addShapeCircle(const ShapePlacement& placement, const float* center, float radius, int axisA, int axisB, D3DCOLOR color)
{
    float last[3];
    for (int i = 0; i <= shapeSegments; ++i)
    {
        const float angle = 6.2831853f * (float)i / (float)shapeSegments;
        float point[3] = { center[0], center[1], center[2] };
        point[axisA] += cosf(angle) * radius;
        point[axisB] += sinf(angle) * radius;
        if (i > 0)
        {
            addShapeLine(placement, last, point, color);
        }
        memcpy(last, point, sizeof(last));
    }
}

void addShapeBox(const ShapePlacement& placement, const float* minMax, D3DCOLOR color)
{
    // Corner bits pick min or max for x, y and z, an edge joins two corners that differ in one
    for (int corner = 0; corner < 8; ++corner)
    {
        for (int axis = 0; axis < 3; ++axis)
        {
            if ((corner & (1 << axis)) != 0)
            {
                continue;
            }

            float from[3], to[3];
            for (int i = 0; i < 3; ++i)
            {
                from[i] = minMax[(corner >> i & 1) * 3 + i];
                to[i] = minMax[((corner | 1 << axis) >> i & 1) * 3 + i];
            }
            addShapeLine(placement, from, to, color);
        }
    }
}

void addShapeCylinder(const ShapePlacement& placement, const float* base, float radius, float height, D3DCOLOR color)
{
    const float top[3] = { base[0], base[1] + height, base[2] };
    addShapeCircle(placement, base, radius, 0, 2, color);
    addShapeCircle(placement, top, radius, 0, 2, color);
    for (int i = 0; i < 4; ++i)
    {
        const float x = i == 0 ? radius : i == 1 ? -radius : 0.0f;
        const float z = i == 2 ? radius : i == 3 ? -radius : 0.0f;
        const float from[3] = { base[0] + x, base[1], base[2] + z };
        const float to[3] = { top[0] + x, top[1], top[2] + z };
        addShapeLine(placement, from, to, color);
    }
}

void addShapeMesh(const ShapePlacement& placement, const void* mesh, D3DCOLOR color)
{
    if (mesh == nullptr || readField<uintptr_t>(mesh, 0) != collisionMeshVtbl)
    {
        return;
    }

    const void* triangles = readField<const void*>(mesh, collisionMeshTrianglesOffset);
    if (triangles == nullptr)
    {
        return;
    }

    const float (*vertices)[3] = nullptr;
    const int* indices = nullptr;
    const int vertexCount = readVector(readField<const void*>(triangles, triangleListVerticesOffset), vertices);
    const int indexCount = readVector(readField<const void*>(triangles, triangleListIndicesOffset), indices);
    for (int i = 0; i + 2 < indexCount; i += 3)
    {
        for (int corner = 0; corner < 3; ++corner)
        {
            const int from = indices[i + corner];
            const int to = indices[i + (corner + 1) % 3];
            if (from >= 0 && from < vertexCount && to >= 0 && to < vertexCount)
            {
                addShapeLine(placement, vertices[from], vertices[to], color);
            }
        }
    }
}

void addShapeExtent(const ShapePlacement& placement, const void* extent, D3DCOLOR color, int depth = 0)
{
    if (extent == nullptr || depth > maxExtentDepth)
    {
        return;
    }

    const float* shape = (const float*)((const uint8_t*)extent + extentShapeOffset);
    const uintptr_t vtbl = readField<uintptr_t>(extent, 0);
    switch (vtbl)
    {
    case sphereExtentVtbl:
    {
        const float* center = (const float*)((const uint8_t*)extent + extentSphereCenterOffset);
        const float radius = readField<float>(extent, extentSphereRadiusOffset);
        addShapeCircle(placement, center, radius, 0, 1, color);
        addShapeCircle(placement, center, radius, 0, 2, color);
        addShapeCircle(placement, center, radius, 1, 2, color);
        break;
    }
    case boxExtentVtbl:
        addShapeBox(placement, shape, color);
        break;
    case cylinderExtentVtbl:
        addShapeCylinder(placement, shape, shape[3], shape[4], color);
        break;
    case meshExtentVtbl:
        addShapeMesh(placement, readField<const void*>(extent, extentShapeOffset), color);
        break;
    case componentExtentVtbl:
    case compositeExtentVtbl:
    case detailExtentVtbl:
    {
        const void* const* children = nullptr;
        const int count = readVector(readField<const void*>(extent, extentShapeOffset), children);
        // Detail goes from coarse to fine, only the finest one decides what's hit
        for (int i = vtbl == detailExtentVtbl ? max(0, count - 1) : 0; i < count; ++i)
        {
            addShapeExtent(placement, children[i], color, depth + 1);
        }
        break;
    }
    }
}

void addShapeFloor(const ShapePlacement& placement, const void* mesh)
{
    if (mesh == nullptr || readField<uintptr_t>(mesh, 0) != floorMeshVtbl)
    {
        return;
    }

    const float (*vertices)[3] = nullptr;
    const FloorTriangle* triangles = nullptr;
    const int vertexCount = readVector(readField<const void*>(mesh, floorMeshVerticesOffset), vertices);
    const int triangleCount = readVector(readField<const void*>(mesh, floorMeshTrianglesOffset), triangles);
    for (int i = 0; i < triangleCount; ++i)
    {
        for (int edge = 0; edge < 3; ++edge)
        {
            const int from = triangles[i].corners[edge];
            const int to = triangles[i].corners[(edge + 1) % 3];
            if (from >= 0 && from < vertexCount && to >= 0 && to < vertexCount)
            {
                addShapeLine(placement, vertices[from], vertices[to], triangles[i].edgeTypes[edge] == floorEdgeCrossable ? floorColor : floorBlockedColor);
            }
        }
    }
}

// The building or room data of an object, null for anything else
const void* getContainerProperty(const void* object, uintptr_t vtbl)
{
    const void* property = object != nullptr ? readField<const void*>(object, objectContainerPropertyOffset) : nullptr;
    return property != nullptr && readField<uintptr_t>(property, 0) == vtbl ? property : nullptr;
}

const void* getCollisionExtent(const void* object)
{
    // Rooms and the outside of buildings have theirs in the building's portal layout
    int cellIndex = 0;
    const void* portalProperty = getContainerProperty(object, portalPropertyVtbl);
    const void* cellProperty = getContainerProperty(object, cellPropertyVtbl);
    if (cellProperty != nullptr)
    {
        portalProperty = readField<const void*>(cellProperty, cellPortalPropertyOffset);
        cellIndex = readField<int>(cellProperty, cellIndexOffset);
    }
    else
    {
        // The game also looks here first
        const void* appearance = readField<const void*>(object, objectAppearanceOffset);
        const void* appearanceTemplate = appearance != nullptr ? readField<const void*>(appearance, appearanceTemplateOffset) : nullptr;
        const void* extent = appearanceTemplate != nullptr ? readField<const void*>(appearanceTemplate, appearanceTemplateCollisionOffset) : nullptr;
        if (extent != nullptr)
        {
            return extent;
        }
    }

    const void* portalTemplate = portalProperty != nullptr ? readField<const void*>(portalProperty, portalPropertyTemplateOffset) : nullptr;
    const void* const* cells = nullptr;
    const int cellCount = portalTemplate != nullptr ? readVector(readField<const void*>(portalTemplate, portalTemplateCellsOffset), cells) : 0;
    if (cellIndex < 0 || cellIndex >= cellCount || cells[cellIndex] == nullptr)
    {
        return nullptr;
    }
    return readField<const void*>(cells[cellIndex], cellTemplateCollisionOffset);
}

void addObjectShapes(void* object)
{
    const ShapePlacement placement = { getTransformO2w(object), (const float*)((const uint8_t*)object + objectScaleOffset) };
    if (placement.transform == nullptr)
    {
        return;
    }

    if ((shapeOptions & optionShowCollision) != 0)
    {
        // Rooms keep their floor themselves
        const void* cellProperty = getContainerProperty(object, cellPropertyVtbl);
        const void* collision = readField<const void*>(object, objectCollisionPropertyOffset);
        const void* floor = cellProperty != nullptr ? readField<const void*>(cellProperty, cellFloorOffset)
            : collision != nullptr ? readField<const void*>(collision, collisionPropertyFloorOffset) : nullptr;
        if (floor != nullptr)
        {
            addShapeFloor(placement, readField<const void*>(floor, floorMeshOffset));
        }
        addShapeExtent(placement, getCollisionExtent(object), collisionColor);
    }

    if ((shapeOptions & optionShowExtent) != 0)
    {
        const void* appearance = readField<const void*>(object, objectAppearanceOffset);
        if (appearance != nullptr)
        {
            const auto getExtent = (pGetExtent)(*(void* const* const*)appearance)[appearanceGetExtentVtblIndex];
            addShapeExtent(placement, getExtent(appearance), extentColor);
        }
    }
}

// The selected object, and the room the player is in when its building or nothing is selected
void updateShapes()
{
    shapeVertexCount = 0;
    if (shapeOptions == 0 || !hasFrameView)
    {
        return;
    }

    __try
    {
        void* target = getPlayerLookAtTarget();
        if (target != nullptr)
        {
            addObjectShapes(target);
        }

        void* player = getPlayerCreature();
        void* room = player != nullptr ? readField<void*>(player, objectParentOffset) : nullptr;
        if (getContainerProperty(room, cellPropertyVtbl) != nullptr && (target == nullptr || readField<void*>(room, objectParentOffset) == target))
        {
            addObjectShapes(room);
        }
    }
    __except (faultFilter(GetExceptionCode()))
    {
        // Off until it's turned on again rather than risk it every frame
        logError("reading the selected object's shapes faulted, exception", GetExceptionCode());
        shapeOptions = 0;
        shapeVertexCount = 0;
    }
}

void drawMarkers(IDirect3DDevice9* device)
{
    const int64_t hovered = hoveredMarker;
    const int64_t target = getTargetId();

    const int ringVertexCount = addSoundRings();
    int vertexCount = 0;
    for (int i = 0; i < screenMarkerCount; ++i)
    {
        const ScreenMarker& screen = screenMarkers[i];
        const MarkerData& marker = markers[screen.index];
        const bool isHot = marker.networkId == hovered || marker.networkId == target;
        const float size = isHot ? markerHoverSize : markerSize;
        const D3DCOLOR outline = isHot ? D3DCOLOR_ARGB(0xFF, 0xFF, 0xFF, 0xFF) : D3DCOLOR_ARGB(screen.isLoaded ? 0xC0 : 0x60, 0, 0, 0);

        vertexCount += addShape(overlayVertices + vertexCount, marker.type, screen.x, screen.y, size + 2.0f, outline);
        vertexCount += addShape(overlayVertices + vertexCount, marker.type, screen.x, screen.y, size, markerColor(marker.type, screen.isLoaded));
    }

    if ((vertexCount == 0 && ringVertexCount == 0 && shapeVertexCount == 0) || device->TestCooperativeLevel() != D3D_OK)
    {
        return;
    }

    IDirect3DStateBlock9* stateBlock = nullptr;
    if (device->CreateStateBlock(D3DSBT_ALL, &stateBlock) != D3D_OK || stateBlock == nullptr)
    {
        return;
    }

    IDirect3DSurface9* oldTarget = nullptr;
    IDirect3DSurface9* backBuffer = nullptr;
    device->GetRenderTarget(0, &oldTarget);
    if (device->GetBackBuffer(0, 0, D3DBACKBUFFER_TYPE_MONO, &backBuffer) == D3D_OK)
    {
        device->SetRenderTarget(0, backBuffer);
    }

    if (device->BeginScene() == D3D_OK)
    {
        D3DSURFACE_DESC desc = {};
        if (backBuffer != nullptr)
        {
            backBuffer->GetDesc(&desc);
        }
        D3DVIEWPORT9 viewport = { 0, 0, desc.Width != 0 ? desc.Width : (DWORD)getRenderTargetWidth(), desc.Height != 0 ? desc.Height : (DWORD)getRenderTargetHeight(), 0.0f, 1.0f };
        device->SetViewport(&viewport);

        device->SetPixelShader(nullptr);
        device->SetVertexShader(nullptr);
        device->SetFVF(overlayFvf);
        device->SetTexture(0, nullptr);
        device->SetRenderState(D3DRS_FILLMODE, D3DFILL_SOLID);
        device->SetRenderState(D3DRS_CULLMODE, D3DCULL_NONE);
        device->SetRenderState(D3DRS_LIGHTING, FALSE);
        device->SetRenderState(D3DRS_ZENABLE, FALSE);
        device->SetRenderState(D3DRS_ZWRITEENABLE, FALSE);
        device->SetRenderState(D3DRS_STENCILENABLE, FALSE);
        device->SetRenderState(D3DRS_FOGENABLE, FALSE);
        device->SetRenderState(D3DRS_ALPHATESTENABLE, FALSE);
        device->SetRenderState(D3DRS_SCISSORTESTENABLE, FALSE);
        device->SetRenderState(D3DRS_SRGBWRITEENABLE, FALSE);
        device->SetRenderState(D3DRS_COLORWRITEENABLE, 0x0F);
        device->SetRenderState(D3DRS_ALPHABLENDENABLE, TRUE);
        device->SetRenderState(D3DRS_BLENDOP, D3DBLENDOP_ADD);
        device->SetRenderState(D3DRS_SRCBLEND, D3DBLEND_SRCALPHA);
        device->SetRenderState(D3DRS_DESTBLEND, D3DBLEND_INVSRCALPHA);
        device->SetTextureStageState(0, D3DTSS_COLOROP, D3DTOP_SELECTARG1);
        device->SetTextureStageState(0, D3DTSS_COLORARG1, D3DTA_DIFFUSE);
        device->SetTextureStageState(0, D3DTSS_ALPHAOP, D3DTOP_SELECTARG1);
        device->SetTextureStageState(0, D3DTSS_ALPHAARG1, D3DTA_DIFFUSE);
        device->SetTextureStageState(1, D3DTSS_COLOROP, D3DTOP_DISABLE);
        device->SetTextureStageState(1, D3DTSS_ALPHAOP, D3DTOP_DISABLE);

        if (shapeVertexCount > 0)
        {
            device->DrawPrimitiveUP(D3DPT_LINELIST, shapeVertexCount / 2, shapeVertices, sizeof(OverlayVertex));
        }
        if (ringVertexCount > 0)
        {
            device->DrawPrimitiveUP(D3DPT_LINELIST, ringVertexCount / 2, ringVertices, sizeof(OverlayVertex));
        }
        if (vertexCount > 0)
        {
            device->DrawPrimitiveUP(D3DPT_TRIANGLELIST, vertexCount / 3, overlayVertices, sizeof(OverlayVertex));
        }
        device->EndScene();
    }

    if (oldTarget != nullptr)
    {
        device->SetRenderTarget(0, oldTarget);
        oldTarget->Release();
    }
    if (backBuffer != nullptr)
    {
        backBuffer->Release();
    }

    stateBlock->Apply();
    stateBlock->Release();
}

void guardedOverlay()
{
    __try
    {
        updateMarkers();
        updateShapes();
        IDirect3DDevice9* device = getDevice();
        if (device != nullptr)
        {
            drawMarkers(device);
        }
    }
    __except (faultFilter(GetExceptionCode()))
    {
        // Leaves the markers off for the rest of the session rather than risk it every frame
        logError("drawing the markers faulted, exception", GetExceptionCode());
        overlayFaulted = true;
        markerCount = 0;
        screenMarkerCount = 0;
        pickFramesLeft = 0;
        InterlockedExchange64(&hoveredMarker, 0);
    }
}

bool hasOverlay()
{
    return (markerCount > 0 || shapeOptions != 0) && !overlayFaulted && !isRendering;
}

uint32_t __cdecl hkGlPresent()
{
    if (hasOverlay())
    {
        guardedOverlay();
    }

    return originalGlPresent();
}

bool __cdecl hkGlPresentWindow(HWND hwnd, int width, int height)
{
    // The preview presents through here too, with isRendering set
    if (hasOverlay())
    {
        guardedOverlay();
    }

    return originalGlPresentWindow(hwnd, width, height);
}

bool swapGlApiSlot(int offset, void* hook, void** original)
{
    void** slot = (void**)((uint8_t*)*glApi + offset);
    if (*slot == hook)
    {
        return true;
    }

    DWORD oldProtect = 0;
    if (!VirtualProtect(slot, sizeof(void*), PAGE_READWRITE, &oldProtect))
    {
        logError("couldn't unprotect a Gl_api slot at offset", offset);
        return false;
    }
    *original = *slot;
    InterlockedExchangePointer(slot, hook);
    VirtualProtect(slot, sizeof(void*), oldProtect, &oldProtect);
    return true;
}

bool installMarkerOverlay(HMODULE core)
{
    getGroundScene = (pGetStatic)GetProcAddress(core, "?get@GroundScene@utinni@@SAPAV12@XZ");
    getCurrentCamera = (pGetCurrentCamera)GetProcAddress(core, "?getCurrentCamera@GroundScene@utinni@@QAEPAVCamera@2@XZ");
    getObjectById = (pGetObjectById)GetProcAddress(core, "?getObjectById@Network@utinni@@SAPAVObject@2@AB_J@Z");
    getTransformO2w = (pGetTransform)GetProcAddress(core, "?getTransform_o2w@Object@utinni@@QAEPAUTransform@math@swg@@XZ");
    getDevice = (pGetDevice)GetProcAddress(core, "?getDevice@directX@@YAPAUIDirect3DDevice9@@XZ");
    getClientHwnd = (pGetHwnd)GetProcAddress(core, "?getHwnd@Client@utinni@@SAPAUHWND__@@XZ");
    getPlayerLookAtTarget = (pGetStatic)GetProcAddress(core, "?getPlayerLookAtTargetObject@Game@utinni@@SAPAVObject@2@XZ");
    gizmoHasMouseHover = (pHasMouseHover)GetProcAddress(core, "?hasMouseHover@imgui_gizmo@@YA_NXZ"); // Optional
    if (getGroundScene == nullptr || getCurrentCamera == nullptr || getObjectById == nullptr || getTransformO2w == nullptr || getDevice == nullptr || getClientHwnd == nullptr || getPlayerLookAtTarget == nullptr)
    {
        logError("UtinniCore.dll is missing exports the markers need");
        return false;
    }

    // Swap the Gl_api slots instead of patching code
    return swapGlApiSlot(glApiPresentOffset, (void*)&hkGlPresent, (void**)&originalGlPresent) && swapGlApiSlot(glApiPresentWindowOffset, (void*)&hkGlPresentWindow, (void**)&originalGlPresentWindow);
}

bool isClientSupportedCached()
{
    // Game thread only so no locking
    static int clientSupported = -1;
    if (clientSupported == -1)
    {
        clientSupported = isClientSupported() ? 1 : 0;
        if (clientSupported == 1)
        {
            installAppearanceGuard();
        }
    }

    return clientSupported == 1;
}

bool isCustomizationSupportedCached()
{
    // Game thread only so no locking
    static int customizationSupported = -1;
    if (customizationSupported == -1)
    {
        customizationSupported = isClientSupportedCached() ? 1 : 0;
        for (const CodeSignature& signature : customizationSignatures)
        {
            if (customizationSupported == 1 && !matchesSignature(signature))
            {
                customizationSupported = 0;
            }
        }
    }

    return customizationSupported == 1;
}

bool isShapeDisplaySupportedCached()
{
    // Game thread only so no locking
    static int shapeDisplaySupported = -1;
    if (shapeDisplaySupported == -1)
    {
        shapeDisplaySupported = isClientSupportedCached() ? 1 : 0;
        for (const CodeSignature& signature : shapeSignatures)
        {
            if (shapeDisplaySupported == 1 && !matchesSignature(signature))
            {
                shapeDisplaySupported = 0;
            }
        }
    }

    return shapeDisplaySupported == 1;
}

extern "C"
{
    // Game thread only. Checks the client and registers the render pass with UtinniCore, safe to call again
    __declspec(dllexport) int __cdecl tjtPreviewInstall()
    {
        if (isInstalled)
        {
            return installOk;
        }

        if (!isClientSupportedCached())
        {
            return installUnsupportedClient;
        }

        const HMODULE core = GetModuleHandleA("UtinniCore.dll");
        if (core == nullptr)
        {
            logError("UtinniCore.dll isn't loaded");
            return installMissingCoreExports;
        }

        const auto addPreBeginSceneCallback = (pAddCallback)GetProcAddress(core, "?addPreBeginSceneCallback@Graphics@utinni@@SAXP6AXXZ@Z");
        const auto addPostBeginSceneCallback = (pAddCallback)GetProcAddress(core, "?addPostBeginSceneCallback@Graphics@utinni@@SAXP6AXXZ@Z");
        const auto addPostEndSceneCallback = (pAddCallback)GetProcAddress(core, "?addPostEndSceneCallback@Graphics@utinni@@SAXP6AXXZ@Z");
        if (addPreBeginSceneCallback == nullptr || addPostBeginSceneCallback == nullptr || addPostEndSceneCallback == nullptr)
        {
            logError("UtinniCore.dll is missing the graphics callback exports");
            return installMissingCoreExports;
        }

        addPreBeginSceneCallback(&onPreBeginScene);
        addPostBeginSceneCallback(&onPostBeginScene);
        addPostEndSceneCallback(&onPostEndScene);

        // The preview still works without the markers
        installMarkerOverlay(core);

        isInstalled = true;
        return installOk;
    }

    // Game thread only. The client fatals when it's asked to load an appearance file that isn't in its trees,
    // which some shipped templates point at, so check before creating anything from a template
    __declspec(dllexport) int __cdecl tjtPreviewFileExists(const char* filename)
    {
        if (filename == nullptr)
        {
            return fileUnknown;
        }

        return isClientSupportedCached() ? guardedFileExists(filename) : fileUnknown;
    }

    // Any thread
    __declspec(dllexport) void __cdecl tjtPreviewSetWindow(HWND hwnd, int width, int height)
    {
        std::lock_guard<std::mutex> lock(viewMutex);
        targetHwnd = hwnd;
        targetWidth = width;
        targetHeight = height;
    }

    // Any thread. Back to the fitted, auto spinning view
    __declspec(dllexport) void __cdecl tjtPreviewResetView()
    {
        std::lock_guard<std::mutex> lock(viewMutex);
        yaw = 0.0f;
        pitch = 0.0f;
        zoom = 1.0f;
        autoSpin = true;
        lastTick = 0;
    }

    // Game thread only. The caller owns the object, clear it here before deleting it.
    // Each new object starts from the fitted, auto spinning view
    __declspec(dllexport) void __cdecl tjtPreviewSetObject(void* object)
    {
        previewObject = object;
        InterlockedExchange(&status, statusIdle);
        if (object != nullptr)
        {
            tjtPreviewResetView();
        }
    }

    // Game thread only. Makes the object the player's target, the same as clicking it, so null clears the target.
    // One of the SelectResult values
    __declspec(dllexport) int __cdecl tjtPreviewSelectObject(void* object)
    {
        return isClientSupportedCached() ? guardedSelectObject(object) : selectUnsupported;
    }

    // Any thread. One of the Status values
    __declspec(dllexport) int __cdecl tjtPreviewGetStatus()
    {
        return (int)status;
    }

    // Any thread. Turning by hand stops the auto spin
    __declspec(dllexport) void __cdecl tjtPreviewRotate(float deltaYaw, float deltaPitch)
    {
        if (!std::isfinite(deltaYaw) || !std::isfinite(deltaPitch))
        {
            return;
        }

        std::lock_guard<std::mutex> lock(viewMutex);
        autoSpin = false;
        yaw = fmodf(yaw + deltaYaw, 6.2831853f);
        pitch = min(maxPitch, max(-maxPitch, pitch + deltaPitch));
    }

    // Any thread. Above 1 moves the camera further away
    __declspec(dllexport) void __cdecl tjtPreviewZoom(float factor)
    {
        if (!std::isfinite(factor) || factor <= 0.0f)
        {
            return;
        }

        std::lock_guard<std::mutex> lock(viewMutex);
        zoom = min(maxZoom, max(minZoom, zoom * factor));
    }

    // Game thread only. Replaces the hidden object markers, an empty list hides them
    __declspec(dllexport) void __cdecl tjtPreviewSetMarkers(const MarkerData* newMarkers, int count)
    {
        count = newMarkers != nullptr ? max(0, min(count, maxMarkers)) : 0;
        if (count > 0)
        {
            memcpy(markers, newMarkers, count * sizeof(MarkerData));
        }
        memset(markerWasLoaded, 0, sizeof(markerWasLoaded));
        markerCount = count;
        screenMarkerCount = 0;
        pendingSelectFrames = 0;
        pickFramesLeft = 0;
        InterlockedExchange64(&hoveredMarker, 0);
    }

    // Game thread only. MarkerOption flags: what the marker list is used for
    __declspec(dllexport) void __cdecl tjtPreviewSetMarkerOptions(int options)
    {
        markerOptions = options;
        if ((options & optionClickToSelect) == 0)
        {
            pickFramesLeft = 0;
        }
    }

    // Game thread only. ShapeOption flags: which shapes of the selected object to draw. Needs tjtPreviewInstall first.
    // 0 when they can't be drawn on this client
    __declspec(dllexport) int __cdecl tjtPreviewSetShapeOptions(int options)
    {
        const bool canDraw = originalGlPresentWindow != nullptr && !overlayFaulted && isShapeDisplaySupportedCached();
        shapeOptions = canDraw ? options : 0;
        return canDraw ? 1 : 0;
    }

    // Game thread only. Copies up to capacity bytes of a file from the game's trees into buffer, which may be null.
    // Returns the file's full length, or a ReadFileResult
    __declspec(dllexport) int __cdecl tjtPreviewReadFile(const char* filename, uint8_t* buffer, int capacity)
    {
        if (filename == nullptr || filename[0] == '\0' || capacity < 0)
        {
            return readFileMissing;
        }

        return isClientSupportedCached() ? guardedReadFile(filename, buffer, capacity) : readFileUnsupported;
    }

    // Any thread. Network id of the marker under the cursor, 0 for none
    __declspec(dllexport) int64_t __cdecl tjtPreviewGetHoveredMarker()
    {
        return InterlockedCompareExchange64(&hoveredMarker, 0, 0);
    }

    // Any thread. Network id of the last marker clicked since the previous call, 0 for none
    __declspec(dllexport) int64_t __cdecl tjtPreviewTakeClickedMarker()
    {
        return InterlockedExchange64(&clickedMarker, 0);
    }

    // Game thread only. Lists the colors, shapes and textures the object can be changed to.
    // Returns how many, or a CustomizationResult
    __declspec(dllexport) int __cdecl tjtPreviewGetCustomization(void* object, CustomizationOption* options, int capacity)
    {
        if (!isCustomizationSupportedCached())
        {
            return customizationUnsupported;
        }

        return object != nullptr && options != nullptr ? guardedGetCustomization(object, options, capacity) : 0;
    }

    // Game thread only. Copies up to capacity colors (0xAARRGGBB) of a color option's palette, returns how many
    __declspec(dllexport) int __cdecl tjtPreviewGetCustomizationColors(void* object, const char* name, uint32_t* colors, int capacity)
    {
        if (object == nullptr || name == nullptr || colors == nullptr || !isCustomizationSupportedCached())
        {
            return 0;
        }

        return guardedGetCustomizationColors(object, name, colors, capacity);
    }

    // Game thread only. Only changes the object in this client, nothing is sent to the server. 0 when it has no such option
    __declspec(dllexport) int __cdecl tjtPreviewSetCustomization(void* object, const char* name, int value)
    {
        return object != nullptr && name != nullptr && isCustomizationSupportedCached() && guardedSetCustomization(object, name, value) ? 1 : 0;
    }

    // Game thread only. Gives a new plain object the options of its SharedObjectTemplate, which the game only does for its
    // own objects. Call it once, before the object gets its appearance. 0 when the template can't have any
    __declspec(dllexport) int __cdecl tjtPreviewAddCustomization(void* object, const void* objectTemplate)
    {
        return object != nullptr && objectTemplate != nullptr && isCustomizationSupportedCached() && guardedAddCustomization(object, objectTemplate) ? 1 : 0;
    }
}
