using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using WindowsOpenCanvas.Configuration;
using WindowsOpenCanvas.Core;
using WindowsOpenCanvas.Platform;

namespace WindowsOpenCanvas;

public partial class MainWindow : Window
{
    private sealed record DesktopTarget(MonitorBounds Monitor, Guid? VirtualDesktopId, string Label);
    private sealed record WindowRowItem(
        IntPtr Hwnd,
        string ProcessName,
        string Title,
        string RoleBadge,
        string RoleBg,
        string MainBg,
        string LeftBg,
        string AutoBg,
        string RightBg);

    private readonly OpenCanvasManager _manager;
    private readonly Action _exitAction;
    private readonly List<System.Windows.Controls.CheckBox> _monitorCheckBoxes = [];
    private readonly List<System.Windows.Controls.CheckBox> _desktopCheckBoxes = [];
    private List<DesktopTarget> _desktopTargets = [];
    private int _selectedDesktopIndex;
    private bool _isLoading;
    private bool _forceClose;
    private System.Windows.Point _dragStartPoint;
    private IntPtr _dragSourceHwnd;

    internal MainWindow(OpenCanvasManager manager, Action exitAction)
    {
        InitializeComponent();
        _manager = manager;
        _exitAction = exitAction;

        _manager.StateChanged += () => Dispatcher.Invoke(RefreshLists);
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible)
                _manager.ScanEligibleWindows(relayoutIfEnabled: false);
        };
        LoadFromSettings();
        RefreshLists();
    }

    public void ForceClose()
    {
        _forceClose = true;
        Close();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_forceClose)
        {
            if (_manager.Settings.MinimizeToTrayOnClose)
            {
                e.Cancel = true;
                Hide();
                return;
            }

            // Close (X) exits and restores all windows automatically
            e.Cancel = true;
            Dispatcher.BeginInvoke(_exitAction);
            return;
        }
        base.OnClosing(e);
    }

    private void LoadFromSettings()
    {
        _isLoading = true;
        try
        {
            var s = _manager.Settings;
            EnabledCheckBox.IsChecked = s.Enabled;
            VirtualDesktopOnlyCheckBox.IsChecked = s.CurrentVirtualDesktopOnly;
            ActiveWidthSlider.Value = s.ActiveWidthPercent;
            SecondaryStripSlider.Value = s.SecondaryVisibilityPercent;
            MaxWindowsSlider.Value = s.MaxManagedWindows;
            WindowGapSlider.Value = s.WindowGapPx;
            VerticalPaddingSlider.Value = s.VerticalPaddingPx;
            AutoManageCheckBox.IsChecked = s.AutoManageNewWindows;
            HoverDelaySlider.Value = s.HoverDelayMs;
            AnimDurationSlider.Value = s.AnimationDurationMs;
            StartupCheckBox.IsChecked = s.StartWithWindows;
            MinimizeToTrayCheckBox.IsChecked = s.MinimizeToTrayOnClose;

            SelectComboByTag(SwitchModeCombo, s.ActivationMode.ToString());
            QuickHoverCheckBox.IsChecked = s.IsHoverEnabled;
            SelectComboByTag(PositioningCombo, s.PositioningStrategy.ToString());
            SelectComboByTag(EasingCombo, s.EasingMode.ToString());
            PopulateMonitors(s);
            PopulateVirtualDesktops(s);
            UpdateValueLabels();
        }
        finally
        {
            _isLoading = false;
        }
    }

    private void PopulateMonitors(AppSettings s)
    {
        MonitorsPanel.Children.Clear();
        _monitorCheckBoxes.Clear();

        var monitors = MonitorService.GetAllMonitors();
        foreach (var mon in monitors)
        {
            bool isChecked = s.EnabledMonitorIds.Count == 0 ||
                             s.EnabledMonitorIds.Contains(mon.DeviceName, StringComparer.OrdinalIgnoreCase);

            var cb = new System.Windows.Controls.CheckBox
            {
                Content = mon.DisplayLabel,
                Tag = mon.DeviceName,
                IsChecked = isChecked,
                Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(241, 245, 249)),
                Margin = new Thickness(0, 0, 0, 4)
            };
            cb.Checked += OnMonitorCheckChanged;
            cb.Unchecked += OnMonitorCheckChanged;
            MonitorsPanel.Children.Add(cb);
            _monitorCheckBoxes.Add(cb);
        }
    }

    private void OnMonitorCheckChanged(object sender, RoutedEventArgs e)
    {
        if (_isLoading) return;

        var selected = _monitorCheckBoxes
            .Where(cb => cb.IsChecked == true && cb.Tag is string)
            .Select(cb => (string)cb.Tag)
            .ToList();

        // Prevent unchecking every monitor silently — keep at least one or clear to none
        var s = _manager.Settings;
        s.EnabledMonitorIds = selected.Count == _monitorCheckBoxes.Count ? [] : selected;
        if (selected.Count == 0)
        {
            // Keep a sentinel so 0 selected actually disables all monitors rather than meaning "all"
            s.EnabledMonitorIds = ["__NONE__"];
        }

        _manager.UpdateSettings(s);
    }

    private static void SelectComboByTag(System.Windows.Controls.ComboBox combo, string tag)
    {
        foreach (ComboBoxItem item in combo.Items)
        {
            if (string.Equals(item.Tag?.ToString(), tag, StringComparison.Ordinal))
            {
                combo.SelectedItem = item;
                break;
            }
        }
    }

    private void UpdateValueLabels()
    {
        ActiveWidthValue.Text = $"{(int)ActiveWidthSlider.Value}%";
        SecondaryStripValue.Text = $"{(int)SecondaryStripSlider.Value}%";
        MaxWindowsValue.Text = $"{(int)MaxWindowsSlider.Value}";
        WindowGapValue.Text = $"{(int)WindowGapSlider.Value} px";
        VerticalPaddingValue.Text = $"{(int)VerticalPaddingSlider.Value} px";
        HoverDelayValue.Text = $"{(int)HoverDelaySlider.Value} ms";
        AnimDurationValue.Text = $"{(int)AnimDurationSlider.Value} ms";
    }

    private void ApplySettings()
    {
        if (_isLoading) return;

        var s = _manager.Settings;
        s.Enabled = EnabledCheckBox.IsChecked == true;
        s.CurrentVirtualDesktopOnly = VirtualDesktopOnlyCheckBox.IsChecked == true;
        s.ActiveWidthPercent = ActiveWidthSlider.Value;
        s.SecondaryVisibilityPercent = SecondaryStripSlider.Value;
        s.MaxManagedWindows = (int)MaxWindowsSlider.Value;
        s.WindowGapPx = (int)WindowGapSlider.Value;
        s.VerticalPaddingPx = (int)VerticalPaddingSlider.Value;
        s.AutoManageNewWindows = AutoManageCheckBox.IsChecked == true;
        s.HoverDelayMs = (int)HoverDelaySlider.Value;
        s.AnimationDurationMs = (int)AnimDurationSlider.Value;
        s.StartWithWindows = StartupCheckBox.IsChecked == true;
        s.MinimizeToTrayOnClose = MinimizeToTrayCheckBox.IsChecked == true;

        if (SwitchModeCombo.SelectedItem is ComboBoxItem switchItem &&
            Enum.TryParse<SwitchMode>(switchItem.Tag?.ToString(), out var switchMode))
        {
            s.ActivationMode = switchMode;
            _isLoading = true;
            QuickHoverCheckBox.IsChecked = s.IsHoverEnabled;
            _isLoading = false;
        }

        if (PositioningCombo.SelectedItem is ComboBoxItem posItem &&
            Enum.TryParse<PositioningMode>(posItem.Tag?.ToString(), out var posMode))
        {
            s.PositioningStrategy = posMode;
        }

        if (EasingCombo.SelectedItem is ComboBoxItem easeItem &&
            Enum.TryParse<EasingType>(easeItem.Tag?.ToString(), out var easeMode))
        {
            s.EasingMode = easeMode;
        }

        _manager.UpdateSettings(s);
    }

    private void PopulateVirtualDesktops(AppSettings s)
    {
        VirtualDesktopsPanel.Children.Clear();
        _desktopCheckBoxes.Clear();

        var desktops = VirtualDesktopHelper.GetVirtualDesktops();
        if (desktops.Count == 0)
        {
            VirtualDesktopsPanel.Children.Add(new TextBlock
            {
                Text = "Single virtual desktop active",
                Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(148, 163, 184)),
                FontSize = 12
            });
            return;
        }

        foreach (var vd in desktops)
        {
            bool isChecked = s.EnabledVirtualDesktopIds.Count == 0 ||
                             s.EnabledVirtualDesktopIds.Contains(vd.Id);

            var cb = new System.Windows.Controls.CheckBox
            {
                Content = vd.DisplayLabel,
                Tag = vd.Id,
                IsChecked = isChecked,
                Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(241, 245, 249)),
                Margin = new Thickness(0, 0, 0, 4)
            };
            cb.Checked += OnVirtualDesktopCheckChanged;
            cb.Unchecked += OnVirtualDesktopCheckChanged;
            VirtualDesktopsPanel.Children.Add(cb);
            _desktopCheckBoxes.Add(cb);
        }
    }

    private void OnVirtualDesktopCheckChanged(object sender, RoutedEventArgs e)
    {
        if (_isLoading) return;

        var selected = _desktopCheckBoxes
            .Where(cb => cb.IsChecked == true && cb.Tag is Guid)
            .Select(cb => (Guid)cb.Tag)
            .ToList();

        var s = _manager.Settings;
        s.EnabledVirtualDesktopIds = selected.Count == _desktopCheckBoxes.Count ? [] : selected;
        if (selected.Count == 0)
        {
            s.EnabledVirtualDesktopIds = [Guid.Empty];
        }

        _manager.UpdateSettings(s);
    }

    private void RefreshLists()
    {
        _isLoading = true;
        try
        {
            EnabledCheckBox.IsChecked = _manager.Settings.Enabled;
        }
        finally
        {
            _isLoading = false;
        }

        RebuildDesktopTargets();
        var currentTarget = _desktopTargets.ElementAtOrDefault(_selectedDesktopIndex);
        DesktopPagerLabel.Text = currentTarget != null
            ? $"{currentTarget.Label} ({_selectedDesktopIndex + 1}/{_desktopTargets.Count})"
            : "No active desktop";

        var previewPlans = currentTarget != null
            ? _manager.GetPreviewLayout(currentTarget.Monitor, currentTarget.VirtualDesktopId)
            : Array.Empty<WindowLayoutPlan>();

        RenderDesktopPreview(previewPlans);

        const string selectedBg = "#0284C7";
        const string normalBg = "#334155";
        const string stageBg = "#0369A1";

        var windowsForTarget = _manager.GetManagedWindows()
            .Where(w => currentTarget == null ||
                        (w.MonitorHandle == currentTarget.Monitor.Handle &&
                         (currentTarget.VirtualDesktopId == null || w.VirtualDesktopId == null || w.VirtualDesktopId == currentTarget.VirtualDesktopId)))
            .ToList();

        var activeOnPreview = previewPlans.FirstOrDefault(p => p.IsActive)?.Window;

        ManagedWindowsList.ItemsSource = windowsForTarget
            .Select(w =>
            {
                var plan = previewPlans.FirstOrDefault(p => p.Window.Hwnd == w.Hwnd);
                bool isMain = activeOnPreview?.Hwnd == w.Hwnd;
                string role = w.IsMinimized ? "MIN"
                    : isMain ? "MAIN"
                    : plan?.Window.AssignedSide == EdgeSide.Left ? "LEFT"
                    : plan?.Window.AssignedSide == EdgeSide.Right ? "RIGHT"
                    : "IDLE";

                return new WindowRowItem(
                    w.Hwnd,
                    w.ProcessName,
                    w.Title,
                    role,
                    isMain ? stageBg : normalBg,
                    isMain ? selectedBg : normalBg,
                    w.PinnedSide == EdgeSide.Left ? selectedBg : normalBg,
                    w.PinnedSide == null ? selectedBg : normalBg,
                    w.PinnedSide == EdgeSide.Right ? selectedBg : normalBg);
            })
            .ToList();

        ExclusionsList.ItemsSource = _manager.Settings.ExcludedProcesses.ToList();
    }

    private void RebuildDesktopTargets()
    {
        var monitors = MonitorService.GetAllMonitors();
        var desktops = VirtualDesktopHelper.GetVirtualDesktops();
        var targets = new List<DesktopTarget>();

        if (desktops.Count == 0)
        {
            foreach (var m in monitors)
            {
                string shortMon = m.DeviceName.Replace(@"\\.\DISPLAY", "Display ");
                targets.Add(new DesktopTarget(m, null, shortMon));
            }
        }
        else
        {
            foreach (var vd in desktops)
            {
                foreach (var m in monitors)
                {
                    string shortMon = m.DeviceName.Replace(@"\\.\DISPLAY", "Display ");
                    targets.Add(new DesktopTarget(m, vd.Id, $"{shortMon} • {vd.Name}"));
                }
            }
        }

        _desktopTargets = targets;
        if (_desktopTargets.Count == 0)
            _selectedDesktopIndex = 0;
        else
            _selectedDesktopIndex = Math.Clamp(_selectedDesktopIndex, 0, _desktopTargets.Count - 1);
    }

    private void RenderDesktopPreview(IReadOnlyList<WindowLayoutPlan> plans)
    {
        DesktopPreviewGrid.Children.Clear();
        DesktopPreviewGrid.ColumnDefinitions.Clear();

        if (plans.Count == 0)
        {
            DesktopPreviewGrid.Children.Add(new TextBlock
            {
                Text = "No managed windows on this desktop",
                Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(148, 163, 184)),
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            });
            return;
        }

        var ordered = plans.OrderBy(p => p.ExposedStripRect.Left).ToList();
        int totalWidth = Math.Max(1, ordered.Sum(p => Math.Max(1, p.ExposedStripRect.Width)));

        for (int i = 0; i < ordered.Count; i++)
        {
            var plan = ordered[i];
            double ratio = Math.Max(0.06, (double)Math.Max(1, plan.ExposedStripRect.Width) / totalWidth);
            DesktopPreviewGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(ratio, GridUnitType.Star) });

            var bg = plan.IsActive
                ? new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(0xFF, 2, 132, 199))
                : new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(0xFF, 51, 65, 85));

            var borderBrush = plan.IsActive
                ? new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(56, 189, 248))
                : new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(71, 85, 105));

            // Role badge (MAIN / LEFT / RIGHT)
            string roleText = plan.IsActive
                ? $"MAIN ({(int)_manager.Settings.ActiveWidthPercent}%)"
                : plan.Window.AssignedSide == EdgeSide.Left ? "LEFT" : "RIGHT";

            var roleBadge = new TextBlock
            {
                Text = roleText,
                FontSize = 9,
                FontWeight = FontWeights.Bold,
                Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(224, 242, 254)),
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 3)
            };

            // App icon
            plan.Window.AppIcon ??= WindowHelper.GetWindowIcon(plan.Window.Hwnd);
            UIElement iconElement;
            if (plan.Window.AppIcon != null)
            {
                iconElement = new System.Windows.Controls.Image
                {
                    Source = plan.Window.AppIcon,
                    Width = 28,
                    Height = 28,
                    Stretch = System.Windows.Media.Stretch.Uniform,
                    HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                    Margin = new Thickness(0, 0, 0, 4)
                };
                RenderOptions.SetBitmapScalingMode((DependencyObject)iconElement, System.Windows.Media.BitmapScalingMode.HighQuality);
            }
            else
            {
                string mono = plan.Window.ProcessName.Length >= 2
                    ? plan.Window.ProcessName[..2].ToUpperInvariant()
                    : plan.Window.ProcessName.ToUpperInvariant();
                iconElement = new Border
                {
                    Width = 28,
                    Height = 28,
                    Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(0x60, 15, 23, 42)),
                    CornerRadius = new CornerRadius(6),
                    HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                    Margin = new Thickness(0, 0, 0, 4),
                    Child = new TextBlock
                    {
                        Text = mono,
                        FontSize = 11,
                        FontWeight = FontWeights.Bold,
                        Foreground = System.Windows.Media.Brushes.White,
                        HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center
                    }
                };
            }

            // Process name
            var nameLabel = new TextBlock
            {
                Text = plan.Window.ProcessName,
                FontSize = 10,
                FontWeight = FontWeights.SemiBold,
                Foreground = System.Windows.Media.Brushes.White,
                TextTrimming = TextTrimming.CharacterEllipsis,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                TextAlignment = System.Windows.TextAlignment.Center
            };

            // Window title (active tile only, or on all in full width)
            var stack = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center
            };
            stack.Children.Add(roleBadge);
            stack.Children.Add(iconElement);
            stack.Children.Add(nameLabel);

            if (plan.IsActive)
            {
                stack.Children.Add(new TextBlock
                {
                    Text = plan.Window.Title,
                    FontSize = 10,
                    Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(186, 230, 253)),
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    MaxWidth = 320,
                    Margin = new Thickness(0, 2, 0, 0),
                    HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                    TextAlignment = System.Windows.TextAlignment.Center
                });
            }

            var dropHighlightBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(56, 189, 248));
            var tile = new Border
            {
                Background = bg,
                BorderBrush = borderBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Margin = new Thickness(2),
                Padding = new Thickness(6),
                AllowDrop = true,
                Cursor = System.Windows.Input.Cursors.Hand,
                ToolTip = $"{plan.Window.ProcessName}: {plan.Window.Title}\nClick to set Main • Drag onto another slot to move/arrange",
                Tag = plan.Window.Hwnd,
                Child = stack
            };

            var targetHwnd = plan.Window.Hwnd;
            var targetIsActive = plan.IsActive;
            var targetSide = plan.Window.AssignedSide;

            tile.PreviewMouseLeftButtonDown += (_, e) =>
            {
                _dragStartPoint = e.GetPosition(this);
                _dragSourceHwnd = targetHwnd;
            };
            tile.PreviewMouseMove += (_, e) =>
            {
                if (e.LeftButton != System.Windows.Input.MouseButtonState.Pressed || _dragSourceHwnd != targetHwnd)
                    return;

                var diff = _dragStartPoint - e.GetPosition(this);
                if (Math.Abs(diff.X) > SystemParameters.MinimumHorizontalDragDistance ||
                    Math.Abs(diff.Y) > SystemParameters.MinimumVerticalDragDistance)
                {
                    _dragSourceHwnd = IntPtr.Zero;
                    System.Windows.DragDrop.DoDragDrop(tile, targetHwnd, System.Windows.DragDropEffects.Move);
                }
            };
            tile.MouseLeftButtonUp += (_, _) =>
            {
                if (_dragSourceHwnd == targetHwnd)
                {
                    _dragSourceHwnd = IntPtr.Zero;
                    _manager.SetMainWindowForDesktop(targetHwnd);
                }
            };
            tile.DragEnter += (_, e) =>
            {
                if (e.Data.GetDataPresent(typeof(IntPtr)))
                {
                    tile.BorderBrush = dropHighlightBrush;
                    tile.BorderThickness = new Thickness(2);
                }
            };
            tile.DragLeave += (_, _) =>
            {
                tile.BorderBrush = borderBrush;
                tile.BorderThickness = new Thickness(1);
            };
            tile.DragOver += (_, e) =>
            {
                e.Effects = e.Data.GetDataPresent(typeof(IntPtr))
                    ? System.Windows.DragDropEffects.Move
                    : System.Windows.DragDropEffects.None;
                e.Handled = true;
            };
            tile.Drop += (_, e) =>
            {
                tile.BorderBrush = borderBrush;
                tile.BorderThickness = new Thickness(1);
                if (e.Data.GetData(typeof(IntPtr)) is IntPtr sourceHwnd && sourceHwnd != IntPtr.Zero && sourceHwnd != targetHwnd)
                {
                    if (targetIsActive)
                        _manager.SetMainWindowForDesktop(sourceHwnd);
                    else
                        _manager.ReorderWindow(sourceHwnd, targetHwnd, targetSide);
                }
                e.Handled = true;
            };

            Grid.SetColumn(tile, i);
            DesktopPreviewGrid.Children.Add(tile);
        }
    }

    private void OnListPreviewMouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (FindVisualParent<System.Windows.Controls.Button>(e.OriginalSource as DependencyObject) != null)
        {
            _dragSourceHwnd = IntPtr.Zero;
            return;
        }

        var item = FindVisualParent<ListBoxItem>(e.OriginalSource as DependencyObject);
        if (item?.DataContext is WindowRowItem row)
        {
            _dragStartPoint = e.GetPosition(this);
            _dragSourceHwnd = row.Hwnd;
        }
    }

    private void OnListPreviewMouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (e.LeftButton != System.Windows.Input.MouseButtonState.Pressed || _dragSourceHwnd == IntPtr.Zero)
            return;

        var diff = _dragStartPoint - e.GetPosition(this);
        if (Math.Abs(diff.X) > SystemParameters.MinimumHorizontalDragDistance ||
            Math.Abs(diff.Y) > SystemParameters.MinimumVerticalDragDistance)
        {
            var hwnd = _dragSourceHwnd;
            _dragSourceHwnd = IntPtr.Zero;
            System.Windows.DragDrop.DoDragDrop(ManagedWindowsList, hwnd, System.Windows.DragDropEffects.Move);
        }
    }

    private void OnListDragOver(object sender, System.Windows.DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(typeof(IntPtr))
            ? System.Windows.DragDropEffects.Move
            : System.Windows.DragDropEffects.None;
        e.Handled = true;
    }

    private void OnListDrop(object sender, System.Windows.DragEventArgs e)
    {
        if (e.Data.GetData(typeof(IntPtr)) is not IntPtr sourceHwnd || sourceHwnd == IntPtr.Zero)
            return;

        var targetContainer = FindVisualParent<ListBoxItem>(e.OriginalSource as DependencyObject);
        if (targetContainer?.DataContext is WindowRowItem targetRow && targetRow.Hwnd != sourceHwnd)
        {
            _manager.ReorderWindow(sourceHwnd, targetRow.Hwnd);
        }
        e.Handled = true;
    }

    private static T? FindVisualParent<T>(DependencyObject? child) where T : DependencyObject
    {
        while (child != null)
        {
            if (child is T found) return found;
            child = System.Windows.Media.VisualTreeHelper.GetParent(child);
        }
        return null;
    }

    private void OnPrevDesktopClick(object sender, RoutedEventArgs e)
    {
        if (_desktopTargets.Count == 0) return;
        _selectedDesktopIndex = (_selectedDesktopIndex - 1 + _desktopTargets.Count) % _desktopTargets.Count;
        RefreshLists();
    }

    private void OnNextDesktopClick(object sender, RoutedEventArgs e)
    {
        if (_desktopTargets.Count == 0) return;
        _selectedDesktopIndex = (_selectedDesktopIndex + 1) % _desktopTargets.Count;
        RefreshLists();
    }

    private void OnSetMainClick(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button { Tag: IntPtr hwnd })
            _manager.SetMainWindowForDesktop(hwnd);
    }

    private void OnWidthPresetClick(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button { Tag: string tag } && double.TryParse(tag, out double pct))
        {
            _isLoading = true;
            ActiveWidthSlider.Value = pct;
            SecondaryStripSlider.Value = Math.Clamp(100.0 - pct, 5.0, 40.0);
            UpdateValueLabels();
            _isLoading = false;
            ApplySettings();
        }
    }

    private void OnSettingChanged(object sender, RoutedEventArgs e) => ApplySettings();

    private void OnQuickHoverChanged(object sender, RoutedEventArgs e)
    {
        if (_isLoading) return;
        bool hoverOn = QuickHoverCheckBox.IsChecked == true;
        var mode = hoverOn ? SwitchMode.HoverAndClick : SwitchMode.ClickOnly;
        _isLoading = true;
        SelectComboByTag(SwitchModeCombo, mode.ToString());
        _isLoading = false;
        ApplySettings();
    }

    private void OnSliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!IsLoaded) return;
        UpdateValueLabels();
        ApplySettings();
    }

    private void OnComboChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded) return;
        ApplySettings();
    }

    private void OnRescanClick(object sender, RoutedEventArgs e)
    {
        _isLoading = true;
        PopulateMonitors(_manager.Settings);
        PopulateVirtualDesktops(_manager.Settings);
        _isLoading = false;
        _manager.ScanEligibleWindows();
    }

    private void OnMoveUpClick(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button { Tag: IntPtr hwnd })
            _manager.MoveWindowOrder(hwnd, -1);
    }

    private void OnMoveDownClick(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button { Tag: IntPtr hwnd })
            _manager.MoveWindowOrder(hwnd, +1);
    }

    private void OnPinLeftClick(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button { Tag: IntPtr hwnd })
            _manager.SetWindowSide(hwnd, EdgeSide.Left);
    }

    private void OnPinAutoClick(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button { Tag: IntPtr hwnd })
            _manager.SetWindowSide(hwnd, null);
    }

    private void OnPinRightClick(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button { Tag: IntPtr hwnd })
            _manager.SetWindowSide(hwnd, EdgeSide.Right);
    }

    private void OnFocusWindowClick(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button { Tag: IntPtr hwnd })
            _manager.ActivateWindow(hwnd);
    }

    private void OnRemoveWindowClick(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button { Tag: IntPtr hwnd })
            _manager.RemoveWindow(hwnd);
    }

    private void OnExcludeProcessClick(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button { Tag: string proc })
            _manager.ExcludeProcess(proc);
    }

    private void OnAddExclusionClick(object sender, RoutedEventArgs e)
    {
        string text = ExcludeInputBox.Text.Trim();
        if (string.IsNullOrEmpty(text)) return;
        if (text.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            text = text[..^4];
        _manager.ExcludeProcess(text);
        ExcludeInputBox.Clear();
    }

    private void OnRemoveExclusionClick(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button { Tag: string proc })
            _manager.RemoveExclusion(proc);
    }

    private void OnSetAndActivateClick(object sender, RoutedEventArgs e)
    {
        ApplySettings();
        _manager.ActivateAndRelayout();
    }

    private void OnResetDefaultsClick(object sender, RoutedEventArgs e)
    {
        _manager.ResetToDefaults();
        LoadFromSettings();
        RefreshLists();
    }

    private void OnRestoreAllClick(object sender, RoutedEventArgs e)
    {
        if (_manager.Settings.Enabled)
            _manager.SetEnabled(false);
        else
            _manager.RestoreAllWindows();
    }
    private void OnHideToTrayClick(object sender, RoutedEventArgs e) => Hide();
    private void OnQuitClick(object sender, RoutedEventArgs e) => _exitAction();
}
