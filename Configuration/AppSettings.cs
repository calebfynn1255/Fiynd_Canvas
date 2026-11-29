namespace WindowsOpenCanvas.Configuration;

public enum EasingType
{
    CubicOut,
    QuintOut,
    EaseInOut,
    Linear
}

public enum PositioningMode
{
    AlternatingLeftRight,
    KeepSide,
    RightOnly,
    LeftOnly
}

public enum SwitchMode
{
    ClickOnly,
    HoverOnly,
    HoverAndClick
}

public sealed class AppSettings
{
    public bool Enabled { get; set; } = true;
    public double ActiveWidthPercent { get; set; } = 90.0;
    public double SecondaryVisibilityPercent { get; set; } = 10.0;
    public SwitchMode ActivationMode { get; set; } = SwitchMode.HoverAndClick;
    public int HoverDelayMs { get; set; } = 200;
    public int AnimationDurationMs { get; set; } = 220;
    public EasingType EasingMode { get; set; } = EasingType.CubicOut;
    public PositioningMode PositioningStrategy { get; set; } = PositioningMode.AlternatingLeftRight;
    public int MaxManagedWindows { get; set; } = 6;
    public int WindowGapPx { get; set; } = 4;
    public int VerticalPaddingPx { get; set; } = 0;
    public bool AutoManageNewWindows { get; set; } = true;
    public bool CurrentVirtualDesktopOnly { get; set; } = true;
    public bool MinimizeToTrayOnClose { get; set; } = true;
    public bool StartWithWindows { get; set; } = false;

    /// <summary>
    /// Empty list means all monitors are enabled.
    /// </summary>
    public List<string> EnabledMonitorIds { get; set; } = [];

    /// <summary>
    /// Empty list means all virtual desktops are enabled.
    /// </summary>
    public List<Guid> EnabledVirtualDesktopIds { get; set; } = [];

    public List<string> ExcludedProcesses { get; set; } =
    [
        "Taskmgr",
        "ScreenClippingHost",
        "SnippingTool",
        "CalculatorApp",
        "Calculator",
        "StickyNotes",
        "Microsoft.Notes",
        "Time",
        "Charmap",
        "Magnify",
        "osk",
        "SoundRecorder",
        "VoiceRecorder",
        "QuickAssist",
        "PowerToys.ColorPickerUI",
        "SearchHost",
        "ShellExperienceHost",
        "StartMenuExperienceHost",
        "LockApp",
        "TextInputHost",
        "SystemSettings"
    ];

    public bool IsHoverEnabled => ActivationMode is SwitchMode.HoverOnly or SwitchMode.HoverAndClick;
    public bool IsClickEnabled => ActivationMode is SwitchMode.ClickOnly or SwitchMode.HoverAndClick;
}
