using System.Runtime.InteropServices;

namespace MuteMyMike.Mac.Native;

internal static class CgEventNative
{
    private const string CoreGraphics = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";
    private const string CoreFoundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
    private const string ApplicationServices = "/System/Library/Frameworks/ApplicationServices.framework/ApplicationServices";

    public const uint kCGSessionEventTap = 1;
    public const uint kCGHeadInsertEventTap = 0;
    public const uint kCGEventTapOptionDefault = 0;

    public const uint kCGEventKeyDown = 10;
    public const uint kCGEventKeyUp = 11;
    public const uint kCGEventFlagsChanged = 12;
    public const uint kCGKeyboardEventKeycode = 9;

    public const ulong NX_DEVICELCTLKEYMASK = 0x00000001;
    public const ulong NX_DEVICERCTLKEYMASK = 0x00002000;
    public const ulong NX_DEVICELSHIFTKEYMASK = 0x00000002;
    public const ulong NX_DEVICERSHIFTKEYMASK = 0x00000004;
    public const ulong NX_DEVICELCMDKEYMASK = 0x00000008;
    public const ulong NX_DEVICERCMDKEYMASK = 0x00000010;
    public const ulong NX_DEVICELALTKEYMASK = 0x00000020;
    public const ulong NX_DEVICERALTKEYMASK = 0x00000040;

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    public delegate IntPtr CGEventTapCallBack(IntPtr proxy, uint type, IntPtr eventRef, IntPtr userInfo);

    public static readonly IntPtr kCFBooleanTrue;
    public static readonly IntPtr kCFTypeDictionaryKeyCallBacks;
    public static readonly IntPtr kCFTypeDictionaryValueCallBacks;
    public static readonly IntPtr kAXTrustedCheckOptionPrompt;

    static CgEventNative()
    {
        var cf = dlopen(CoreFoundation, 0);
        kCFBooleanTrue = ReadSymbol(cf, "kCFBooleanTrue");
        kCFTypeDictionaryKeyCallBacks = dlsym(cf, "kCFTypeDictionaryKeyCallBacks");
        kCFTypeDictionaryValueCallBacks = dlsym(cf, "kCFTypeDictionaryValueCallBacks");

        var ax = dlopen(ApplicationServices, 0);
        kAXTrustedCheckOptionPrompt = ReadSymbol(ax, "kAXTrustedCheckOptionPrompt");
    }

    [DllImport(CoreGraphics)]
    public static extern IntPtr CGEventTapCreate(
        uint tap,
        uint place,
        uint options,
        ulong eventsOfInterest,
        CGEventTapCallBack callback,
        IntPtr userInfo);

    [DllImport(CoreGraphics)]
    public static extern void CGEventTapEnable(IntPtr tap, [MarshalAs(UnmanagedType.I1)] bool enable);

    [DllImport(CoreGraphics)]
    public static extern ulong CGEventGetIntegerValueField(IntPtr eventRef, uint field);

    [DllImport(CoreGraphics)]
    public static extern ulong CGEventGetFlags(IntPtr eventRef);

    [DllImport(CoreFoundation)]
    public static extern IntPtr CFMachPortCreateRunLoopSource(IntPtr allocator, IntPtr port, nint order);

    [DllImport(CoreFoundation)]
    public static extern IntPtr CFRunLoopGetMain();

    [DllImport(CoreFoundation)]
    public static extern void CFRunLoopAddSource(IntPtr rl, IntPtr source, IntPtr mode);

    [DllImport(CoreFoundation)]
    public static extern void CFRunLoopRemoveSource(IntPtr rl, IntPtr source, IntPtr mode);

    [DllImport(CoreFoundation)]
    public static extern void CFRelease(IntPtr cf);

    // These APIs return CoreAudio/CoreFoundation style Boolean (one byte).
    [DllImport(ApplicationServices)]
    [return: MarshalAs(UnmanagedType.I1)]
    public static extern bool AXIsProcessTrustedWithOptions(IntPtr options);

    /// <summary>Checks Accessibility trust without showing another prompt.</summary>
    public static bool IsAccessibilityTrusted() => AXIsProcessTrustedWithOptions(IntPtr.Zero);

    [DllImport(CoreFoundation)]
    public static extern IntPtr CFDictionaryCreate(
        IntPtr allocator,
        IntPtr[] keys,
        IntPtr[] values,
        nint numValues,
        IntPtr keyCallbacks,
        IntPtr valueCallbacks);

    [DllImport("libdl.dylib")]
    private static extern IntPtr dlopen(string path, int mode);

    [DllImport("libdl.dylib")]
    private static extern IntPtr dlsym(IntPtr handle, string symbol);

    public static ulong EventMaskBit(uint eventType) => 1UL << (int)eventType;

    public static IntPtr GetCommonModes()
    {
        var ptr = dlsym(dlopen(CoreFoundation, 0), "kCFRunLoopCommonModes");
        return ptr == IntPtr.Zero ? IntPtr.Zero : Marshal.ReadIntPtr(ptr);
    }

    private static IntPtr ReadSymbol(IntPtr module, string name)
    {
        var ptr = dlsym(module, name);
        return ptr == IntPtr.Zero ? IntPtr.Zero : Marshal.ReadIntPtr(ptr);
    }
}
