using System.Globalization;
using OpenVSRO.BSNet;
using OpenVSRO.ServerFramework;
using OpenVSRO.SMC.Core;
using OpenVSRO.SMC.Plugins.UserDataRef;
using OpenVSRO.SMC.UI;

namespace OpenVSRO.SMC.Plugins;

public sealed partial class SRUserData
{
    private static string Dec(int nValue) => nValue.ToString(CultureInfo.InvariantCulture);
    private static string Dec(uint dwValue) => unchecked((int)dwValue).ToString(CultureInfo.InvariantCulture);

    // A character page of the original: shard, a name and "Query", disabled while a request is
    // pending.
    internal abstract class NameQueryPage(SmcContext context, int cx, int cy) : Page(context, cx, cy)
    {
        protected ComboBox Shard = null!;
        protected TextBox NameBox = null!;
        protected Button QueryButton = null!;

        // Whether EnableQuery enables the shard too (SKILL & MASTERY never disables it).
        protected virtual bool ShardFollowsQuery => true;

        protected void SetQueryEnabled(bool bEnable)
        {
            NameBox.Enabled = bEnable;
            QueryButton.Enabled = bEnable;
            if (ShardFollowsQuery)
                Shard.Enabled = bEnable;
        }

        public override void EnableQuery() => SetQueryEnabled(true);

        // The name and shard of the fields; false (and the warning) when one is missing or the
        // name is over 32 bytes (when checked).
        protected bool GetInput(string missing, bool bCheckLength, out ushort wShardId, out string name)
        {
            wShardId = ShardId(Shard);
            name = NameBox.Text;
            if (name.Length == 0 || wShardId == 0)
            {
                Warning(missing);
                return false;
            }
            if (bCheckLength && ByteCount(name) > 0x20)
            {
                Warning($"character name is under {0x20} bytes");
                return false;
            }
            return true;
        }
    }

    // "SKILL & MASTERY" (dialog 106): the skills and masteries of a character: 0x4002 {BYTE 6,
    // string name}, answer 0x8002 kind 6. (The two copy buttons have no handler.)
    internal sealed class SkillPage : NameQueryPage
    {
        private readonly ListView _masteries, _skills;

        public SkillPage(SmcContext context) : base(context, 488, 316)
        {
            D.Label(this, "Shard", 7, 7, 20, 8);
            Shard = ShardCombo(32, 7, 78, 197);
            NameBox = D.Edit(this, 150, 7, 74, 13);
            QueryButton = D.Button(this, "Query", 225, 7, 50, 14, (_, _) => OnQuery());
            D.Label(this, "CharName", 112, 10, 34, 8);
            _masteries = AddAnchor(List(7, 23, 474, 101, true, ("Description", 300)), 0x8F);
            _skills = AddAnchor(List(7, 125, 474, 184, true, ("Mastery", 80), ("Description", 400)), 0x4F);
            D.Button(this, "CopyToClipBoardMastery", 280, 7, 86, 14);
            D.Button(this, "CopyToClipBoardSkill", 371, 7, 72, 14);
        }

        protected override bool ShardFollowsQuery => false;

        private void OnQuery()
        {
            if (!GetInput("please type char name or select shard", true, out ushort wShardId, out string name))
                return;
            if (SendCharacterRequest(wShardId, 6, name))
            {
                NameBox.Enabled = false;
                QueryButton.Enabled = false;
            }
        }

        // {WORD skill count, BYTE mastery count, skills (DWORD ID, BYTE level), masteries (DWORD
        // ID, BYTE level)}. The skills are sorted by ID.
        public void ReadSkillList(MassiveMsg massive)
        {
            EnableQuery();
            _masteries.Items.Clear();
            _skills.Items.Clear();
            ushort wSkillCount = massive.ReadUInt16();
            byte byMasteryCount = massive.ReadByte();
            _skills.BeginUpdate();
            _masteries.BeginUpdate();
            try
            {
                for (int i = 0; i < wSkillCount; ++i)
                {
                    uint dwSkillId = massive.ReadUInt32();
                    byte byLevel = massive.ReadByte();
                    RefDataMgr? refs = RefDataMgr.Get();
                    if (refs == null)
                        continue;
                    string text;
                    RefSkill? skill = refs.FindSkill(dwSkillId);
                    if (skill != null)
                    {
                        string code = skill.NameCode;
                        string name = string.Empty;
                        if (code.Length == 0)
                        {
                            Fatal($"^2Cannot find skill code name !!! (Skill ID : {Dec(dwSkillId)})");
                        }
                        else
                        {
                            name = refs.GetText(code);
                            if (name.Length == 0)
                                Fatal($"^2Cannot find skill name !!! (Skill Code Name : {code})");
                        }
                        text = $"Level[ {byLevel:D2}] : {name}( {code} )";
                    }
                    else
                    {
                        // The row's text is empty (the original keeps the previous row's text).
                        text = string.Empty;
                        Fatal($"^2Cannot find skill data !!! (Skill ID : {Dec(dwSkillId)})");
                    }
                    Lists.AddRow(_skills, null, Dec(dwSkillId), text);
                }
                for (int i = 0; i < byMasteryCount; ++i)
                {
                    uint dwMasteryId = massive.ReadUInt32();
                    byte byLevel = massive.ReadByte();
                    RefDataMgr? refs = RefDataMgr.Get();
                    if (refs == null)
                        continue;
                    // An unknown mastery gets an empty text (the original repeats the previous
                    // row's).
                    RefSkillMastery? mastery = refs.SkillMasteries.GetValueOrDefault(dwMasteryId);
                    string text = mastery != null
                        ? $"{unchecked((int)dwMasteryId):D3} : Level[ {byLevel:D2}] : {refs.GetText(mastery.NameCode)}"
                        : string.Empty;
                    Lists.AddRow(_masteries, null, text);
                }
                SortOnce(_skills, (a, b) =>
                    ReferenceText.Atol(CellText(a, 0)).CompareTo(ReferenceText.Atol(CellText(b, 0))));
            }
            finally
            {
                _masteries.EndUpdate();
                _skills.EndUpdate();
            }
        }
    }

