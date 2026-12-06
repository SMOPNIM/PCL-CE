using System;
using PCL.Core.App;
using PCL.Core.App.Configuration;
using PCL.Core.App.IoC;
using PCL.Core.Platform;
using PCL.Core.UI.Threading;

namespace PCL.Core.UI.Theme;

/// <summary>配色模式更改事件。</summary>
/// <param name="isDarkMode">当前是否为深色模式</param>
/// <param name="theme">当前配色主题</param>
public delegate void ColorModeChangedEvent(bool isDarkMode, ColorTheme theme);

/// <summary>配色主题更改事件。</summary>
/// <param name="theme">当前配色主题</param>
public delegate void ColorThemeChangedEvent(ColorTheme theme);

/// <summary>经典主题更改事件。</summary>
/// <param name="themeId">当前经典主题 ID</param>
public delegate void ClassicThemeChangedEvent(int themeId);

[LifecycleScope("theme", "主题", false)]
[LifecycleService(LifecycleState.WindowCreating)]
public sealed partial class ThemeService
{
    [AnyConfigItem<ToneProfileConfig>("UiToneProfiles", ConfigSource.Local)]
    public static partial ToneProfileConfig ToneProfiles { get; set; }

    [RegisterConfigEvent]
    public static ConfigEventRegistry OnColorModeConfigChanged =>
        new(
            Config.Preference.Theme.ColorModeConfig,
            trigger: ConfigEvent.Update,
            handler: _ => RefreshColorMode()
        );

    [RegisterConfigEvent]
    public static ConfigEventRegistry OnColorThemeConfigChanged =>
        new(
            [Config.Preference.Theme.DarkColorConfig, Config.Preference.Theme.LightColorConfig],
            trigger: ConfigEvent.Update,
            handler: e =>
            {
                // ignore no change or non-current color theme change
                if (e.OldValue == e.Value) return;
                if (IsClassicThemeMode) return;
                if (IsDarkMode)
                {
                    if (e.Item == Config.Preference.Theme.LightColorConfig) return;
                }
                else
                {
                    if (e.Item == Config.Preference.Theme.DarkColorConfig) return;
                }

                // trigger color refresh
                if (Lifecycle.CurrentState > LifecycleState.Loading)
                    UiDispatcher.Post(() =>
                    {
                        ApplyColorResources();
                        ColorThemeChanged?.Invoke(CurrentTheme);
                        _AprilFoolLogic();
                    });
            }
        );

    [RegisterConfigEvent]
    public static ConfigEventRegistry OnClassicThemeEnabledConfigChanged => new(
        scope:
        [
            Config.Preference.Theme.UseClassicThemeConfig,
            Config.Preference.Theme.UseCeThemeConfig
        ],
        trigger: ConfigEvent.Update,
        handler: _ => RefreshClassicMode()
    );

    [RegisterConfigEvent]
    public static ConfigEventRegistry OnClassicThemeSelectedConfigChanged => new(
        scope: Config.Preference.Theme.ThemeSelectedConfig,
        trigger: ConfigEvent.Update,
        handler: _ => RefreshClassicThemeSelection()
    );

    [RegisterConfigEvent]
    public static ConfigEventRegistry OnClassicCustomThemeConfigChanged => new(
        scope:
        [
            Config.Preference.Theme.WindowHueConfig,
            Config.Preference.Theme.WindowSatConfig,
            Config.Preference.Theme.WindowLightConfig,
            Config.Preference.Theme.WindowDeltaConfig
        ],
        trigger: ConfigEvent.Update,
        handler: _ => RefreshClassicCustomTheme()
    );

    /// <summary>当前是否为深色主题。</summary>
    public static bool IsDarkMode { get; private set; }

    /// <summary>当前使用的色彩属性。</summary>
    public static ToneProfile CurrentTone => IsDarkMode ? ToneProfiles.Dark : ToneProfiles.Light;

