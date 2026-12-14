using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace PCL.UI.Controls;

/// <summary>
///     卡片阴影层：按原版 MyDropShadow 的九宫格渐变绘制，但只保留卡片外侧的圆环。
///     CE 的卡片背景是半透明的，原版藏在阴影中心/角部的整块渐变会透进卡片内部，
///     因此这里用「外轮廓 + 反向圆角矩形孔」的几何裁剪把孔内全部裁掉，
///     中心纯色块不再绘制。阴影从卡片边缘向外扩散，配合负 Margin 使用。
/// </summary>
public sealed class CardShadow : Control
{
    /// <summary>阴影颜色，通常绑定到主题的 ColorObject1 / ColorObject4。</summary>
    public static readonly StyledProperty<Color> ColorProperty =
        AvaloniaProperty.Register<CardShadow, Color>(
            nameof(Color),
            Color.FromArgb(0x71, 0x00, 0x00, 0x00));

    /// <summary>阴影渐变的扩散半径。</summary>
    public static readonly StyledProperty<double> ShadowRadiusProperty =
        AvaloniaProperty.Register<CardShadow, double>(nameof(ShadowRadius), 5d);

    public static readonly StyledProperty<CornerRadius> CornerRadiusProperty =
        AvaloniaProperty.Register<CardShadow, CornerRadius>(
            nameof(CornerRadius),
            default,
            validate: IsCornerRadiusValid);

    private static readonly object ResourceAccess = new();
    private static Brush[]? _commonBrushes;
    private static CornerRadius _commonCornerRadius;
    private static Color _commonColor;
    private static double _commonShadowRadius;

    private Brush[]? _brushes;
    private Color _brushesColor;
    private CornerRadius _brushesCornerRadius;
    private double _brushesShadowRadius;

    public CardShadow()
    {
        IsHitTestVisible = false;
    }

    static CardShadow()
    {
        AffectsRender<CardShadow>(ColorProperty, ShadowRadiusProperty, CornerRadiusProperty);
    }

    /// <summary>阴影颜色，通常绑定到主题的 ColorObject1 / ColorObject4。</summary>
    public Color Color
    {
        get => GetValue(ColorProperty);
        set => SetValue(ColorProperty, value);
    }

    /// <summary>阴影渐变的扩散半径。</summary>
    public double ShadowRadius
    {
        get => GetValue(ShadowRadiusProperty);
        set => SetValue(ShadowRadiusProperty, value);
    }

    public CornerRadius CornerRadius
    {
        get => GetValue(CornerRadiusProperty);
        set => SetValue(CornerRadiusProperty, value);
    }

    private static bool IsCornerRadiusValid(CornerRadius value)
    {
        return !(value.TopLeft < 0d)
            && !(value.TopRight < 0d)
            && !(value.BottomLeft < 0d)
            && !(value.BottomRight < 0d)
            && !double.IsNaN(value.TopLeft)
            && !double.IsNaN(value.TopRight)
            && !double.IsNaN(value.BottomLeft)
            && !double.IsNaN(value.BottomRight)
            && !double.IsInfinity(value.TopLeft)
            && !double.IsInfinity(value.TopRight)
            && !double.IsInfinity(value.BottomLeft)
            && !double.IsInfinity(value.BottomRight);
    }

