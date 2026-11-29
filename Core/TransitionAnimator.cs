using System.Diagnostics;
using System.Windows.Media;
using WindowsOpenCanvas.Configuration;
using WindowsOpenCanvas.Platform;

namespace WindowsOpenCanvas.Core;

internal sealed class TransitionAnimator : IDisposable
{
    private sealed class AnimationItem
    {
        public required ManagedWindow Window { get; init; }
        public required NativeMethods.RECT StartRect { get; init; }
        public required NativeMethods.RECT TargetRect { get; init; }
        public required WindowInsets Insets { get; init; }
        public required bool IsActive { get; init; }
        public required bool NeedsRegionClip { get; init; }
        public required NativeMethods.RECT AllowedClipRect { get; init; }
        public required bool SizeMatchesTarget { get; init; }
        public required int ZOrderPriority { get; init; }
    }

    private readonly Stopwatch _stopwatch = new();
    private readonly List<AnimationItem> _items = new();
    private int _durationMs = 220;
    private EasingType _easing = EasingType.CubicOut;
    private DateTime _cooldownUntilUtc = DateTime.MinValue;
    private bool _firstFrame;
    private bool _renderingHooked;

    public bool IsAnimating { get; private set; }
    public bool IsInCooldown => IsAnimating || DateTime.UtcNow < _cooldownUntilUtc;
    public event Action? AnimationStarted;
    public event Action? AnimationCompleted;

    public TransitionAnimator(System.Windows.Threading.Dispatcher _)
    {
    }

    public void AnimateTo(IReadOnlyList<WindowLayoutPlan> plans, AppSettings settings)
    {
        StopRendering();
        _items.Clear();

        if (plans.Count == 0)
        {
            IsAnimating = false;
            return;
        }

        _durationMs = Math.Clamp(settings.AnimationDurationMs, 0, 1000);
        _easing = settings.EasingMode;

        foreach (var plan in plans)
        {
            var hwnd = plan.Window.Hwnd;
            if (!NativeMethods.IsWindow(hwnd)) continue;

            if (NativeMethods.IsZoomed(hwnd))
            {
                NativeMethods.ShowWindow(hwnd, NativeMethods.SW_RESTORE);
            }

            var current = WindowHelper.GetVisualRect(hwnd);
            var insets = WindowHelper.GetDwmInsets(hwnd);

            plan.Window.TargetVisualRect = plan.TargetVisualRect;
            plan.Window.ExposedStripRect = plan.ExposedStripRect;

            if (plan.Window.HasRegionClip)
            {
                WindowHelper.ClearRegionClip(hwnd);
                plan.Window.HasRegionClip = false;
            }

            bool sameSize = Math.Abs(current.Width - plan.TargetVisualRect.Width) <= 2 &&
                            Math.Abs(current.Height - plan.TargetVisualRect.Height) <= 2;

            _items.Add(new AnimationItem
            {
                Window = plan.Window,
                StartRect = current,
                TargetRect = plan.TargetVisualRect,
                Insets = insets,
                IsActive = plan.IsActive,
                NeedsRegionClip = plan.NeedsRegionClip,
                AllowedClipRect = plan.AllowedClipRect,
                SizeMatchesTarget = sameSize,
                ZOrderPriority = plan.ZOrderPriority
            });
        }

        _firstFrame = true;
        AnimationStarted?.Invoke();

        if (_durationMs <= 16)
        {
            ApplyFrame(1.0, isFinal: true);
            FinishAnimation();
            return;
        }

        IsAnimating = true;
        _stopwatch.Restart();
        StartRendering();
    }

    private void StartRendering()
    {
        if (!_renderingHooked)
        {
            CompositionTarget.Rendering += OnRendering;
            _renderingHooked = true;
        }
    }

    private void StopRendering()
    {
        if (_renderingHooked)
        {
            CompositionTarget.Rendering -= OnRendering;
            _renderingHooked = false;
        }
    }

    private void OnRendering(object? sender, EventArgs e)
    {
        if (!IsAnimating)
        {
            StopRendering();
            return;
        }

        double elapsed = _stopwatch.Elapsed.TotalMilliseconds;
        double t = Math.Clamp(elapsed / _durationMs, 0.0, 1.0);
        double eased = Ease(t, _easing);
        bool isFinal = t >= 1.0;

        ApplyFrame(eased, isFinal);

        if (isFinal)
        {
            FinishAnimation();
        }
    }