    /// <summary>当前使用的主题色。</summary>
    public static ColorTheme CurrentTheme
    {
        get
        {
            var theme = Config.Preference.Theme;
            return IsDarkMode ? theme.DarkColor : theme.LightColor;
        }
        set
        {
            var theme = Config.Preference.Theme;
            var config = IsDarkMode ? theme.DarkColorConfig : theme.LightColorConfig;
            config.SetValue(value);
        }
    }

    private static CatColorResource[] LightGrayCache
    {
        get => field ??= _CalculateGrays(ToneProfiles.Light);
        set;
    } = null!;

    private static CatColorResource[] DarkGrayCache
    {
        get => field ??= _CalculateGrays(ToneProfiles.Dark);
        set;
    } = null!;

    /// <summary>
    /// 2.99 原版 <c>Application.xaml</c> 中的静态灰阶，经典主题固定使用这些值。
    /// </summary>
    private static readonly CatColorResource[] ClassicGrayCache =
    [
        new PclColor(0x40, 0x40, 0x40).ToCatColor("Gray1"),
        new PclColor(0x73, 0x73, 0x73).ToCatColor("Gray2"),
        new PclColor(0x8C, 0x8C, 0x8C).ToCatColor("Gray3"),
        new PclColor(0xA6, 0xA6, 0xA6).ToCatColor("Gray4"),
        new PclColor(0xCC, 0xCC, 0xCC).ToCatColor("Gray5"),
        new PclColor(0xEB, 0xEB, 0xEB).ToCatColor("Gray6"),
        new PclColor(0xF0, 0xF0, 0xF0).ToCatColor("Gray7"),
        new PclColor(0xF5, 0xF5, 0xF5).ToCatColor("Gray8")
    ];

    [LifecycleStart]
    private static void _Start()
    {
        IsClassicThemeMode = _IsClassicThemeEnabled();
        // UiLauncherTheme 需要始终对原版 PCL 有效，因此即使当前使用 CE 模式也要检查
        _ResetInvalidClassicThemeSelection();
        IsDarkMode = IsClassicThemeMode ? false : _IsDarkMode();
        _SubscribeSystemTheme();
        _LogStatus();
        _RefreshAll();
    }

    private static void _SubscribeSystemTheme()
    {
        if (ApplicationRuntime.GetService<ISystemThemeProvider>() is { } provider)
            provider.ThemeChanged += _OnSystemThemeChanged;
    }

    private static void _OnSystemThemeChanged(object? sender, EventArgs e)
    {
        if (Config.Preference.Theme.ColorMode != ColorMode.System) return;
        UiDispatcher.Post(RefreshColorMode);
    }

    private static void _LogStatus()
    {
        Context.Debug($"当前状态: {(IsClassicThemeMode ? "Classic" : IsDarkMode ? "Dark" : "Light")}, " +
                      $"{(IsClassicThemeMode ? $"ClassicTheme={Config.Preference.Theme.ThemeSelected}" : CurrentTheme.ToString())}");
    }

    private static bool _IsDarkMode()
    {
        return Config.Preference.Theme.ColorMode switch
        {
            ColorMode.Light => false,
            ColorMode.Dark => true,
            ColorMode.System => ApplicationRuntime.GetService<ISystemThemeProvider>()?.IsDarkMode
                ?? false,
            _ => false
        };
    }

    /// <summary>
    /// 当前配置是否要求使用原版经典主题。
    /// <para>
    /// CE 使用独立的 <c>UiUseCeTheme</c> 标记配色模式，默认值为 <see langword="false" />，即使用原版经典主题。
    /// 这样可以保持 <c>UiLauncherTheme</c> 始终为原版可识别的主题 ID，与原版 PCL 共用配置时不会被重置。
    /// <c>UiUseClassicTheme</c> 仅作为旧配置的兼容开关保留。
    /// </para>
    /// </summary>
    public static bool IsClassicThemeConfigured =>
        !Config.Preference.Theme.UseCeTheme ||
        Config.Preference.Theme.UseClassicTheme;

    private static bool _IsClassicThemeEnabled() => IsClassicThemeConfigured;