    // "GUILD" (dialog 103): a guild by name with its members and alliance: 0x4002 {BYTE 8, string
    // guild name}, answer 0x8002 kind 8. (The two copy buttons have no handler.)
    internal sealed class GuildPage : NameQueryPage
    {
        private readonly TextBox _guildId, _level, _name, _gatheredSp, _noticeTitle, _notice, _foundationDate, _curCrestRev,
                                 _lastCrestRev, _mercenaryAttr, _fortress;
        private readonly ListView _members, _alliance;

        public GuildPage(SmcContext context) : base(context, 478, 325)
        {
            Shard = ShardCombo(29, 7, 78, 245);
            D.Label(this, "Shard", 7, 9, 20, 8);
            D.Label(this, "Guild Name", 120, 9, 37, 8);
            NameBox = D.Edit(this, 165, 7, 67, 14);
            QueryButton = D.Button(this, "Query", 235, 7, 50, 14, (_, _) => OnQuery());
            D.Label(this, "Guild ID", 7, 28, 36, 8);
            D.Label(this, "Guild Name", 7, 44, 36, 8);
            D.Label(this, "Guild Level", 120, 28, 39, 8);
            D.Label(this, "Guild SP", 120, 44, 39, 8);
            _guildId = Field(48, 26, 67, 14, HorizontalAlignment.Center);
            _level = Field(165, 26, 67, 14, HorizontalAlignment.Center);
            _name = Field(48, 42, 67, 14, HorizontalAlignment.Center);
            _gatheredSp = Field(165, 42, 67, 14, HorizontalAlignment.Center);
            _noticeTitle = Field(87, 62, 358, 14, HorizontalAlignment.Left);
            D.Label(this, "Master Comment Title", 7, 64, 69, 8);
            D.Label(this, "Master Comment", 7, 80, 54, 8);
            _notice = Field(87, 77, 358, 14, HorizontalAlignment.Left);
            _members = AddAnchor(List(7, 131, 464, 119, true, ("Num", 50), ("Name", 100), ("Level", 50), ("Donation Point", 100),
                                      ("Join Date", 120), ("Member Class", 100), ("Permission", 300), ("GuildNick", 100)), 0x8F);
            // The alliance columns are its cells 0..4 (the original numbers them on from 8).
            _alliance = AddAnchor(List(7, 252, 464, 66, true, ("Num", 50), ("Name", 100), ("Level", 50),
                                       ("Foundation Date", 150), ("Gathered SP", 100)), 0x4F);
            D.Label(this, "Foundation Date", 238, 28, 53, 8);
            _foundationDate = Field(297, 26, 174, 14, HorizontalAlignment.Left);
            D.Label(this, "CurrentCrestRev", 7, 96, 55, 8);
            _curCrestRev = Field(67, 94, 48, 14, HorizontalAlignment.Left);
            D.Label(this, "LastCrestRev", 120, 97, 45, 8);
            _lastCrestRev = Field(180, 95, 48, 14, HorizontalAlignment.Left);
            D.Label(this, "MercenaryAbility", 7, 116, 55, 8);
            _mercenaryAttr = Field(67, 113, 378, 14, HorizontalAlignment.Left);
            D.Button(this, "CopyToClipBoardMember", 297, 7, 86, 14);
            D.Button(this, "CopyToClipBoardAlliance", 385, 7, 86, 14);
            D.Label(this, "Have Fortress", 238, 44, 47, 8);
            _fortress = Field(297, 42, 88, 14, HorizontalAlignment.Center);
        }

        // The permission flags of a member ("JOIN | BAN | ..."; "NONE" without any).
        public static string GetPermissionText(uint dwPermission)
        {
            List<string> names = [];
            if ((dwPermission & 0x01) != 0)
                names.Add("JOIN");
            if ((dwPermission & 0x02) != 0)
                names.Add("BAN");
            if ((dwPermission & 0x04) != 0)
                names.Add("ALIANCE_CHAT");
            if ((dwPermission & 0x08) != 0)
                names.Add("STORAGE");
            if ((dwPermission & 0x10) != 0)
                names.Add("COMMENT");
            return names.Count != 0 ? string.Join(" | ", names) : "NONE";
        }

        // The mercenary attributes as abilities ("Ability: Increased Defense,...").
        public static string GetAbilityText(byte byAttr)
        {
            System.Text.StringBuilder text = new("Ability: ");
            if ((byAttr & 0x01) != 0)
                text.Append("Increased Defense,");
            if ((byAttr & 0x02) != 0)
                text.Append("Increased Offense,");
            if ((byAttr & 0x04) != 0)
                text.Append("Increased Hit/Dodge Ratio,");
            if ((byAttr & 0x08) != 0)
                text.Append("Increased Vitality,");
            if ((byAttr & 0x10) != 0)
                text.Append("Increased Endurance");
            return text.ToString();
        }

