namespace HITAPEX.Setup.Views;

/// <summary>
/// 向导页面约定：宿主据此管理"下一步"可用性与页面副作用。
/// </summary>
public interface IWizardPage
{
    /// <summary>"下一步"是否可点击</summary>
    bool CanGoNext { get; }

    /// <summary>页面内部状态变化（校验结果、勾选变化等）——宿主据此刷新按钮</summary>
    event Action? StateChanged;

    /// <summary>进入该页面时调用（宿主进行页面级副作用准备）</summary>
    void OnEntered();
}