using OpenVSRO.BSNet;
using OpenVSRO.ServerFramework;
using OpenVSRO.SMC.Core;
using OpenVSRO.SMC.UI;

namespace OpenVSRO.SMC.Plugins;

// Notice (SMPlugins\Notice.dll): the notices ("articles") the gateway shows at login (_Notice of
// the division DB). 0x7206 {BYTE content} queries them (massive 0xB206 {BYTE result, (BYTE 1,
// DWORD id, BYTE content, string subject, string article, timestamp)..., BYTE 0}); 0x7207 adds,
// 0x7208 deletes and 0x7209 edits one (answers 0xB207 / 0xB208 / 0xB209 {BYTE result}).
public sealed class Notice : PluginPage
{
    public const ushort MsgQueryArticleReq = 0x7206;
    public const ushort MsgAddArticleReq = 0x7207;
    public const ushort MsgDeleteArticleReq = 0x7208;
    public const ushort MsgEditArticleReq = 0x7209;
    public const ushort MsgQueryArticleAck = 0xB206;
    public const ushort MsgAddArticleAck = 0xB207;
    public const ushort MsgDeleteArticleAck = 0xB208;
    public const ushort MsgEditArticleAck = 0xB209;
    public const int SubjectMax = 80;
    public const int ArticleMax = 1024;

    public sealed record Article(uint ArticleId, byte ContentId, string Subject, string Text, SqlTimestamp EditDate);

    private readonly ComboBox _content;
    private readonly Button _query;
    private readonly TextBox _subject;
    private readonly TextBox _article;
    private readonly Button _cancel;
    private readonly Button _add;
    private readonly Button _update;
    private readonly ListView _list;
    private byte _byContentId;          // content of the last query
    private uint _dwArticleId;          // article of the selected row

    public override string Name => "Notice";

    public Notice(SmcContext context) : base(context)
    {
        RegisterMassiveHandler(MsgQueryArticleAck, OnQueryArticleAck);
        RegisterHandler(MsgAddArticleAck, msg => OnEditResult(msg, "add", true));
        RegisterHandler(MsgDeleteArticleAck, msg => OnEditResult(msg, "delete", false));
        RegisterHandler(MsgEditArticleAck, msg => OnEditResult(msg, "edit", true));

        // IDD_NOTICE (432 x 299)
        _content = D.Combo(this, 34, 7, 110, 361);
        _query = D.Button(this, "Query", 146, 7, 50, 13, (_, _) => OnQuery());
        _subject = D.Edit(this, 7, 139, 418, 14);
        _article = PluginUtil.Anchor(D.Edit(this, 7, 165, 418, 127, bMultiline: true));
        _article.AcceptsReturn = true;
        _cancel = D.Button(this, "Cancel", 273, 122, 50, 14, (_, _) => EndArticleEdit());
        _add = D.Button(this, "Add", 324, 122, 50, 14, (_, _) => OnAdd());
        _update = D.Button(this, "Update", 375, 122, 50, 14, (_, _) => OnUpdate());
        D.Label(this, "Content", 7, 9, 26, 8);
        _list = PluginUtil.Anchor(D.List(this, 7, 22, 418, 88, ("Subject", 500), ("EditDate", 250)),
                                  AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right);
        D.Label(this, "Subject", 7, 127, 25, 8);
        D.Label(this, "Article", 7, 154, 22, 8);
        _list.SelectedIndexChanged += (_, _) => OnSelected();
        _list.MouseUp += (_, e) =>
        {
            if (e.Button == MouseButtons.Right)
                ShowMenu(e.Location);
        };

        foreach (CertContent content in Arch.CurrentContents)
            AddComboItem(_content, $"[{content.Id}] {content.Name}", content);
        if (_content.Items.Count != 0)
            _content.SelectedIndex = 0;
        _subject.Enabled = false;
        _article.Enabled = false;
        _update.Enabled = false;
        _cancel.Enabled = false;
        _add.Enabled = false;
    }

    private void SendQueryArticle()
    {
        Msg msg = new(MsgQueryArticleReq);
        msg.WriteByte(_byContentId);
        Net.SendMsg(msg);
    }

    // The controls of the article edits back to their list state.
    private void EndArticleEdit()
    {
        _subject.Enabled = false;
        _article.Enabled = false;
        _update.Enabled = false;
        _cancel.Enabled = false;
        _add.Enabled = false;
        _query.Enabled = true;
        _list.Enabled = true;
    }

