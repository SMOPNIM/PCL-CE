using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Text;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using PCL.Core.App;
using PCL.Core.App.Localization;
using PCL.Core.IO;
using PCL.Core.Logging;
using PCL.Core.Platform;
using PCL.Core.UI;
using PCL.Core.UI.Dialogs;
using PCL.Core.UI.Hints;
using PCL.Core.Utils.Secret;
using PCL.Core.Utils.Validate;
using PCL.Network;
using PCL.Network.Loaders;
using PCL.UI;
using PCL.UI.Controls;

namespace PCL.Views.Pages.Tools;

/// <summary>
/// 测试工具页：常用工具（清理垃圾、内存优化、今日人品、千万别点、启动次数、创建快捷方式、手动崩溃）、回声洞、
/// 自定义下载、正版玩家皮肤下载、服务器查询、自定义成就图片与皮肤头像生成器。
/// 自定义下载走统一的下载管线，皮肤与成就图片通过联网接口获取，头像在本地由皮肤贴图裁切生成。
/// </summary>
public partial class PageToolsTest : MyPageRight
{
    private const string CaveHeightAnimationKey = "Echo Cave Height";
    private const int CaveHeightShrinkTime = 200;

    private bool _caveAnimating;

    public PageToolsTest()
    {
        InitializeComponent();
        PanScroll = PanBack;
        Current = this;
        DataContext = ViewModel;
        RenderOptions.SetBitmapInterpolationMode(ImgHead, BitmapInterpolationMode.None);

        TextDownloadUrl.ValidateRules.Add(new HttpAndUncValidator());
        TextDownloadFolder.ValidateRules.Add(new FolderPathValidator());
        TextDownloadName.ValidateRules.Add(new FileNameValidator());
        TextAchievementItem.ValidateRules.Add(
            new RegexValidator("^[a-z0-9_]+$")
            {
                ErrorKey = "Tools.Test.Achievement.InvalidId"
            });
        TextAchievementTitle.ValidateRules.Add(new NullOrEmptyValidator());
        TextAchievementLine1.ValidateRules.Add(new NullOrEmptyValidator());

        TextDownloadUrl.TextChanged += (_, _) =>
        {
            ViewModel.DownloadUrl = TextDownloadUrl.Text ?? string.Empty;
            RefreshDownloadButtons();
        };
        TextDownloadFolder.TextChanged += (_, _) =>
        {
            ViewModel.DownloadFolder = TextDownloadFolder.Text ?? string.Empty;
            TextDownloadName.Validate();
            RefreshDownloadButtons();
        };
        TextDownloadFolder.ValidatedTextChanged += (_, _) =>
        {
            if (TextDownloadFolder.IsValidated
                && !string.IsNullOrWhiteSpace(ViewModel.DownloadFolder))
                States.Tool.DownloadFolder = ViewModel.DownloadFolder;
        };
        TextDownloadName.TextChanged += (_, _) =>
        {
            ViewModel.DownloadName = TextDownloadName.Text ?? string.Empty;
            RefreshDownloadButtons();
        };
        TextDownloadUrl.Validate();
        TextDownloadFolder.Validate();
        TextDownloadName.Validate();
        RefreshDownloadButtons();

        TextAchievementItem.TextChanged += (_, _) => RefreshAchievementButtons();
        TextAchievementTitle.TextChanged += (_, _) => RefreshAchievementButtons();
        TextAchievementLine1.TextChanged += (_, _) => RefreshAchievementButtons();
        TextAchievementLine2.TextChanged += (_, _) => RefreshAchievementButtons();
        TextAchievementItem.Validate();
        TextAchievementTitle.Validate();
        TextAchievementLine1.Validate();
        RefreshAchievementButtons();

        CmbHeadSize.ItemsSource = new List<string>
        {
            "64x64",
            "96x96",
            "128x128"
        };
        CmbHeadSize.SelectedIndex = 0;

        CollapseTestCard(CardAchievement);
        CollapseTestCard(CardAvatar);
    }

    public static PageToolsTest? Current { get; private set; }

    public PageToolsTestViewModel ViewModel { get; } = new();

