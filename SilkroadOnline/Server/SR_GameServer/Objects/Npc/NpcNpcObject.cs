using JmxVsro.GameServer.Items.Mall;
using JmxVsro.GameServer.Util;
using JmxVsro.GameServer.World;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Objects.Npc;

/// <summary>
/// A town NPC (CGObjNPCNPC, GObjNPCNPC.cpp; TypeID 1-2-2): an NPC that stands, never regenerates
/// (its update is CGObj's only) and has no vital changes. It has its shop group (InitShop), the
/// interactions of its reference and of the code name rules, and the interactions of the player
/// that selected it last (m_setInteractionPerGObj, NpcNpcObject.Talk.cs).
/// </summary>
/// <remarks>
/// Not ported yet: the item quotations of the special merchants (LoadQuotations, the trade jobs
/// of Phase 6: interaction 0x0C is added, its quotations are not loaded), the talk menus of the
/// quest scripts (SetTalkMenuTitle / RegisterTalkMenuItem, Phase 8) and the NPC's storages of
/// OnStorageLoaded's COS target.
/// </remarks>
public sealed partial class NpcNpcObject(InstanceCOS record) : NpcObject(record)
{
    /// <summary>The TypeID key of the special trade goods (InitShop: 0x46C, the goods 3-3-8 of the trade jobs).</summary>
    public const ushort SpecialTradeGoodsKey = 0x46C;

    /// <summary>CGObj::GetRefObjID: the reference character of the record.</summary>
    public uint RefObjID => unchecked((uint)Record.RefCharID);

    /// <summary>m_pShop: the shop group of the NPC (null for an NPC without a shop).</summary>
    public ShopGroup? Shop { get; private set; }

    /// <summary>
    /// CGObjNPCNPC::Initialize without the game (the tests of the spawn): the NPC's, the parameters,
    /// the post initialisation; no shop and no interactions.
    /// </summary>
    public override bool Initialize(GameMap map, uint dwGameID, ushort wWorldID, ushort wLayerID)
    {
        if (!base.Initialize(map, dwGameID, wWorldID, wLayerID))
            return false;
        InitParams();
        PostInitialize();
        return true;
    }

    /// <summary>
    /// CGObjNPCNPC::Initialize (slot 212, 0x4C6350): the NPC's, the shop (InitShop), the parameters,
    /// the post initialisation; then the interactions: the teleport flags of the reference (when it
    /// has a teleport), the code name rules (the agents are hidden, body mode 4, on a teenage shard),
    /// the battle arena / open market / flag world / instance exit / siege dungeon NPCs, and by the
    /// shard: on a teenage shard the gacha NPCs are hidden and a link to "GATE_TD" removes
    /// interaction 8; otherwise the gacha map's NPC in service gets 0x11 and the gacha operator 0x12.
    /// </summary>
    /// <remarks>
    /// The teenage shard logs the code name of every NPC (LogPrintf 0x1000000, as in the original).
    /// The hidden body mode is set on the state byte before the NPC enters the world (the original's
    /// SetBodyMode sends its state notice to no region at that time either).
    /// </remarks>
    public bool Initialize(Game game, GameMap map, uint dwGameID, ushort wWorldID, ushort wLayerID)
    {
        if (!base.Initialize(map, dwGameID, wWorldID, wLayerID) || !InitShop(game))
            return false;
        InitParams();
        PostInitialize();

        RefObjCommon? refObj = Record.RefObj;
        if (refObj?.Teleport != null)
        {
            foreach (byte byKind in refObj.TeleportFlags)
            {
                if (!HasInteraction(byKind))
                    AddInteraction(byKind);
            }
        }

        GameServices services = game.Services;
        byte byTeenage = services.HasMain ? services.Main.ShardInfo.Teenage : (byte)0;
        string code = refObj?.CodeName128 ?? string.Empty;

        NpcInteractionRules.ApplyFirst(this, code);
        if (NpcInteractionRules.IsAgent(code) && byTeenage == 1)
            _state[CharStateByte.BodyMode] = 4;
        NpcInteractionRules.ApplySecond(this, code);
        NpcInteractionRules.ApplyNamed(this, code);

        if (byTeenage != 0)
        {
            Diagnostics.Log(LogFlags.Warning, code);
            if (string.Equals(code, "NPC_CH_GACHA_MACHINE", StringComparison.OrdinalIgnoreCase)
                || string.Equals(code, "NPC_CH_GACHA_OPERATOR", StringComparison.OrdinalIgnoreCase))
                _state[CharStateByte.BodyMode] = 4;
            if (refObj?.Teleport is { } teleport)
            {
                foreach (RefTeleLink link in teleport.Links)
                {
                    if (link.TargetTeleport is { } target && string.Equals(target.CodeName128, "GATE_TD", StringComparison.OrdinalIgnoreCase))
                    {
                        RemoveInteraction(8);
                        break;
                    }
                }
            }
        }
        else
        {
            if (services.RefData.FindGachaNpcMap(RefObjID) is { Service: not 0 })
                AddAvailableInteraction(NpcInteraction.Gacha);
            if (code.Contains("NPC_CH_GACHA_OPERATOR", StringComparison.Ordinal))
                AddAvailableInteraction(NpcInteraction.GachaOperator);
        }
        return true;
    }

