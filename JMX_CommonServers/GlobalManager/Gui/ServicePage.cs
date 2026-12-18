using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using OpenVSRO.GlobalManager.Billing;
using OpenVSRO.GlobalManager.Punishments;
using OpenVSRO.ServerFramework;
using OpenVSRO.ServerGui;
using OpenVSRO.SroUi.Wpf;
using OpenVSRO.SroUi.Wpf.Controls;

namespace OpenVSRO.GlobalManager.Gui;

/// <summary>
/// The "Service" page of the module window: the SMC consoles logged in, the patch upload and
/// delivery, billing, and the punishments.
/// </summary>
internal sealed class ServicePage(GlobalManagerApp app) : IModulePage
{
    private readonly StackPanel _patch = new();
    private readonly StackPanel _billing = new();
    private readonly TableView _consoles = new(
        [("Session", 90), ("Account", 0), ("ID", 90), ("Security", 90)],
        emptyText: "No SMC is logged in");
    private readonly TableView _punishments = new(
        [("JID", 100), ("Type", 70), ("State", 100), ("Begin", 170), ("End", 0)],
        emptyText: "No punishment is loaded");

    private Grid? _view;
    private string? _shownKey;

    public string Title => "Service";
    public string Tip => "SMC consoles, patches, billing and punishments";
    public FrameworkElement View => _view ??= BuildView();

    public void Refresh()
    {
        _ = View;
        GlobalManagerMainProcess? main = app.MainProcess;
        ShowPatch(main?.SM);
        ShowBilling(main);
        ShowTables(main);
    }

    private Grid BuildView()
    {
        Grid view = Ui.Grid("380,*", "*,*");
        view.Children.Add(Placed(Ui.Card("Patches", new ScrollViewer { Content = _patch }, out _), 0, 0, new Thickness(16, 16, 8, 8)));
        view.Children.Add(Placed(Ui.Card("Billing", new ScrollViewer { Content = _billing }, out _), 1, 0, new Thickness(16, 8, 8, 16)));
        view.Children.Add(Placed(Ui.Card("SMC consoles", _consoles, out _), 0, 1, new Thickness(8, 16, 16, 8)));
        view.Children.Add(Placed(Ui.Card("Punishments", _punishments, out _), 1, 1, new Thickness(8, 8, 16, 16)));
        return view;
    }

    private static SroBorder Placed(SroBorder card, int row, int column, Thickness margin)
    {
        card.Margin = margin;
        Grid.SetRow(card, row);
        Grid.SetColumn(card, column);
        return card;
    }

    private void ShowPatch(ServiceManagerProcess? sm)
    {
        string upload = sm is null ? "—"
            : !sm.PatchUploading ? "none"
            : $"{(sm.PatchStep == 0 ? "receiving" : "delivering")} module {sm.PatchModule.ModuleId} · {sm.PatchFilesLeft} of {sm.PatchFileCount} file(s) left";
        _patch.Children.Clear();
        _patch.Children.Add(Ui.Kv(
        [
            ("Upload", Ui.T(upload)),
            ("By", Ui.T(sm?.PatchUser?.UserId ?? "—")),
            ("Targets", Ui.T(sm is null ? "—" : $"{sm.PatchTargets.Count} module(s) · {sm.PatchTargets.Values.Count(t => t.Sent)} sent")),
            ("Preparing", Ui.T(sm is { PreparingPatch: true } ? $"module {sm.PrepareModule} · {sm.PrepareBodies.Count} body(ies) to answer" : "no")),
            ("Patch files", Ui.T($"{ModuleVersion.Files?.Count ?? 0} file(s) · {ModuleVersion.Modules?.Count ?? 0} module version(s)")),
        ], 100));
    }

    private void ShowBilling(GlobalManagerMainProcess? main)
    {
        IBillingManager? billing = main?.Billing;
        _billing.Children.Clear();
        _billing.Children.Add(Ui.Kv(
        [
            ("Manager", Ui.T(billing?.Name ?? "—")),
            ("Ready", Ui.T(billing is null ? "—" : billing.IsReady ? "yes" : "no")),
            ("Settings", Ui.T(BillingSettings.FileName)),
        ], 100));
    }

    private void ShowTables(GlobalManagerMainProcess? main)
    {
        SMUser[] consoles = main is not null ? [.. main.SM.Users.Values] : [];
        Punishment[] punishments = main?.Punishments.GetAll() ?? [];
        string key = string.Join(';', consoles.Select(c => $"{c.SessionId}:{c.UserId}")) + "|"
                     + string.Join(';', punishments.Select(p => $"{p.JID}:{p.Type}:{p.Active}:{p.End.Ticks}"));
        if (key == _shownKey)
            return;
        _shownKey = key;

        _consoles.SetRows([.. consoles.OrderBy(c => c.SessionId).Select(c => new string?[]
        {
            Number(c.SessionId), c.UserId, Number(c.Id), Number(c.Security),
        })]);
        _punishments.SetRows([.. punishments.OrderBy(p => p.JID).Select(p => new string?[]
        {
            Number(p.JID), Number(p.Type), p.Active ? "active" : "waiting", Time(p.Begin), Time(p.End),
        })]);
    }

    private static string Time(DateTime time) =>
        time == DateTime.MinValue ? "—" : time.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);

    private static string Number<T>(T value) where T : IFormattable => value.ToString(null, CultureInfo.InvariantCulture);
}
