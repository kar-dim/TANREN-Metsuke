using System;
using Avalonia;
using Avalonia.Controls;

namespace TANREN_Metsuke.Views;

public partial class MainWindow : Window
{
    public MainWindow() => InitializeComponent();

    // resize the window to 75% of the working area,
    // must be done here rather than in XAML (else DPI scaling breaks...)
    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        var screen = Screens.Primary;
        if (screen != null)
        {
            var area = screen.WorkingArea;
            var border = (FrameSize ?? ClientSize) - ClientSize; // title bar and window borders
            Width = area.Width * 0.75 / screen.Scaling;
            Height = area.Height * 0.75 / screen.Scaling;
            // center it again, the first time it was done with the default size
            var frame = PixelSize.FromSize(new Size(Width + border.Width, Height + border.Height), screen.Scaling);
            Position = area.CenterRect(new PixelRect(frame)).Position;
        }
    }
}