    private async void CaveClickArea_OnPointerReleased(
        object? sender,
        PointerReleasedEventArgs e)
    {
        if (e.InitialPressMouseButton != MouseButton.Left || _caveAnimating)
            return;

        _caveAnimating = true;
        // 回声洞自己控制高度过渡；MyCard 的内容高度动画会接管 MinHeight 的逐帧变化，
        // 并在动画结束时把高度直接跳回自动值，造成两行到一行的突然跳变。
        CardCave.UseAnimation = false;
        try
        {
            var newText = EchoCaveData.GetRandomCave();
            // 不要提前把完整留言写进 TextBlock：那会先把卡片撑到最终行数，
            // 逐字显示时高度就不再变化，等于提前暴露留言有多长。
            // 闪烁阶段继续显示旧留言，结束后清空再从零逐字显示。
            var preservedHeight = CaveClickArea.Bounds.Height;
            LabCave.Opacity = 1d;
            await FlickerCaveAsync();
            await Task.Delay(145);

            // 清空文本时保留旧留言的高度，避免卡片瞬间缩成一行。
            // 随后在逐字输出期间把保底高度平滑收回；新留言换行时卡片仍会自然增高。
            CaveClickArea.MinHeight = preservedHeight;
            LabCave.Text = string.Empty;
            LabCave.Opacity = 1d;

            var shrinkDuration = TimeSpan.Zero;
            var shrinkStartedAt = Stopwatch.GetTimestamp();
            if (preservedHeight > 0d)
            {
                shrinkDuration =
                    AnimationService.ScaleDuration(TimeSpan.FromMilliseconds(CaveHeightShrinkTime));
                if (shrinkDuration > TimeSpan.Zero)
                {
                    AnimationService.CancelAnimationByName(CaveHeightAnimationKey);
                    AnimationService.Run(
                        new DoubleAnimation(
                            delta => CaveClickArea.MinHeight =
                                Math.Max(0d, CaveClickArea.MinHeight + delta),
                            -CaveClickArea.MinHeight,
                            CaveHeightShrinkTime,
                            ease: new FluentEaseOut()),
                        CaveHeightAnimationKey);
                }
                else
                {
                    CaveClickArea.MinHeight = 0d;
                }
            }

            var elements = StringInfo.GetTextElementEnumerator(newText);
            var shown = new StringBuilder();
            while (elements.MoveNext())
            {
                shown.Append(elements.GetTextElement());
                LabCave.Text = shown.ToString();
                await Task.Delay(60);
            }

            LabCave.Text = newText;
            LabCave.Opacity = 1d;

            if (shrinkDuration > TimeSpan.Zero)
            {
                var remaining = shrinkDuration - Stopwatch.GetElapsedTime(shrinkStartedAt);
                if (remaining > TimeSpan.Zero)
                    await Task.Delay(remaining);
            }
        }
        finally
        {
            CaveClickArea.MinHeight = 0d;
            AnimationService.CancelAnimationByName(CaveHeightAnimationKey);
            CardCave.UseAnimation = true;
            _caveAnimating = false;
        }
    }

    /// <summary>复刻原版回声洞的闪烁节奏：先快速熄灭再逐级回亮，随后重新逐字显示留言。</summary>
    private async Task FlickerCaveAsync()
    {
        LabCave.Opacity = 0d;
        await Task.Delay(30);
        LabCave.Opacity = 1d;
        await Task.Delay(5);
        LabCave.Opacity = 0d;
        await Task.Delay(40);
        LabCave.Opacity = 0.9d;
        await Task.Delay(10);
        LabCave.Opacity = 0d;
        await Task.Delay(30);
        LabCave.Opacity = 0.8d;
        await Task.Delay(20);
        LabCave.Opacity = 0d;
        await Task.Delay(30);
        LabCave.Opacity = 0.7d;
        await Task.Delay(15);
        LabCave.Opacity = 0d;
        await Task.Delay(25);
        LabCave.Opacity = 0.5d;
        await Task.Delay(15);
        LabCave.Opacity = 0d;
        await Task.Delay(25);
        LabCave.Opacity = 0d;
    }

    private void RefreshDownloadButtons()
    {
        ViewModel.RefreshDownloadButtons(
            TextDownloadUrl.IsValidated,
            TextDownloadFolder.IsValidated,
            TextDownloadName.IsValidated);
    }

    private void RefreshAchievementButtons()
    {
        ViewModel.RefreshAchievementButtons(
            TextAchievementItem.IsValidated,
            TextAchievementTitle.IsValidated,
            TextAchievementLine1.IsValidated);
    }

