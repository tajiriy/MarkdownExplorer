using System;
using System.Runtime.InteropServices;
using Accessibility;

namespace MdxAppCheck
{
    public class AccItem
    {
        public int Index; public string Name; public string Value; public int Role; public int State;
        public int Left; public int Top; public int Width; public int Height;
        public bool Unavailable { get { return (State & 0x1) != 0; } }
        public bool Selected { get { return (State & 0x2) != 0; } }
        public bool Focused { get { return (State & 0x4) != 0; } }
        public bool Pressed { get { return (State & 0x8) != 0; } }
        public bool Checked { get { return (State & 0x10) != 0; } }
        public bool Expanded { get { return (State & 0x200) != 0; } }
        public bool Collapsed { get { return (State & 0x400) != 0; } }
        public bool Invisible { get { return (State & 0x8000) != 0; } }
        public int CenterX { get { return Left + Width / 2; } }
        public int CenterY { get { return Top + Height / 2; } }
        public override string ToString() { return Index + ":" + Name; }
    }

    // MSAA（IAccessible）。WinForms の ToolStrip・StatusStrip・独自のタブの帯・一覧（仮想モードでも、OS の一覧の代理が名前と選択を返す）の子を読む。
    // 一覧の LVM_GETITEMTEXT のようにポインタを渡すメッセージを送らない（アプリが落ちる。08 §3）
    public static class Acc
    {
        [DllImport("oleacc.dll")]
        private static extern int AccessibleObjectFromWindow(IntPtr hwnd, uint id, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out IAccessible acc);
        [DllImport("oleacc.dll")]
        private static extern int AccessibleChildren(IAccessible container, int start, int count, [Out] object[] children, out int obtained);

        public static IAccessible FromWindow(IntPtr hwnd)
        {
            Guid iid = new Guid("618736E0-3C3D-11CF-810C-00AA00389B71");
            IAccessible acc;
            int hr = AccessibleObjectFromWindow(hwnd, 0xFFFFFFFC, ref iid, out acc);
            if (hr != 0) throw new COMException("AccessibleObjectFromWindow", hr);
            return acc;
        }

        private static AccItem Read(IAccessible acc, object child, int index)
        {
            AccItem item = new AccItem();
            item.Index = index;
            try { object v = acc.get_accName(child); item.Name = v == null ? null : v.ToString(); } catch (Exception) { }
            try { object v = acc.get_accValue(child); item.Value = v == null ? null : v.ToString(); } catch (Exception) { }
            try { item.Role = Convert.ToInt32(acc.get_accRole(child)); } catch (Exception) { }
            try { item.State = Convert.ToInt32(acc.get_accState(child)); } catch (Exception) { }
            try { int l, t, w, h; acc.accLocation(out l, out t, out w, out h, child); item.Left = l; item.Top = t; item.Width = w; item.Height = h; } catch (Exception) { }
            return item;
        }

        private static object[] Kids(IAccessible acc, int max)
        {
            int count = acc.accChildCount;
            if (max >= 0 && count > max) count = max;
            object[] kids = new object[count];
            int got = 0;
            if (count > 0)
            {
                int hr = AccessibleChildren(acc, 0, count, kids, out got);
                if (hr < 0) throw new COMException("AccessibleChildren", hr);
            }
            object[] result = new object[got];
            Array.Copy(kids, result, got);
            return result;
        }

        public static AccItem Self(IntPtr hwnd) { return Read(FromWindow(hwnd), 0, -1); }

        public static AccItem[] Children(IntPtr hwnd, int max)
        {
            IAccessible acc = FromWindow(hwnd);
            object[] kids = Kids(acc, max);
            AccItem[] items = new AccItem[kids.Length];
            for (int i = 0; i < kids.Length; i++)
            {
                IAccessible child = kids[i] as IAccessible;
                items[i] = child != null ? Read(child, 0, i) : Read(acc, kids[i], i);
            }
            return items;
        }

        // 子の既定の動作（ToolStrip の項目は PerformClick・ドロップダウンは開く、タブは選ぶ）。モーダルのダイアログを開く項目には使わない（閉じるまで返らない）
        public static void DoDefault(IntPtr hwnd, int index)
        {
            IAccessible acc = FromWindow(hwnd);
            object[] kids = Kids(acc, index + 1);
            if (index >= kids.Length) throw new ArgumentOutOfRangeException("index");
            IAccessible child = kids[index] as IAccessible;
            if (child != null) child.accDoDefaultAction(0); else acc.accDoDefaultAction(kids[index]);
        }
    }
}
