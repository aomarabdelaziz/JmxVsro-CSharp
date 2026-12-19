using JmxVsro.ServerFramework;
using JmxVsro.SMC.Core;
using JmxVsro.SMC.UI;

namespace JmxVsro.SMC.Plugins;

// UserStatistics (SMPlugins\UserStatistics.dll): the user count of the division and of each of
// its shards over time, read once a second from the architecture (which the console fills from
// the division manager's 0xB204). The numbers are only shown with "Detail_Statistics". It sends
// and handles no message.
public sealed class UserStatistics : PluginPage
{
    public const uint GraphDivision = 0x300;

    private readonly MonitorGraphView _view;

    public override string Name => "UserStatistics";

    public UserStatistics(SmcContext context) : base(context)
    {
        _view = new MonitorGraphView
        {
            Dock = DockStyle.Fill,
            ShowNumbers = Arch.HasPermission("Detail_Statistics"),
        };
        Controls.Add(_view);
        // The division graph reads the first division of the list (as the original).
        CertDivision? division = Arch.Divisions.FirstOrDefault();
        if (division != null)
            _view.AddGraph(GraphDivision, division.Name, () => Arch.GetDivisionStatus(division.Id)?.UserCount ?? 0);
        foreach (CertShard shard in Arch.Shards)
        {
            ushort wShardId = shard.Id;
            _view.AddGraph(GraphDivision + wShardId, shard.Name, () => Arch.GetShardStatus(wShardId)?.UserCount ?? 0);
        }
        _view.Start();
    }

    public override bool OnMsg(JmxVsro.BSNet.Msg? msg, MassiveMsg? massive) => false;
}
