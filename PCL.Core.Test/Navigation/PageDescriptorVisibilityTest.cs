using Avalonia.Controls;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PCL.Navigation;

namespace PCL.Core.Test.Navigation;

[TestClass]
public sealed class PageDescriptorVisibilityTest
{
    [TestMethod]
    public void NormalizeSubPageShouldKeepRequestedHiddenPage()
    {
        const bool hidden = true;
        var page = new PageDescriptor(
            PageIds.Setup,
            "Setup",
            null,
            MainTab.Setup,
            152d,
            SubPageIds.SetupLaunch,
            [],
            [
                new SubPageDescriptor(
                    SubPageIds.SetupUi,
                    "Ui",
                    null,
                    null,
                    0,
                    (_, _) => new Control(),
                    () => !hidden),
                new SubPageDescriptor(
                    SubPageIds.SetupLaunch,
                    "Launch",
                    null,
                    null,
                    1,
                    (_, _) => new Control())
            ],
            (_, _) => null!);

        Assert.AreEqual(SubPageIds.SetupLaunch, page.NormalizeSubPage(null));
        Assert.AreEqual(SubPageIds.SetupLaunch, page.NormalizeSubPage(null, true));
        Assert.AreEqual(SubPageIds.SetupUi, page.NormalizeSubPage(SubPageIds.SetupUi));
        Assert.AreEqual(SubPageIds.SetupUi, page.NormalizeSubPage(SubPageIds.SetupUi, true));
        Assert.AreEqual(SubPageIds.SetupLaunch, page.FirstVisibleSubPage());
        Assert.AreEqual(SubPageIds.SetupUi, page.FirstVisibleSubPage(true));
    }
}