    private void ApplyFrame(double progress, bool isFinal)
    {
        if (_items.Count == 0) return;

        var ordered = _items
            .Where(i => NativeMethods.IsWindow(i.Window.Hwnd))
            .OrderBy(i => i.ZOrderPriority)
            .ToList();

        if (ordered.Count == 0) return;

        bool deferredOk = false;
        if (_firstFrame || isFinal)
        {
            // Commit positions and top-to-bottom Z-order atomically in one frame so DirectComposition/Electron
            // windows never reorder asynchronously behind each other's backs.
            var topDown = ordered.AsEnumerable().Reverse().ToList();
            IntPtr hdwp = NativeMethods.BeginDeferWindowPos(topDown.Count);
            if (hdwp != IntPtr.Zero)
            {
                IntPtr insertAfter = NativeMethods.HWND_TOP;
                bool allOk = true;
                foreach (var item in topDown)
                {
                    var visual = LerpRect(item.StartRect, item.TargetRect, progress);
                    item.Window.CurrentVisualRect = visual;
                    var raw = WindowHelper.VisualToRawRect(visual, item.Insets);
                    int w = Math.Max(50, item.TargetRect.Width + item.Insets.Left + item.Insets.Right);
                    int h = Math.Max(50, item.TargetRect.Height + item.Insets.Top + item.Insets.Bottom);

                    uint flags = NativeMethods.SWP_NOACTIVATE;
                    if (!_firstFrame && !isFinal || item.SizeMatchesTarget)
                        flags |= NativeMethods.SWP_NOSIZE;
                    if (!isFinal)
                        flags |= NativeMethods.SWP_NOSENDCHANGING;

                    hdwp = NativeMethods.DeferWindowPos(hdwp, item.Window.Hwnd, insertAfter, raw.Left, raw.Top, w, h, flags);
                    if (hdwp == IntPtr.Zero)
                    {
                        allOk = false;
                        break;
                    }
                    insertAfter = item.Window.Hwnd;
                }

                if (allOk)
                {
                    deferredOk = NativeMethods.EndDeferWindowPos(hdwp);
                }
            }
        }

        if (!deferredOk)
        {
            foreach (var item in ordered)
            {
                var visual = LerpRect(item.StartRect, item.TargetRect, progress);
                item.Window.CurrentVisualRect = visual;
                var raw = WindowHelper.VisualToRawRect(visual, item.Insets);

                bool applySize = _firstFrame || isFinal;
                int w = Math.Max(50, item.TargetRect.Width + item.Insets.Left + item.Insets.Right);
                int h = Math.Max(50, item.TargetRect.Height + item.Insets.Top + item.Insets.Bottom);

                uint flags = NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_ASYNCWINDOWPOS;

                if (!applySize || item.SizeMatchesTarget)
                    flags |= NativeMethods.SWP_NOSIZE;

                if (!_firstFrame && !isFinal)
                    flags |= NativeMethods.SWP_NOZORDER;

                if (!isFinal)
                    flags |= NativeMethods.SWP_NOSENDCHANGING;

                IntPtr insertAfter = (_firstFrame || isFinal) ? NativeMethods.HWND_TOP : IntPtr.Zero;

                NativeMethods.SetWindowPos(
                    item.Window.Hwnd,
                    insertAfter,
                    raw.Left,
                    raw.Top,
                    w,
                    h,
                    flags);
            }
        }

        if (isFinal)
        {
            foreach (var item in ordered)
            {
                if (!item.NeedsRegionClip) continue;
                var raw = WindowHelper.VisualToRawRect(item.TargetRect, item.Insets);
                WindowHelper.ApplyRegionClip(item.Window.Hwnd, raw, item.AllowedClipRect);
                item.Window.HasRegionClip = true;
            }
        }

        _firstFrame = false;
    }

    private void FinishAnimation()
    {
        StopRendering();
        _stopwatch.Stop();
        IsAnimating = false;
        _cooldownUntilUtc = DateTime.UtcNow.AddMilliseconds(450);
        AnimationCompleted?.Invoke();
    }

    private static NativeMethods.RECT LerpRect(NativeMethods.RECT a, NativeMethods.RECT b, double t) =>
        new()
        {
            Left = (int)Math.Round(a.Left + (b.Left - a.Left) * t),
            Top = (int)Math.Round(a.Top + (b.Top - a.Top) * t),
            Right = (int)Math.Round(a.Right + (b.Right - a.Right) * t),
            Bottom = (int)Math.Round(a.Bottom + (b.Bottom - a.Bottom) * t)
        };

    private static double Ease(double t, EasingType easing) => easing switch
    {
        EasingType.Linear => t,
        EasingType.CubicOut => 1.0 - Math.Pow(1.0 - t, 3),
        EasingType.QuintOut => 1.0 - Math.Pow(1.0 - t, 5),
        EasingType.EaseInOut => t < 0.5 ? 4 * t * t * t : 1 - Math.Pow(-2 * t + 2, 3) / 2,
        _ => 1.0 - Math.Pow(1.0 - t, 3)
    };

    public void Stop()
    {
        StopRendering();
        _stopwatch.Stop();
        _items.Clear();
        IsAnimating = false;
    }

    public void Dispose()
    {
        StopRendering();
    }
}