    /// <summary>
    /// 若保存的主题 ID 不存在，则按原版 <c>ThemeCheckAll</c> 的行为重置为默认主题。
    /// 该值需要始终对原版 PCL 有效，因此无论当前使用哪种模式都会检查。
    /// </summary>
    private static void _ResetInvalidClassicThemeSelection()
    {
        var selected = Config.Preference.Theme.ThemeSelected;
        if (PclThemeCatalog.GetById(selected) is not null) return;

        Context.Warn($"检测到未定义的主题：{selected}，已重置为默认主题");
        Config.Preference.Theme.ThemeSelected = 0;
    }

    /// <summary>配色模式更改事件。</summary>
    public static event ColorModeChangedEvent? ColorModeChanged;

    /// <summary>
    /// 当前是否处于经典主题模式。经典主题仅支持浅色模式，因此该值为 <see langword="true" /> 时
    /// <see cref="IsDarkMode" /> 始终为 <see langword="false" />。
    /// </summary>
    public static bool IsClassicThemeMode { get; private set; }

    /// <summary>配色主题更改事件。</summary>
    public static event ColorThemeChangedEvent? ColorThemeChanged;

    /// <summary>经典主题更改事件。</summary>
    public static event ClassicThemeChangedEvent? ClassicThemeChanged;

    private static void _RefreshAll()
    {
        ApplyGrayResources();
        ApplyColorResources();
        ColorModeChanged?.Invoke(IsDarkMode, CurrentTheme);
        ClassicThemeChanged?.Invoke(Config.Preference.Theme.ThemeSelected);
        _AprilFoolLogic();
    }

    private static void _AprilFoolLogic()
    {
        // for HMCL theme on April Fools' Day
        if (Basics.IsAprilFool)
            Config.Preference.WindowTitleTypeConfig.TriggerEvent(ConfigEvent.Changed, null);
        else if (CurrentTheme == ColorTheme.HmclBlue) CurrentTheme = ColorTheme.CatBlue;
    }

    /// <summary>刷新配色模式，若检测到当前配色模式有实际更改，则会触发主题刷新。</summary>
    public static void RefreshColorMode()
    {
        // 经典主题强制浅色，配置值保留到关闭经典主题后再生效
        if (IsClassicThemeMode)
        {
            IsDarkMode = false;
            return;
        }

        var isDarkMode = _IsDarkMode();
        if (IsDarkMode == isDarkMode) return;
        Context.Info("正在更改配色模式");
        IsDarkMode = isDarkMode;
        _LogStatus();
        if (Lifecycle.CurrentState > LifecycleState.Loading) UiDispatcher.Post(_RefreshAll);
    }

    /// <summary>
    /// 刷新经典主题模式。启用时临时强制浅色，关闭时恢复用户原本的配色模式。
    /// </summary>
    public static void RefreshClassicMode()
    {
        var enabled = _IsClassicThemeEnabled();
        if (enabled == IsClassicThemeMode) return;

        IsClassicThemeMode = enabled;
        IsDarkMode = enabled ? false : _IsDarkMode();
        if (enabled) _ResetInvalidClassicThemeSelection();
        if (!enabled) PclThemeRuntime.ResetCurrentThemeTracking();
        Context.Info(enabled ? "已启用经典主题模式" : "已关闭经典主题模式");
        _LogStatus();
        if (Lifecycle.CurrentState > LifecycleState.Loading) UiDispatcher.Post(_RefreshAll);
    }

    private static void RefreshClassicThemeSelection()
    {
        var wasClassic = IsClassicThemeMode;
        RefreshClassicMode();

        // 模式切换已经触发了完整刷新
        if (!IsClassicThemeMode || !wasClassic) return;

        _InvokeClassicThemeChanged();
    }

    private static void RefreshClassicCustomTheme()
    {
        if (!IsClassicThemeMode || Config.Preference.Theme.ThemeSelected != 14) return;

        _InvokeClassicThemeChanged();
    }

