using JmxVsro.BSLib.DB;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Items;

/// <summary>The rent info of a new item from a rent row (the shop purchase and the GM item drop).</summary>
public static class RentInfo
{
    /// <summary>
    /// CInstanceRentItemInfo::SetFromRentItem (sub_85FB80) on a new record (after InitData): the
    /// type (Flags) and can-delete; type bit 0 the period; type bit 1 the meter time
    /// (<paramref name="now"/> + PickValue() minutes, to the second) and can-recharge.
    /// </summary>
    public static void SetFromRentItem(InstanceRentItemInfo info, RefRentItem rent, DateTime now)
    {
        info.nRentType = unchecked((int)rent.Flags);
        info.nCanDelete = rent.B04;
        if ((info.nRentType & 1) != 0)
        {
            info.PeriodBeginTime = rent.Ts0C;
            info.PeriodEndTime = rent.Ts1C;
        }
        if ((info.nRentType & 2) != 0)
        {
            DateTime meter = now.AddMinutes(rent.PickValue());
            info.MeterRateTime = DBTimestamp.FromDateTime(new DateTime(meter.Ticks - meter.Ticks % TimeSpan.TicksPerSecond, meter.Kind));
            info.nCanRecharge = rent.B05;
        }
    }
}
