using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

namespace NarrativeWorkbench.WpfCommon;

public static class WindowBoundsSafety
{
    public const double DefaultMinimumWidth = 420;
    public const double DefaultMinimumHeight = 280;

    private const int WmGetMinMaxInfo = 0x0024;
    private const int WmSettingChange = 0x001A;
    private const int WmDisplayChange = 0x007E;
    private const int WmExitSizeMove = 0x0232;
    private const uint MonitorDefaultToNearest = 0x00000002;
    private const uint SwpNoActivate = 0x0010;
    private const uint SwpNoZOrder = 0x0004;
    private static readonly ConditionalWeakTable<Window, SafetyState> States =
        new();
    private static int _isEnabled;

    public static void EnableForApplication()
    {
        if (Interlocked.Exchange(ref _isEnabled, 1) != 0)
        {
            return;
        }

        EventManager.RegisterClassHandler(
            typeof(Window),
            FrameworkElement.LoadedEvent,
            new RoutedEventHandler(Window_Loaded),
            handledEventsToo: true);
    }

    public static Rect CalculateContainedBounds(Rect bounds, Rect workArea)
    {
        if (workArea.Width <= 0 || workArea.Height <= 0)
        {
            return bounds;
        }

        var width = Math.Min(Math.Max(1, bounds.Width), workArea.Width);
        var height = Math.Min(Math.Max(1, bounds.Height), workArea.Height);
        var left = Math.Clamp(
            bounds.Left,
            workArea.Left,
            workArea.Right - width);
        var top = Math.Clamp(
            bounds.Top,
            workArea.Top,
            workArea.Bottom - height);
        return new Rect(left, top, width, height);
    }

    private static void Window_Loaded(object sender, RoutedEventArgs e)
    {
        if (sender is not Window window || States.TryGetValue(window, out _))
        {
            return;
        }

        window.MinWidth = Math.Max(window.MinWidth, DefaultMinimumWidth);
        window.MinHeight = Math.Max(window.MinHeight, DefaultMinimumHeight);

        var handle = new WindowInteropHelper(window).Handle;
        var source = HwndSource.FromHwnd(handle);
        if (handle == IntPtr.Zero || source is null)
        {
            return;
        }

        var state = new SafetyState(window, source);
        States.Add(window, state);
        source.AddHook(state.WindowProcedure);
        window.ContentRendered += state.Window_ContentRendered;
        window.StateChanged += state.Window_StateChanged;
        window.Closed += state.Window_Closed;
        state.ClampToWorkArea();
    }

    private sealed class SafetyState
    {
        private readonly Window _window;
        private readonly HwndSource _source;

        public SafetyState(Window window, HwndSource source)
        {
            _window = window;
            _source = source;
        }

        public IntPtr WindowProcedure(
            IntPtr windowHandle,
            int message,
            IntPtr wordParameter,
            IntPtr longParameter,
            ref bool handled)
        {
            if (message is WmExitSizeMove or WmDisplayChange or WmSettingChange)
            {
                _window.Dispatcher.BeginInvoke(
                    ClampToWorkArea,
                    DispatcherPriority.Loaded);
                return IntPtr.Zero;
            }

            if (message != WmGetMinMaxInfo || longParameter == IntPtr.Zero)
            {
                return IntPtr.Zero;
            }

            var information = Marshal.PtrToStructure<MinMaxInfo>(longParameter);
            var dpi = _source.CompositionTarget?.TransformToDevice
                ?? System.Windows.Media.Matrix.Identity;
            information.MinimumTrackSize.X = Math.Max(
                information.MinimumTrackSize.X,
                (int)Math.Ceiling(_window.MinWidth * dpi.M11));
            information.MinimumTrackSize.Y = Math.Max(
                information.MinimumTrackSize.Y,
                (int)Math.Ceiling(_window.MinHeight * dpi.M22));
            Marshal.StructureToPtr(information, longParameter, fDeleteOld: false);
            handled = true;
            return IntPtr.Zero;
        }

        public void Window_ContentRendered(object? sender, EventArgs e)
        {
            _window.ContentRendered -= Window_ContentRendered;
            ClampToWorkArea();
        }

        public void Window_StateChanged(object? sender, EventArgs e)
        {
            if (_window.WindowState == WindowState.Normal)
            {
                _window.Dispatcher.BeginInvoke(
                    ClampToWorkArea,
                    DispatcherPriority.Loaded);
            }
        }

        public void Window_Closed(object? sender, EventArgs e)
        {
            _source.RemoveHook(WindowProcedure);
            _window.ContentRendered -= Window_ContentRendered;
            _window.StateChanged -= Window_StateChanged;
            _window.Closed -= Window_Closed;
            States.Remove(_window);
        }

        public void ClampToWorkArea()
        {
            if (_window.WindowState != WindowState.Normal)
            {
                return;
            }

            var handle = _source.Handle;
            var monitor = MonitorFromWindow(handle, MonitorDefaultToNearest);
            var monitorInformation = new MonitorInfo
            {
                Size = Marshal.SizeOf<MonitorInfo>(),
            };
            if (monitor == IntPtr.Zero
                || !GetMonitorInfo(monitor, ref monitorInformation)
                || !GetWindowRect(handle, out var windowRectangle))
            {
                return;
            }

            var current = windowRectangle.ToRect();
            var contained = CalculateContainedBounds(
                current,
                monitorInformation.WorkArea.ToRect());
            if (contained == current)
            {
                return;
            }

            SetWindowPos(
                handle,
                IntPtr.Zero,
                (int)Math.Round(contained.X),
                (int)Math.Round(contained.Y),
                (int)Math.Round(contained.Width),
                (int)Math.Round(contained.Height),
                SwpNoActivate | SwpNoZOrder);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MinMaxInfo
    {
        public NativePoint Reserved;
        public NativePoint MaximumSize;
        public NativePoint MaximumPosition;
        public NativePoint MinimumTrackSize;
        public NativePoint MaximumTrackSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;

        public readonly Rect ToRect() => new(
            Left,
            Top,
            Math.Max(0, Right - Left),
            Math.Max(0, Bottom - Top));
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct MonitorInfo
    {
        public int Size;
        public NativeRect MonitorArea;
        public NativeRect WorkArea;
        public uint Flags;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(
        IntPtr windowHandle,
        uint flags);

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(
        IntPtr monitor,
        ref MonitorInfo monitorInformation);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(
        IntPtr windowHandle,
        out NativeRect rectangle);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(
        IntPtr windowHandle,
        IntPtr insertAfter,
        int x,
        int y,
        int width,
        int height,
        uint flags);
}
