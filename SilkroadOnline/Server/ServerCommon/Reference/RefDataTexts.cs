namespace OpenVSRO.ServerCommon.Reference;

/// <summary>
/// The long message box texts of the object readers (RefDataObj.cpp), decoded from the Korean
/// (CP949) literals of the original. The "%d" places are format items.
/// </summary>
internal static class RefDataTexts
{
    /// <summary>RefObjItem::Read: an item of Country 2 (the original's note on country specific drop items).</summary>
    public const string CountryItem =
        "[**알림**] 이슬람 국가용 아이템이 입력되었습니다!!!!!!! 현재 이슬람 국가용 아이템 드랍은 불가능하도록 막아놓은 상황입니다.\t\t\t\t\t\t\t이슬람 국가 아이템이 드랍 테이블에 Assign 되어있다면 전국가 드랍 아이템에 대한 서포트 코드가 들어가야합니다.\t\t\t\t\t\t\t\t\t\t\t관련 Define은 [DROP_SUPPORT_COUNTRY_ALL]로 작업되어 있으며 이슬람 아이템이 드랍 Assign 되어있는 시점부터 필수로 적용되어야 합니다.\t\t\t\t\t\t이 Define 적용전 드랍 테이블에 이슬람 국가로 설정된 아이템이 입력되면 안된다는것을 꼭!!!!! 염두 해주세요~\t\t\t\t\t\t\t\t\t\t\t\t이해가 어렵다면 담당자인 김준수, 김태협님에게 문의 해주시길 바랍니다~ (경고!) 대충 지나치면 안되는 문제입니다! 꼭 확인바랍니다!";

    /// <summary>RefObjItem::Read: MaxMagicOptCount above the limit ({0}, {1}: the count, {2}: the limit).</summary>
    public const string MagicOptCount =
        "Attachable MagicOptCount has wrong value! (MagOptCount({0}) < 0 || MagOptCount({1}) > {2})\t\t\t\t\t\t\t 이 메시지 박스가 출력되었다는 것은 아바타 시스템 define이 적용되면서\t\t\t\t\t\t\t 모든 아이템에 매직옵션 갯수를 제한하게 되었다. (UserMax = 9 : SystemMax = 12(3개여유))\t\t\t\t\t\t\t 또한 각각의 아바타 아이템에도 매직옵션 갯수가 제한되는데 GUST 데이터 오류로 인하여\t\t\t\t\t\t\t 매직옵션 갯수가 다를 경우에 발생한다. 문의사항은 개발1실 허승욱에게~~";

    /// <summary>RefObjItem::Read: ChildItemCount of an avatar item above 1 ({0}, {1}: the count, {2}: 1).</summary>
    public const string AvatarItemCount =
        "Attachable AvatarItem Count has wrong value! (ItemCount({0}) < 0 || ItemCount({1}) > {2})\t\t\t\t\t\t\t\t 이 메시지 박스가 출력되었다는 것은 아바타 시스템 define이 적용되면서\t\t\t\t\t\t\t\t 아바타 아이템에 Add-on 아이템이 부착 가능한지 여부를 체크하는 컬럼을 추가하였다.\t\t\t\t\t\t\t\t Gust 데이터 입력 실수로 아바타 아이템 부착 갯수 범위를 벗어나는 값을 입력하였다.\t\t\t\t\t\t\t\t 문의사항은 개발1실 허승욱에게~~";
}
