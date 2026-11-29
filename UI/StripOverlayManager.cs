using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using WindowsOpenCanvas.Core;
using WindowsOpenCanvas.Platform;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using Color = System.Windows.Media.Color;
using Cursors = System.Windows.Input.Cursors;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using Image = System.Windows.Controls.Image;
using Point = System.Windows.Point;
using VerticalAlignment = System.Windows.VerticalAlignment;

namespace WindowsOpenCanvas.UI;

internal sealed class StripOverlayManager : IDisposable
{
    private sealed class StripOverlayWindow : Window
    {
        private readonly Border _glassBorder;
        private readonly Border _sheenBorder;
        private readonly Border _iconPill;
        private readonly Image _iconImage;
        private readonly TextBlock _monogramText;
        private readonly Action<IntPtr> _onActivate;
        private IntPtr _targetHwnd;
        private IntPtr _ownHwnd;

        private static readonly Brush NormalBg = CreateGlassGradient(
            Color.FromArgb(0x6E, 0x1E, 0x29, 0x3B),
            Color.FromArgb(0x54, 0x0F, 0x17, 0x2A),
            Color.FromArgb(0x68, 0x1E, 0x29, 0x3B));

        private static readonly Brush HoverBg = CreateGlassGradient(
            Color.FromArgb(0x88, 0x1E, 0x29, 0x3B),
            Color.FromArgb(0x6E, 0x0F, 0x17, 0x2A),
            Color.FromArgb(0x82, 0x33, 0x41, 0x55));

        private static readonly SolidColorBrush NormalBorder = CreateFrozenBrush(Color.FromArgb(0x5A, 0xCB, 0xD5, 0xE1));
        private static readonly SolidColorBrush HoverBorder = CreateFrozenBrush(Color.FromArgb(0xCC, 0x38, 0xBD, 0xF8));
        private static readonly SolidColorBrush SheenBorder = CreateFrozenBrush(Color.FromArgb(0x28, 0xFF, 0xFF, 0xFF));
        private static readonly SolidColorBrush PillBg = CreateFrozenBrush(Color.FromArgb(0xAC, 0x0F, 0x17, 0x2A));
        private static readonly SolidColorBrush PillBorder = CreateFrozenBrush(Color.FromArgb(0x70, 0xE2, 0xE8, 0xF0));

        public StripOverlayWindow(Action<IntPtr> onActivate)
        {
            _onActivate = onActivate;

            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = true;
            ResizeMode = ResizeMode.NoResize;
            Cursor = Cursors.Hand;

            _iconImage = new Image
            {
                Width = 28,
                Height = 28,
                Stretch = Stretch.Uniform
            };
            RenderOptions.SetBitmapScalingMode(_iconImage, BitmapScalingMode.HighQuality);

            _monogramText = new TextBlock
            {
                FontSize = 13,
                FontWeight = FontWeights.Bold,
                Foreground = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Collapsed
            };

            var pillContent = new Grid();
            pillContent.Children.Add(_iconImage);
            pillContent.Children.Add(_monogramText);

            _iconPill = new Border
            {
                Background = PillBg,
                BorderBrush = PillBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(7),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Child = pillContent
            };

            _sheenBorder = new Border
            {
                BorderBrush = SheenBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(7),
                Child = _iconPill
            };

            _glassBorder = new Border
            {
                Background = NormalBg,
                BorderBrush = NormalBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Child = _sheenBorder
            };

            Content = _glassBorder;

            SourceInitialized += OnSourceInitialized;
            MouseEnter += (_, _) =>
            {
                _glassBorder.Background = HoverBg;
                _glassBorder.BorderBrush = HoverBorder;
            };
            MouseLeave += (_, _) =>
            {
                _glassBorder.Background = NormalBg;
                _glassBorder.BorderBrush = NormalBorder;
            };
            MouseLeftButtonDown += (_, e) =>
            {
                e.Handled = true;
                if (_targetHwnd != IntPtr.Zero)
                    _onActivate(_targetHwnd);
            };
        }

