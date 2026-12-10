using System;
using System.Runtime.InteropServices;

public static class AuthenticodeIntegrity
{
    // WinVerifyTrust validates the embedded PE digest and the signing certificate.
    [DllImport("wintrust.dll", ExactSpelling = true)]
    private static extern int WinVerifyTrust(IntPtr window, ref Guid action, ref TrustData data);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct FileInformation
    {
        public uint Size;
        [MarshalAs(UnmanagedType.LPWStr)] public string Path;
        public IntPtr File;
        public IntPtr Subject;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TrustData
    {
        public uint Size;
        public IntPtr PolicyCallbackData;
        public IntPtr SipClientData;
        public uint UIChoice;
        public uint RevocationChecks;
        public uint UnionChoice;
        public IntPtr File;
        public uint StateAction;
        public IntPtr StateData;
        public IntPtr Url;
        public uint ProviderFlags;
        public uint UIContext;
        public IntPtr SignatureSettings;
    }

    public static string Verify(string path)
    {
        var action = new Guid("00AAC56B-CD44-11D0-8CC2-00C04FC295EE");
        var info = new FileInformation { Size = (uint)Marshal.SizeOf<FileInformation>(), Path = path };
        IntPtr pointer = Marshal.AllocHGlobal(Marshal.SizeOf<FileInformation>());
        Marshal.StructureToPtr(info, pointer, false);
        var data = new TrustData
        {
            Size = (uint)Marshal.SizeOf<TrustData>(),
            UIChoice = 2, // WTD_UI_NONE
            UnionChoice = 1, // WTD_CHOICE_FILE
            File = pointer,
            StateAction = 1, // WTD_STATEACTION_VERIFY
            ProviderFlags = 0x1000 // WTD_CACHE_ONLY_URL_RETRIEVAL
        };
        try
        {
            int result = WinVerifyTrust(new IntPtr(-1), ref action, ref data);
            return unchecked((uint)result).ToString("X8");
        }
        finally
        {
            data.StateAction = 2; // WTD_STATEACTION_CLOSE
            WinVerifyTrust(new IntPtr(-1), ref action, ref data);
            Marshal.DestroyStructure<FileInformation>(pointer);
            Marshal.FreeHGlobal(pointer);
        }
    }
}
