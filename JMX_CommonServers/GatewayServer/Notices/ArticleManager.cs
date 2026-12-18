using OpenVSRO.BSLib.DB;
using OpenVSRO.ServerFramework;

namespace OpenVSRO.GatewayServer;

// Notices ("articles") shown by the client at login, rows of exec _GetArticleData
// {BYTE type, char title[80], char text[1024], 16 bytes SQL timestamp} (0x461 bytes).
public sealed class Article
{
    public const int Size = 0x461;
    public const int TitleSize = 80;
    public const int TextSize = 1024;
    public const int TimeSize = 16;

    public byte Type;                       // 1 or 2, the client asks for one type
    public byte[] Title = [];               // bytes up to the first NUL
    public byte[] Text = [];
    public byte[] Time = new byte[TimeSize];    // sent as is

    public static Article FromRow(ReadOnlySpan<byte> row) => new()
    {
        Type = row[0],
        Title = CString(row.Slice(1, TitleSize)),
        Text = CString(row.Slice(1 + TitleSize, TextSize)),
        Time = row.Slice(1 + TitleSize + TextSize, TimeSize).ToArray(),
    };

    private static byte[] CString(ReadOnlySpan<byte> field)
    {
        int n = field.IndexOf((byte)0);
        return (n < 0 ? field : field[..n]).ToArray();
    }
}

public sealed class ArticleManager
{
    public static readonly ArticleManager Instance = new();

    private readonly object _lock = new();
    private List<Article> _articles = [];

    public int Count
    {
        get { lock (_lock) return _articles.Count; }
    }

    // A copy of the articles (for the window).
    public List<Article> Snapshot()
    {
        lock (_lock)
            return [.. _articles];
    }

    public void Clear()
    {
        lock (_lock)
            _articles = [];
    }

    public void Set(List<Article> articles)
    {
        lock (_lock)
            _articles = articles;
    }

    // BYTE count of the articles of the type, then per article WORD length + title, WORD
    // length + text, 16 bytes time. The count is one byte: only the first 255 articles of the
    // type are written.
    public void WriteArticles(MassiveMsg msg, byte byType)
    {
        List<Article> selected;
        lock (_lock)
            selected = _articles.Where(a => a.Type == byType).Take(255).ToList();
        msg.WriteByte((byte)selected.Count);
        foreach (Article article in selected)
        {
            msg.WriteUInt16((ushort)article.Title.Length);
            if ((ushort)article.Title.Length != 0)
                msg.Write(article.Title.AsSpan(0, (ushort)article.Title.Length));
            msg.WriteUInt16((ushort)article.Text.Length);
            if ((ushort)article.Text.Length != 0)
                msg.Write(article.Text.AsSpan(0, (ushort)article.Text.Length));
            msg.Write(article.Time);
        }
    }

    // CArticleManager_ReloadFromDB: replaces the notices with the rows of exec _GetArticleData.
    // False when the query fails (the notices are empty then).
    public static bool ReloadFromDB()
    {
        Instance.Clear();
        List<Article> articles = [];
        DBQuery query = new(GatewayData.GatewayDB, 0, Article.Size)
        {
            Trigger = q =>
            {
                if (!q.RowFetched)
                    Array.Clear(q.Buffer);
                else
                    articles.Add(Article.FromRow(q.Buffer.AsSpan(q.BufferOffset, Article.Size)));
                return true;
            },
        };
        if (query.ExecuteFormat("exec _GetArticleData") < 0)
        {
            Log.Printf(0x2000000, "article load failed !!");
            return false;
        }
        Instance.Set(articles);
        Log.Printf(0, $"article loaded : {articles.Count}");
        return true;
    }
}
