using WindowsOpenCanvas.Configuration;
using WindowsOpenCanvas.Platform;

namespace WindowsOpenCanvas.Core;

internal sealed record WindowLayoutPlan(
    ManagedWindow Window,
    NativeMethods.RECT TargetVisualRect,
    NativeMethods.RECT ExposedStripRect,
    bool IsActive,
    bool NeedsRegionClip,
    NativeMethods.RECT AllowedClipRect,
    int ZOrderPriority = 0);

internal sealed class LayoutEngine
{
    public IReadOnlyList<WindowLayoutPlan> ComputeLayout(
        MonitorBounds monitor,
        IReadOnlyList<ManagedWindow> windowsOnMonitor,
        ManagedWindow? activeWindow,
        EdgeSide? incomingPreviousSide,
        AppSettings settings)
    {
        var visible = windowsOnMonitor
            .Where(w => w.IsManaged && !w.IsMinimized && NativeMethods.IsWindow(w.Hwnd))
            .ToList();

        if (visible.Count == 0)
            return Array.Empty<WindowLayoutPlan>();

        activeWindow ??= visible.OrderByDescending(w => w.LastActiveUtc).First();
        if (!visible.Contains(activeWindow))
            activeWindow = visible.OrderByDescending(w => w.LastActiveUtc).First();

        var rawWork = monitor.WorkArea;
        int vPad = Math.Clamp(settings.VerticalPaddingPx, 0, 40);
        int gap = Math.Clamp(settings.WindowGapPx, 0, 32);
        var work = new NativeMethods.RECT
        {
            Left = rawWork.Left,
            Top = rawWork.Top + vPad,
            Right = rawWork.Right,
            Bottom = rawWork.Bottom - vPad
        };
        var plans = new List<WindowLayoutPlan>(visible.Count);

        // Single window on monitor gets full work area
        if (visible.Count == 1)
        {
            activeWindow.AssignedSide = null;
            plans.Add(new WindowLayoutPlan(
                activeWindow,
                work,
                work,
                IsActive: true,
                NeedsRegionClip: false,
                AllowedClipRect: work));
            return plans;
        }

        double activeRatio = Math.Clamp(settings.ActiveWidthPercent, 50.0, 95.0) / 100.0;
        double secondaryRatio = Math.Clamp(settings.SecondaryVisibilityPercent, 5.0, 50.0) / 100.0;

        int stripBudget = Math.Max(48, (int)Math.Round(work.Width * secondaryRatio));
        int activeWidth = (int)Math.Round(work.Width * activeRatio);
        if (activeWidth + stripBudget > work.Width)
            activeWidth = Math.Max(200, work.Width - stripBudget);
        else
            stripBudget = work.Width - activeWidth;

        var inactive = visible
            .Where(w => w != activeWindow)
            .OrderBy(w => w.CustomOrder)
            .ThenBy(w => w.SequenceId)
            .ToList();

        AssignSides(inactive, incomingPreviousSide, settings.PositioningStrategy);

        foreach (var w in inactive)
        {
            w.LastSide = w.AssignedSide;
        }

        var leftWindows = inactive.Where(w => w.AssignedSide == EdgeSide.Left).ToList();
        var rightWindows = inactive.Where(w => w.AssignedSide == EdgeSide.Right).ToList();

        int leftStripTotal = 0;
        int rightStripTotal = 0;

        if (leftWindows.Count > 0 && rightWindows.Count > 0)
        {
            leftStripTotal = stripBudget / 2;
            rightStripTotal = stripBudget - leftStripTotal;
        }
        else if (leftWindows.Count > 0)
        {
            leftStripTotal = stripBudget;
        }
        else if (rightWindows.Count > 0)
        {
            rightStripTotal = stripBudget;
        }

        // Active window occupies the center/main stage with optional gap from edge strips
        int leftGap = leftWindows.Count > 0 ? gap : 0;
        int rightGap = rightWindows.Count > 0 ? gap : 0;
        var activeRect = new NativeMethods.RECT
        {
            Left = work.Left + leftStripTotal + leftGap,
            Top = work.Top,
            Right = work.Right - rightStripTotal - rightGap,
            Bottom = work.Bottom
        };

        activeWindow.AssignedSide = null;
        plans.Add(new WindowLayoutPlan(
            activeWindow,
            activeRect,
            activeRect,
            IsActive: true,
            NeedsRegionClip: false,
            AllowedClipRect: work,
            ZOrderPriority: int.MaxValue));

        // Keep inactive windows at the exact same width as the active stage so switching
        // is a pure horizontal slide with zero window-resize reflows or flicker.
        int peekWidth = Math.Max(200, activeRect.Width);

        // Left edge strips (index 0 = outermost, last = closest to center)
        if (leftWindows.Count > 0)
        {
            int sliceW = Math.Max(16, leftStripTotal / leftWindows.Count);
            for (int i = 0; i < leftWindows.Count; i++)
            {
                var w = leftWindows[i];
                int stripLeft = work.Left + i * sliceW;
                int stripRight = (i == leftWindows.Count - 1)
                    ? work.Left + leftStripTotal
                    : stripLeft + sliceW;

                var exposed = new NativeMethods.RECT
                {
                    Left = stripLeft,
                    Top = work.Top,
                    Right = stripRight,
                    Bottom = work.Bottom
                };

                var target = new NativeMethods.RECT
                {
                    Left = stripRight - peekWidth,
                    Top = work.Top,
                    Right = stripRight,
                    Bottom = work.Bottom
                };

                plans.Add(new WindowLayoutPlan(
                    w,
                    target,
                    exposed,
                    IsActive: false,
                    NeedsRegionClip: true,
                    AllowedClipRect: exposed,
                    ZOrderPriority: leftWindows.Count - 1 - i));
            }
        }

        // Right edge strips (index 0 = closest to center, last = outermost)
        if (rightWindows.Count > 0)
        {
            int sliceW = Math.Max(16, rightStripTotal / rightWindows.Count);
            int baseLeft = work.Right - rightStripTotal;
            for (int i = 0; i < rightWindows.Count; i++)
            {
                var w = rightWindows[i];
                int stripLeft = baseLeft + i * sliceW;
                int stripRight = (i == rightWindows.Count - 1)
                    ? work.Right
                    : stripLeft + sliceW;

                var exposed = new NativeMethods.RECT
                {
                    Left = stripLeft,
                    Top = work.Top,
                    Right = stripRight,
                    Bottom = work.Bottom
                };

                var target = new NativeMethods.RECT
                {
                    Left = stripLeft,
                    Top = work.Top,
                    Right = stripLeft + peekWidth,
                    Bottom = work.Bottom
                };

                plans.Add(new WindowLayoutPlan(
                    w,
                    target,
                    exposed,
                    IsActive: false,
                    NeedsRegionClip: true,
                    AllowedClipRect: exposed,
                    ZOrderPriority: i));
            }
        }

        return plans;
    }