        private void OnSourceInitialized(object? sender, EventArgs e)
        {
            _ownHwnd = new WindowInteropHelper(this).Handle;
            if (_ownHwnd == IntPtr.Zero) return;

            long exStyle = NativeMethods.GetWindowLongPtr(_ownHwnd, NativeMethods.GWL_EXSTYLE).ToInt64();
            exStyle |= NativeMethods.WS_EX_NOACTIVATE | NativeMethods.WS_EX_TOOLWINDOW;
            SetWindowLongPtr(_ownHwnd, NativeMethods.GWL_EXSTYLE, new IntPtr(exStyle));
        }

        public void BindAndShow(ManagedWindow win)
        {
            _targetHwnd = win.Hwnd;
            ToolTip = $"{win.ProcessName} — {win.Title}";

            win.AppIcon ??= WindowHelper.GetWindowIcon(win.Hwnd);

            var rect = win.ExposedStripRect;
            int iconSize = Math.Clamp(rect.Width - 20, 16, 28);
            _iconImage.Width = iconSize;
            _iconImage.Height = iconSize;
            _iconPill.Padding = new Thickness(rect.Width < 40 ? 4 : 7);

            if (win.AppIcon != null)
            {
                _iconImage.Source = win.AppIcon;
                _iconImage.Visibility = Visibility.Visible;
                _monogramText.Visibility = Visibility.Collapsed;
            }
            else
            {
                _iconImage.Source = null;
                _iconImage.Visibility = Visibility.Collapsed;
                string proc = win.ProcessName.Trim();
                _monogramText.Text = proc.Length >= 2 ? proc[..2].ToUpperInvariant() : proc.ToUpperInvariant();
                _monogramText.FontSize = rect.Width < 40 ? 10 : 13;
                _monogramText.Visibility = Visibility.Visible;
            }

            if (!IsVisible)
            {
                Show();
            }

            if (_ownHwnd != IntPtr.Zero)
            {
                NativeMethods.SetWindowPos(
                    _ownHwnd,
                    new IntPtr(-1), // HWND_TOPMOST
                    rect.Left,
                    rect.Top,
                    Math.Max(8, rect.Width),
                    Math.Max(8, rect.Height),
                    NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_SHOWWINDOW);
            }
        }

        private static LinearGradientBrush CreateGlassGradient(Color c1, Color c2, Color c3)
        {
            var g = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0),
                EndPoint = new Point(1, 1)
            };
            g.GradientStops.Add(new GradientStop(c1, 0.0));
            g.GradientStops.Add(new GradientStop(c2, 0.5));
            g.GradientStops.Add(new GradientStop(c3, 1.0));
            g.Freeze();
            return g;
        }

        private static SolidColorBrush CreateFrozenBrush(Color color)
        {
            var b = new SolidColorBrush(color);
            b.Freeze();
            return b;
        }

        [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
        private static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong);
    }

    private readonly Action<IntPtr> _activateCallback;
    private readonly List<StripOverlayWindow> _pool = new();

    public StripOverlayManager(Action<IntPtr> activateCallback)
    {
        _activateCallback = activateCallback;
    }

    public void UpdateOverlays(IEnumerable<ManagedWindow> inactiveStrips)
    {
        var list = inactiveStrips
            .Where(w => w.IsManaged && !w.IsMinimized && w.ExposedStripRect.Width >= 12 && w.ExposedStripRect.Height >= 40)
            .ToList();

        while (_pool.Count < list.Count)
        {
            _pool.Add(new StripOverlayWindow(_activateCallback));
        }

        for (int i = 0; i < list.Count; i++)
        {
            _pool[i].BindAndShow(list[i]);
        }

        for (int i = list.Count; i < _pool.Count; i++)
        {
            if (_pool[i].IsVisible)
                _pool[i].Hide();
        }
    }

    public void HideAll()
    {
        foreach (var overlay in _pool)
        {
            if (overlay.IsVisible)
                overlay.Hide();
        }
    }

    public void Dispose()
    {
        foreach (var overlay in _pool)
        {
            overlay.Close();
        }
        _pool.Clear();
    }
}
