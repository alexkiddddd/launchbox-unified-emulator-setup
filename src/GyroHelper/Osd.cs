using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

/// <summary>
/// A short on-screen notice over the game (for example the gyro speed). The window never takes the focus or the
/// mouse, so the emulator and the frontend keep the foreground. It runs on its own UI thread.
/// </summary>
internal sealed class Osd : IDisposable
{
    private readonly Thread thread;
    private readonly ManualResetEventSlim ready = new();
    private NoticeForm? form;

    internal Osd()
    {
        thread = new Thread(() =>
        {
            Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
            form = new NoticeForm();
            _ = form.Handle; // create the window so Invoke works before it is first shown
            ready.Set();
            Application.Run();
        }) { IsBackground = true, Name = "On-screen notice" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        ready.Wait(2000);
    }

    /// <summary>Shows the text at the top of the given window's monitor for the given time.</summary>
    internal void Show(string text, nint window, int milliseconds = 1500)
    {
        if (form is { IsHandleCreated: true } notice)
            notice.BeginInvoke(() => notice.Notify(text, window, milliseconds));
    }

    internal static string LastPlacement => NoticeForm.LastPlacement;

    public void Dispose()
    {
        if (form is { IsHandleCreated: true } notice)
            notice.BeginInvoke(() => { notice.Close(); Application.ExitThread(); });
    }

    private sealed class NoticeForm : Form
    {
        private const int NoActivate = 0x08000000, ExTopMost = 0x00000008, ToolWindow = 0x00000080,
            Transparent = 0x00000020, Layered = 0x00080000;
        private const int ShowNoActivate = 4;
        private readonly Label label = new()
        {
            AutoSize = true,
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 20f, FontStyle.Bold),
            Padding = new Padding(18, 10, 18, 10)
        };
        private readonly System.Windows.Forms.Timer hide = new();

        internal NoticeForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            BackColor = Color.FromArgb(24, 24, 24);
            Opacity = 0.85;
            label.Location = Point.Empty;
            Controls.Add(label);
            // Shown and hidden with ShowWindow directly, so hide it the same way (WinForms' Visible is not updated).
            hide.Tick += (_, _) => { hide.Stop(); ShowWindow(Handle, 0); };
        }

        /// <summary>Where the last notice went, for the --notice check.</summary>
        internal static string LastPlacement { get; private set; } = "";

        protected override bool ShowWithoutActivation => true;

        protected override CreateParams CreateParams
        {
            get
            {
                var parameters = base.CreateParams;
                // Never activated, always on top, out of Alt+Tab, and clicks pass through to the game.
                parameters.ExStyle |= NoActivate | ExTopMost | ToolWindow | Transparent | Layered;
                return parameters;
            }
        }

        internal void Notify(string text, nint window, int milliseconds)
        {
            label.Text = text;
            // Centre on the game's own window; its rectangle uses the same coordinates as SetWindowPos here, whatever
            // the display scaling.
            var area = window != 0 && GetWindowRect(window, out var rect) && rect.Right > rect.Left
                ? Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom)
                : Screen.PrimaryScreen!.Bounds;
            // Size the window to the measured text before centring it on the game's monitor; long notices wrap at
            // most of the game's width.
            label.MaximumSize = new Size(Math.Max(320, area.Width * 4 / 5), 0);
            var size = label.PreferredSize;
            label.Size = size;
            var left = area.Left + (area.Width - size.Width) / 2;
            var top = area.Top + area.Height / 12;
            SetWindowPos(Handle, -1, left, top, size.Width, size.Height, 0x0010); // HWND_TOPMOST, no activation
            ShowWindow(Handle, ShowNoActivate);
            GetWindowRect(Handle, out var shown);
            LastPlacement = $"area={area} size={size} left={left} top={top} shown={shown.Left},{shown.Top},{shown.Right},{shown.Bottom}";
            hide.Stop();
            hide.Interval = milliseconds;
            hide.Start();
        }

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(nint window, int command);

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(nint window, out NativeRect rect);

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeRect
        {
            public int Left, Top, Right, Bottom;
        }

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);
    }
}
