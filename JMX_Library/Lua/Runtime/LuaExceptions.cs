namespace JmxVsro.Lua;

/// <summary>A chunk that cannot be loaded (Lua 5.1 <c>LUA_ERRSYNTAX</c> / <c>LUA_ERRFILE</c>).</summary>
public sealed class LuaLoadException(string message) : Exception(message);

/// <summary>
/// A script error (Lua 5.1 <c>LUA_ERRRUN</c>): raised by the interpreter or a host function
/// (<see cref="LuaArgs.Error"/>) and caught by the protected call that ran the script.
/// </summary>
public sealed class LuaRuntimeException(string message) : Exception(message);
