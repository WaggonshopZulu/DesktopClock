using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using DesktopClock.Properties;

namespace DesktopClock;

/// <summary>
/// A simple countdown timer shown as a second line under the clock.
/// Right-click > Timer... to start it. At zero the whole clock flashes until it's clicked and dismissed.
/// </summary>
public partial class MainWindow
{
    /// <summary>
    /// How big the timer line is compared with the clock line.
    /// </summary>
    private const double TimerLineScale = 0.6;

    private DateTimeOffset? _timerEnd;
    private DispatcherTimer _flashTimer;
    private bool _dismissDialogOpen;
    private ICommand _startTimerCommand;
    private ICommand _cancelTimerCommand;

    /// <summary>
    /// The remaining time, such as 00:44:59.
    /// </summary>
    public string TimerText { get; set; } = string.Empty;

    /// <summary>
    /// True while a timer is counting down or waiting to be dismissed.
    /// </summary>
    public bool IsTimerActive { get; set; }

    /// <summary>
    /// True once the timer has reached zero and the clock is flashing.
    /// </summary>
    public bool IsTimerFinished { get; set; }

    /// <summary>
    /// The height of the whole clock, taller while the timer line shows so the clock line keeps its size.
    /// </summary>
    public double DisplayHeight { get; set; } = Settings.Default.Height;

    public ICommand StartTimerCommand => _startTimerCommand ??= new RelayCommand(OpenTimerDialog);

    public ICommand CancelTimerCommand => _cancelTimerCommand ??= new RelayCommand(ClearTimer);

    private void UpdateDisplayHeight()
    {
        DisplayHeight = Settings.Default.Height * (IsTimerActive ? 1 + TimerLineScale : 1);
    }