    private static void CollapseTestCard(MyCard card)
    {
        card.SwapControl = card.Children.OfType<StackPanel>().LastOrDefault();
        if (card.SwapControl is null)
            return;
        card.IsSwapped = false;
        card.IsSwapped = true;
    }

    /// <summary>WPF <c>PageToolsTest.RubbishClear</c> 的等价实现：运行中游戏、下载任务、清理确认、 完整清理范围与重启行为都与原版一致。</summary>
    public static void ClearTrash()
    {
        LauncherCommon.RunInUi(() =>
        {
            if (Current is { } page)
                page.ViewModel.CleanEnabled = false;
        });

        LauncherCommon.RunInNewThread(
            async () =>
            {
                try
                {
                    if (GameWatcher.hasRunningMinecraft
                        || GameLaunch.mcLaunchLoader.State == LoadState.Loading)
                    {
                        HintService.Show(Hints.Info(Lang.Text("Tools.Test.Clean.CloseGameFirst")));
                        return;
                    }

                    if (NetFacade.HasDownloadingTask())
                    {
                        HintService.Show(Hints.Info(Lang.Text("Tools.Test.Clean.WaitForDownload")));
                        return;
                    }

                    if (GameFolders.mcFolderList.Count == 0)
                        GameFolders.McFolderListLoader.Start();

                    if (States.Hint.CleanJunkFile <= 2)
                    {
                        if ((await DialogService.Instance.ShowAsync(
                                new TextDialogRequest
                                {
                                    Title = Lang.Text("Tools.Test.Clean.ConfirmTitle"),
                                    Content = Lang.Text("Tools.Test.Clean.ConfirmMessage"),
                                    Buttons = DialogButtons.OkCancel
                                })).Button
                            == 2)
                            return;
                        States.Hint.CleanJunkFile += 1;
                    }

                    var count = 0;
                    var cleanFolders = new List<DirectoryInfo>();
                    if (GameFolders.mcFolderList.Count == 0)
                        GameFolders.McFolderListLoader.WaitForExit();
                    foreach (var mcFolder in GameFolders.mcFolderList)
                    {
                        cleanFolders.Add(new DirectoryInfo(mcFolder.Location));
                        var versionsFolder = new DirectoryInfo(
                            Path.Combine(mcFolder.Location, "versions"));
                        if (versionsFolder.Exists)
                            cleanFolders.AddRange(versionsFolder.EnumerateDirectories());
                    }

                    foreach (var folder in cleanFolders)
                    {
                        count += _DeleteDirectory(
                            Path.Combine(folder.FullName, "crash-reports"));
                        count += _DeleteDirectory(Path.Combine(folder.FullName, "logs"));
                        foreach (var file in folder.EnumerateFiles("*"))
                            if (file.Name.StartsWith("hs_err_pid", StringComparison.Ordinal)
                                || file.Name.EndsWith(".log", StringComparison.OrdinalIgnoreCase)
                                || file.Name == "WailaErrorOutput.txt")
                            {
                                file.Delete();
                                count += 1;
                            }

                        count += folder
                            .EnumerateDirectories()
                            .Where(nativeFolder => nativeFolder.Name.EndsWith(
                                    "-natives",
                                    StringComparison.Ordinal)
                                || nativeFolder.Name == "natives-windows-x86_64")
                            .Sum(nativeFolder => _DeleteDirectory(nativeFolder.FullName));
                    }

                    count += _DeleteDirectory(LauncherPaths.Temp);
                    count += ApplicationRuntime.Current.Platform.ProcessCleanup
                        .CleanupAdditionalData();

                    if (count != 0)
                    {
                        await DialogService.Instance.ShowAsync(
                            new TextDialogRequest
                            {
                                Title = Lang.Text("Tools.Test.Clean.Cleared"),
                                Content = Lang.Text("Tools.Test.Clean.ClearedMessage", count),
                                Buttons = DialogButtons.Ok
                            });
                        UiInteraction.Restart();
                    }
                    else
                    {
                        HintService.Show(Hints.Info(Lang.Text("Tools.Test.Clean.NoFiles")));
                    }
                }
                catch (Exception ex)
                {
                    LauncherCommon.Log(
                        ex,
                        "清理垃圾失败",
                        LauncherLogLevel.Hint,
                        userSummary: Lang.Text("Tools.Test.Error.OperationFailed"));
                }
                finally
                {
                    LauncherCommon.RunInUi(() =>
                    {
                        if (Current is { } page)
                            page.ViewModel.CleanEnabled = true;
                    });
                }
            },
            "Rubbish Clear");
    }

