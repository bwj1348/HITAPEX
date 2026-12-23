using System.Windows;
using System.Windows.Controls;
using HITAPEX.Setup.Models;

namespace HITAPEX.Setup.Views;

public partial class CompletePage : UserControl, IWizardPage
{
    private readonly InstallContext _ctx;

    /// <summary>用户点击"立即启动"</summary>
    public event Action? LaunchRequested;

    public CompletePage(InstallContext ctx)
    {
        InitializeComponent();
        _ctx = ctx;
    }

    public bool CanGoNext => true;

    event Action? IWizardPage.StateChanged { add { } remove { } }

    public void OnEntered()
    {
        // 无副作用
    }

    private void LaunchBtn_Click(object sender, RoutedEventArgs e) => LaunchRequested?.Invoke();
}