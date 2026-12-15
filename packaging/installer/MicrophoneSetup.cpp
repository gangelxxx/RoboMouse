#define UNICODE
#define _UNICODE
#include <windows.h>
#include <setupapi.h>
#include <newdev.h>
#include <devguid.h>
#include <string>

#pragma comment(lib, "setupapi.lib")
#pragma comment(lib, "newdev.lib")
#pragma comment(lib, "uuid.lib")

// A fixed root instance lets an upgrade find exactly the device we created.
constexpr wchar_t Device[] = L"ROOT\\MEDIA\\RoboMouseMic";
constexpr wchar_t Hardware[] = L"Root\\RoboMouseMic\0";

static DWORD Configure(HDEVINFO devices, bool install)
{
    SP_DEVINFO_DATA device = {};
    device.cbSize = sizeof(device);
    bool existing = SetupDiOpenDeviceInfo(devices, Device, nullptr, 0, &device) != FALSE;
    if (!install)
    {
        if (!existing)
            return GetLastError() == ERROR_NO_SUCH_DEVINST ? ERROR_SUCCESS : GetLastError();
        return SetupDiCallClassInstaller(DIF_REMOVE, devices, &device) ? ERROR_SUCCESS : GetLastError();
    }

    wchar_t path[MAX_PATH];
    DWORD length = GetModuleFileName(nullptr, path, MAX_PATH);
    if (!length || length >= MAX_PATH)
        return ERROR_BAD_PATHNAME;
    std::wstring inf(path);
    inf.replace(inf.rfind(L'\\') + 1, std::wstring::npos, L"RoboMouseMic.inf");

    // Stage the driver through Windows before creating a devnode. Never set trust policy.
    BOOL restart = FALSE;
    if (!DiInstallDriver(nullptr, inf.c_str(), 0, &restart))
        return GetLastError();
    if (!existing)
    {
        if (!SetupDiCreateDeviceInfo(devices, Device, &GUID_DEVCLASS_MEDIA, L"RoboMouse Microphone",
                                     nullptr, 0, &device) ||
            !SetupDiSetDeviceRegistryProperty(devices, &device, SPDRP_HARDWAREID,
                                             reinterpret_cast<const BYTE*>(Hardware), sizeof(Hardware)) ||
            !SetupDiCallClassInstaller(DIF_REGISTERDEVICE, devices, &device))
            return GetLastError();
    }

    BOOL reboot = FALSE;
    if (!UpdateDriverForPlugAndPlayDevices(nullptr, Hardware, inf.c_str(), INSTALLFLAG_NONINTERACTIVE, &reboot))
    {
        DWORD error = GetLastError();
        if (!existing)
            SetupDiCallClassInstaller(DIF_REMOVE, devices, &device);
        return error;
    }
    return restart || reboot ? ERROR_SUCCESS_REBOOT_REQUIRED : ERROR_SUCCESS;
}

int wmain(int argc, wchar_t** argv)
{
    if (argc != 2 || (wcscmp(argv[1], L"install") && wcscmp(argv[1], L"remove")))
        return ERROR_INVALID_PARAMETER;
    auto devices = SetupDiCreateDeviceInfoList(&GUID_DEVCLASS_MEDIA, nullptr);
    if (devices == INVALID_HANDLE_VALUE)
        return GetLastError();
    DWORD result = Configure(devices, !wcscmp(argv[1], L"install"));
    SetupDiDestroyDeviceInfoList(devices);
    return static_cast<int>(result);
}
