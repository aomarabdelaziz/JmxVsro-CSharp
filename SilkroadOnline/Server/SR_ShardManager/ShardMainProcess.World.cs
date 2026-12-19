using System.Globalization;
using System.Text;
using OpenVSRO.ServerCommon.Reference;
using OpenVSRO.ServerCommon.Shard;
using OpenVSRO.ShardManager.Protocol;
using OpenVSRO.ShardManager.Worlds;

namespace OpenVSRO.ShardManager;

// The world parts of the main process (MainProcessWorld1.cpp): the weather, the Seth temple, the
// suspected users and the level 3 uniques.
public sealed partial class ShardMainProcess
{
    /// <summary>The file of the suspected users (CShardManager::vf17).</summary>
    public const string SuspectedUserFile = "SuspectedUserJID.txt";

    private readonly List<Climate> _changedClimates = [];

    /// <summary>A spot of a level 3 unique (the code name, region and position).</summary>
    public readonly record struct UniqueSpawnSpot(string CodeName, ushort RegionID, float X, float Y, float Z);

    /// <summary>The spots of the original in their order (one 0x34BB message each).</summary>
    public static readonly UniqueSpawnSpot[] UniqueSpawnSpots =
    [
        new("MOB_CH_TIGERWOMAN_L3", 24225, 971.0f, 695.1f, 143.0f),
        new("MOB_CH_TIGERWOMAN_L3", 23970, 1435.0f, 1057.5f, 1652.0f),
        new("MOB_CH_TIGERWOMAN_L3", 23712, 914.0f, 1368.6f, 924.0f),
        new("MOB_CH_TIGERWOMAN_L3", 24223, 1582.0f, 935.1f, 56.0f),
        new("MOB_CH_TIGERWOMAN_L3", 24478, 379.0f, 549.9f, 96.0f),
        new("MOB_OA_URUCHI_L3", 24468, 1207.0f, 1036.1f, 1640.0f),
        new("MOB_OA_URUCHI_L3", 24211, 1063.0f, 1120.6f, 1234.0f),
        new("MOB_OA_URUCHI_L3", 24722, 13.0f, 885.7f, 661.0f),
        new("MOB_OA_URUCHI_L3", 23447, 365.0f, 409.4f, 1481.0f),
        new("MOB_OA_URUCHI_L3", 23699, 1059.0f, 220.3f, 1590.0f),
        new("MOB_AM_IVY_L3", 25698, 1832.0f, 180.0f, 115.0f),
        new("MOB_AM_IVY_L3", 25954, 1743.0f, 180.0f, 914.0f),
        new("MOB_AM_IVY_L3", 25954, 1609.0f, 180.0f, 1008.0f),
        new("MOB_AM_IVY_L3", 25700, 185.0f, 180.0f, 1430.0f),
        new("MOB_AM_IVY_L3", 25954, 135.0f, 179.0f, 964.0f),
        new("MOB_EU_KERBEROS_L3", 25414, 1570.0f, -0.0f, 1700.0f),
        new("MOB_EU_KERBEROS_L3", 25671, 1578.0f, 0.5f, 1033.0f),
        new("MOB_EU_KERBEROS_L3", 25415, 1047.0f, 172.3f, 347.0f),
        new("MOB_EU_KERBEROS_L3", 25414, 401.0f, 0.0f, 867.0f),
        new("MOB_EU_KERBEROS_L3", 25670, 46.0f, 1.3f, 648.0f),
        new("MOB_KK_ISYUTARU_L3", 22396, 1738.0f, 864.1f, 1729.0f),
        new("MOB_KK_ISYUTARU_L3", 22654, 1732.0f, 800.0f, 1405.0f),
        new("MOB_KK_ISYUTARU_L3", 22656, 1148.0f, 800.0f, 1605.0f),
        new("MOB_KK_ISYUTARU_L3", 23424, 327.0f, 800.0f, 601.0f),
        new("MOB_KK_ISYUTARU_L3", 23422, 715.0f, 800.0f, 1627.0f),
        new("MOB_TK_BONELORD_L3", 27006, 1654.0f, 491.4f, 960.0f),
        new("MOB_TK_BONELORD_L3", 27007, 216.0f, 599.2f, 59.0f),
        new("MOB_TK_BONELORD_L3", 26240, 1767.0f, 80.6f, 1647.0f),
        new("MOB_TK_BONELORD_L3", 26246, 1839.0f, -39.7f, 956.0f),
        new("MOB_TK_BONELORD_L3", 26500, 1285.0f, -59.9f, 591.0f),
        new("MOB_RM_TAHOMET_L3", 23664, 1131.0f, 4207.0f, 852.0f),
        new("MOB_RM_TAHOMET_L3", 23153, 173.0f, 4149.7f, 1131.0f),
        new("MOB_RM_TAHOMET_L3", 22895, 97.0f, 3631.8f, 861.0f),
        new("MOB_RM_TAHOMET_L3", 23149, 1072.0f, 3189.3f, 1153.0f),
        new("MOB_RM_TAHOMET_L3", 23919, 260.0f, 3845.0f, 990.0f),
        new("MOB_TQ_BLACKSNAKE_L3", 32772, 972.0f, -47.0f, -82.0f),
        new("MOB_TQ_BLACKSNAKE_L3", 32772, 15771.0f, -45.2f, -20.0f),
        new("MOB_TQ_BLACKSNAKE_L3", 32772, -14801.0f, -17.5f, 1489.0f),
        new("MOB_TQ_BLACKSNAKE_L3", 32772, 437.0f, -39.0f, -15339.0f),
        new("MOB_TQ_BLACKSNAKE_L3", 32772, -69.0f, -10.4f, 15281.0f),
    ];

