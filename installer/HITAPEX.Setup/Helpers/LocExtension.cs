using System.ComponentModel;
using System.Windows;
using System.Windows.Data;
using System.Windows.Markup;
using HITAPEX.Setup.Services;

namespace HITAPEX.Setup.Helpers;

/// <summary>
/// XAML 标记扩展，将本地化字符串绑定到 UI 属性（TextBlock.Text、Button.Content 等）。
/// 底层创建到 LocalizationService.Instance[key] 的单向绑定，语言切换时自动刷新。
/// 用法：xmlns:lex="clr-namespace:HITAPEX.Setup.Helpers"；&lt;TextBlock Text="{lex:Loc Setup.Xxx}" /&gt;
/// </summary>
public class LocExtension : MarkupExtension
{
    public string Key { get; set; } = string.Empty;

    public LocExtension() { }

    public LocExtension(string key)
    {
        Key = key;
    }

    public override object ProvideValue(IServiceProvider serviceProvider)
    {
        if (string.IsNullOrEmpty(Key))
            return string.Empty;

        if (IsInDesignMode(serviceProvider))
            return $"[{Key}]";

        var binding = new Binding
        {
            Source = LocalizationService.Instance,
            Path = new PropertyPath($"[{Key}]"),
            Mode = BindingMode.OneWay,
            FallbackValue = Key
        };

        return binding.ProvideValue(serviceProvider);
    }

    private static bool IsInDesignMode(IServiceProvider serviceProvider)
    {
        if (serviceProvider.GetService(typeof(IProvideValueTarget)) is IProvideValueTarget pvt)
        {
            if (pvt.TargetObject is DependencyObject d)
                return DesignerProperties.GetIsInDesignMode(d);
        }
        return false;
    }
}