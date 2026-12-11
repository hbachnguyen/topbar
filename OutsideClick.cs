using System;
using System.Runtime.InteropServices;
using System.Windows.Threading;

partial class CornerNote {
    delegate IntPtr MouseCallback(int code,IntPtr message,IntPtr data);
    [DllImport("user32",SetLastError=true)] static extern IntPtr SetWindowsHookEx(int kind,MouseCallback fn,IntPtr module,uint thread);
    [DllImport("user32")] static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32")] static extern IntPtr CallNextHookEx(IntPtr hook,int code,IntPtr message,IntPtr data);
    [DllImport("kernel32",CharSet=CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);
    [DllImport("user32")] static extern IntPtr WindowFromPoint(System.Drawing.Point point);
    IntPtr clickHook;
    MouseCallback clickCallback;
    int visibilityGeneration;

    void TrackOutsideClicks() {
        clickCallback = OnMouseMessage;
        window.IsVisibleChanged += delegate {
            visibilityGeneration++;
            if (window.IsVisible && clickHook == IntPtr.Zero)
                clickHook = SetWindowsHookEx(14,clickCallback,GetModuleHandle(null),0);
            else if (!window.IsVisible && clickHook != IntPtr.Zero) {
                UnhookWindowsHookEx(clickHook);
                clickHook = IntPtr.Zero;
            }
        };
    }
    IntPtr OnMouseMessage(int code,IntPtr message,IntPtr data) {
        int id = message.ToInt32();
        if (!expanded && code >= 0 && (id == 0x201 || id == 0x204 || id == 0x207 || id == 0x20B)) {
            var point = new System.Drawing.Point(Marshal.ReadInt32(data),Marshal.ReadInt32(data,4));
            uint owner;
            if (WindowProcess(WindowFromPoint(point),out owner) != 0 && owner != processId) {
                int opened = visibilityGeneration;
                window.Dispatcher.BeginInvoke(DispatcherPriority.Input,new Action(delegate {
                    if (!expanded && opened == visibilityGeneration && window.IsVisible) HideNote();
                }));
            }
        }
        return CallNextHookEx(IntPtr.Zero,code,message,data);
    }
}
