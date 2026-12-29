using System.Security.Cryptography;
using System.Text;
using JmxVsro.ServerCommon.Billing;

namespace JmxVsro.Tests;

// The silk of a player from the billing pages (CCgiCallForMuiltiFarmMgr::GetSilkData, the answer
// of AQ_GDBSelector): the answer "1:<silk>,<gift>,<point>,<md5>" and its checks. The pages are
// faked; nothing touches the network.
internal static partial class GameServerTests
{
    private const string SilkTestKey = "TESTKEY";

    private static string SilkAnswer(uint dwJID, int a, int b, int c, string key) =>
        $"1:{a},{b},{c},{Convert.ToHexStringLower(MD5.HashData(Encoding.ASCII.GetBytes($"{dwJID}.{a}.{b}.{c}.{key}")))}";

    public static void BillingSilkData()
    {
        string? requested = null;
        string page = SilkAnswer(1, 10000, 2000, 300, SilkTestKey);
        CgiCallForMultiFarmManager billing = new()
        {
            BaseUrl = "http://billing/",
            SilkDataHashKey = SilkTestKey,
            GetTimed = url => { requested = url; return (page, 0u); },
        };

        Check(billing.GetSilkData(1, out int nSilk, out int nGift, out int nPoint), "a signed answer is taken");
        Check(requested == "http://billing/billing_silkdatacall.asp?JID=1", "the page and the JID: " + requested);
        Check(nSilk == 10000 && nGift == 2000 && nPoint == 300, $"the three amounts: {nSilk} {nGift} {nPoint}");

        page = SilkAnswer(1, 10000, 2000, 300, "OTHERKEY");
        Check(!billing.GetSilkData(1, out nSilk, out nGift, out nPoint) && nSilk == 0 && nGift == 0 && nPoint == 0,
            "an answer signed with another key is refused and the amounts stay 0");

        page = SilkAnswer(2, 10000, 2000, 300, SilkTestKey);
        Check(!billing.GetSilkData(1, out _, out _, out _), "an answer for another JID is refused");

        page = "-4";
        Check(!billing.GetSilkData(1, out _, out _, out _), "an error code is refused");

        page = "2:1,2,3,abc";
        Check(!billing.GetSilkData(1, out _, out _, out _), "another success code is refused");

        page = "1:1,2";
        Check(!billing.GetSilkData(1, out _, out _, out _), "fewer than three values are refused");

        CgiCallForMultiFarmManager offline = new() { BaseUrl = "http://billing/", GetTimed = _ => (null, 0u) };
        Check(!offline.GetSilkData(1, out _, out _, out _), "an unreachable page is refused");
    }
}
