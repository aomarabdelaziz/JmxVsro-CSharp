using OpenVSRO.ServerCommon.Util;

namespace OpenVSRO.ServerCommon.Guilds;

/// <summary>
/// The pool bookkeeping of the pooled ServerCommon objects (PoolObject.h: PoolObject_Alloc /
/// PoolObject_FreePtr / PoolObject_Release over CChunkAllocatorST). Deviation: the objects are
/// plain objects, not taken from a chunk allocator; only the in-use flag, the reset on release and
/// the double-release log of the original are kept.
/// </summary>
public abstract class PooledObject
{
    /// <summary>m_bInUse: taken from the pool (true for a new object, PoolObject_Alloc).</summary>
    public bool InUse { get; private set; } = true;

    /// <summary>The name of the pool in the double-release log line.</summary>
    protected abstract string PoolName { get; }

    /// <summary>ResetForPool: what the object clears before it goes back to the pool.</summary>
    protected abstract void ResetForPool();

    /// <summary>
    /// The Release slot (PoolObject_Release): resets an object in use; a second release logs
    /// "why do you about to delete already deleted !!! [name]" (fatal) and asserts.
    /// </summary>
    public void Release()
    {
        if (InUse)
        {
            InUse = false;
            ResetForPool();
        }
        else
        {
            ServerCommonDiagnostics.LogPrintf(0x2000000, $"why do you about to delete already deleted !!! [{PoolName}]");
            ServerCommonDiagnostics.AssertFail("PoolObject_Release: " + PoolName);
        }
    }

    /// <summary>PoolObject_FreePtr: resets an object in use (nothing for null or a released one) and clears the reference.</summary>
    public static void FreePtr<T>(ref T? obj) where T : PooledObject
    {
        if (obj != null)
        {
            if (obj.InUse)
            {
                obj.InUse = false;
                obj.ResetForPool();
            }
            obj = null;
        }
    }
}
