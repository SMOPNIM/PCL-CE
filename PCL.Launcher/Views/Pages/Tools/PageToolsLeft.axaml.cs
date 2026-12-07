using Avalonia.Controls;
using Avalonia.Threading;
using PCL.Navigation;
using PCL.UI.Controls;
using PCL.UI.Controls.Navigation;
using PCL.Views.Shell;

namespace PCL.Views.Pages.Tools;

/// <summary>联机与工具页左栏：由页面描述生成联机大厅 / 测试工具导航项。</summary>
public partial class PageToolsLeft : MyPageLeft
{
    private static readonly PageDescriptor Page = PageCatalog.RequirePage(PageIds.Tools);
    private readonly List<(TextBlock Title, string GroupKey)> _groups = [];
    private readonly List<(SubPageId Sub, MyListItem Item)> _items = [];
    private bool _isSynchronizing;

    public PageToolsLeft()
    {
        InitializeComponent();
        AnimatedControl = PanItem;
        BuildItems();
        AttachedToVisualTree += (_, _) =>
        {
            HiddenFeatureState.Changed += OnHiddenStateChanged;
            ApplyHiddenState();
        };
        DetachedFromVisualTree += (_, _) => HiddenFeatureState.Changed -= OnHiddenStateChanged;
    }

    public PageToolsLeftViewModel ViewModel { get; } = new();

    public event Action<SubPageId>? PageSelected;

    public override void OnNavigatedTo(PageParameter? parameter)
    {
        ApplyHiddenState();
    }

    public override void OnNavigatedFrom()
    {
    }

    public void Select(SubPageId subPage)
    {
        ViewModel.Select(Page.NormalizeSubPage(
            subPage,
            HiddenFeatureState.ForceShow));
        SyncChecked(ViewModel.SelectedPage);
        ApplyHiddenState();
    }

    private void OnHiddenStateChanged()
    {
        if (!Dispatcher.UIThread.CheckAccess())
        {
            Dispatcher.UIThread.Post(OnHiddenStateChanged);
            return;
        }

        ApplyHiddenState();
    }

    public void ApplyHiddenState()
    {
        var visiblePages = Page.VisibleSubPages(HiddenFeatureState.ForceShow);
        var visible = visiblePages.Select(item => item.Id).ToHashSet();
        foreach (var (sub, item) in _items)
            item.IsVisible = visible.Contains(sub);
        foreach (var (title, groupKey) in _groups)
            title.IsVisible = visiblePages.Any(item => string.Equals(
                item.GroupKey,
                groupKey,
                StringComparison.Ordinal));
        // 隐藏当前子页时保留原页面，避免正在编辑的界面被强制切走。
    }

    private void SyncChecked(SubPageId subPage)
    {
        _isSynchronizing = true;
        try
        {
            foreach (var (itemSub, item) in _items)
                item.SetChecked(itemSub == subPage, false, false);
        }
        finally
        {
            _isSynchronizing = false;
        }
    }

    public static SubPageId FirstVisible()
    {
        return Page.FirstVisibleSubPage();
    }

    public static bool IsSubPageHidden(SubPageId subPage)
    {
        return Page.VisibleSubPages().All(item => item.Id != subPage);
    }

    private void BuildItems()
    {
        // 始终生成全部子页，靠 IsVisible 切换显隐，避免刷新功能隐藏时重建侧栏。
        var result = PageNavigationListBuilder.Build(
            Page,
            PanItem,
            true,
            sub =>
            {
                if (_isSynchronizing) return;
                ViewModel.Select(sub);
                PageSelected?.Invoke(sub);
            },
            onRefresh: _ =>
            {
                Select(SubPageIds.ToolsGameLink);
                PageSelected?.Invoke(SubPageIds.ToolsGameLink);
                PageToolsGameLink.Current?.Reload();
            });
        _items.Clear();
        _items.AddRange(result.Items);
        _groups.Clear();
        _groups.AddRange(result.Groups);
    }
}