using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace OpenVSRO.SroUi.Wpf.Controls;

// Modal dialogs drawn inside the window (dark metal frame, like the game's message boxes) over a
// dimmed page, as in PK2 Studio. One at a time; every method returns when the dialog closes.
public sealed class Dialogs : Grid
{
    private TaskCompletionSource<int>? _open;

    public Dialogs()
    {
        Visibility = Visibility.Collapsed;
        Background = new SolidColorBrush(Color.FromArgb(0xA8, 0, 0, 0));
    }

    public bool IsOpen => _open is not null;

    // Shows a dialog; returns the index of the button pressed, -1 when cancelled (Esc). A label
    // starting with '!' is a danger button.
    public async Task<int> Run(string title, UIElement body, string[] buttons, int defaultButton = 0, int cancelButton = -1,
                               UIElement? focus = null, double width = 480)
    {
        if (_open is not null)
            return -1;
        TaskCompletionSource<int> tcs = new();
        _open = tcs;

        void Close(int index) => tcs.TrySetResult(index == cancelButton ? -1 : index);

        StackPanel buttonRow = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0) };
        Button? defaultButtonControl = null;
        for (int i = 0; i < buttons.Length; i++)
        {
            int index = i;
            string label = buttons[i];
            string kind = "sro";
            if (label.StartsWith('!'))
            {
                kind = "danger";
                label = label[1..];
            }
            else if (i == defaultButton)
            {
                kind = "primary";
            }
            Button b = Ui.Btn(label, kind, () => Close(index));
            b.Margin = new Thickness(8, 0, 0, 0);
            if (i == defaultButton)
                defaultButtonControl = b;
            buttonRow.Children.Add(b);
        }

        Border titleBar = new()
        {
            Padding = new Thickness(0, 5, 0, 5),
            Margin = new Thickness(1, 1, 1, 0),
            BorderBrush = Brushes.Black,
            BorderThickness = new Thickness(0, 0, 0, 1),
            CornerRadius = new CornerRadius(3, 3, 0, 0),
            Background = Palette.Vertical("#4a4a4a", "#262626"),
            Child = new TextBlock { Text = title, HorizontalAlignment = HorizontalAlignment.Center, Foreground = Palette.Brush("#e6e6e6"), FontSize = 13 },
        };
        DockPanel content = new();
        content.Children.Add(titleBar.Docked(Dock.Top));
        content.Children.Add(new Border { Padding = new Thickness(20, 0, 20, 16), Child = buttonRow }.Docked(Dock.Bottom));
        content.Children.Add(new Border { Padding = new Thickness(20, 16, 20, 0), Child = body });
        SroBorder frame = SroBorder.Dialog(content);
        frame.Width = width;
        frame.MaxHeight = 680;
        frame.HorizontalAlignment = HorizontalAlignment.Center;
        frame.VerticalAlignment = VerticalAlignment.Center;
        frame.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                Close(-1);
                e.Handled = true;
            }
            else if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.None && e.OriginalSource is not Button)
            {
                Close(defaultButton);
                e.Handled = true;
            }
        };

        Children.Clear();
        Children.Add(frame);
        Visibility = Visibility.Visible;
        _ = Dispatcher.BeginInvoke(() =>
        {
            if (focus is not null)
            {
                focus.Focus();
                if (focus is TextBox tb)
                    tb.SelectAll();
            }
            else
            {
                defaultButtonControl?.Focus();
            }
        }, DispatcherPriority.Loaded);

        try
        {
            return await tcs.Task;
        }
        finally
        {
            Children.Clear();
            Visibility = Visibility.Collapsed;
            _open = null;
        }
    }

    private static TextBlock Message(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap, LineHeight = 20 };

    public async Task<bool> Confirm(string title, string message, string ok = "OK", bool danger = false) =>
        await Run(title, Message(message), [danger ? "!" + ok : ok, "Cancel"], defaultButton: danger ? 1 : 0, cancelButton: 1) == 0;

    public async Task Info(string title, string message) => await Run(title, Message(message), ["OK"]);
}

// Short notes in the bottom right corner that disappear after a few seconds.
public sealed class Toasts : StackPanel
{
    public Toasts()
    {
        HorizontalAlignment = HorizontalAlignment.Right;
        VerticalAlignment = VerticalAlignment.Bottom;
        Margin = new Thickness(20, 20, 20, 44);
        IsHitTestVisible = false;
    }

    public void Show(string text, bool error = false)
    {
        Border toast = new()
        {
            Padding = new Thickness(16, 10, 16, 10),
            CornerRadius = new CornerRadius(2),
            BorderThickness = new Thickness(1),
            BorderBrush = Palette.Brush(error ? "#8a3a3a" : "#5f8a4a"),
            Background = error ? Palette.Vertical("#2a1212", "#150808") : Palette.Vertical("#1a2616", "#0e150c"),
            Margin = new Thickness(0, 8, 0, 0),
            MaxWidth = 460,
            HorizontalAlignment = HorizontalAlignment.Right,
            Child = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Foreground = Palette.Brush(error ? "#f2b8b8" : "#d4f2c8") },
        };
        Children.Add(toast);
        while (Children.Count > 4)
            Children.RemoveAt(0);
        Ui.RunOnce(TimeSpan.FromSeconds(error ? 7 : 4), () => Children.Remove(toast));
    }
}