        private void OnQuery()
        {
            if (!GetInput("please type guild name or select shard", false, out ushort wShardId, out string name))
                return;
            if (!SendCharacterRequest(wShardId, 8, name))
                return;
            _members.Items.Clear();
            _alliance.Items.Clear();
            SetQueryEnabled(false);
        }

        // {DWORD guild ID, string name, BYTE level, DWORD gathered SP, string foundation date,
        // string notice title, string notice, DWORD fortress ID, DWORD current crest revision,
        // DWORD last crest revision, BYTE mercenary attributes, DWORD member count, members
        // (string name, BYTE level, DWORD donation, string join date, BYTE class, DWORD
        // permission, string nick), DWORD alliance count, guilds (string name, BYTE level, string
        // foundation date, DWORD SP)}. Without reference data the rest is not read (original).
        public void ReadGuildData(MassiveMsg massive)
        {
            EnableQuery();
            _members.Items.Clear();
            _alliance.Items.Clear();
            uint dwGuildId = massive.ReadUInt32();
            string name = ReadText(massive);
            byte byLevel = massive.ReadByte();
            uint dwGatheredSp = massive.ReadUInt32();
            string foundationDate = ReadText(massive);
            string noticeTitle = ReadText(massive);
            string notice = ReadText(massive);
            uint dwFortressId = massive.ReadUInt32();
            RefDataMgr? refs = RefDataMgr.Get();
            if (refs == null)
                return;
            _fortress.Text = refs.SiegeFortresses.GetValueOrDefault(dwFortressId)?.CodeName128 ?? "NO HAVE";
            _guildId.Text = Dec(dwGuildId);
            _level.Text = Dec(byLevel);
            _gatheredSp.Text = Dec(dwGatheredSp);
            _name.Text = name;
            _foundationDate.Text = foundationDate;
            _noticeTitle.Text = noticeTitle;
            _notice.Text = notice;
            uint dwCurCrestRev = massive.ReadUInt32();
            uint dwLastCrestRev = massive.ReadUInt32();
            byte byMercenaryAttr = massive.ReadByte();
            _curCrestRev.Text = Dec(dwCurCrestRev);
            _lastCrestRev.Text = Dec(dwLastCrestRev);
            _mercenaryAttr.Text = GetAbilityText(byMercenaryAttr);

            uint dwMemberCount = massive.ReadUInt32();
            _members.BeginUpdate();
            try
            {
                for (uint i = 0; i < dwMemberCount; ++i)
                {
                    string memberName = ReadText(massive);
                    byte byMemberLevel = massive.ReadByte();
                    uint dwDonation = massive.ReadUInt32();
                    string joinDate = ReadText(massive);
                    byte byClass = massive.ReadByte();
                    uint dwPermission = massive.ReadUInt32();
                    string memberClass = byClass switch { 0 => "Master", 5 => "Executive", 10 => "Member", _ => "Unknown" };
                    string nickName = ReadText(massive);
                    Lists.AddRow(_members, null, Dec(_members.Items.Count), memberName, Dec(byMemberLevel), Dec(dwDonation),
                                 joinDate, memberClass, GetPermissionText(dwPermission), nickName);
                }
            }
            finally
            {
                _members.EndUpdate();
            }

            uint dwAllianceCount = massive.ReadUInt32();
            _alliance.BeginUpdate();
            try
            {
                for (uint i = 0; i < dwAllianceCount; ++i)
                {
                    string allyName = ReadText(massive);
                    byte byAllyLevel = massive.ReadByte();
                    string allyFoundationDate = ReadText(massive);
                    uint dwAllySp = massive.ReadUInt32();
                    Lists.AddRow(_alliance, null, Dec(_alliance.Items.Count), allyName, Dec(byAllyLevel), allyFoundationDate,
                                 Dec(dwAllySp));
                }
            }
            finally
            {
                _alliance.EndUpdate();
            }
            Notify($"Guild [{name}] has {Dec(dwMemberCount)} Members, {Dec(dwAllianceCount)} Alliance");
        }
    }

    // "TRAINING CAMP" (dialog 113): the training camp of a character: 0x4002 {BYTE 12, string
    // name}, answer 0x8002 kind 12.
    internal sealed class TrainingCampPage : NameQueryPage
    {
        private readonly TextBox _campId, _buffRank, _evaluationPoint, _commentTitle, _comment, _foundationDate, _graduateCount,
                                 _latestEvalDate;
        private readonly ListView _members, _buffs;

        public TrainingCampPage(SmcContext context) : base(context, 452, 325)
        {
            Shard = ShardCombo(29, 7, 78, 245);
            D.Label(this, "Shard", 7, 9, 20, 8);
            D.Label(this, "Char Name", 120, 9, 36, 8);
            NameBox = D.Edit(this, 165, 7, 67, 14);
            QueryButton = D.Button(this, "Query", 235, 7, 50, 14, (_, _) => OnQuery());
            D.Label(this, "CampID", 7, 28, 36, 8);
            D.Label(this, "Buff Rank", 120, 28, 39, 8);
            D.Label(this, "GraduateCount", 7, 47, 50, 8);
            _campId = Field(48, 26, 67, 14, HorizontalAlignment.Center);
            _buffRank = Field(165, 26, 67, 14, HorizontalAlignment.Center);
            _evaluationPoint = Field(172, 43, 60, 14, HorizontalAlignment.Center);
            _commentTitle = Field(87, 62, 358, 14, HorizontalAlignment.Left);
            D.Label(this, "Master Comment Title", 7, 64, 69, 8);
            D.Label(this, "Master Comment", 7, 80, 54, 8);
            _comment = Field(87, 77, 358, 14, HorizontalAlignment.Left);
            _members = AddAnchor(List(7, 99, 438, 96, true, ("Num", 50), ("Name", 100), ("Join Date", 120), ("Join Level", 70),
                                      ("Member Class", 100), ("CurLevel", 50), ("MaxLevel", 50), ("HonorPoint", 100)), 0x8F);
            D.Label(this, "Foundation Date", 238, 28, 53, 8);
            _foundationDate = Field(297, 26, 148, 14, HorizontalAlignment.Left);
            _graduateCount = Field(58, 44, 57, 14, HorizontalAlignment.Center);
            D.Label(this, "EvaluationPoint", 120, 46, 50, 8);
            D.Label(this, "Latest Eval Date", 238, 45, 53, 8);
            _latestEvalDate = Field(297, 43, 148, 14, HorizontalAlignment.Left);
            _buffs = AddAnchor(List(7, 199, 438, 119, true, ("Num", 50), ("Recipient", 100), ("Donor", 100),
                                    ("StartingTime", 120), ("RemainBuffPoint", 130), ("BuffType", 180)), 0x4F);
        }

