using JmxVsro.BSLib.DB;
using JmxVsro.GameServer.Login;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Records;

namespace JmxVsro.GameServer.Objects.Cos;

/// <summary>
/// The pick-up pet of the item mall (CGObjCOS_SilkPet, GObjCOS_Pet.cpp; TypeID 1-2-3-4): a pet with
/// an inventory of 28 slots (the owner moves items to and from it, operations 0x1A / 0x1B) and a
/// rent end; it picks up for its owner (PetObject.PickUp.cs).
/// </summary>
public sealed class SilkPetObject(InstanceCOS record) : PetObject(record)
{
    /// <summary>The usable slots of the pet's inventory (CGObjCOS_SilkPet::CreateInventory).</summary>
    public const int InventorySlots = 28;
    /// <summary>The log operation of a pet whose rent ended (CGObjCOS_SilkPet::OnTick30s).</summary>
    public const byte LogOpRentEnded = 0xD5;

    private float _tick30sElapsed;

    /// <summary>
    /// CGObjCOS_SilkPet::CreateInventory (slot 349): 28 usable slots of the reference's inventory
    /// size (the storage type 2), with the items of the data; failed: "Create Pet Inventory
    /// Failed!! COSID[%d]" and false.
    /// </summary>
    protected override bool CreateInventory(Game game, CosData data)
    {
        int nCapacity = RefChar?.InventorySize ?? 0;
        if (!Inventory.Load(InventorySlots, nCapacity, data.Items, data.InventorySlots, data.BindingOptions, data.RentItemInfos,
                            game.Services.RefData, new Items.StorageOwner(Record.GetName(), ID64, false, TypeID)))
        {
            Diagnostics.Log(LogFlags.Fatal, $"Create Pet Inventory Failed!! COSID[{unchecked((int)ID64)}]");
            return false;
        }
        return true;
    }

    /// <summary>The 30 s schedule of a silk pet (CGObjChar::Init registers OnSchedule30s for it).</summary>
    protected override void UpdatePet(Game game, float fElapsed)
    {
        _tick30sElapsed += fElapsed;
        if (_tick30sElapsed < 30f)
            return;
        _tick30sElapsed -= 30f;
        OnTick30s(game);
    }

    /// <summary>
    /// CGObjCOS_SilkPet::OnTick30s (slot 365): once the record's RentEndTime is not after now (local
    /// time), the owner logs 0xD5 and the pet despawns.
    /// </summary>
    public void OnTick30s(Game game)
    {
        DBTimestamp end = Record.RentEndTime;
        DateTime now = game.LocalNow();
        DateTime timeEnd;
        try
        {
            timeEnd = new DateTime(end.Year, end.Month, end.Day, end.Hour, end.Minute, end.Second);
        }
        catch (ArgumentOutOfRangeException)
        {
            timeEnd = DateTime.MinValue;
        }
        if ((long)(timeEnd - now).TotalSeconds > 0)
            return;
        game.Services.Log.LogChar(null, Owner, LogOpRentEnded, 0, 0);
        Despawn(game);
    }
}
