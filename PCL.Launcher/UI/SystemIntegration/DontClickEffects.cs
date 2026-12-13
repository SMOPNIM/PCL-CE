using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Threading;
using PCL.Core.App;
using PCL.Core.Logging;
using PCL.Core.UI.Animation;
using PCL.Core.UI.Animation.Core;
using PCL.Core.UI.Animation.Easings;
using PCL.Core.UI.Theme;
using PCL.Views;

namespace PCL.UI.SystemIntegration;

/// <summary>
///     “千万别点”的窗口级效果。所有改变窗口布局或主题的效果都可以通过 <see cref="Reset" /> 还原，
///     并在主窗口关闭时自动清理，避免把恶作剧状态写入配置。
/// </summary>
internal static class DontClickEffects
{
    private const string ScaleAnimationKey = "Don't Click Scale";
    private const string RotateAnimationKey = "Don't Click Rotate";
    private const string MoveXAnimationKey = "Don't Click Move X";
    private const string MoveYAnimationKey = "Don't Click Move Y";

    private static readonly string[] AnimationKeys =
    [
        ScaleAnimationKey,
        RotateAnimationKey,
        MoveXAnimationKey,
        MoveYAnimationKey
    ];

    private static bool _active;
    private static int _generation;
    private static MainWindow? _window;
    private static WindowStateStore? _stateStore;
    private static WindowSnapshot? _windowSnapshot;
    private static ThemeSnapshot? _themeSnapshot;
    private static DispatcherTimer? _wrapTimer;
    private static PixelRect? _wrapBounds;
    private static double _wrapScaling = 1d;

    /// <summary>当前是否有“千万别点”效果正在生效。</summary>
    public static bool IsActive => _active;

    /// <summary>用于让等待警告弹窗的调用在重置后放弃执行。</summary>
    public static int Generation => _generation;

    /// <summary>应用一组“千万别点”效果。返回是否实际应用。</summary>
    public static bool Run(MainWindow window, IReadOnlyList<int> effects, int generation)
    {
        if (generation != _generation || _active)
            return false;

        _active = true;
        _window = window;
        _windowSnapshot ??= WindowSnapshot.Capture(window);
        _themeSnapshot ??= ThemeSnapshot.Capture();

        if (effects.Any(effect => effect is 3 or 4 or 6))
        {
            _stateStore = window.StateStore;
            _stateStore.SuspendSaving();
        }

        try
        {
            foreach (var effect in effects)
                Apply(window, effect);
        }
        catch
        {
            Reset(window);
            throw;
        }

        return true;
    }

    /// <summary>停止所有动画并还原窗口、主题与尺寸保存状态。</summary>
    public static void Reset(MainWindow? window = null)
    {
        _generation++;
        if (!_active)
            return;

        _active = false;
        _wrapTimer?.Stop();
        _wrapTimer = null;
        _wrapBounds = null;
        foreach (var key in AnimationKeys)
            AnimationService.CancelAnimationByName(key);

        var target = window ?? _window;
        if (target is not null)
        {
            target.PanRoot.RenderTransform = null;
            target.PanRoot.RenderTransformOrigin = new RelativePoint(0d, 0d, RelativeUnit.Relative);
            _windowSnapshot?.Restore(target);
        }

        _stateStore?.ResumeSaving();
        _themeSnapshot?.Restore();
        _window = null;
        _stateStore = null;
        _windowSnapshot = null;
        _themeSnapshot = null;
    }

    private static void Apply(MainWindow window, int effect)
    {
        switch (effect)
        {
            case 0:
                ThemeSnapshot.ApplyClassic(PclThemeCatalog.BlindingWhiteThemeId);
                break;

            case 1:
                ThemeSnapshot.ApplyClassic(PclThemeCatalog.TrueComicalColorThemeId);
                break;

            case 2:
                ApplyFlip(window);
                break;

            case 3:
                AnimationService.CancelAnimationByName(ScaleAnimationKey);
                ApplyEnlarge(window);
                break;

            case 4:
                AnimationService.CancelAnimationByName(RotateAnimationKey);
                ApplyShrink(window);
                break;

            case 5:
                AnimationService.CancelAnimationByName(ScaleAnimationKey);
                ApplyRotate(window);
                break;

            case 6:
                ApplyMove(window);
                break;

            case 7:
                Basics.OpenPath("https://www.bilibili.com/video/BV1GJ411x7h7");
                break;
        }
    }

    private static void ApplyFlip(MainWindow window)
    {
        var (scaleX, scaleY) = Random.Shared.Next(3) switch
        {
            0 => (1d, -1d),
            1 => (-1d, -1d),
            _ => (-1d, 1d)
        };
        window.PanRoot.RenderTransformOrigin = new RelativePoint(0.5d, 0.5d, RelativeUnit.Relative);
        window.PanRoot.RenderTransform = new ScaleTransform(scaleX, scaleY);
    }

