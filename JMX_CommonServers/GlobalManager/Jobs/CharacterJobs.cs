using OpenVSRO.BSLib.DB;
using OpenVSRO.BSNet;
using OpenVSRO.ServerFramework;

namespace OpenVSRO.GlobalManager.Jobs;

/// <summary>
/// 0x620B from a shard: "exec _CheckCharName" on the division DB; 0xA20B {1}, or {2, error}
/// back through the relay.
/// </summary>
public sealed class CheckCharacterNameJob : GlobalJob
{
    private byte _first;            // the procedure's first, third and fourth arguments
    private byte _third;
    private byte _fourth;
    private string _name = string.Empty;
    private uint _sessionId;
    private uint _relayId;
    private byte _result;

    /// <summary>The job of the request {BYTE, BYTE, BYTE, name}.</summary>
    public static CheckCharacterNameJob Create(ProcessTask? owner, Msg request, uint relayId)
    {
        CheckCharacterNameJob job = Create<CheckCharacterNameJob>(owner);
        job._first = request.ReadByte();
        job._third = request.ReadByte();
        job._fourth = request.ReadByte();
        job._name = request.ReadString();
        job._sessionId = request.SessionId;
        job._relayId = relayId;
        return job;
    }

    // The session must still be open.
    public override bool Prepare() => IsSessionOpen();

    /// <summary>The result byte of the procedure; 2 when the query fails.</summary>
    public override bool Execute()
    {
        DBQuery query = new(GmDB.Default, 0, 1);
        _result = query.ExecuteFormat($"exec _CheckCharName {_first},'{GmUtil.Sql(_name)}',{_third},{_fourth}") < 0
            ? (byte)2
            : query.Buffer[0];
        return true;
    }

    public override bool OnComplete()
    {
        if (!IsSessionOpen())
            return false;
        Msg reply = new(GlobalOpcodes.CheckCharNameAck);
        if (_result != 0)
            reply.WriteByte(2).WriteByte(_result);
        else
            reply.WriteByte(1);
        Process?.SendRelayReply(_sessionId, _relayId, reply);
        return true;
    }

    private bool IsSessionOpen() => NetEngine.Current?.GetSessionSocketState(_sessionId) != -1;
}

/// <summary>What happened to a character (0x620E / 0x620F / 0x6210).</summary>
public enum CharacterChange : byte
{
    Created = 0,
    Deleted = 1,
    Renamed = 2,
}

/// <summary>
/// A shard created, deleted or renamed a character: "exec _ManageShardCharName" on the account
/// DB; 0xA20E / 0xA20F / 0xA210 {1} or {2} back through the relay.
/// </summary>
public sealed class ManageShardCharacterJob : GlobalJob
{
    private uint _sessionId;
    private uint _relayId;
    private CharacterChange _change;
    private ushort _shardId;
    private uint _jid;
    private string _name = string.Empty;
    private string _newName = string.Empty;    // rename only

    /// <summary>The answer opcode of the change.</summary>
    public static ushort AckOpcode(CharacterChange change) => change switch
    {
        CharacterChange.Created => GlobalOpcodes.CharCreateAck,
        CharacterChange.Deleted => GlobalOpcodes.CharDeleteAck,
        _ => GlobalOpcodes.CharRenameAck,
    };

    /// <summary>
    /// The job of the request {JID, name[, new name]} after the shard ID; null when a name is
    /// empty (the request is then answered with {2}).
    /// </summary>
    public static ManageShardCharacterJob? TryCreate(ProcessTask? owner, Msg request, uint relayId, CharacterChange change, ushort shardId)
    {
        uint jid = request.ReadUInt32();
        string name = request.ReadString();
        if (name.Length == 0)
            return null;
        string newName = string.Empty;
        if (change == CharacterChange.Renamed)
        {
            newName = request.ReadString();
            if (newName.Length == 0)
                return null;
        }

        ManageShardCharacterJob job = Create<ManageShardCharacterJob>(owner);
        job._sessionId = request.SessionId;
        job._relayId = relayId;
        job._change = change;
        job._shardId = shardId;
        job._jid = jid;
        job._name = name;
        job._newName = newName;
        return job;
    }

    public override bool Execute()
    {
        DBQuery query = new(GmDB.Account, 0, 1);
        return query.ExecuteFormat(
            $"exec _ManageShardCharName {(byte)_change}, {(int)_jid}, {_shardId}, '{GmUtil.Sql(_name)}', '{GmUtil.Sql(_newName)}'") >= 0;
    }

    public override bool OnComplete() => Answer(1);

    public override bool OnFail() => Answer(2);

    private bool Answer(byte result)
    {
        Process?.SendRelayReply(_sessionId, _relayId, new Msg(AckOpcode(_change)).WriteByte(result));
        return true;
    }
}