    public override void Render(DrawingContext context)
    {
        var cornerRadius = CornerRadius;
        var rect = new Rect(0d, 0d, Bounds.Width, Bounds.Height);
        var color = Color;
        if (!(rect.Width > 0d) || !(rect.Height > 0d) || color.A <= 0)
            return;

        var radius = ShadowRadius;
        var innerWidth = rect.Width - 2d * radius;
        var innerHeight = rect.Height - 2d * radius;
        if (innerWidth <= 0d || innerHeight <= 0d)
            return;

        // 孔的圆角不超过孔宽高的一半
        var maxInnerCorner = Math.Min(innerWidth * 0.5d, innerHeight * 0.5d);
        cornerRadius = new CornerRadius(
            Math.Min(cornerRadius.TopLeft, maxInnerCorner),
            Math.Min(cornerRadius.TopRight, maxInnerCorner),
            Math.Min(cornerRadius.BottomRight, maxInnerCorner),
            Math.Min(cornerRadius.BottomLeft, maxInnerCorner));

        var brushes = GetBrushes(color, cornerRadius);
        var top = rect.Top + radius;
        var left = rect.Left + radius;
        var right = rect.Right - radius;
        var bottom = rect.Bottom - radius;
        double[] xs =
        [
            left,
            left + cornerRadius.TopLeft,
            right - cornerRadius.TopRight,
            left + cornerRadius.BottomLeft,
            right - cornerRadius.BottomRight,
            right
        ];
        double[] ys =
        [
            top,
            top + cornerRadius.TopLeft,
            top + cornerRadius.TopRight,
            bottom - cornerRadius.BottomLeft,
            bottom - cornerRadius.BottomRight,
            bottom
        ];

        // 只保留卡片外侧的圆环：整层矩形 Exclude 卡片自身的圆角矩形孔。
        // PushGeometryClip 是「保留几何内部」，直接传孔会把孔外的内容全部裁掉。
        var clip = new CombinedGeometry(
            GeometryCombineMode.Exclude,
            new RectangleGeometry(rect),
            new RectangleGeometry(
                new Rect(left, top, innerWidth, innerHeight),
                Math.Max(cornerRadius.TopLeft, Math.Max(cornerRadius.TopRight, Math.Max(cornerRadius.BottomRight, cornerRadius.BottomLeft))),
                Math.Max(cornerRadius.TopLeft, Math.Max(cornerRadius.TopRight, Math.Max(cornerRadius.BottomRight, cornerRadius.BottomLeft)))));
        using var clipPush = context.PushGeometryClip(clip);

        // 四角（角刷的径向渐变圆心在孔的角点上，向外淡出）
        var outerCorner = new CornerRadius(
            cornerRadius.TopLeft + radius,
            cornerRadius.TopRight + radius,
            cornerRadius.BottomRight + radius,
            cornerRadius.BottomLeft + radius);
        context.DrawRectangle(brushes[0], null, new Rect(rect.Left, rect.Top, outerCorner.TopLeft, outerCorner.TopLeft));
        context.DrawRectangle(brushes[2], null, new Rect(xs[2], rect.Top, outerCorner.TopRight, outerCorner.TopRight));
        context.DrawRectangle(brushes[6], null, new Rect(rect.Left, ys[3], outerCorner.BottomLeft, outerCorner.BottomLeft));
        context.DrawRectangle(brushes[8], null, new Rect(xs[4], ys[4], outerCorner.BottomRight, outerCorner.BottomRight));

        // 四边
        if (xs[2] - xs[1] > 0d)
            context.DrawRectangle(brushes[1], null, new Rect(xs[1], rect.Top, xs[2] - xs[1], radius));
        if (ys[4] - ys[2] > 0d)
            context.DrawRectangle(brushes[3], null, new Rect(rect.Left, ys[2], radius, ys[4] - ys[2]));
        if (ys[4] - ys[2] > 0d)
            context.DrawRectangle(brushes[5], null, new Rect(xs[5], ys[2], radius, ys[4] - ys[2]));
        if (xs[4] - xs[3] > 0d)
            context.DrawRectangle(brushes[7], null, new Rect(xs[3], ys[5], xs[4] - xs[3], radius));
    }

    /// <summary>构建从纯色到透明的渐变停靠点，模拟原版 MyDropShadow 的高斯淡出曲线。</summary>
    private static GradientStops _CreateStops(Color color, double shadowRadius, double cornerRadius)
    {
        var factor = 1d / (shadowRadius + cornerRadius);
        return
        [
            new GradientStop(color, (shadowRadius * 0.1d + cornerRadius) * factor),
            new GradientStop(
                WithAlpha(color, (byte)Math.Round(0.74336d * color.A)),
                (shadowRadius * 0.3d + cornerRadius) * factor),
            new GradientStop(
                WithAlpha(color, (byte)Math.Round(0.38053d * color.A)),
                (shadowRadius * 0.5d + cornerRadius) * factor),
            new GradientStop(
                WithAlpha(color, (byte)Math.Round(0.12389d * color.A)),
                (shadowRadius * 0.7d + cornerRadius) * factor),
            new GradientStop(
                WithAlpha(color, (byte)Math.Round(0.02654d * color.A)),
                (shadowRadius * 0.9d + cornerRadius) * factor),
            new GradientStop(WithAlpha(color, 0), (shadowRadius + cornerRadius) * factor)
        ];
    }

    private static Color WithAlpha(Color color, byte alpha)
    {
        return Color.FromArgb(alpha, color.R, color.G, color.B);
    }

