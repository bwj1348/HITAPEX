using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace HITAPEX.Setup.Controls;

/// <summary>
/// 模态对话框控件：依赖属性 Title / DialogContent / ShowIcon / ShowCloseButton，
/// 提供 Show/Hide 与 AddButton/ClearButtons。由主程序 Controls\ModalDialog 复刻（命名空间独立）。
/// </summary>
public partial class ModalDialog : UserControl
{
    // ═══════════════════════════════════════════════════════════════
    // 依赖属性定义
    // ═══════════════════════════════════════════════════════════════

    public static readonly DependencyProperty TitleProperty =
        DependencyProperty.Register(nameof(Title), typeof(string), typeof(ModalDialog),
            new PropertyMetadata(string.Empty, OnTitleChanged));

    public static readonly DependencyProperty DialogContentProperty =
        DependencyProperty.Register(nameof(DialogContent), typeof(object), typeof(ModalDialog),
            new PropertyMetadata(null, OnDialogContentChanged));

    public static readonly DependencyProperty ShowIconProperty =
        DependencyProperty.Register(nameof(ShowIcon), typeof(bool), typeof(ModalDialog),
            new PropertyMetadata(false, OnShowIconChanged));

    public static readonly DependencyProperty ShowCloseButtonProperty =
        DependencyProperty.Register(nameof(ShowCloseButton), typeof(bool), typeof(ModalDialog),
            new PropertyMetadata(false, OnShowCloseButtonChanged));

    /// <summary>对话框标题</summary>
    public string Title
    {
        get => (string)GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    /// <summary>对话框内容区域的显示对象</summary>
    public object DialogContent
    {
        get => GetValue(DialogContentProperty);
        set => SetValue(DialogContentProperty, value);
    }

    /// <summary>是否显示标题前的图标</summary>
    public bool ShowIcon
    {
        get => (bool)GetValue(ShowIconProperty);
        set => SetValue(ShowIconProperty, value);
    }

    /// <summary>是否在右上角显示关闭按钮</summary>
    public bool ShowCloseButton
    {
        get => (bool)GetValue(ShowCloseButtonProperty);
        set => SetValue(ShowCloseButtonProperty, value);
    }

    /// <summary>初始化模态对话框，加载 XAML 模板中定义的视觉树</summary>
    public ModalDialog()
    {
        InitializeComponent();
    }

    private static void OnTitleChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is ModalDialog dialog)
        {
            var newTitle = e.NewValue as string;
            dialog.TitleText.Text = newTitle ?? string.Empty;
            dialog.TitleText.Visibility = string.IsNullOrWhiteSpace(newTitle)
                ? Visibility.Collapsed
                : Visibility.Visible;
        }
    }

    private static void OnDialogContentChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is ModalDialog dialog)
            dialog.DialogContentPresenter.Content = e.NewValue;
    }

    private static void OnShowIconChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is ModalDialog dialog)
            dialog.TitleIcon.Visibility = (bool)e.NewValue ? Visibility.Visible : Visibility.Collapsed;
    }

    private static void OnShowCloseButtonChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is ModalDialog dialog)
            dialog.CloseButton.Visibility = (bool)e.NewValue ? Visibility.Visible : Visibility.Collapsed;
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        Hide();
    }

    /// <summary>
    /// 向对话框底部按钮栏动态添加按钮。第一个按钮左对齐，后续按钮右对齐；
    /// isPrimary 为红色渐变主按钮，否则半透明白色按钮。
    /// </summary>
    public void AddButton(string text, RoutedEventHandler clickHandler, bool isPrimary = false)
    {
        var buttonIndex = ButtonPanel.Children.Count;

        HorizontalAlignment hAlign;
        Thickness margin;

        if (buttonIndex == 0)
        {
            hAlign = HorizontalAlignment.Left;
            margin = new Thickness(70, 0, 0, 0);
        }
        else
        {
            hAlign = HorizontalAlignment.Right;
            margin = new Thickness(0, 0, 70, 0);
        }

        var button = new Button
        {
            Content = text,
            Width = 172,
            Height = 32,
            Margin = margin,
            Cursor = System.Windows.Input.Cursors.Hand,
            HorizontalAlignment = hAlign
        };

        Grid.SetColumn(button, buttonIndex);

        var template = new ControlTemplate(typeof(Button));
        var gridFactory = new FrameworkElementFactory(typeof(Grid));

        var pathFactory = new FrameworkElementFactory(typeof(Path));
        pathFactory.SetValue(Path.DataProperty, Geometry.Parse("M0 6V32H166L172 26V0H6L0 6Z"));
        pathFactory.SetValue(Path.StretchProperty, Stretch.Fill);
        pathFactory.SetValue(Path.WidthProperty, 172.0);
        pathFactory.SetValue(Path.HeightProperty, 32.0);

        if (isPrimary)
        {
            var gradient = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0),
                EndPoint = new Point(0, 1),
                Opacity = 0.8
            };
            gradient.GradientStops.Add(new GradientStop(Color.FromRgb(198, 14, 14), 0));
            gradient.GradientStops.Add(new GradientStop(Color.FromRgb(96, 7, 7), 1));
            pathFactory.SetValue(Path.FillProperty, gradient);
        }
        else
        {
            var solidBrush = new SolidColorBrush(Color.FromRgb(238, 238, 238)) { Opacity = 0.2 };
            pathFactory.SetValue(Path.FillProperty, solidBrush);
        }

        var contentFactory = new FrameworkElementFactory(typeof(ContentPresenter));
        contentFactory.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        contentFactory.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
        contentFactory.SetValue(TextBlock.ForegroundProperty, new SolidColorBrush(Color.FromRgb(238, 238, 238)));
        contentFactory.SetValue(TextBlock.FontSizeProperty, 18.0);
        contentFactory.SetValue(TextBlock.FontWeightProperty, FontWeights.Bold);

        gridFactory.AppendChild(pathFactory);
        gridFactory.AppendChild(contentFactory);

        template.VisualTree = gridFactory;
        button.Template = template;

        button.Click += clickHandler;
        ButtonPanel.Children.Add(button);
    }

    /// <summary>清除底部按钮栏中所有已添加的按钮</summary>
    public void ClearButtons()
    {
        ButtonPanel.Children.Clear();
    }

    /// <summary>显示模态对话框</summary>
    public void Show()
    {
        if (ButtonPanel.Children.Count == 1 && ButtonPanel.Children[0] is Button onlyButton)
        {
            onlyButton.HorizontalAlignment = HorizontalAlignment.Center;
            onlyButton.Margin = new Thickness(0);
            Grid.SetColumnSpan(onlyButton, 2);
        }
        Visibility = Visibility.Visible;
    }

    /// <summary>隐藏模态对话框并重置状态，防止污染下一次调用</summary>
    public void Hide()
    {
        Visibility = Visibility.Collapsed;
        ShowIcon = false;
        ShowCloseButton = false;
        Title = string.Empty;
        DialogContent = null!;
        ClearButtons();
    }
}