        private void OnQuery()
        {
            // The text speaks of a guild name; the field is the character's name (original).
            if (!GetInput("please type guild name or select shard", false, out ushort wShardId, out string name))
                return;
            if (!SendCharacterRequest(wShardId, 12, name))
                return;
            _members.Items.Clear();
            _buffs.Items.Clear();
            SetQueryEnabled(false);
        }

        // {DWORD camp ID, string foundation date, BYTE buff rank, DWORD graduate count, DWORD
        // evaluation point, string latest evaluation date, string comment title, string comment,
        // DWORD member count, members (string name, string join date, BYTE class, BYTE join
        // level, BYTE level, BYTE max level, DWORD honor point), DWORD buff count, buffs (string
        // recipient, string donor, string starting time, DWORD remaining point, BYTE type)}. A buff
        // without donor is not shown.
        public void ReadTrainingCampData(MassiveMsg massive)
        {
            EnableQuery();
            _members.Items.Clear();
            _buffs.Items.Clear();
            uint dwCampId = massive.ReadUInt32();
            string foundationDate = ReadText(massive);
            byte byBuffRank = massive.ReadByte();
            uint dwGraduateCount = massive.ReadUInt32();
            uint dwEvaluationPoint = massive.ReadUInt32();
            string latestEvalDate = ReadText(massive);
            string commentTitle = ReadText(massive);
            string comment = ReadText(massive);
            _campId.Text = Dec(dwCampId);
            _buffRank.Text = Dec(byBuffRank);
            _graduateCount.Text = Dec(dwGraduateCount);
            _evaluationPoint.Text = Dec(dwEvaluationPoint);
            _foundationDate.Text = foundationDate;
            _latestEvalDate.Text = latestEvalDate;
            _commentTitle.Text = commentTitle;
            _comment.Text = comment;

            uint dwMemberCount = massive.ReadUInt32();
            _members.BeginUpdate();
            try
            {
                for (uint i = 0; i < dwMemberCount; ++i)
                {
                    string memberName = ReadText(massive);
                    string joinDate = ReadText(massive);
                    byte byClass = massive.ReadByte();
                    byte byJoinLevel = massive.ReadByte();
                    byte byCurLevel = massive.ReadByte();
                    byte byMaxLevel = massive.ReadByte();
                    uint dwHonorPoint = massive.ReadUInt32();
                    string memberClass = byClass switch { 0 => "Mentor", 1 => "SubMentor", 2 => "Apprentice", _ => "Unknown" };
                    Lists.AddRow(_members, null, Dec(_members.Items.Count), memberName, joinDate, Dec(byJoinLevel), memberClass,
                                 Dec(byCurLevel), Dec(byMaxLevel), Dec(dwHonorPoint));
                }
            }
            finally
            {
                _members.EndUpdate();
            }

            uint dwBuffCount = massive.ReadUInt32();
            uint dwBuffShown = 0;
            _buffs.BeginUpdate();
            try
            {
                for (uint i = 0; i < dwBuffCount; ++i)
                {
                    string recipient = ReadText(massive);
                    string donor = ReadText(massive);
                    string startingTime = ReadText(massive);
                    uint dwRemainBuffPoint = massive.ReadUInt32();
                    byte byBuffType = massive.ReadByte();
                    if (donor.Length == 0)
                        continue;
                    string type = byBuffType switch
                    {
                        0 => "None (SaveUpData)",
                        1 => "ExpSaveUp Activated",
                        2 => "ExpSaveUp Deactivated",
                        3 => "None (ExpBuffData)",
                        4 => "ExpBuff Activated",
                        _ => "Unknown",
                    };
                    Lists.AddRow(_buffs, null, Dec(_buffs.Items.Count), recipient, donor, startingTime, Dec(dwRemainBuffPoint), type);
                    ++dwBuffShown;
                }
            }
            finally
            {
                _buffs.EndUpdate();
            }
            Notify($"TrainingCamp [{Dec(dwCampId)}] has {Dec(dwMemberCount)} Members");
            Notify($"TrainingCamp [{Dec(dwCampId)}] has {Dec(dwBuffShown)}/{Dec(dwBuffCount)} Buff Status Info");
        }
    }

    // "QUEST" (dialog 105): the quests of a character: 0x4002 {BYTE 5, string name} (no length
    // check), answer 0x8002 kind 5. ("CopyToClipBoard" has no handler.)
    internal sealed class QuestPage : NameQueryPage
    {
        private readonly ListView _list;