    // -------------------------------------------------------------------------------------------
    // Weather

    /// <summary>CClimateManager_BroadcastWeather_3809 (0x40da30, every 10 s): the changed climates.</summary>
    public void TickClimate() => BroadcastWeather(false);

    /// <summary>CClimateManager_BroadcastWeatherActive_3809 (0x40db50): every climate (a game server reached state 5).</summary>
    public void BroadcastWeatherActive() => BroadcastWeather(true);

    private void BroadcastWeather(bool bForce)
    {
        _changedClimates.Clear();
        int nChanged = Climates.UpdateAll(_changedClimates, bForce, TickNow());
        if (nChanged <= 0)
            return;
        foreach (Msg msg in BuildWeatherMessages(_changedClimates))
            BroadcastToGameServers(msg, 0);
        _changedClimates.Clear();
    }

    /// <summary>
    /// 0x3809 {BYTE count, (DWORD ID, BYTE weather, BYTE amount) × count}: at most 255 climates
    /// a message (CWorldMap::OnShardMsg reads a one-byte count).
    /// </summary>
    public static List<Msg> BuildWeatherMessages(IReadOnlyList<Climate> changed)
    {
        List<Msg> messages = [];
        for (int nFirst = 0; nFirst < changed.Count; nFirst += 255)
        {
            byte byCount = (byte)Math.Min(changed.Count - nFirst, 255);
            Msg msg = new Msg(ShardOpcodes.Weather).WriteByte(byCount);
            for (int i = nFirst; i < nFirst + byCount; ++i)
                changed[i].WriteToMsg(msg);
            messages.Add(msg);
        }
        return messages;
    }

    // -------------------------------------------------------------------------------------------
    // Temple of Seth

    /// <summary>
    /// TempleSeth_OpenGameWorld (0x416ea0, 0x7CE6 1): opens a layer of INS_TEMPLE_SETH (0x3C15 1 to
    /// the game servers) and returns its world and layer ID. False when it cannot.
    /// </summary>
    public bool TempleSethOpenGameWorld(out ushort wWorldID, out ushort wLayerID)
    {
        wWorldID = 1;
        wLayerID = 1;
        RefGameWorld? refWorld = _services.RefData.FindGameWorldByCodeName("INS_TEMPLE_SETH");
        if (refWorld == null)
        {
            Log.Printf(LogFlags.Fatal, "Seth Of Temple data is not exists!! check the gust and service for the data");
            Diagnostics.AssertFail("TempleSeth_OpenGameWorld: no row");
            return false;
        }
        GameWorldCreateParam param = new()
        {
            Dw0 = 0,
            B4 = 7,
            Dw8 = 0,
            B12 = 1,
            B13 = 0,
            Duration = (uint)refWorld.WorldDurationTime,
            EmptyRemainTime = (uint)refWorld.WorldEmptyRemainTime,
            B24 = 0,
        };
        ushort wID = (ushort)refWorld.ID;
        GameWorld? world = _services.GameWorlds.FindWorld(wID);
        if (world == null)
        {
            Log.Printf(LogFlags.Fatal, "Failed to find Seth Of Temple GameWorld!!");
            Diagnostics.AssertFail("TempleSeth_OpenGameWorld: no world");
            return false;
        }
        byte byResult = 1;
        GameWorldLayer? layer = _services.GameWorlds.OpenLayer(ref byResult, wID, param);
        if (layer == null)
        {
            Log.Printf(LogFlags.Fatal, $"Open Seth Of Temple GameWorld Failed!! error [ {byResult} ] ");
            Diagnostics.AssertFail("TempleSeth_OpenGameWorld: open");
            return false;
        }
        Log.Printf(LogFlags.Notify, "Seth Of Temple is now Opened ...");
        _services.GameWorlds.BroadcastOpened((ushort)world.Ref.ID, layer);
        wWorldID = (ushort)world.Ref.ID;
        wLayerID = layer.LayerID;
        return true;
    }