    /// <summary>
    /// 删除目录并返回真正删除成功的文件数。与 WPF <c>Common.DeleteDirectory</c> 一样，
    /// 只在单个文件删除成功后计数，删除失败的目录不计入清理数量。
    /// </summary>
    private static int _DeleteDirectory(string path, bool ignoreIssue = true)
    {
        if (!Directory.Exists(path))
            return 0;

        var deletedCount = 0;
        string[] files;
        try
        {
            files = Directory.GetFiles(path);
        }
        catch (DirectoryNotFoundException ex)
        {
            LogWrapper.Warn(ex, "Tools", $"疑似为孤立符号链接，尝试直接删除（{path}）");
            try
            {
                Directory.Delete(path);
            }
            catch (Exception deleteEx)
            {
                LogWrapper.Warn(deleteEx, "Tools", $"清理目录失败：{path}");
            }

            return 0;
        }
        catch (Exception ex)
        {
            LogWrapper.Warn(ex, "Tools", $"读取目录失败：{path}");
            if (!ignoreIssue)
                throw;
            return 0;
        }

        foreach (var filePath in files)
            for (var attempt = 0; attempt < 2; attempt++)
                try
                {
                    File.Delete(filePath);
                    deletedCount++;
                    break;
                }
                catch (Exception ex)
                {
                    if (attempt == 0)
                    {
                        LogWrapper.Warn(ex, "Tools", $"删除文件失败，将在 0.3s 后重试（{filePath}）");
                        Thread.Sleep(300);
                        continue;
                    }

                    if (!ignoreIssue)
                        throw;
                    LogWrapper.Warn(ex, "Tools", $"删除文件失败（{filePath}）");
                }

        string[] directories;
        try
        {
            directories = Directory.GetDirectories(path);
        }
        catch (Exception ex)
        {
            LogWrapper.Warn(ex, "Tools", $"读取子目录失败：{path}");
            if (!ignoreIssue)
                throw;
            return deletedCount;
        }

        deletedCount += directories.Sum(directory => _DeleteDirectory(directory, ignoreIssue));

        for (var attempt = 0; attempt < 2; attempt++)
            try
            {
                Directory.Delete(path, true);
                break;
            }
            catch (Exception ex)
            {
                if (attempt == 0 && !LauncherCommon.RunInUi())
                {
                    LogWrapper.Warn(ex, "Tools", $"删除文件夹失败，将在 0.3s 后重试（{path}）");
                    Thread.Sleep(300);
                    continue;
                }

                if (!ignoreIssue)
                    throw;
                LogWrapper.Warn(ex, "Tools", $"删除文件夹失败（{path}）");
            }

        return deletedCount;
    }

    /// <summary>WPF <c>PageToolsTest.Jrrp</c> 的等价实现。</summary>
    public static async void ShowDailyFortune()
    {
        try
        {
            var random = new Random(GenerateDailySeed());
            var luckValue = random.Next(0, 101);
            var rating = GetRating(luckValue);
            var title = Lang.Text("Tools.Test.Luck.MsgboxTitle", Lang.Date(DateTime.Now, "d"));

            if (luckValue >= 60)
                await DialogService.Instance.ShowAsync(
                    new TextDialogRequest
                    {
                        Title = title,
                        Content = Lang.Text("Tools.Test.Luck.MessageGood", luckValue, rating),
                        Buttons = DialogButtons.Ok
                    });
            else
                await DialogService.Instance.ShowAsync(
                    new TextDialogRequest
                    {
                        Title = title,
                        Content = Lang.Text("Tools.Test.Luck.MessageBad", luckValue, rating),
                        Buttons = DialogButtons.Ok,
                        IsWarn = luckValue <= 30
                    });
        }
        catch (Exception ex)
        {
            LauncherCommon.Log(
                ex,
                "显示今日人品弹窗失败",
                LauncherLogLevel.Feedback,
                userSummary: Lang.Text("Tools.Test.Error.OperationFailed"));
        }
    }