        public QuestPage(SmcContext context) : base(context, 431, 305)
        {
            _list = AddAnchor(List(7, 28, 417, 270, false, ("Count", 80), ("Quest Name", 200), ("Status", 100),
                                   ("Achivement Count", 50), ("Start Time", 200), ("End Time", 200)), 0x4F);
            NameBox = D.Edit(this, 153, 7, 74, 13);
            QueryButton = D.Button(this, "Query", 229, 7, 50, 14, (_, _) => OnQuery());
            D.Label(this, "CharName", 117, 9, 34, 8);
            D.Label(this, "Shard", 7, 9, 20, 8);
            Shard = ShardCombo(30, 7, 78, 192);
            D.Button(this, "CopyToClipBoard", 286, 7, 60, 14);
        }

        private void OnQuery()
        {
            // The text says "guild name" (original); the field is the character's name.
            if (!GetInput("please type guild name or select shard", false, out ushort wShardId, out string name))
                return;
            if (!SendCharacterRequest(wShardId, 5, name))
                return;
            _list.Items.Clear();
            SetQueryEnabled(false);
        }

        public static string GetStatusText(byte byStatus, ushort wAchievementCount)
        {
            string text = byStatus switch
            {
                1 => "Quest Initialized",
                2 => "Quest Completed, but not Supplied",
                3 or 4 => "Quest Completed",
                5 => "Quest Unavailable",
                6 => "Quest Canceled",
                7 => "Quest Started by User",
                8 => "Quest Completed by User, but not Supplied",
                _ => string.Empty,
            };
            return byStatus == 4 ? $"{text} {wAchievementCount} Times" : text;
        }

        // {WORD count, quests (DWORD ID, BYTE status, WORD achievement count, string start time,
        // string end time)}. Quest 1 is not listed; the first column is the position in the
        // answer.
        public void ReadQuestList(MassiveMsg massive)
        {
            EnableQuery();
            _list.Items.Clear();
            ushort wCount = massive.ReadUInt16();
            _list.BeginUpdate();
            try
            {
                for (int i = 0; i < wCount; ++i)
                {
                    uint dwQuestId = massive.ReadUInt32();
                    byte byStatus = massive.ReadByte();
                    ushort wAchievementCount = massive.ReadUInt16();
                    string startTime = ReadText(massive);
                    string endTime = ReadText(massive);
                    if (dwQuestId == 1)
                        continue;
                    RefDataMgr? refs = RefDataMgr.Get();
                    if (refs == null)
                        continue;
                    string name;
                    RefQuest? quest = refs.Quests.GetValueOrDefault(dwQuestId);
                    if (quest == null)
                    {
                        name = $"Unknown Quest (ID : {Dec(dwQuestId)})";
                        Warning($"There are no Quest Data ( ID : {Dec(dwQuestId)} )");
                    }
                    else
                    {
                        name = refs.GetText(quest.NameString);
                        if (name.Length == 0)
                        {
                            name = $"Unknown Quest (ID : {Dec(dwQuestId)})";
                            Warning("Please patch the file.(TextQuest.txt)");
                        }
                    }
                    Lists.AddRow(_list, null, Dec(i), name, GetStatusText(byStatus, wAchievementCount), Dec(wAchievementCount),
                                 startTime, endTime);
                }
            }
            finally
            {
                _list.EndUpdate();
            }
        }
    }

    // "PET" (dialog 109): the pets (COS) of a character: 0x4002 {BYTE 9, string name}, answer
    // 0x8002 kind 9; "Show Detail Information" on a pet asks its inventory: 0x4002 {BYTE 10,
    // string name, DWORD pet ID}, answer 0x8002 kind 10.
    internal sealed class PetPage : NameQueryPage
    {
        private static readonly string[] s_locations = ["Summoned", "Inventory", "Chest"];

        private readonly ListView _pets, _items;

        public PetPage(SmcContext context) : base(context, 475, 284)
        {
            NameBox = D.Edit(this, 178, 10, 65, 13);
            Shard = ShardCombo(36, 10, 73, 74);
            QueryButton = D.Button(this, "Query", 256, 10, 42, 13, (_, _) => OnQuery());
            _pets = AddAnchor(List(7, 31, 453, 113, true, ("ID", 50), ("Type", 120), ("Name", 80), ("State", 120), ("Lvl", 50),
                                   ("Exp", 100), ("HGP", 80), ("RentEndTime", 150), ("Location", 80)), 0x8F);
            _items = AddAnchor(List(7, 146, 454, 120, true, ("Slot", 50), ("ItemName", 200), ("ItemSerial", 180),
                                    ("Count or Durability", 150), ("Description", 400)), 0x4F);
            D.Label(this, "Shard :", 7, 10, 25, 8);
            D.Label(this, "Charactor Name :", 119, 10, 56, 8);
            D.Button(this, "Copy To Clipboard", 305, 10, 63, 13, (_, _) => OnCopy());
            // Pets: Type, State, Lvl and RentEndTime in ^2; inventory: ItemName, ItemSerial and
            // Description.
            UseColorDraw(_pets, (nColumn, text) => nColumn is 1 or 3 or 4 or 7 ? "^2" + text : text);
            UseColorDraw(_items, (nColumn, text) => nColumn is 1 or 2 or 4 ? "^2" + text : text);
            _pets.MouseUp += (_, e) =>
            {
                if (e.Button == MouseButtons.Right)
                    OnPetMenu();
            };
            _items.MouseUp += (_, e) =>
            {
                if (e.Button == MouseButtons.Right)
                    OnItemMenu();
            };
        }