    /// <summary>
    /// 推进动态经典主题（12 号滑稽彩与 44 号真·滑稽彩）。由界面主时钟定期调用。
    /// </summary>
    public static void TickClassicThemeAnimation()
    {
        if (!IsClassicThemeMode) return;

        if (Config.Preference.Theme.ThemeSelected == 12)
        {
            if (!PclThemeRuntime.AdvanceTheme12()) return;
            _InvokeClassicThemeChanged();
            return;
        }

        if (Config.Preference.Theme.ThemeSelected != PclThemeCatalog.TrueComicalColorThemeId) return;

        PclThemeRuntime.RandomizeCurrent();
        _InvokeClassicThemeChanged();
    }

    private static void _InvokeClassicThemeChanged()
    {
        if (Lifecycle.CurrentState <= LifecycleState.Loading) return;

        UiDispatcher.Post(() =>
        {
            ApplyColorResources();
            // 让依赖配色事件刷新画刷的控件跟随经典主题切换
            ColorThemeChanged?.Invoke(CurrentTheme);
            ClassicThemeChanged?.Invoke(Config.Preference.Theme.ThemeSelected);
        });
    }

    /// <summary>获取当前色彩主题对应的各种参数。</summary>
    public static (int Hue, double LightAdjust, double ChromaAdjust) GetCurrentThemeArgs()
    {
        var theme = CurrentTheme;
        return theme switch
        {
            ColorTheme.SkyBlue => (235, 0.36, 0.2),
            ColorTheme.CatBlue => (255, 0, -0.2),
            ColorTheme.DeathBlue => (268, -0.05, -0.1),
            ColorTheme.HmclBlue => (275, -0.03, -0.35),
#if DEBUG
            _ => ((int)theme, 0, 0)
#else
            _ => throw new IndexOutOfRangeException($"Invalid theme index: {(int)theme}")
#endif
        };
    }

    private static double _AdjustLinear(double value, double adjustment)
    {
        if (adjustment == 0) return value;
        // 确保输入在合理范围内
        value = Math.Clamp(value, 0.0, 1.0);
        adjustment = Math.Clamp(adjustment, -1.0, 1.0);
        // 非对称线性插值
        return adjustment switch
        {
            > 0 => value + (1.0 - value) * adjustment,
            _ => value + value * adjustment
        };
    }

    private static CatColorResource[] _CalculateGrays(ToneProfile tone)
    {
        return
        [
            LabColor.FromLch(tone.L1).ToCatColor("Gray1"),
            LabColor.FromLch(tone.L2).ToCatColor("Gray2"),
            LabColor.FromLch(tone.L3).ToCatColor("Gray3"),
            LabColor.FromLch(tone.L4).ToCatColor("Gray4"),
            LabColor.FromLch(tone.L5).ToCatColor("Gray5"),
            LabColor.FromLch(tone.L6).ToCatColor("Gray6"),
            LabColor.FromLch(tone.L7).ToCatColor("Gray7"),
            LabColor.FromLch(tone.L8).ToCatColor("Gray8"),
            LabColor.FromLch(tone.LWhite, alpha: tone.AHalfWhite).ToCatColor("HalfWhite", false),
            LabColor.FromLch(tone.LWhite, alpha: tone.ASemiWhite).ToCatColor("SemiWhite", false),
            LabColor.FromLch(tone.LWhite).ToCatColor("White", false),
            LabColor
                .FromLch(tone.LWhite, alpha: tone.ATransparent)
                .ToCatColor("Transparent", false),
            LabColor
                .FromLch(tone.LBackground, alpha: tone.ABackground)
                .ToCatColor("TransparentBackground", false),
            LabColor.FromLch(tone.LBackground).ToCatColor("Background", false),
            LabColor.FromLch(tone.LBackground, alpha: tone.AToolTip).ToCatColor("ToolTip", false),
            LabColor.FromLch(tone.L7, 0.25, 30, tone.AHalfTransparent).ToCatColor("RedBack", false),
            LabColor.FromLch(tone.LForeground).ToCatColor("Memory", false)
        ];
    }

