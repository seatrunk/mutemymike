using System.Runtime.InteropServices;

namespace MuteMyMike.Mac.Native;

internal static class CoreAudioNative
{
    public const string CoreAudio = "/System/Library/Frameworks/CoreAudio.framework/CoreAudio";

    public const uint kAudioObjectSystemObject = 1;
    public const uint kAudioHardwarePropertyDefaultInputDevice = 0x64696e53; // 'dInS'
    public const uint kAudioDevicePropertyMute = 0x6d757465; // 'mute'
    public const uint kAudioObjectPropertyScopeGlobal = 0x676c6f62; // 'glob'
    public const uint kAudioObjectPropertyScopeInput = 0x696e7074; // 'inpt'
    public const uint kAudioObjectPropertyElementMain = 0;

    [StructLayout(LayoutKind.Sequential)]
    public struct AudioObjectPropertyAddress
    {
        public uint Selector;
        public uint Scope;
        public uint Element;
    }

    public delegate int AudioObjectPropertyListenerProc(
        uint objectId,
        uint numberAddresses,
        [MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 1)]
        AudioObjectPropertyAddress[] addresses,
        IntPtr clientData);

    [DllImport(CoreAudio)]
    public static extern int AudioObjectGetPropertyData(
        uint inObjectID,
        ref AudioObjectPropertyAddress inAddress,
        uint inQualifierDataSize,
        IntPtr inQualifierData,
        ref uint ioDataSize,
        IntPtr outData);

    [DllImport(CoreAudio)]
    public static extern int AudioObjectSetPropertyData(
        uint inObjectID,
        ref AudioObjectPropertyAddress inAddress,
        uint inQualifierDataSize,
        IntPtr inQualifierData,
        uint inDataSize,
        IntPtr inData);

    [DllImport(CoreAudio)]
    public static extern int AudioObjectHasProperty(
        uint inObjectID,
        ref AudioObjectPropertyAddress inAddress);

    [DllImport(CoreAudio)]
    public static extern int AudioObjectAddPropertyListener(
        uint inObjectID,
        ref AudioObjectPropertyAddress inAddress,
        AudioObjectPropertyListenerProc inListener,
        IntPtr inClientData);

    [DllImport(CoreAudio)]
    public static extern int AudioObjectRemovePropertyListener(
        uint inObjectID,
        ref AudioObjectPropertyAddress inAddress,
        AudioObjectPropertyListenerProc inListener,
        IntPtr inClientData);
}