        private void OnQuery()
        {
            if (!GetInput("please type char name or select shard", true, out ushort wShardId, out string name))
                return;
            _pets.Items.Clear();
            _items.Items.Clear();
            if (!SendCharacterRequest(wShardId, 9, name))
                return;
            SetQueryEnabled(false);
        }

        // To the clipboard (colour codes stripped), every cell followed by a tab, every row by CR
        // LF: without a selected pet, all the pets; with one, that pet, an empty line and the
        // inventory list.
        private void OnCopy()
        {
            System.Text.StringBuilder text = new();
            void AppendRow(ListViewItem item, int nColumns)
            {
                for (int i = 0; i < nColumns; ++i)
                    text.Append(CellText(item, i)).Append('\t');
                text.Append("\r\n");
            }
            if (_pets.SelectedItems.Count == 0)
            {
                foreach (ListViewItem item in _pets.Items)
                    AppendRow(item, 9);
            }
            else
            {
                AppendRow(_pets.SelectedItems[0], 9);
                text.Append("\r\n");
                foreach (ListViewItem item in _items.Items)
                    AppendRow(item, 5);
            }
            SetClipboard(text.ToString());
        }

        // "Show Detail Information" for the name and shard of the fields (not those of the query
        // that filled the list); the controls stay enabled.
        private void OnPetMenu()
        {
            if (_pets.SelectedItems.Count == 0 || _pets.SelectedItems[0].Tag is not uint dwPetId)
                return;
            ShowMenu(_pets, ("Show Detail Information", () =>
            {
                if (!GetInput("please type char name or select shard", true, out ushort wShardId, out string name))
                    return;
                CertShard? shard = FindShard(wShardId);
                if (shard == null)
                    return;
                Msg msg = BeginRelay(shard, MsgCharacterReq);
                msg.WriteByte(10);
                msg.WriteString(name);
                msg.WriteUInt32(dwPetId);
                Net.SendMsg(msg);
            }));
        }

        private void OnItemMenu()
        {
            if (_items.SelectedItems.Count == 0)
                return;
            ListViewItem item = _items.SelectedItems[0];
            ShowMenu(_items, ("Copy to ClipBoard Item-SerialNumber", () => SetClipboard(CellText(item, 2))));
        }

        // Kind 9: WORD summoned, WORD inventory, WORD chest (the counts, in this order in the
        // rows), then per pet DWORD pet ID, DWORD RefObjID, string name, BYTE state (bit 0 alive,
        // bit 1 summoned), BYTE level, INT64 exp, WORD HGP, string rent end time. Kind 10: BYTE
        // count, then per item BYTE slot, DWORD RefItemID, INT64 ID, INT64 serial, DWORD count or
        // durability, string description. The inventory list is emptied for any kind.
        public void ReadPetData(MassiveMsg massive, byte byKind)
        {
            EnableQuery();
            _items.Items.Clear();
            if (byKind == 9)
            {
                _pets.Items.Clear();
                ushort wSummoned = massive.ReadUInt16();
                ushort wInventory = massive.ReadUInt16();
                ushort wChest = massive.ReadUInt16();
                int nCount = wSummoned + wInventory + wChest;
                _pets.BeginUpdate();
                try
                {
                    for (int i = 0; i < nCount; ++i)
                    {
                        uint dwPetId = massive.ReadUInt32();
                        uint dwRefObjId = massive.ReadUInt32();
                        RefDataMgr? refs = RefDataMgr.Get();
                        if (refs == null)
                            return;
                        string type = refs.Chars.GetValueOrDefault(dwRefObjId)?.ObjName128 ?? $"Unknown,({Dec(dwRefObjId)})";
                        string name = ReadText(massive);
                        byte byState = massive.ReadByte();
                        byte byLevel = massive.ReadByte();
                        long nExp = ReadInt64(massive);
                        ushort wHgp = massive.ReadUInt16();
                        string rentEndTime = ReadText(massive);
                        string state;
                        if (byState != 0)
                            state = ((byState & 1) != 0 ? "alive" : string.Empty) + ((byState & 2) != 0 ? " & summoned" : string.Empty);
                        else
                            state = "dead";
                        // The whole 64-bit exp (the original's "%ld" shows its low 32 bits).
                        string location = s_locations[i < wSummoned ? 0 : i < wSummoned + wInventory ? 1 : 2];
                        Lists.AddRow(_pets, dwPetId, Dec(dwPetId), $"[{type}]", name, state, Dec(byLevel),
                                     nExp.ToString(CultureInfo.InvariantCulture), Dec(wHgp), rentEndTime, location);
                    }
                }
                finally
                {
                    _pets.EndUpdate();
                }
            }
            else if (byKind == 10)
            {
                byte byCount = massive.ReadByte();
                if (byCount == 0)
                    Notify("No Detail Information exists..");
                _items.BeginUpdate();
                try
                {
                    for (int i = 0; i < byCount; ++i)
                    {
                        byte bySlot = massive.ReadByte();
                        uint dwRefItemId = massive.ReadUInt32();
                        ReadInt64(massive);
                        long nSerial = ReadInt64(massive);
                        uint dwCount = massive.ReadUInt32();
                        string description = ReadText(massive);
                        RefDataMgr? refs = RefDataMgr.Get();
                        if (refs == null)
                            return;
                        string itemName = string.Empty;
                        RefObjItem? item = refs.FindItem(dwRefItemId);
                        if (item == null)
                        {
                            Fatal($"^2Cannot find item data !!! (Item ID : {Dec(dwRefItemId)})^0");
                        }
                        else if (item.NameStrID128.Length == 0)
                        {
                            Fatal($"^2Cannot find item code name !!! (Item ID : {Dec(dwRefItemId)})^0");
                        }
                        else
                        {
                            itemName = refs.GetText(item.NameStrID128);
                            if (itemName.Length == 0)
                            {
                                Fatal($"^2Cannot find item name !!! (Item Code Name : {item.NameStrID128})^0");
                                itemName = item.NameStrID128;
                            }
                            if (item.IsRare)
                                itemName += "^2(RARE)^0";
                        }
                        Lists.AddRow(_items, nSerial, Dec(bySlot), itemName, nSerial.ToString(CultureInfo.InvariantCulture),
                                     Dec(dwCount), description);
                    }
                }
                finally
                {
                    _items.EndUpdate();
                }
            }
            else
            {
                Warning($"^2Unknow Pet Information Type!! [{byKind}]");
            }
        }
    }