    private static CatColorResource[] _CalculateColors(
        ToneProfile tone,
        (int hue, double lightAdj, double chromaAdj) args)
    {
        return
        [
            LabColor
                .FromLch(
                    _AdjustLinear(tone.L1, args.lightAdj * 0.1),
                    _AdjustLinear(tone.C1, args.chromaAdj * 0.25),
                    args.hue)
                .ToCatColor("1"),
            LabColor
                .FromLch(
                    _AdjustLinear(tone.L2, args.lightAdj),
                    _AdjustLinear(tone.C2, args.chromaAdj),
                    args.hue)
                .ToCatColor("2"),
            LabColor
                .FromLch(
                    _AdjustLinear(tone.L3, args.lightAdj),
                    _AdjustLinear(tone.C3, args.chromaAdj),
                    args.hue)
                .ToCatColor("3"),
            LabColor
                .FromLch(
                    _AdjustLinear(tone.L4, args.lightAdj),
                    _AdjustLinear(tone.C4, args.chromaAdj),
                    args.hue)
                .ToCatColor("4"),
            LabColor
                .FromLch(
                    _AdjustLinear(tone.L5, args.lightAdj),
                    _AdjustLinear(tone.C5, args.chromaAdj),
                    args.hue)
                .ToCatColor("5"),
            LabColor
                .FromLch(
                    _AdjustLinear(tone.L6, args.lightAdj),
                    _AdjustLinear(tone.C6, args.chromaAdj),
                    args.hue)
                .ToCatColor("6"),
            LabColor
                .FromLch(
                    _AdjustLinear(tone.L7, args.lightAdj),
                    _AdjustLinear(tone.C7, args.chromaAdj),
                    args.hue)
                .ToCatColor("7"),
            LabColor
                .FromLch(
                    _AdjustLinear(tone.L8, args.lightAdj),
                    _AdjustLinear(tone.C8, args.chromaAdj),
                    args.hue)
                .ToCatColor("8"),
            LabColor
                .FromLch(
                    _AdjustLinear(tone.L8, args.lightAdj),
                    _AdjustLinear(tone.C8, args.chromaAdj),
                    args.hue,
                    tone.ASemiTransparent)
                .ToCatColor("SemiTransparent", false),
            LabColor
                .FromLch(
                    _AdjustLinear(tone.L5, args.lightAdj),
                    _AdjustLinear(tone.C5, args.chromaAdj),
                    args.hue)
                .ToCatColor("Bg0"),
            LabColor
                .FromLch(
                    _AdjustLinear(tone.L7, args.lightAdj),
                    _AdjustLinear(tone.C7, args.chromaAdj),
                    args.hue,
                    tone.ASemiWhite)
                .ToCatColor("Bg1")
        ];
    }

    /// <summary>清除灰度配色的计算缓存。</summary>
    public static void InvalidateGrayCache()
    {
        LightGrayCache = null!;
        DarkGrayCache = null!;
    }

    /// <summary>
    /// 把灰度配色写入界面框架的应用资源字典（由 <see cref="PCL.Core.Platform.IThemeBackend" /> 实现， Avalonia
    /// 侧即 <c>Application.Resources</c>）。
    /// </summary>
    public static void ApplyGrayResources()
    {
        var cache = IsDarkMode ? DarkGrayCache : LightGrayCache;
        foreach (var c in cache) c.Apply();

        // 经典主题固定使用原版静态灰阶，覆盖 CE 的 OKLCH 灰阶
        if (!IsClassicThemeMode) return;
        foreach (var c in ClassicGrayCache) c.Apply();
    }

    /// <summary>
    /// 把彩色配色写入界面框架的应用资源字典（由 <see cref="PCL.Core.Platform.IThemeBackend" /> 实现， Avalonia
    /// 侧即 <c>Application.Resources</c>）。
    /// </summary>
    public static void ApplyColorResources()
    {
        if (IsClassicThemeMode)
        {
            PclThemeRuntime.RefreshPalette().ApplyResources();
            return;
        }

        var colors = _CalculateColors(CurrentTone, GetCurrentThemeArgs());
        foreach (var c in colors) c.Apply();
    }
}