    private static int GenerateDailySeed()
    {
        var datePart = DateTime.Today.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        return _Djb2Hash(datePart + Identify.LauncherId);
    }

    private static int _Djb2Hash(string text)
    {
        const long prime = 33L;
        var hash = text.Aggregate(
            5381L,
            (current, character) => (current * prime + character) % 0x100000000L);

        return (int)(hash & 0x7FFFFFFFL);
    }

    private static string GetRating(int luckValue)
    {
        var key = luckValue switch
        {
            100 => "Tools.Test.Luck.Rating100",
            >= 95 => "Tools.Test.Luck.Rating95",
            >= 90 => "Tools.Test.Luck.Rating90",
            >= 60 => "Tools.Test.Luck.Rating60",
            >= 40 => "Tools.Test.Luck.Rating40",
            >= 30 => "Tools.Test.Luck.Rating30",
            >= 10 => "Tools.Test.Luck.Rating10",
            _ => "Tools.Test.Luck.Rating0"
        };

        return Lang.Text(key);
    }

    public static async Task StartCustomDownloadAsync(
        string url,
        string? fileName,
        string? folder,
        string userAgent = "")
    {
        try
        {
            fileName = string.IsNullOrWhiteSpace(fileName)
                ? Files.GetFileNameFromPath(WebUtility.UrlDecode(url) ?? url)
                : fileName;
            if (string.IsNullOrWhiteSpace(folder))
            {
                folder = await SystemDialogs.SelectSaveFileAsync(
                    Lang.Text("Tools.Test.CustomDownload.SelectLocation"),
                    fileName);
                if (string.IsNullOrEmpty(folder)) return;
                var folderPath = Path.GetDirectoryName(folder);
                if (string.IsNullOrEmpty(folderPath)) return;
                folder = folderPath;
            }

            folder = Path.GetFullPath(folder);
            Directory.CreateDirectory(folder);
            Directories.EnsureWritable(folder);

            LauncherCommon.Log($"[Download] 自定义下载文件名：{fileName}");
            LauncherCommon.Log($"[Download] 自定义下载文件目标：{folder}");
            var uuid = LauncherCommon.GetUuid();
            var savePath = Path.Combine(folder, fileName);
            Loading.LoaderBase loader;
            if ((await new HttpValidator().ValidateAsync(url)).IsValid)
                loader = new LoaderDownload(
                    Lang.Text("Tools.Test.CustomDownload.LoaderName", fileName),
                    [new DownloadFile([url], savePath, null, true, userAgent)]);
            else
                loader = new LoaderDownloadUnc(
                    Lang.Text("Tools.Test.CustomDownload.LoaderName", fileName),
                    new Tuple<string, string>(url, savePath));

            var combo = new Loading.LoaderCombo<int>(
                Lang.Text("Tools.Test.CustomDownload.LoaderTitle", uuid),
                [loader])
            {
                Identifier = "CustomDownload:" + uuid
            };
            combo.OnStateChangedUi += (loaderBase, state, _) =>
            {
                switch (state)
                {
                    case LoadState.Finished:
                        HintService.Show(
                            Hints.Success(
                                Lang.Text("Tools.Test.CustomDownload.Finished", loaderBase.name)));
                        break;

                    case LoadState.Aborted:
                        HintService.Show(
                            Hints.Info(
                                Lang.Text("Tools.Test.CustomDownload.Aborted", loaderBase.name)));
                        break;

                    case LoadState.Failed:
                        LogWrapper.Error(
                            loaderBase.Error,
                            "Tools",
                            $"{loaderBase.name}失败");
                        HintService.Show(
                            Hints.Error(Lang.Text("Tools.Test.Error.OperationFailed")));
                        break;

                    case LoadState.Waiting:
                    case LoadState.Loading:
                        break;
                }
            };
            combo.Start();
            Loading.LoaderTaskbarAdd(combo);
            UiInteraction.RefreshDownloadButton(nameof(StartCustomDownloadAsync));
        }
        catch (Exception ex)
        {
            LauncherCommon.Log(
                ex,
                "开始自定义下载失败",
                LauncherLogLevel.Feedback,
                userSummary: Lang.Text("Tools.Test.Error.OperationFailed"));
        }
    }
}