    private static Brush[] CreateBrushes(Color color, CornerRadius cornerRadius, double shadowRadius)
    {
        var brushes = new Brush[9]
        {
            null!,
            null!,
            null!,
            null!,
            new SolidColorBrush(color),
            null!,
            null!,
            null!,
            null!
        };

        var stops = _CreateStops(color, shadowRadius, 0d);
        var top = new LinearGradientBrush
        {
            GradientStops = stops,
            StartPoint = new RelativePoint(0d, 1d, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0d, 0d, RelativeUnit.Relative)
        };
        brushes[1] = top;
        brushes[3] = new LinearGradientBrush
        {
            GradientStops = stops,
            StartPoint = new RelativePoint(1d, 0d, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0d, 0d, RelativeUnit.Relative)
        };
        brushes[5] = new LinearGradientBrush
        {
            GradientStops = stops,
            StartPoint = new RelativePoint(0d, 0d, RelativeUnit.Relative),
            EndPoint = new RelativePoint(1d, 0d, RelativeUnit.Relative)
        };
        brushes[7] = new LinearGradientBrush
        {
            GradientStops = stops,
            StartPoint = new RelativePoint(0d, 0d, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0d, 1d, RelativeUnit.Relative)
        };

        var topLeftStops = cornerRadius.TopLeft != 0d
            ? _CreateStops(color, shadowRadius, cornerRadius.TopLeft)
            : stops;
        brushes[0] = new RadialGradientBrush
        {
            GradientStops = topLeftStops,
            RadiusX = new RelativeScalar(1d, RelativeUnit.Relative),
            RadiusY = new RelativeScalar(1d, RelativeUnit.Relative),
            Center = new RelativePoint(1d, 1d, RelativeUnit.Relative),
            GradientOrigin = new RelativePoint(1d, 1d, RelativeUnit.Relative)
        };

        var topRightStops = cornerRadius.TopRight switch
        {
            0d => stops,
            _ when cornerRadius.TopRight == cornerRadius.TopLeft => topLeftStops,
            _ => _CreateStops(color, shadowRadius, cornerRadius.TopRight)
        };
        brushes[2] = new RadialGradientBrush
        {
            GradientStops = topRightStops,
            RadiusX = new RelativeScalar(1d, RelativeUnit.Relative),
            RadiusY = new RelativeScalar(1d, RelativeUnit.Relative),
            Center = new RelativePoint(0d, 1d, RelativeUnit.Relative),
            GradientOrigin = new RelativePoint(0d, 1d, RelativeUnit.Relative)
        };

        var bottomLeftStops = cornerRadius.BottomLeft switch
        {
            0d => stops,
            _ when cornerRadius.BottomLeft == cornerRadius.TopLeft => topLeftStops,
            _ when cornerRadius.BottomLeft == cornerRadius.TopRight => topRightStops,
            _ => _CreateStops(color, shadowRadius, cornerRadius.BottomLeft)
        };
        brushes[6] = new RadialGradientBrush
        {
            GradientStops = bottomLeftStops,
            RadiusX = new RelativeScalar(1d, RelativeUnit.Relative),
            RadiusY = new RelativeScalar(1d, RelativeUnit.Relative),
            Center = new RelativePoint(1d, 0d, RelativeUnit.Relative),
            GradientOrigin = new RelativePoint(1d, 0d, RelativeUnit.Relative)
        };

        var bottomRightStops = cornerRadius.BottomRight switch
        {
            0d => stops,
            _ when cornerRadius.BottomRight == cornerRadius.TopLeft => topLeftStops,
            _ when cornerRadius.BottomRight == cornerRadius.TopRight => topRightStops,
            _ when cornerRadius.BottomRight == cornerRadius.BottomLeft => bottomLeftStops,
            _ => _CreateStops(color, shadowRadius, cornerRadius.BottomRight)
        };
        brushes[8] = new RadialGradientBrush
        {
            GradientStops = bottomRightStops,
            RadiusX = new RelativeScalar(1d, RelativeUnit.Relative),
            RadiusY = new RelativeScalar(1d, RelativeUnit.Relative),
            Center = new RelativePoint(0d, 0d, RelativeUnit.Relative),
            GradientOrigin = new RelativePoint(0d, 0d, RelativeUnit.Relative)
        };

        return brushes;
    }

    private Brush[] GetBrushes(Color color, CornerRadius cornerRadius)
    {
        var shadowRadius = ShadowRadius;
        lock (ResourceAccess)
        {
            if (_commonBrushes is null)
            {
                _commonBrushes = CreateBrushes(color, cornerRadius, shadowRadius);
                _commonCornerRadius = cornerRadius;
                _commonColor = color;
                _commonShadowRadius = shadowRadius;
                return _commonBrushes;
            }

            if (color == _commonColor
                && cornerRadius == _commonCornerRadius
                && shadowRadius == _commonShadowRadius)
                return _commonBrushes;
        }

        // 颜色动画期间 Color 会逐帧变化，画刷必须跟着当前颜色重建；
        // 只按“共同颜色”判断会让实例画刷停留在第一帧，悬停时阴影无法过渡到主题色。
        if (_brushes is not null
            && color == _brushesColor
            && cornerRadius == _brushesCornerRadius
            && shadowRadius == _brushesShadowRadius)
            return _brushes;

        _brushes = CreateBrushes(color, cornerRadius, shadowRadius);
        _brushesColor = color;
        _brushesCornerRadius = cornerRadius;
        _brushesShadowRadius = shadowRadius;
        return _brushes;
    }
}
