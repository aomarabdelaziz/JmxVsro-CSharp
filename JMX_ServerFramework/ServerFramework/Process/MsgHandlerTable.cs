namespace OpenVSRO.ServerFramework;

/// <summary>
/// Handlers by opcode. A flat 64K table (the original's) costs 512 KB of references per process;
/// this one has a page of 256 entries per high byte that has handlers, so a lookup is still two
/// array reads and a process with a few dozen handlers needs a few KB.
/// </summary>
internal sealed class MsgHandlerTable
{
    private const int PageSize = 256;
    private readonly MsgHandler?[]?[] _pages = new MsgHandler?[]?[PageSize];

    public MsgHandler? this[ushort wOpcode]
    {
        get => _pages[wOpcode >> 8]?[wOpcode & 0xFF];
        set
        {
            MsgHandler?[] page = _pages[wOpcode >> 8] ??= new MsgHandler?[PageSize];
            page[wOpcode & 0xFF] = value;
        }
    }
}
