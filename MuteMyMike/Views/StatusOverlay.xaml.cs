using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using MuteMyMike.Models;
using MuteMyMike.Native;

namespace MuteMyMike.Views;

public partial class StatusOverlay : Window
{
    private static readonly Color MutedBg = Color.FromArgb(0xF2, 0x12, 0x18, 0x28);
    private static readonly Color LiveBg = Color.FromArgb(0xF5, 0x0D, 0x94, 0x88);
    private static readonly Color MutedDot = Color.FromRgb(0x94, 0xA3, 0xB8);
    private static readonly Color LiveDot = Color.FromRgb(0xF0, 0xFD, 0xFA);
    private static readonly Color MutedText = Color.FromRgb(0xE2, 0xE8, 0xF0);
    private static readonly Color LiveText = Color.FromRgb(0xF0, 0xFD, 0xFA);

    private readonly DispatcherTimer _hideTimer;
    private readonly DispatcherTimer _topmostTimer;
    private OverlayCorner _corner = OverlayCorner.BottomRight;
    private bool _isLive;
    private bool _forceVisible;

    public StatusOverlay()
    {
        InitializeComponent();
        SourceInitialized += OnSourceInitialized;
        Loaded += (_, _) =>
        {
            PositionToCorner();
            EnsureTopmost();
        };

        _hideTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1600) };
        _hideTimer.Tick += (_, _) =>
        {
            _hideTimer.Stop();
            if (!_isLive && !_forceVisible)
            {
                AnimateHide();
            }
        };

        // Re-assert z-order while live so Meet/fullscreen can't bury the pill.
        _topmostTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(750) };
        _topmostTimer.Tick += (_, _) =>
        {
            if (_isLive || _forceVisible || Pill.Opacity > 0.05)
            {
                EnsureTopmost();
            }
        };
        _topmostTimer.Start();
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
            StatusText.Text = string.IsNullOrWhiteSpace(hint) ? "Mic off" : hint;
            AnimateColor(PillBackground, MutedBg);
            AnimateColor(DotBrush, MutedDot);
            StatusText.Foreground = new SolidColorBrush(MutedText);
            PulseDot(false);
            ShowBriefly();
        }
        else
        {
            StatusText.Text = "Mic on";
            AnimateColor(PillBackground, LiveBg);
            AnimateColor(DotBrush, LiveDot);
            StatusText.Foreground = new SolidColorBrush(LiveText);
            PulseDot(true);
            ShowPersistent();
        }
    }

    public void ShowHint(string message)
    {
        _isLive = false;
        StatusText.Text = message;
        AnimateColor(PillBackground, MutedBg);
        AnimateColor(DotBrush, Color.FromRgb(0xFB, 0xBF, 0x24));
        StatusText.Foreground = new SolidColorBrush(MutedText);
        PulseDot(false);
        ShowBriefly();
    }

    private void ShowBriefly()
    {
        _forceVisible = false;
        AnimateShow();
        _hideTimer.Stop();
        _hideTimer.Start();
    }

    private void ShowPersistent()
    {
        _forceVisible = true;
        _hideTimer.Stop();
        AnimateShow();
    }

    private void AnimateShow()
    {
        if (!IsVisible)
        {
            Show();
        }

        PositionToCorner();
        EnsureTopmost();

        // Clear any held hide animation so opacity can rise again.
        Pill.BeginAnimation(OpacityProperty, null);
        PillTranslate.BeginAnimation(TranslateTransform.YProperty, null);

        var fade = new DoubleAnimation(Pill.Opacity, 1, TimeSpan.FromMilliseconds(180))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut },
            FillBehavior = FillBehavior.Stop
        };
        fade.Completed += (_, _) => Pill.Opacity = 1;

        var slide = new DoubleAnimation(PillTranslate.Y, 0, TimeSpan.FromMilliseconds(220))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut },
            FillBehavior = FillBehavior.Stop
        };
        slide.Completed += (_, _) => PillTranslate.Y = 0;

        Pill.BeginAnimation(OpacityProperty, fade);
        PillTranslate.BeginAnimation(TranslateTransform.YProperty, slide);
    }

    private void AnimateHide()
    {
        Pill.BeginAnimation(OpacityProperty, null);
        PillTranslate.BeginAnimation(TranslateTransform.YProperty, null);

        var fade = new DoubleAnimation(Pill.Opacity, 0, TimeSpan.FromMilliseconds(220))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn },
            FillBehavior = FillBehavior.Stop
        };
        fade.Completed += (_, _) =>
        {
            if (!_isLive && !_forceVisible)
            {
                Pill.Opacity = 0;
            }
        };

        var slide = new DoubleAnimation(PillTranslate.Y, 8, TimeSpan.FromMilliseconds(220))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn },
            FillBehavior = FillBehavior.Stop
        };
        slide.Completed += (_, _) =>
        {
            if (!_isLive && !_forceVisible)
            {
                PillTranslate.Y = 8;
            }
        };

        Pill.BeginAnimation(OpacityProperty, fade);
        PillTranslate.BeginAnimation(TranslateTransform.YProperty, slide);
    }

    private void PulseDot(bool on)
    {
        StatusDot.BeginAnimation(OpacityProperty, null);
        if (!on)
        {
            StatusDot.Opacity = 1;
            return;
        }

        var pulse = new DoubleAnimation(1, 0.45, TimeSpan.FromMilliseconds(700))
        {
            AutoReverse = true,
            RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
        };
        StatusDot.BeginAnimation(OpacityProperty, pulse);
    }

    private static void AnimateColor(SolidColorBrush brush, Color to)
    {
        var from = brush.Color;
        brush.BeginAnimation(SolidColorBrush.ColorProperty, null);
        brush.Color = from;

        var anim = new ColorAnimation(from, to, TimeSpan.FromMilliseconds(180))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut },
            FillBehavior = FillBehavior.Stop
        };
        anim.Completed += (_, _) => brush.Color = to;
        brush.BeginAnimation(SolidColorBrush.ColorProperty, anim);
    }

    private void PositionToCorner()
    {
        var work = SystemParameters.WorkArea;
        const double margin = 20;
        Left = _corner switch
        {
            OverlayCorner.TopLeft or OverlayCorner.BottomLeft => work.Left + margin,
            _ => work.Right - Width - margin
        };
        Top = _corner switch
        {
            OverlayCorner.TopLeft or OverlayCorner.TopRight => work.Top + margin,
            _ => work.Bottom - Height - margin
        };
    }

    private void EnsureTopmost()
    {
        Topmost = false;
        Topmost = true;

        var helper = new WindowInteropHelper(this);
        if (helper.Handle == IntPtr.Zero)
        {
            helper.EnsureHandle();
        }

        if (helper.Handle != IntPtr.Zero)
        {
            NativeMethods.SetWindowPos(
                helper.Handle,
                NativeMethods.HwndTopmost,
                0,
                0,
                0,
                0,
                NativeMethods.SwpNoMove | NativeMethods.SwpNoSize | NativeMethods.SwpNoActivate | NativeMethods.SwpShowWindow);
        }
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        var helper = new WindowInteropHelper(this);
        var ex = NativeMethods.GetWindowLongPtr(helper.Handle, NativeMethods.GwlExStyle).ToInt32();
        ex |= NativeMethods.WsExToolWindow
              | NativeMethods.WsExTransparent
              | NativeMethods.WsExNoActivate
              | NativeMethods.WsExLayered;
        NativeMethods.SetWindowLongPtr(helper.Handle, NativeMethods.GwlExStyle, new IntPtr(ex));
        EnsureTopmost();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var helper = new WindowInteropHelper(this);
        helper.EnsureHandle();
    }

    protected override void OnClosed(EventArgs e)
    {
        _hideTimer.Stop();
        _topmostTimer.Stop();
        base.OnClosed(e);
    }
}
