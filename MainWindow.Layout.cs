using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace CodegaVpn;

public partial class MainWindow
{
    private const double PreferredMinWidth = 460;
    private const double PreferredMinHeight = 300;

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        UpdateDisplayLimits();
        LocationChanged += (_, _) => UpdateDisplayLimits();
        DpiChanged += (_, _) => Dispatcher.InvokeAsync(UpdateDisplayLimits, DispatcherPriority.Loaded);
        SizeChanged += (_, args) =>
        {
            if (args.HeightChanged && SizeToContent == SizeToContent.Height)
                Dispatcher.InvokeAsync(KeepAutomaticHeightOnScreen, DispatcherPriority.Loaded);
        };
    }

    private void UpdateDisplayLimits()
    {
        var handle = new WindowInteropHelper(this).Handle;
        if (handle == IntPtr.Zero || HwndSource.FromHwnd(handle)?.CompositionTarget is not { } target)
            return;

        var workArea = Forms.Screen.FromHandle(handle).WorkingArea;
        var size = target.TransformFromDevice.Transform(new Vector(workArea.Width, workArea.Height));
        MinWidth = Math.Min(PreferredMinWidth, size.X);
        MinHeight = Math.Min(PreferredMinHeight, size.Y);
        MaxWidth = size.X;
        MaxHeight = size.Y;
    }

    private void KeepAutomaticHeightOnScreen()
    {
        if (!IsVisible || WindowState != WindowState.Normal || SizeToContent != SizeToContent.Height)
            return;

        var handle = new WindowInteropHelper(this).Handle;
        if (!GetWindowRect(handle, out var window))
            return;

        var workArea = Forms.Screen.FromHandle(handle).WorkingArea;
        if (window.Bottom <= workArea.Bottom)
            return;

        var top = Math.Max(workArea.Top, workArea.Bottom - (window.Bottom - window.Top));
        const uint noSize = 0x0001, noZOrder = 0x0004, noActivate = 0x0010;
        SetWindowPos(handle, IntPtr.Zero, window.Left, top, 0, 0, noSize | noZOrder | noActivate);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WindowBounds
    {
        public int Left, Top, Right, Bottom;
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(IntPtr handle, out WindowBounds bounds);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(IntPtr handle, IntPtr insertAfter, int left, int top, int width, int height, uint flags);
}
