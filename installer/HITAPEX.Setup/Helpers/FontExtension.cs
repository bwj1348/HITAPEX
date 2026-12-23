using System.ComponentModel;
using System.Windows;
using System.Windows.Data;
using System.Windows.Markup;
using System.Windows.Media;
using HITAPEX.Setup.Services;

namespace HITAPEX.Setup.Helpers;

/// <summary>
/// XAML 标记扩展，将当前语言对应的字体绑定到 FontFamily 属性。
/// 语言切换时自动更新所有使用该扩展的控件字体。
/// 用法：&lt;TextBlock FontFamily="{lex:Font}" /&gt;
/// </summary>
public class FontExtension : MarkupExtension
{
    public FontExtension() { }

    public override object ProvideValue(IServiceProvider serviceProvider)
    {
        if (IsInDesignMode(serviceProvider))
            return new FontFamily("Microsoft YaHei");

        var binding = new Binding
        {
            Source = LocalizationService.Instance,
            Path = new PropertyPath(nameof(LocalizationService.CurrentFontFamily)),
            Mode = BindingMode.OneWay,
            FallbackValue = new FontFamily("Microsoft YaHei")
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