    private static void AssignSides(
        IReadOnlyList<ManagedWindow> inactive,
        EdgeSide? incomingPreviousSide,
        PositioningMode mode)
    {
        if (mode == PositioningMode.RightOnly)
        {
            foreach (var w in inactive) w.AssignedSide = EdgeSide.Right;
            return;
        }

        if (mode == PositioningMode.LeftOnly)
        {
            foreach (var w in inactive) w.AssignedSide = EdgeSide.Left;
            return;
        }

        if (mode == PositioningMode.KeepSide)
        {
            for (int i = 0; i < inactive.Count; i++)
            {
                var w = inactive[i];
                w.AssignedSide = w.PinnedSide ?? w.LastSide ?? w.AssignedSide ?? (i % 2 == 0 ? EdgeSide.Right : EdgeSide.Left);
            }
            return;
        }

        // AlternatingLeftRight:
        // - Always honor explicit PinnedSide first.
        // - With 2 windows (1 inactive): outgoing window goes to the OPPOSITE side of where the
        //   incoming window came from, so 2 windows alternate Left <-> Center <-> Right.
        // - With 3+ windows (2+ inactive): keep Left and Right balanced (at most ceil(N/2) per side)
        //   while preserving existing LastSide assignments so strips don't randomly jump or bunch up.
        foreach (var w in inactive)
        {
            if (w.PinnedSide.HasValue)
            {
                w.AssignedSide = w.PinnedSide.Value;
            }
        }

        var unpinned = inactive.Where(w => !w.PinnedSide.HasValue).ToList();
        if (unpinned.Count == 0)
            return;

        if (inactive.Count == 1)
        {
            var single = unpinned[0];
            single.AssignedSide = incomingPreviousSide.HasValue
                ? (incomingPreviousSide == EdgeSide.Right ? EdgeSide.Left : EdgeSide.Right)
                : (single.LastSide ?? EdgeSide.Right);
            return;
        }

        int leftCount = inactive.Count(w => w.PinnedSide == EdgeSide.Left);
        int rightCount = inactive.Count(w => w.PinnedSide == EdgeSide.Right);
        int maxPerSide = (inactive.Count + 1) / 2;

        // Identify the most recently active unpinned window (the outgoing stage window, if any)
        var outgoing = unpinned.OrderByDescending(w => w.LastActiveUtc).First();
        var pending = new List<ManagedWindow>();

        foreach (var w in unpinned)
        {
            if (w == outgoing && incomingPreviousSide.HasValue)
            {
                pending.Add(w);
                continue;
            }

            if (w.LastSide == EdgeSide.Left && leftCount < maxPerSide)
            {
                w.AssignedSide = EdgeSide.Left;
                leftCount++;
            }
            else if (w.LastSide == EdgeSide.Right && rightCount < maxPerSide)
            {
                w.AssignedSide = EdgeSide.Right;
                rightCount++;
            }
            else
            {
                pending.Add(w);
            }
        }

        foreach (var w in pending)
        {
            if (leftCount < rightCount)
            {
                w.AssignedSide = EdgeSide.Left;
                leftCount++;
            }
            else if (rightCount < leftCount)
            {
                w.AssignedSide = EdgeSide.Right;
                rightCount++;
            }
            else if (w == outgoing && incomingPreviousSide.HasValue)
            {
                w.AssignedSide = incomingPreviousSide.Value;
                if (incomingPreviousSide.Value == EdgeSide.Left) leftCount++;
                else rightCount++;
            }
            else
            {
                w.AssignedSide = EdgeSide.Right;
                rightCount++;
            }
        }
    }
}
