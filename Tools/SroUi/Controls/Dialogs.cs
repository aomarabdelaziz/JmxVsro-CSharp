using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using OpenVSRO.SroUi.Controls;

namespace OpenVSRO.SroUi.Controls;

// Modal dialogs drawn inside the window (dark metal frame, like the game's message boxes) over a
// dimmed page, as in PK2 Studio. One at a time; every method returns when the dialog closes.
public sealed class Dialogs : Panel
{
    private TaskCompletionSource<int>? _open;

    public Dialogs()
    {
        IsVisible = false;
        Background = new SolidColorBrush(Color.FromArgb(0xA8, 0, 0, 0));
    }

    public bool IsOpen => _open is not null;

    // Shows a dialog; returns the index of the button pressed, -1 when cancelled (Esc). A label
    // starting with '!' is a danger button.
    public async Task<int> Run(string title, Control body, string[] buttons, int defaultButton = 0, int cancelButton = -1,
                               Control? focus = null, double width = 480)
    {
        if (_open is not null)
            return -1;
        TaskCompletionSource<int> tcs = new();
        _open = tcs;

        void Close(int index) => tcs.TrySetResult(index == cancelButton ? -1 : index);

        StackPanel buttonRow = new()
        {
            Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 18, 0, 0),
        };
        for (int i = 0; i < buttons.Length; i++)
        {
            int index = i;
            string label = buttons[i];
            string cls = "sro";
            if (label.StartsWith('!'))
            {
                cls = "danger";
                label = label[1..];
            }
            else if (i == defaultButton)
            {
                cls = "primary";
            }
            buttonRow.Children.Add(Ui.Btn(label, cls, () => Close(index)));
        }

        Border titleBar = new Border { Child = new TextBlock { Text = title, HorizontalAlignment = HorizontalAlignment.Center } }
            .Cls("dialogtitle");
        SroBorder frame = new SroBorder
        {
            Width = width,
            MaxHeight = 680,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Child = new DockPanel
            {
                Children =
                {
                    Docked(titleBar, Dock.Top),
                    Docked(new Border { Padding = new Thickness(20, 0, 20, 16), Child = buttonRow }, Dock.Bottom),
                    new Border { Padding = new Thickness(20, 16, 20, 0), Child = body },
                },
            },
        }.Cls("dialog");

        frame.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                Close(-1);
                e.Handled = true;
            }
            else if (e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.None && e.Source is not Button)
            {
                Close(defaultButton);
                e.Handled = true;
            }
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);

        Children.Clear();
        Children.Add(frame);
        IsVisible = true;
        Dispatcher.UIThread.Post(() =>
        {
            if (focus is not null)
            {
                focus.Focus();
                if (focus is TextBox tb)
                    tb.SelectAll();
            }
            else
            {
                (buttonRow.Children[Math.Clamp(defaultButton, 0, buttonRow.Children.Count - 1)] as Button)?.Focus();
            }
        }, DispatcherPriority.Loaded);

        try
        {
            return await tcs.Task;
        }
        finally
        {
            Children.Clear();
            IsVisible = false;
            _open = null;
        }
    }

    private static Control Docked(Control c, Dock dock)
    {
        DockPanel.SetDock(c, dock);
        return c;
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
        Border toast = new Border { Child = new TextBlock { Text = text } }.Cls("toast");
        if (error)
            toast.Classes.Add("error");
        Children.Add(toast);
        while (Children.Count > 4)
            Children.RemoveAt(0);
        DispatcherTimer.RunOnce(() => Children.Remove(toast), TimeSpan.FromSeconds(error ? 7 : 4));
    }
}