    private static void ApplyEnlarge(MainWindow window)
    {
        if (GetScreen(window) is { } screen)
        {
            var scaling = screen.Scaling <= 0d ? 1d : screen.Scaling;
            window.WindowState = WindowState.Normal;
            window.Width = Math.Max(window.MinWidth, screen.WorkingArea.Width / scaling - 200d);
            window.Height = Math.Max(window.MinHeight, screen.WorkingArea.Height / scaling - 200d);
            window.Position = new PixelPoint(0, 0);
        }

        window.PanRoot.RenderTransformOrigin = new RelativePoint(0d, 0d, RelativeUnit.Relative);
        window.PanRoot.RenderTransform = new ScaleTransform(2.5d, 2.5d);
    }

    private static void ApplyShrink(MainWindow window)
    {
        window.PanRoot.RenderTransformOrigin = new RelativePoint(0.5d, 0.5d, RelativeUnit.Relative);
        window.PanRoot.RenderTransform = new ScaleTransform(1d, 1d);
        AnimationService.Run(
            new ScaleTransformAnimation(
                window.PanRoot,
                -0.85d,
                5000,
                ease: new FluentEaseOut(EasePower.ExtraStrong)),
            ScaleAnimationKey);
    }

    private static void ApplyRotate(MainWindow window)
    {
        window.PanRoot.RenderTransformOrigin = new RelativePoint(0.5d, 0.5d, RelativeUnit.Relative);
        window.PanRoot.RenderTransform = new RotateTransform();
        var direction = Random.Shared.Next(2) == 0 ? 1d : -1d;
        AnimationService.Run(
            new RotateTransformAnimation(window.PanRoot, 1_000_000d * direction, 10_000_000),
            RotateAnimationKey);
    }

    private static void ApplyMove(MainWindow window)
    {
        var horizontal = Random.Shared.Next(2) == 0;
        var direction = Random.Shared.Next(2) == 0 ? 1d : -1d;
        AnimationService.Run(
            horizontal
                ? new XAnimation(window, 10_000_000d * direction, 30_000_000)
                : new YAnimation(window, 10_000_000d * direction, 50_000_000),
            horizontal ? MoveXAnimationKey : MoveYAnimationKey);

        if (GetScreen(window) is not { } screen)
            return;

        _wrapBounds = screen.Bounds;
        _wrapScaling = screen.Scaling <= 0d ? 1d : screen.Scaling;
        _wrapTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(10d)
        };
        _wrapTimer.Tick += (_, _) => WrapWindow(window);
        _wrapTimer.Start();
    }

    private static void WrapWindow(MainWindow window)
    {
        if (_wrapBounds is not { } bounds)
            return;

        var width = (int)Math.Ceiling(window.Bounds.Width * _wrapScaling);
        var height = (int)Math.Ceiling(window.Bounds.Height * _wrapScaling);
        var position = window.Position;
        var x = position.X;
        var y = position.Y;

        if (y < -height) y = bounds.Y + bounds.Height + 49;
        if (y > bounds.Y + bounds.Height + 50) y = -height + 1;
        if (x < -width) x = bounds.X + bounds.Width + 49;
        if (x > bounds.X + bounds.Width + 50) x = -width + 1;

        if (x == position.X && y == position.Y)
            return;

        try
        {
            window.Position = new PixelPoint(x, y);
        }
        catch (Exception ex)
        {
            LogWrapper.Warn(ex, "UI", "“千万别点”窗口移动效果已停止");
            _wrapTimer?.Stop();
        }
    }

    private static Screen? GetScreen(MainWindow window)
    {
        return window.Screens.ScreenFromWindow(window) ?? window.Screens.Primary;
    }

    private sealed record WindowSnapshot(
        double Width,
        double Height,
        PixelPoint Position,
        WindowState State)
    {
        public static WindowSnapshot Capture(Window window)
        {
            return new WindowSnapshot(
                window.Width,
                window.Height,
                window.Position,
                window.WindowState);
        }

        public void Restore(Window window)
        {
            try
            {
                window.WindowState = WindowState.Normal;
                if (!double.IsNaN(Width) && Width > 0d)
                    window.Width = Width;
                if (!double.IsNaN(Height) && Height > 0d)
                    window.Height = Height;
                window.Position = Position;
                window.WindowState = State;
            }
            catch (Exception ex)
            {
                LogWrapper.Warn(ex, "UI", "还原“千万别点”窗口位置失败");
            }
        }
    }

    private sealed record ThemeSnapshot(bool UseCeTheme, bool UseClassicTheme, int ThemeSelected)
    {
        public static ThemeSnapshot Capture()
        {
            var theme = Config.Preference.Theme;
            return new ThemeSnapshot(
                theme.UseCeTheme,
                theme.UseClassicTheme,
                theme.ThemeSelected);
        }

        public static void ApplyClassic(int themeId)
        {
            var theme = Config.Preference.Theme;
            theme.ThemeSelected = themeId;
            theme.UseClassicTheme = true;
            theme.UseCeTheme = false;
        }

        public void Restore()
        {
            var theme = Config.Preference.Theme;
            theme.UseCeTheme = UseCeTheme;
            theme.ThemeSelected = ThemeSelected;
            theme.UseClassicTheme = UseClassicTheme;
        }
    }
}
