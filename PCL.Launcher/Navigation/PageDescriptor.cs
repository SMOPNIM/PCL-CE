using Avalonia.Controls;

namespace PCL.Navigation;

/// <summary>顶级页面中的分组标题。</summary>
public sealed record PageGroupDescriptor(
    string Key,
    string TitleKey,
    int Order);

/// <summary>二级页面描述。标题、图标、分组、排序、可见性和创建方式集中在这里。</summary>
public sealed record SubPageDescriptor(
    SubPageId Id,
    string TitleKey,
    string? IconKey,
    string? GroupKey,
    int Order,
    Func<IServiceProvider, PageRoute, Control> CreateRight,
    Func<bool>? IsVisible = null,
    bool CanRefresh = false,
    string? ResetMessageKey = null,
    double LogoScale = 1d);

/// <summary>顶级页面描述。Host 由描述表创建，标题栏和左栏通过它获取元数据。</summary>
public sealed record PageDescriptor(
    PageId Id,
    string TitleKey,
    string? IconKey,
    MainTab? Tab,
    double LeftWidth,
    SubPageId? DefaultSubPage,
    IReadOnlyList<PageGroupDescriptor> Groups,
    IReadOnlyList<SubPageDescriptor> SubPages,
    Func<IServiceProvider, PageDescriptor, IPageHost>? CreateHost = null)
{
    public SubPageDescriptor? FindSubPage(SubPageId id)
    {
        return id.Parent == Id
            ? SubPages.FirstOrDefault(page => page.Id == id)
            : null;
    }

    /// <summary>
    /// 将空子页或未知子页归一化到默认子页或第一个可见子页。
    /// 已知子页即使已被隐藏也会保留，避免导航时把正在编辑的界面重定向走。
    /// </summary>
    /// <param name="sub">待归一化的子页。</param>
    /// <param name="forceShow">忽略隐藏设置，用于 F12 暂时显示被隐藏的功能。</param>
    public SubPageId NormalizeSubPage(SubPageId? sub, bool forceShow = false)
    {
        if (sub is { } requested && FindSubPage(requested) is not null)
            return requested;

        if (DefaultSubPage is { } defaultSub
            && FindSubPage(defaultSub) is { } defaultDescriptor
            && (forceShow || IsVisible(defaultDescriptor)))
            return defaultSub;

        return FirstVisibleSubPage(forceShow);
    }

    public SubPageId FirstVisibleSubPage(bool forceShow = false)
    {
        var visible = SubPages
            .Where(page => forceShow || IsVisible(page))
            .OrderBy(page => page.Order)
            .Select(page => (SubPageId?)page.Id)
            .FirstOrDefault();
        return visible
            ?? SubPages
                .OrderBy(page => page.Order)
                .Select(page => page.Id)
                .FirstOrDefault();
    }

    public IReadOnlyList<SubPageDescriptor> VisibleSubPages(bool forceShow = false)
    {
        return
        [
            .. SubPages
                .Where(page => forceShow || IsVisible(page))
                .OrderBy(page => page.Order)
        ];
    }

    public int VisibleSubPageCount(bool forceShow = false)
    {
        return VisibleSubPages(forceShow).Count;
    }

    public static bool IsVisible(SubPageDescriptor page)
    {
        return page.IsVisible?.Invoke() ?? true;
    }
}

/// <summary>标题栏主入口描述。</summary>
public sealed record MainTabDescriptor(
    MainTab Id,
    PageId DefaultPage,
    string TitleKey,
    string IconKey,
    int Order,
    double LogoScale = 1d)
{
    public Func<bool>? IsVisible { get; init; }

    public bool IsVisibleNow => IsVisible?.Invoke() ?? true;
}