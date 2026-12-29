namespace JmxVsro.GameServer.Objects;

/// <summary>
/// PC_ADD_ITEM_MAGIC_OPT (GObjPC.cpp:510): a magic option of CGObjPC::AddItem_EXT: the code name of the
/// option group, the value (also the MLevel of the level looked up) and whether the value is used
/// (dwUseValue 1; else the descriptor of the level draws one).
/// </summary>
/// <param name="Name">strName: the code name of the magic option group.</param>
/// <param name="Value">dwValue.</param>
/// <param name="UseValue">dwUseValue 1: the value is used.</param>
public readonly record struct AddItemMagicOpt(string Name, uint Value, bool UseValue);
