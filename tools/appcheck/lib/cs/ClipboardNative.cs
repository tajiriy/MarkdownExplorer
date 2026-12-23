using System;
using System.Runtime.InteropServices;
namespace MdxAppCheck
{
    public static class ClipboardNative
    {
        [DllImport("user32.dll")]
        public static extern uint GetClipboardSequenceNumber();

        [DllImport("user32.dll")]
        private static extern IntPtr GetClipboardOwner();

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

        // クリップボードに最後に書いたプロセスの ID。持ち主の窓がなければ 0
        public static uint OwnerProcessId()
        {
            IntPtr owner = GetClipboardOwner();
            if (owner == IntPtr.Zero) return 0;
            uint processId;
            GetWindowThreadProcessId(owner, out processId);
            return processId;
        }
    }
}