    /// <summary>
    /// CGObjNPCNPC::InitShop (0x4C8180): the shop group row of the NPC (FindShopGroupByNPC) becomes
    /// a group of the shop factory (AddGroup) whose NPC is this one, with interaction 1; goods of
    /// the special trade key add interaction 0x0C. True without a shop row; false (asserted) when
    /// the group cannot be made.
    /// </summary>
    /// <remarks>Not ported yet: LoadQuotations (sub_4C8220) of the special merchants (the trade jobs, Phase 6).</remarks>
    private bool InitShop(Game game)
    {
        ShopFactory factory = game.ShopFactory;
        RefShopGroup? refGroup = factory.FindShopGroupRefByNPC(RefObjID);
        if (refGroup == null)
            return true;
        if (Shop != null)
            Diagnostics.AssertFail("CGObjNPCNPC::InitShop: shop set");
        Shop = factory.AddGroup(refGroup);
        if (Shop == null)
        {
            Diagnostics.AssertFail("CGObjNPCNPC::InitShop: no group");
            return false;
        }
        Shop.Npc = this;
        AddAvailableInteraction(NpcInteraction.Trade);
        if (Shop.HasGoodsOfKey(SpecialTradeGoodsKey))
        {
            AddAvailableInteraction(NpcInteraction.SpecialTrade);
            NoteQuotations();
        }
        return true;
    }

    private static int s_quotationsNoted;

    private static void NoteQuotations()
    {
        if (Interlocked.Exchange(ref s_quotationsNoted, 1) == 0)
            Diagnostics.Log(LogFlags.Notify, "Not ported yet: CGObjNPCNPC::LoadQuotations (the special trade quotations, Phase 6)");
    }

    /// <summary>CGObjNPCNPC::IsShopItem (0x4C8150): the NPC's shop group sells the item's reference object.</summary>
    public bool IsShopItem(Items.InventoryItem? item) => item != null && Shop != null && Shop.HasRefItem(unchecked((uint)item.Record.RefItemID));

    /// <summary>CGObjNPCNPC::CanTradeItem: a trading NPC (interaction 1); a specialty only at an NPC with interaction 0x0C.</summary>
    public bool CanTradeItem(Items.InventoryItem item)
    {
        if (!HasInteraction(NpcInteraction.Trade))
            return false;
        return !item.IsSpecialty || HasInteraction(NpcInteraction.SpecialTrade);
    }

    /// <summary>CGObjNPCNPC::vf211 (0x4C7910): only CGObj's update (no movers, schedules or vitals).</summary>
    public override void Update(float fElapsed, Game? game = null) => UpdateDecay(game, fElapsed);

    /// <summary>CGObjNPCNPC::vf310 (0x4C79F0): one BYTE 0.</summary>
    protected override void WriteVitalInfo(byte byMode, Msg msg) => msg.WriteByte(0);

    /// <summary>CGObjNPCNPC slot 313 (0x4C5D50): nothing is sent.</summary>
    public override byte SendVitalChange() => 0;
}