    // "Trijob Ranking" (dialog 111): the ranking of a job type on a shard: 0x400C {BYTE job type,
    // BYTE ranking type (0 activity, 1 contribution)}, answer 0x800C.
    internal sealed class TrijobRankingPage : Page
    {
        private readonly ListView _list;
        private readonly ComboBox _shard, _jobType, _rankType;
        private readonly Button _query, _clear, _copy;

        public TrijobRankingPage(SmcContext context) : base(context, 520, 287)
        {
            D.Label(this, "Trijob", 137, 9, 18, 8);
            _query = D.Button(this, "Query", 338, 7, 50, 12, (_, _) => OnQuery());
            D.Label(this, "Type", 226, 9, 17, 8);
            D.Label(this, "Shard", 7, 9, 20, 8);
            _shard = ShardCombo(33, 7, 99, 172);
            _list = AddAnchor(List(7, 25, 504, 255, false, ("Rank", 100), ("NickName", 200), ("JobLvl", 100),
                                   ("Exp/Contribution", 150)), 0xF);
            _jobType = D.Combo(this, 155, 7, 66, 172);
            _rankType = D.Combo(this, 250, 7, 80, 172);
            _clear = D.Button(this, "Clear", 391, 7, 38, 12, (_, _) =>
            {
                _list!.Items.Clear();
                EnableControls(true);
            });
            _copy = D.Button(this, "CopyToClipboard", 431, 7, 61, 12, (_, _) =>
            {
                CopyAllToClipboard(_list!, 4);
                Notify("result data copyed to clipboard");
            });
            for (byte byJob = 1; byJob <= 3; ++byJob)
                AddComboItem(_jobType, CharacterPage.GetJobTypeName(byJob), byJob);
            _jobType.SelectedIndex = 0;
            AddComboItem(_rankType, "Activity", (byte)0);
            AddComboItem(_rankType, "Contribution", (byte)1);
            _rankType.SelectedIndex = 0;
            EnableControls(true);
        }

        private void OnQuery()
        {
            CertShard? shard = Arch.FindShard(ShardId(_shard));
            if (shard == null)
                return;
            Msg msg = BeginRelay(shard, MsgRankingReq);
            msg.WriteByte(SelectedData(_jobType) is byte byJob ? byJob : (byte)0);
            msg.WriteByte(SelectedData(_rankType) is byte byRank ? byRank : (byte)0);
            Net.SendMsg(msg);
            EnableControls(false);
        }

        public override void EnableQuery() => EnableControls(true);

        private void EnableControls(bool bEnable)
        {
            _shard.Enabled = bEnable;
            _jobType.Enabled = bEnable;
            _rankType.Enabled = bEnable;
            _query.Enabled = bEnable;
            _clear.Enabled = bEnable;
            _copy.Enabled = bEnable;
        }

        // {BYTE, BYTE, (BYTE 1, BYTE rank, char nick[17], BYTE job level, DWORD value)..., BYTE 0};
        // the first two bytes are read and dropped.
        public void ReadRankingData(MassiveMsg massive)
        {
            EnableQuery();
            _list.Items.Clear();
            massive.ReadByte();
            massive.ReadByte();
            byte byMore = massive.ReadByte();
            _list.BeginUpdate();
            try
            {
                while (byMore != 0)
                {
                    byte byRank = massive.ReadByte();
                    string nickName = Ansi.GetFixedString(massive.ReadBytes(17));
                    byte byJobLevel = massive.ReadByte();
                    uint dwValue = massive.ReadUInt32();
                    byMore = massive.ReadByte();
                    Lists.AddRow(_list, null, Dec(byRank), nickName, Dec(byJobLevel), dwValue.ToString(CultureInfo.InvariantCulture));
                }
            }
            finally
            {
                _list.EndUpdate();
            }
        }
    }

    // "Siege Fortress" (dialog 114): a fortress of a shard with its owner guild's members of
    // siege authority, guard towers, hired NPCs and siege requests: 0x4010 {BYTE 1, DWORD
    // fortress ID}, answer 0x8010 kind 1. (Offender, Defender, the introduction and its three
    // buttons have no code.)
    internal sealed class SiegeFortressPage : Page
    {
        private static readonly string[] s_npcs = ["Siege Battle Manager", "Siege Smith", "Siege Tamer"];

        private readonly ComboBox _shard, _fortress;
        private readonly Button _query;
        private readonly TextBox _owner, _taxRatio, _tax;
        private readonly ListView _structs, _members, _npcs, _requests;

