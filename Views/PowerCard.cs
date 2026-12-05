using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace GameBooster.Views;

/// <summary>
/// Vizor'daki büyük güç kartı: solda yuvarlak güç simgesi (açıkken vurgu renginde), yanında durum ve alt yazı.
/// Tıklanınca Click olayı gelir; görünümü Set() ile güncellenir.
/// </summary>
public sealed class PowerCard : Button
{
    private readonly Border _bd = new() { CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), Padding = new Thickness(16, 0, 18, 0) };
    private readonly Border _circle = new() { Width = 38, Height = 38, CornerRadius = new CornerRadius(19), VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _icon = new() { FontSize = 17, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _title = new() { FontSize = 14, FontWeight = FontWeights.SemiBold };
    private readonly TextBlock _sub = new() { FontSize = 12, Margin = new Thickness(0, 2, 0, 0) };
    private bool _on;

    public PowerCard()
    {
        Cursor = System.Windows.Input.Cursors.Hand;
        HorizontalAlignment = HorizontalAlignment.Left;
        MinWidth = 300;
        Height = 70;
        FocusVisualStyle = null;

        _icon.Text = "";
        _icon.SetResourceReference(TextBlock.FontFamilyProperty, "IconFont");
        _circle.Child = _icon;
        _title.SetResourceReference(TextBlock.ForegroundProperty, "TitleBrush");

        var text = new StackPanel { Margin = new Thickness(14, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(_title);
        text.Children.Add(_sub);
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(_circle);
        row.Children.Add(text);
        _bd.Child = row;

        var factory = new FrameworkElementFactory(typeof(ContentPresenter));
        Template = new ControlTemplate(typeof(Button)) { VisualTree = factory };
        Content = _bd;

        MouseEnter += (_, _) => _bd.SetResourceReference(Border.BorderBrushProperty, "AccentBrush");
        MouseLeave += (_, _) => Paint();
        Set(false, "", "");
    }

    public void Set(bool on, string title, string sub, string icon = "")
    {
        _on = on;
        _title.Text = title;
        _sub.Text = sub;
        _icon.Text = icon;
        Paint();
    }

    private void Paint()
    {
        _bd.SetResourceReference(Border.BackgroundProperty, _on ? "AccentSoftBrush" : "CardBrush");
        _bd.SetResourceReference(Border.BorderBrushProperty, IsMouseOver ? "AccentBrush" : _on ? "AccentBrush" : "CardBorderBrush");
        _circle.SetResourceReference(Border.BackgroundProperty, _on ? "AccentBrush" : "InsetBrush");
        _icon.SetResourceReference(TextBlock.ForegroundProperty, _on ? "AccentTextBrush" : "TextMutedBrush");
        _sub.SetResourceReference(TextBlock.ForegroundProperty, _on ? "AccentBrush" : "TextMutedBrush");
    }
}
