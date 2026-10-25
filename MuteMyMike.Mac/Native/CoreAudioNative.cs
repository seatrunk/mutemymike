using System.Runtime.InteropServices;

namespace MuteMyMike.Mac.Native;

internal static class CoreAudioNative
{
    public const string CoreAudio = "/System/Library/Frameworks/CoreAudio.framework/CoreAudio";

    public const uint kAudioObjectSystemObject = 1;

    // CoreAudio property selectors are four-character codes. Declare each one
    // as the literal from AudioHardware.h and let FourCC encode it: a
    // hand-written hex literal is easy to mistype into a valid-looking but
    // unknown property, which CoreAudio reports only as a generic failure.
    // (1.0.0 shipped 0x64696E53, 'dinS', instead of 'dIn ', so the default
    // input device was never bound and the mic never muted.)
    public static readonly uint kAudioHardwarePropertyDefaultInputDevice = FourCC("dIn ");
    public static readonly uint kAudioDevicePropertyMute = FourCC("mute");
    public static readonly uint kAudioObjectPropertyScopeGlobal = FourCC("glob");
    public static readonly uint kAudioObjectPropertyScopeInput = FourCC("inpt");
    public const uint kAudioObjectPropertyElementMain = 0;

    /// <summary>Encodes a four-character code (big-endian, as CoreAudio expects).</summary>
    private static uint FourCC(string code)
    {
        if (code.Length != 4)
        {
            throw new ArgumentException($"CoreAudio selector must be 4 characters, got \"{code}\".", nameof(code));
        }

        return ((uint)code[0] << 24)
             | ((uint)code[1] << 16)
             | ((uint)code[2] << 8)
             | code[3];
    }

    static CoreAudioNative()
    {
        // CoreAudio does not reject an unknown selector; it just reports the
        // property as missing, so a mistyped code stays invisible until the
        // microphone never mutes. Fail fast with a clear message instead.
        // Expected values are from AudioHardware.h (macOS 15.5 SDK).
        VerifySelector(kAudioHardwarePropertyDefaultInputDevice, 0x64496E20, "kAudioHardwarePropertyDefaultInputDevice");
        VerifySelector(kAudioDevicePropertyMute, 0x6D757465, "kAudioDevicePropertyMute");
        VerifySelector(kAudioObjectPropertyScopeGlobal, 0x676C6F62, "kAudioObjectPropertyScopeGlobal");
        VerifySelector(kAudioObjectPropertyScopeInput, 0x696E7074, "kAudioObjectPropertyScopeInput");
    }

    private static void VerifySelector(uint actual, uint expected, string name)
    {
        if (actual != expected)
        {
            throw new InvalidOperationException(
                $"CoreAudio selector {name} encoded as 0x{actual:X8}, expected 0x{expected:X8} from AudioHardware.h.");
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct AudioObjectPropertyAddress
    {
        public uint Selector;
        public uint Scope;
        public uint Element;
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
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

    // AudioObjectHasProperty returns CoreAudio's Boolean (an unsigned byte),
    // not an OSStatus int.
    [DllImport(CoreAudio)]
    [return: MarshalAs(UnmanagedType.I1)]
    public static extern bool AudioObjectHasProperty(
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