    /// <summary>
    /// Asks for hours and minutes, then starts the timer.
    /// </summary>
    public void OpenTimerDialog()
    {
        var hoursBox = new TextBox { Text = "0", Width = 60, Margin = new Thickness(0, 0, 8, 0), VerticalContentAlignment = VerticalAlignment.Center };
        var minutesBox = new TextBox { Text = "45", Width = 60, Margin = new Thickness(0, 0, 8, 0), VerticalContentAlignment = VerticalAlignment.Center };
        var error = new TextBlock { Foreground = System.Windows.Media.Brushes.IndianRed, Margin = new Thickness(0, 8, 0, 0), Visibility = Visibility.Collapsed, Text = "Enter a time longer than zero." };

        var fields = new StackPanel { Orientation = Orientation.Horizontal };
        fields.Children.Add(new TextBlock { Text = "Hours", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) });
        fields.Children.Add(hoursBox);
        fields.Children.Add(new TextBlock { Text = "Minutes", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 6, 0) });
        fields.Children.Add(minutesBox);

        var startButton = new Button { Content = "Start", IsDefault = true, MinWidth = 80, Margin = new Thickness(0, 0, 8, 0) };
        var cancelButton = new Button { Content = "Cancel", IsCancel = true, MinWidth = 80 };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
        buttons.Children.Add(startButton);
        buttons.Children.Add(cancelButton);

        var root = new StackPanel { Margin = new Thickness(16) };
        root.Children.Add(fields);
        root.Children.Add(error);
        root.Children.Add(buttons);

        var dialog = CreateDialog("Timer", root);

        startButton.Click += (_, _) =>
        {
            var duration = ParseDuration(hoursBox.Text, minutesBox.Text);
            if (duration <= TimeSpan.Zero)
            {
                error.Visibility = Visibility.Visible;
                return;
            }

            dialog.DialogResult = true;
            StartTimer(duration);
        };

        dialog.Loaded += (_, _) =>
        {
            minutesBox.Focus();
            minutesBox.SelectAll();
        };

        dialog.ShowDialog();
    }

    /// <summary>
    /// Reads whole hours and minutes, treating blank boxes as zero. Returns zero if either box isn't a number.
    /// </summary>
    private static TimeSpan ParseDuration(string hoursText, string minutesText)
    {
        static bool TryRead(string text, out int value)
        {
            value = 0;
            return string.IsNullOrWhiteSpace(text) || int.TryParse(text.Trim(), NumberStyles.Integer, CultureInfo.CurrentCulture, out value);
        }

        if (!TryRead(hoursText, out var hours) || !TryRead(minutesText, out var minutes) || hours < 0 || minutes < 0)
            return TimeSpan.Zero;

        // Keep it under 100 hours so the display stays HH:MM:SS.
        var total = TimeSpan.FromHours(hours) + TimeSpan.FromMinutes(minutes);
        return total > TimeSpan.FromHours(99) ? TimeSpan.FromHours(99) : total;
    }

    /// <summary>
    /// Starts (or restarts) the timer for the given length of time.
    /// </summary>
    public void StartTimer(TimeSpan duration)
    {
        StopFlashing();
        _timerEnd = DateTimeOffset.Now.TruncateToSecond() + duration;
        IsTimerFinished = false;
        IsTimerActive = true;
        TimerText = FormatRemaining(duration);
        UpdateDisplayHeight();
    }

    /// <summary>
    /// Removes the timer and stops any flashing.
    /// </summary>
    public void ClearTimer()
    {
        StopFlashing();
        _timerEnd = null;
        IsTimerFinished = false;
        IsTimerActive = false;
        TimerText = string.Empty;
        UpdateDisplayHeight();
    }

    /// <summary>
    /// Runs on each clock tick, from the timer's thread.
    /// </summary>
    private void UpdateTimer(DateTimeOffset second)
    {
        if (_timerEnd == null)
            return;

        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (_timerEnd is not { } end || IsTimerFinished)
                return;

            var remaining = end - second;
            if (remaining <= TimeSpan.Zero)
            {
                TimerText = FormatRemaining(TimeSpan.Zero);
                FinishTimer();
            }
            else
            {
                TimerText = FormatRemaining(remaining);
            }
        }));
    }

    private static string FormatRemaining(TimeSpan remaining)
    {
        return string.Format(CultureInfo.InvariantCulture, "{0:00}:{1:00}:{2:00}", (int)remaining.TotalHours, remaining.Minutes, remaining.Seconds);
    }

    /// <summary>
    /// Starts flashing the whole clock until it's clicked and dismissed.
    /// </summary>
    private void FinishTimer()
    {
        IsTimerFinished = true;

        // Bring a minimized clock back so the flash can be seen, without stealing focus from what's being typed.
        if (WindowState == WindowState.Minimized)
            WindowState = WindowState.Normal;

        _flashTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        _flashTimer.Tick += (_, _) => ClockRoot.Opacity = ClockRoot.Opacity > 0.5 ? 0.2 : 1;
        _flashTimer.Start();
        ClockRoot.Opacity = 0.2;
    }

    private void StopFlashing()
    {
        _flashTimer?.Stop();
        _flashTimer = null;
        ClockRoot.Opacity = 1;
    }

    /// <summary>
    /// Asks to acknowledge the finished timer. Only the Dismiss button clears it; closing the box leaves it flashing.
    /// </summary>
    private void ShowDismissDialog()
    {
        if (_dismissDialogOpen)
            return;

        _dismissDialogOpen = true;

        var message = new TextBlock { Text = "Time's up.", FontSize = 18, Margin = new Thickness(0, 0, 0, 16) };
        var dismissButton = new Button { Content = "Dismiss", IsDefault = true, MinWidth = 100, HorizontalAlignment = HorizontalAlignment.Right };

        var root = new StackPanel { Margin = new Thickness(16) };
        root.Children.Add(message);
        root.Children.Add(dismissButton);

        var dialog = CreateDialog("Timer", root);
        dismissButton.Click += (_, _) => dialog.DialogResult = true;
        dialog.Loaded += (_, _) => dismissButton.Focus();

        try
        {
            if (dialog.ShowDialog() == true)
                ClearTimer();
        }
        finally
        {
            _dismissDialogOpen = false;
        }
    }

    /// <summary>
    /// Makes a small window in the app's theme that stays above the clock.
    /// </summary>
    private Window CreateDialog(string title, UIElement content)
    {
        var dialog = new Window
        {
            Title = title,
            Content = content,
            SizeToContent = SizeToContent.WidthAndHeight,
            ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
            ShowInTaskbar = false,
            Topmost = true,
            FontFamily = new System.Windows.Media.FontFamily("Segoe UI Variable Text, Segoe UI"),
            FontSize = 14,
            UseLayoutRounding = true,
        };

        dialog.SetResourceReference(BackgroundProperty, "WindowBackgroundBrush");
        dialog.SetResourceReference(ForegroundProperty, "TextPrimaryBrush");

        // The clock may be hidden or minimized, which would hide an owned window too.
        if (IsVisible && WindowState != WindowState.Minimized)
            dialog.Owner = this;

        return dialog;
    }
}