        public SiegeFortressPage(SmcContext context) : base(context, 588, 469)
        {
            D.Label(this, "Shard", 7, 10, 20, 8);
            _shard = ShardCombo(33, 7, 104, 107);
            D.Label(this, "Siege Fortress Name", 148, 9, 68, 8);
            _fortress = D.Combo(this, 225, 7, 109, 99);
            _query = D.Button(this, "Query", 349, 7, 50, 14, (_, _) => OnQuery());
            D.Label(this, "Owner Guild Name", 7, 35, 62, 8);
            _owner = Field(69, 33, 121, 14);
            D.Label(this, "Tax Ratio", 209, 35, 31, 8);
            _taxRatio = Field(242, 33, 121, 14);
            D.Label(this, "Accumulated Tax", 382, 35, 57, 8);
            _tax = Field(441, 33, 121, 14);
            _structs = AddAnchor(List(7, 262, 547, 59, true, ("Num", 50), ("GuardTower Name", 200), ("Current Level", 200)), 0xCF);
            _members = AddAnchor(List(7, 193, 547, 58, true, ("Num", 50), ("Authority", 200), ("Member Name", 200)), 0x8F);
            _npcs = AddAnchor(List(7, 332, 547, 59, true, ("Num", 50), ("Hired NPC", 400)), 0xCF);
            _requests = AddAnchor(List(7, 403, 547, 59, true, ("Num", 50), ("Request Type", 100), ("Request Guild Name", 300)), 0x4F);
            Field(69, 54, 121, 14);
            Field(241, 54, 122, 14);
            D.Label(this, "Offender", 38, 56, 30, 8);
            D.Label(this, "Defender", 209, 55, 29, 9);
            D.Edit(this, 7, 104, 236, 63, bMultiline: true);
            D.Label(this, "Introduction 120 characters", 7, 83, 49, 18);
            D.Button(this, "Update Introduction", 61, 82, 72, 17);
            D.Button(this, "Block Modification Permission", 136, 82, 107, 17);
            D.Button(this, "Unblock Modification Permission", 135, 82, 107, 17);
            RefDataMgr? refs = RefDataMgr.Get();
            if (refs != null)
            {
                foreach (RefSiegeFortress fortress in refs.GetSiegeFortressList())
                    AddComboItem(_fortress, fortress.CodeName128, fortress.FortressId);
            }
            if (_fortress.Items.Count != 0)
                _fortress.SelectedIndex = 0;
        }

        private void OnQuery()
        {
            ushort wShardId = ShardId(_shard);
            uint dwFortress = SelectedData(_fortress) is uint dw ? dw : 0;
            if (wShardId == 0 || dwFortress == 0)
            {
                Warning("please type siege fortress name or select shard");
                return;
            }
            CertShard? shard = FindShard(wShardId);
            if (shard == null)
                return;
            Msg msg = BeginRelay(shard, MsgSiegeReq);
            msg.WriteByte(1);
            msg.WriteUInt32(dwFortress);
            Net.SendMsg(msg);
            SetQueryEnabled(false);
        }

        private void SetQueryEnabled(bool bEnable)
        {
            _fortress.Enabled = bEnable;
            _query.Enabled = bEnable;
            _shard.Enabled = bEnable;
        }

        public override void EnableQuery() => SetQueryEnabled(true);

        // {string owner guild, SHORT tax ratio, INT64 tax, DWORD member count, members (string
        // name, BYTE authority), DWORD tower count, towers (DWORD RefObjID), BYTE hired NPCs (bit
        // per NPC), DWORD request count, requests (BYTE kind, string guild)}.
        public void ReadSiegeData(MassiveMsg massive)
        {
            EnableQuery();
            _members.Items.Clear();
            _structs.Items.Clear();
            _npcs.Items.Clear();
            _requests.Items.Clear();
            _owner.Text = ReadText(massive);
            _taxRatio.Text = Dec((short)massive.ReadUInt16());
            _tax.Text = ReadInt64(massive).ToString(CultureInfo.InvariantCulture);

            uint dwMembers = massive.ReadUInt32();
            for (uint i = 0; i < dwMembers; ++i)
            {
                string member = ReadText(massive);
                byte byAuthority = massive.ReadByte();
                string role = byAuthority switch
                {
                    1 => "Commander",
                    2 => "Vice Commander",
                    4 => "Officer",
                    8 => "Manufacturer",
                    16 => "Tamer",
                    32 => "Engineer",
                    _ => "Unknown",
                };
                Lists.AddRow(_members, null, Dec(_members.Items.Count), role, member);
            }

            uint dwTowers = massive.ReadUInt32();
            for (uint i = 0; i < dwTowers; ++i)
            {
                uint dwId = massive.ReadUInt32();
                RefObjChar? tower = RefDataMgr.Get()?.Chars.GetValueOrDefault(dwId);
                Lists.AddRow(_structs, null, Dec(_structs.Items.Count), tower?.ObjName128 ?? string.Empty, Dec(tower?.Lvl ?? 0));
            }

            byte byHired = massive.ReadByte();
            for (int i = 0; i < s_npcs.Length; ++i)
            {
                if ((byHired & (1 << i)) != 0)
                    Lists.AddRow(_npcs, null, Dec(_npcs.Items.Count), s_npcs[i]);
            }

            uint dwRequests = massive.ReadUInt32();
            for (uint i = 0; i < dwRequests; ++i)
            {
                byte byKind = massive.ReadByte();
                string guild = ReadText(massive);
                Lists.AddRow(_requests, null, Dec(_requests.Items.Count), byKind != 0 ? "Defense" : "Offense", guild);
            }
        }
    }
}
