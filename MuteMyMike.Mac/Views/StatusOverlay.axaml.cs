using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Threading;
using MuteMyMike.Mac.Models;

namespace MuteMyMike.Mac.Views;

public partial class StatusOverlay : Window
{
    private static readonly Color MutedBg = Color.FromArgb(0xF2, 0x12, 0x18, 0x28);
    private static readonly Color LiveBg = Color.FromArgb(0xF5, 0x0D, 0x94, 0x88);
    private static readonly Color MutedDot = Color.FromRgb(0x94, 0xA3, 0xB8);
    private static readonly Color LiveDot = Color.FromRgb(0xF0, 0xFD, 0xFA);
    private static readonly Color MutedText = Color.FromRgb(0xE2, 0xE8, 0xF0);
    private static readonly Color LiveText = Color.FromRgb(0xF0, 0xFD, 0xFA);

    private readonly DispatcherTimer _hideTimer;
    private readonly Border _pill;
    private readonly SolidColorBrush _pillBackground;
    private readonly SolidColorBrush _dotBrush;
    private readonly TextBlock _statusText;

    private OverlayCorner _corner = OverlayCorner.BottomRight;
    private bool _isLive;
    private bool _forceVisible;

    public StatusOverlay()
    {
        AvaloniaXamlLoader.Load(this);
        _pill = this.FindControl<Border>("Pill")!;
        _pillBackground = new SolidColorBrush(MutedBg);
        _pill.Background = _pillBackground;
        _dotBrush = new SolidColorBrush(MutedDot);
        this.FindControl<Ellipse>("StatusDot")!.Fill = _dotBrush;
        _statusText = this.FindControl<TextBlock>("StatusText")!;

        _hideTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1600) };
        _hideTimer.Tick += (_, _) =>
        {
            _hideTimer.Stop();
            if (!_isLive && !_forceVisible)
            {
                _pill.Opacity = 0;
            }
        };

        Opened += (_, _) => PositionToCorner();
        Closed += (_, _) =>
        {
            _hideTimer.Stop();
        };
    }

    public void SetCorner(OverlayCorner corner)
    {
        _corner = corner;
        PositionToCorner();
    }

    public void SetMutedState(bool muted, string? hint = null)
    {
        _isLive = !muted;

        if (muted)
        {
            _statusText.Text = string.IsNullOrWhiteSpace(hint) ? "Mic off" : hint;
            _pillBackground.Color = MutedBg;
            _dotBrush.Color = MutedDot;
            _statusText.Foreground = new SolidColorBrush(MutedText);
            ShowBriefly();
        }
        else
        {
            _statusText.Text = "Mic on";
            _pillBackground.Color = LiveBg;
            _dotBrush.Color = LiveDot;
            _statusText.Foreground = new SolidColorBrush(LiveText);
            ShowPersistent();
        }
    }

    public void ShowHint(string message)
    {
        _isLive = false;
        _statusText.Text = message;
        _pillBackground.Color = MutedBg;
        _dotBrush.Color = Color.FromRgb(0xFB, 0xBF, 0x24);
        _statusText.Foreground = new SolidColorBrush(MutedText);
        ShowBriefly();
    }

    private void ShowBriefly()
    {
        _forceVisible = false;
        EnsureVisible();
        _pill.Opacity = 1;
        _hideTimer.Stop();
        _hideTimer.Start();
    }

    private void ShowPersistent()
    {
        _forceVisible = true;
        _hideTimer.Stop();
        EnsureVisible();
        _pill.Opacity = 1;
    }

    private void EnsureVisible()
    {
        if (!IsVisible)
        {
            Show();
        }

        Topmost = false;
        Topmost = true;
        PositionToCorner();
    }

    private void PositionToCorner()
    {
        var screen = Screens?.Primary?.WorkingArea ?? new PixelRect(0, 0, 1280, 800);
        // WorkingArea and Window.Position are physical pixels; Width/Height are
        // device-independent, so scale them on Retina displays.
        var scaling = Screens?.Primary?.Scaling ?? 1.0;
        var width = (int)Math.Round(Width * scaling);
        var height = (int)Math.Round(Height * scaling);
        const int margin = 20;
        var x = _corner is OverlayCorner.TopLeft or OverlayCorner.BottomLeft
            ? screen.X + margin
            : screen.X + screen.Width - width - margin;
        var y = _corner is OverlayCorner.TopLeft or OverlayCorner.TopRight
            ? screen.Y + margin
            : screen.Y + screen.Height - height - margin;
        Position = new PixelPoint(x, y);
    }
}