    private void OnQuery()
    {
        if (SelectedData(_content) is not CertContent content)
        {
            Warning("select content ..");
            return;
        }
        _byContentId = content.Id;
        SendQueryArticle();
        _query.Enabled = false;
        _list.Enabled = false;
    }

    private void OnQueryArticleAck(MassiveMsg msg)
    {
        _query.Enabled = true;
        _list.Enabled = true;
        if (msg.ReadByte() == 2)
        {
            Fatal("query article failed...");
            return;
        }
        _list.BeginUpdate();
        _list.Items.Clear();
        while (msg.ReadByte() != 0)
        {
            uint dwId = msg.ReadUInt32();
            byte byContent = msg.ReadByte();
            string subject = PluginUtil.ReadString(msg);
            string text = PluginUtil.ReadString(msg);
            SqlTimestamp editDate = SqlTimestamp.Read(msg);
            Article article = new(dwId, byContent, subject, text, editDate);
            Lists.AddRow(_list, article, subject, editDate.ToDateTime().ToString("G"));
        }
        _list.EndUpdate();
        Notify($"query article success : {_list.Items.Count}");
    }

    // The answer of an add, delete or edit {BYTE result}: success queries the articles again.
    private void OnEditResult(Msg msg, string what, bool bEndEdit)
    {
        if (msg.ReadByte() == 1)
        {
            Notify($"{what} article success");
            SendQueryArticle();
            _query.Enabled = false;
        }
        else
        {
            Fatal($"{what} article failed ....");
        }
        if (bEndEdit)
            EndArticleEdit();
    }

    private void OnSelected()
    {
        if (Lists.SelectedTag<Article>(_list) is not Article article)
            return;
        _dwArticleId = article.ArticleId;
        _subject.Text = article.Subject;
        _article.Text = article.Text;
    }

    // The list's menu: Add, and with a selected row Edit / Delete.
    private void ShowMenu(Point location)
    {
        ContextMenuStrip menu = new();
        menu.Items.Add("Add", null, (_, _) =>
        {
            _query.Enabled = false;
            _list.Enabled = false;
            _update.Enabled = false;
            _subject.Enabled = true;
            _article.Enabled = true;
            _cancel.Enabled = true;
            _add.Enabled = true;
            _subject.Text = string.Empty;
            _article.Text = string.Empty;
            _subject.Focus();
        });
        if (Lists.SelectedTag<Article>(_list) is Article article)
        {
            _dwArticleId = article.ArticleId;
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add($"Edit {article.Subject}", null, (_, _) =>
            {
                _query.Enabled = false;
                _list.Enabled = false;
                _add.Enabled = false;
                _subject.Enabled = true;
                _article.Enabled = true;
                _update.Enabled = true;
                _cancel.Enabled = true;
                _subject.Focus();
            });
            menu.Items.Add($"Delete {article.Subject}", null, (_, _) =>
            {
                if (!Ask("are you sure?", "notice"))
                    return;
                Msg msg = new(MsgDeleteArticleReq);
                msg.WriteUInt32(_dwArticleId);
                Net.SendMsg(msg);
            });
        }
        menu.Show(_list, location);
    }

    private bool CheckTexts(out string subject, out string article)
    {
        subject = _subject.Text;
        article = _article.Text;
        if (Ansi.Encoding.GetByteCount(subject) > SubjectMax)
        {
            Warning("subject text length must be under 80 bytes");
            return false;
        }
        if (Ansi.Encoding.GetByteCount(article) > ArticleMax)
        {
            Warning("article text length must be under 1024 bytes");
            return false;
        }
        return true;
    }

    private void OnUpdate()
    {
        if (!CheckTexts(out string subject, out string article))
            return;
        Msg msg = new(MsgEditArticleReq);
        msg.WriteUInt32(_dwArticleId);
        msg.WriteString(subject);
        msg.WriteString(article);
        Net.SendMsg(msg);
        _update.Enabled = false;
    }

    private void OnAdd()
    {
        if (!CheckTexts(out string subject, out string article))
            return;
        Msg msg = new(MsgAddArticleReq);
        msg.WriteByte(_byContentId);
        msg.WriteString(subject);
        msg.WriteString(article);
        Net.SendMsg(msg);
        _add.Enabled = false;
    }
}