    // -------------------------------------------------------------------------------------------
    // Suspected users

    /// <summary>
    /// SuspectedUser_LoadFromFile (0x415ca0, CShardManager::vf17): the JIDs of SuspectedUserJID.txt
    /// and <see cref="SendSuspectedUserCommand"/> with them.
    /// </summary>
    public void LoadSuspectedUsers(uint dwCommand)
    {
        string text;
        try
        {
            text = File.ReadAllText(SuspectedUserFile);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Printf(LogFlags.Fatal, $"Cannot find {SuspectedUserFile} file!");
            return;
        }
        SendSuspectedUserCommand(ParseSuspectedUsers(text), dwCommand);
    }

    /// <summary>
    /// The fscanf("%d\r\n") loop of SuspectedUser_LoadFromFile: the numbers in order; a token that
    /// does not convert stores the previous value once more and ends the list.
    /// </summary>
    public static List<uint> ParseSuspectedUsers(string text)
    {
        List<uint> jids = [];
        int nJID = 0;
        foreach (string token in text.Split([' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            bool bRead = int.TryParse(token, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int nValue);
            if (bRead)
                nJID = nValue;
            jids.Add((uint)nJID);
            if (!bRead)
                break;
        }
        return jids;
    }

    /// <summary>
    /// SuspectedUser_SendCommand (0x415df0, also 0x4014): command 0 registers, 1 unregisters the
    /// JIDs (0x3CC3 {0, command, count, JIDs} to the game servers), 2 logs the registered ones and
    /// appends them to <paramref name="jids"/>: 1. Any other command is logged as unhandled: 2.
    /// </summary>
    public uint SendSuspectedUserCommand(List<uint> jids, uint dwCommand)
    {
        if (dwCommand < 2)
        {
            uint dwCount = (uint)jids.Count;
            Msg msg = new Msg(ShardOpcodes.SuspectedUser).WriteUInt32(0).WriteUInt32(dwCommand).WriteUInt32(dwCount);
            foreach (uint dwJID in jids)
            {
                msg.WriteUInt32(dwJID);
                if (dwCommand == 0)
                {
                    SuspectedUsers.Add(dwJID);
                    Log.Printf(LogFlags.Fatal, $"Send request to register suspected user list (count:{dwCount})");
                }
                else
                {
                    SuspectedUsers.Remove(dwJID);
                    Log.Printf(LogFlags.Fatal, $"Send request to unregister suspected user list (count:{dwCount})");
                }
            }
            BroadcastToGameServers(msg, 0);
            return 1;
        }
        if (dwCommand != 2)
        {
            Log.Printf(LogFlags.Fatal, $"Unhandled Detail Command ({dwCommand})");
            return 2;
        }
        StringBuilder list = new();
        foreach (uint dwJID in SuspectedUsers)
        {
            list.Append(((int)dwJID).ToString(CultureInfo.InvariantCulture)).Append(", ");
            jids.Add(dwJID);
        }
        Log.Printf(LogFlags.Fatal, $"Registered suspected user list : {list}");
        return 1;
    }

    // -------------------------------------------------------------------------------------------
    // Level 3 uniques

    /// <summary>
    /// UniqueSpawn_BroadcastL3Uniques_34BB (0x414450, 0x34BB and the unique spawn schedule job):
    /// flag 0 spawns the level 3 uniques at their spots (0x34BB to every game server), 1 asks the
    /// GlobalManager (0x2327 {0x34BB, 0}).
    /// </summary>
    public void BroadcastL3Uniques(byte byFlag)
    {
        if (byFlag == 0)
        {
            foreach (UniqueSpawnSpot spot in UniqueSpawnSpots)
            {
                Msg msg = new Msg(ShardOpcodes.UniqueSpawn).WriteString(spot.CodeName).WriteUInt16(spot.RegionID)
                    .WriteSingle(spot.X).WriteSingle(spot.Y).WriteSingle(spot.Z);
                BroadcastToAllGameServers(msg);
            }
        }
        else if (byFlag == 1)
        {
            RelayMsgToBody(new Msg(ShardOpcodes.RelayToGlobal).WriteUInt16(ShardOpcodes.UniqueSpawn).WriteByte(0), GlobalManagerID, 0, 0, 0);
        }
        else
        {
            Diagnostics.AssertFail("UniqueSpawn_BroadcastL3Uniques_34BB: flag");
        }
    }
}
