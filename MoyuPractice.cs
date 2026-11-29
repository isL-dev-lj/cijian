using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Media;
using System.Runtime.InteropServices;
using System.Speech.Synthesis;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyTitle("词间")]
[assembly: System.Reflection.AssemblyProduct("词间")]
[assembly: System.Reflection.AssemblyVersion("1.6.2.0")]
[assembly: System.Reflection.AssemblyFileVersion("1.6.2.0")]
[assembly: System.Reflection.AssemblyInformationalVersion("1.6.2-preview")]

internal static class Program
{
    internal const string AppName = "词间";
#if CIJIAN_STARTER
    internal const string ProfileDirectory = "MoyuPracticeStarter";
#else
    internal const string ProfileDirectory = "MoyuPractice";
#endif
    internal static readonly Icon AppIcon = LoadIcon();

    private static Icon LoadIcon()
    {
        using (var stream = typeof(Program).Assembly.GetManifestResourceStream("Cijian.ico"))
            return new Icon(stream);
    }

    [STAThread]
    private static int Main(string[] args)
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        if (args.Length == 4 && args[0] == "--install-update")
            return CijianUpdates.Apply(args[1], args[2], args[3]);
        if (args.Length == 2 && args[0] == "--test-update")
            return CijianUpdates.TestPackage(args[1]);
        if (args.Length == 2 && args[0] == "--cleanup-update")
            CijianUpdates.Cleanup(args[1]);
        if (args.Contains("--self-test"))
            return PracticeWindow.SelfTest(args.Length > 1 ? args[1] : null);
        if (args.Length == 2 && (args[0] == "--test-save-brush" || args[0] == "--test-resume-brush"))
            return PracticeWindow.TestBrushRestart(Path.GetFullPath(args[1]), args[0] == "--test-save-brush");
        bool firstInstance;
        using (var instance = new System.Threading.Mutex(true, "Local\\" + ProfileDirectory, out firstInstance))
        {
            if (!firstInstance) return 0;
            using (var context = new PracticeContext())
                Application.Run(context);
        }
        return 0;
    }

}

internal sealed class PracticeContext : ApplicationContext
{
    private readonly PracticeWindow window = new PracticeWindow();
    private readonly NotifyIcon tray = new NotifyIcon();
    private readonly Timer readingSync = new Timer { Interval = 30000 };
    private ManagementWindow management;

    public PracticeContext()
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add("打开练习", null, (sender, args) => window.Open());
        menu.Items.Add("管理练习", null, (sender, args) => OpenManagement());
        menu.Items.Add("软件更新", null, (sender, args) => ShowUpdates());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("退出", null, (sender, args) => ExitThread());
        tray.ContextMenuStrip = menu;
        tray.Icon = Program.AppIcon;
        tray.Text = Program.AppName;
        tray.Visible = true;
        tray.DoubleClick += (sender, args) => OpenManagement();
        window.InitializeShortcut();
        readingSync.Tick += (sender, args) => SyncReading();
        readingSync.Start();
        SyncReading();
        OpenManagement();
    }

    private void SyncReading()
    {
        if (window.Visible) return;
        if (window.ReceiveReadingBatches() && management != null && !management.IsDisposed)
            management.RefreshSettings();
    }

    private void OpenManagement()
    {
        if (window.Visible) window.ClosePopup();
        if (management == null || management.IsDisposed)
            management = new ManagementWindow(window, ShowUpdates);
        management.Show();
        if (management.WindowState == FormWindowState.Minimized)
            management.WindowState = FormWindowState.Normal;
        management.Activate();
    }

    private void ShowUpdates()
    {
        if (window.Visible) window.ClosePopup();
        if (CijianUpdates.ShowDialog()) ExitThread();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            readingSync.Dispose();
            tray.Visible = false;
            tray.ContextMenuStrip.Dispose();
            tray.Dispose();
            if (management != null) management.Dispose();
            window.Dispose();
        }
        base.Dispose(disposing);
    }
}

internal sealed class PracticeWindow : Form
{
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr handle, int id, uint modifiers, uint key);
    [DllImport("user32.dll")]
    private static extern bool UnregisterHotKey(IntPtr handle, int id);
    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr handle);

    private static readonly string[][] Words = {
        new[] { "account for", "/əˈkaʊnt fɔːr/", "解释；占（比例）" },
        new[] { "substantial", "/səbˈstænʃəl/", "大量的；重大的" },
        new[] { "consequence", "/ˈkɑːnsəkwens/", "后果；结果" },
        new[] { "take into account", "/teɪk ˈɪntu əˈkaʊnt/", "把……考虑在内" },
        new[] { "contribute", "/kənˈtrɪbjuːt/", "促成；贡献" },
        new[] { "in contrast", "/ɪn ˈkɑːntræst/", "相比之下" },
        new[] { "sustainable", "/səˈsteɪnəbəl/", "可持续的" },
        new[] { "evidence", "/ˈevɪdəns/", "证据；依据" },
        new[] { "assume", "/əˈsuːm/", "假定；承担" },
        new[] { "assess", "/əˈses/", "评估" },
        new[] { "allocate", "/ˈæləkeɪt/", "分配" },
        new[] { "emerge", "/ɪˈmɜːrdʒ/", "出现；显现" },
        new[] { "decline", "/dɪˈklaɪn/", "下降；婉拒" },
        new[] { "restrict", "/rɪˈstrɪkt/", "限制" },
        new[] { "imply", "/ɪmˈplaɪ/", "暗示；意味着" },
        new[] { "prevalent", "/ˈprevələnt/", "普遍存在的" },
        new[] { "ambiguous", "/æmˈbɪɡjuəs/", "含义不明确的" },
        new[] { "potential", "/pəˈtenʃəl/", "潜在的；潜力" },
        new[] { "reluctant", "/rɪˈlʌktənt/", "不情愿的" },
        new[] { "consistent", "/kənˈsɪstənt/", "一致的；持续的" },
        new[] { "incentive", "/ɪnˈsentɪv/", "激励；诱因" },
        new[] { "constraint", "/kənˈstreɪnt/", "限制；约束" },
        new[] { "perspective", "/pərˈspektɪv/", "视角；观点" },
        new[] { "feasible", "/ˈfiːzəbəl/", "可行的" },
        new[] { "enhance", "/ɪnˈhæns/", "提升；增强" },
        new[] { "prioritize", "/praɪˈɔːrətaɪz/", "优先处理" },
        new[] { "undermine", "/ˌʌndərˈmaɪn/", "削弱；损害" },
        new[] { "regulate", "/ˈreɡjəleɪt/", "监管；调节" },
        new[] { "intensify", "/ɪnˈtensɪfaɪ/", "加剧；加强" },
        new[] { "confront", "/kənˈfrʌnt/", "面对；直面" },
        new[] { "no longer", "/noʊ ˈlɔːŋɡər/", "不再" },
        new[] { "independent of", "/ˌɪndɪˈpendənt əv/", "独立于；不依赖" },
        new[] { "at odds with", "/ət ˈɑːdz wɪð/", "与……有分歧" },
        new[] { "give rise to", "/ɡɪv ˈraɪz tu/", "导致；引起" },
        new[] { "to some extent", "/tə səm ɪkˈstent/", "在某种程度上" },
        new[] { "be attributed to", "/bi əˈtrɪbjuːtɪd tu/", "被归因于" },
        new[] { "point out", "/pɔɪnt ˈaʊt/", "指出" },
        new[] { "rule out", "/ruːl ˈaʊt/", "排除" },
        new[] { "rely on", "/rɪˈlaɪ ɑːn/", "依赖；依靠" },
        new[] { "in the long run", "/ɪn ðə ˌlɔːŋ ˈrʌn/", "从长远来看" }
    };
    private static readonly string[][] Sentences = {
        new[] { "Small firms can no longer operate independently of major platforms", "", "小企业已无法脱离大型平台独立经营。" },
        new[] { "The report takes regional differences into account", "", "这份报告考虑了地区差异。" },
        new[] { "Online sales account for half of the total revenue", "", "线上销售占总收入的一半。" },
        new[] { "These findings do not rule out other explanations", "", "这些研究结果并未排除其他解释。" },
        new[] { "New rules may give rise to unexpected costs", "", "新规可能带来意想不到的成本。" },
        new[] { "The evidence is consistent with our initial assumption", "", "证据与我们最初的假设一致。" },
        new[] { "The two studies reach substantially different conclusions", "", "这两项研究得出了截然不同的结论。" },
        new[] { "The policy was designed to protect consumers and encourage competition", "", "这项政策旨在保护消费者并促进竞争。" },
        new[] { "A decline in demand does not necessarily imply a decline in quality", "", "需求下降并不一定意味着质量下降。" },
        new[] { "The change can be attributed in part to better public transport", "", "这一变化部分归因于公共交通的改善。" },
        new[] { "Students were reluctant to rely on a single source", "", "学生们不愿只依赖一个信息来源。" },
        new[] { "We need to assess whether the proposal is feasible", "", "我们需要评估这项提议是否可行。" },
        new[] { "Short-term savings may undermine progress in the long run", "", "短期节省的开支可能会妨碍长期进展。" },
        new[] { "Local governments allocate funds according to need", "", "地方政府按需求分配资金。" },
        new[] { "Greater flexibility can help employees manage competing demands", "", "更大的灵活性有助于员工应对相互冲突的要求。" },
        new[] { "Public attitudes may change as more evidence emerges", "", "随着更多证据出现，公众态度可能会改变。" },
        new[] { "Researchers point out that the sample was relatively small", "", "研究人员指出，这个样本相对较小。" },
        new[] { "The findings should be interpreted in the context of local conditions", "", "应结合当地情况解读这些研究结果。" },
        new[] { "In contrast the second approach requires less time and fewer resources", "", "相比之下，第二种方法所需的时间更短、资源更少。" },
        new[] { "The long-term consequences are still difficult to predict", "", "长期后果仍然难以预测。" }
    };
    private readonly string statePath;
    private readonly ComboBox mode = new ComboBox();
    private readonly Label status = new Label();
    private readonly TextBox input = new TextBox();
    private readonly CheckBox automatic = new CheckBox();
    private readonly Timer feedback = new Timer();
    private readonly Font spellingFont = new Font("Consolas", 15);
    private readonly Font queueFont = new Font("Microsoft YaHei UI", 10, FontStyle.Bold);
    private readonly Font smallFont = new Font("Microsoft YaHei UI", 9);
    private const int QueueLength = 5;
    private static readonly Color ContentSurface = Color.FromArgb(255, 255, 255);
    private static readonly Color ActiveSurface = Color.FromArgb(25, 25, 25);
    private enum Result { Pending, Incorrect, Correct }
    private Result result;
    private Point? dragStart;
    private Point dragWindowOrigin;
    private bool dragging;
    private bool wasMoved;
    private bool upgradeLegacySave;
    private bool playOnClick;
    private Rectangle familiarButton;
    private Rectangle undoButton;
    private Rectangle continueButton;
    private Rectangle revealButton;
    private readonly Rectangle[] recallButtons = new Rectangle[3];
    private Rectangle firstPronunciationLine;
    private Rectangle secondPronunciationLine;
    private Rectangle CloseButtonBounds { get { return new Rectangle(Width - 30, 8, 24, 30); } }
    private SpeechSynthesizer speech;
    private readonly System.Windows.Media.MediaPlayer onlineSpeech = new System.Windows.Media.MediaPlayer();
    private readonly Timer speechTimeout = new Timer { Interval = 4500 };
    private System.Net.WebClient speechRequest;
    private string speechFile;
    private int speechVersion;
    private SoundPlayer typingSound;
    private SoundPlayer correctSound;
    private SoundPlayer incorrectSound;
    public bool TypingSoundEnabled { get; private set; }
    private IntPtr previousWindow;
    private bool hotkeyRegistered;
    private bool usingAlternateHotkey;
    private bool updating;
    private int completed;
    private int brushed;
    private int sentencesCompleted;
    private int sentencesBrushed;
    private int graduateCompleted;
    private int graduateBrushed;
    private const int GraduateGroupSize = 50;
    private readonly Func<DateTime> today;
    private GraduateSchedule graduateSchedule;
    private int graduateSpelled;
    private readonly GraduateSchedule[] spellingSchedules = new GraduateSchedule[3];
    private static readonly Lazy<string[]> WordIds = new Lazy<string[]>(() => Words.Select(WordId).ToArray());
    private static readonly Lazy<string[]> SentenceIds = new Lazy<string[]>(() => Sentences.Select(WordId).ToArray());
    private bool backUpOldProgress;
    private System.Collections.Generic.Dictionary<string, ReadingVocabulary> readingWords =
        new System.Collections.Generic.Dictionary<string, ReadingVocabulary>();
    private string graduateUndo;
    private string revealedGraduateId;
    private string graduateUndoRevealedId;
    internal ReadingImportReceipt LatestAutomaticReading { get; private set; }
    private readonly System.Collections.Generic.HashSet<int> graduateFavorites =
        new System.Collections.Generic.HashSet<int>();
    private int[] graduateGroup;
    private int graduateGroupStart;
    private int graduateNext;
    private int GraduatePosition { get { return graduateCompleted % GraduateGroupSize; } }
    public enum Deck { Words, Sentences, Graduate }
    public Deck SelectedDeck { get; private set; }
    internal const int FollowMode = 0;
    internal const int MemoryMode = 1;
    internal const int BrowseMode = 2;
    public static readonly object[] ModeNames = { "跟打", "记忆", "刷词" };
    public int SelectedMode { get { return mode.SelectedIndex; } }
    // Keep the legacy on-disk IDs for memory and brush modes.
    private int StoredMode { get { return SelectedMode == FollowMode ? 0 : SelectedMode + 1; } }
    public bool AutomaticSpeech { get { return automatic.Checked; } }
    public string PracticeShortcut
    {
        get
        {
            if (!hotkeyRegistered) return "快捷键被占用，可从托盘打开练习";
            return (usingAlternateHotkey ? "Ctrl+Shift+F10" : "Ctrl+Shift+O") + " 呼出浮窗 · Esc 收起";
        }
    }
    internal GraduateSchedule GraduateLearning { get { return graduateSchedule; } }
    internal GraduateSchedule GraduateSpelling { get { return spellingSchedules[(int)Deck.Graduate]; } }
    internal GraduateSchedule SelectedSpelling { get { return spellingSchedules[(int)SelectedDeck]; } }
    internal DateTime PracticeToday { get { return today(); } }
    internal string SelectedPracticeProgress
    {
        get
        {
            if (UsingGraduateSchedule && GroupWaiting)
                return graduateSchedule.CanContinue ? "有词义补练" : "暂无词义补练";
            return UsingGraduateSchedule ? "第 " + graduateSchedule.Group + " 组 · 待练 " +
                graduateSchedule.PoolCount + " 词" : "已完成 " + CurrentCount.ToString("N0") + " 次";
        }
    }
    private bool UsingSentences { get { return SelectedDeck == Deck.Sentences; } }
    private bool UsingGraduate { get { return SelectedDeck == Deck.Graduate; } }
    private bool UsingGraduateSchedule { get { return UsingGraduate && SelectedMode == FollowMode; } }
    private bool UsingSpellingSchedule { get { return SelectedMode == MemoryMode; } }
    private bool CanMarkFamiliar { get { return UsingGraduateSchedule || (UsingSpellingSchedule && !UsingSentences); } }
    private GraduateSchedule ActiveSchedule
    {
        get { return UsingSpellingSchedule ? SelectedSpelling : UsingGraduateSchedule ? graduateSchedule : null; }
    }
    private bool GroupWaiting { get { var schedule = ActiveSchedule; return schedule != null && schedule.Waiting; } }
    private bool GraduateRecall { get { return UsingGraduateSchedule && graduateSchedule != null && graduateSchedule.IsRecall; } }
    private bool GraduateWaiting { get { return UsingGraduateSchedule && graduateSchedule.Waiting; } }
    private bool GraduateRevealed { get { return GraduateRecall && revealedGraduateId == graduateSchedule.Current; } }
    private bool NeedsMeaningReview(string id)
    {
        SpellingRating rating;
        return spellingRatings.TryGetValue("2." + id, out rating) && rating != SpellingRating.Remembered;
    }
    private static readonly Lazy<string[][]> GraduateWords = new Lazy<string[][]>(LoadGraduateWords);
    private static readonly Lazy<bool> HasLegacyBernHeadword = new Lazy<bool>(() =>
        GraduateWords.Value.Any(row => string.Equals(row[0], "berning", StringComparison.OrdinalIgnoreCase)));
    private static readonly Lazy<string[]> GraduateIds = new Lazy<string[]>(() =>
        GraduateWords.Value.Select(GraduateWordId).ToArray());
    private static readonly Lazy<System.Collections.Generic.Dictionary<string, int>> GraduateIndexById =
        new Lazy<System.Collections.Generic.Dictionary<string, int>>(() => GraduateIds.Value
            .Select((id, index) => new { id, index }).ToDictionary(item => item.id, item => item.index));
    private static readonly Lazy<string[]> RankedGraduateIds = new Lazy<string[]>(LoadRankedGraduateIds);
    private static readonly Lazy<bool> IsOriginalGraduateDeck = new Lazy<bool>(() =>
    {
        using (var stream = typeof(PracticeWindow).Assembly.GetManifestResourceStream("GraduateFrequency.tsv"))
        using (var sha = System.Security.Cryptography.SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "") ==
                "39E233D50C4FB2CA9F368ADDBC32ABA02DABB3FAF46D1417173030A2DCAB8CDB";
    });
    private string[][] CurrentDeck { get { return EntriesFor(SelectedDeck); } }
    private static string[][] EntriesFor(Deck deck)
    {
        return deck == Deck.Graduate ? GraduateWords.Value : (deck == Deck.Sentences ? Sentences : Words);
    }

    private static string WordId(string[] entry)
    {
        return EncodeWordId(entry[0]);
    }

    private static string GraduateWordId(string[] entry)
    {
        // The v9 vocabulary corrected this headword while keeping the original entry.
        if (string.Equals(entry[0], "Bern", StringComparison.OrdinalIgnoreCase) && !HasLegacyBernHeadword.Value)
            return EncodeWordId("berning");
        return WordId(entry);
    }

    private static string EncodeWordId(string word)
    {
        return Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(word.Trim().ToLowerInvariant()));
    }
    private int CompletedCount { get { return UsingSentences ? sentencesCompleted : completed; } }
    private bool IsBrushing { get { return mode.SelectedIndex == BrowseMode; } }
    private sealed class HintReview
    {
        public Deck Deck;
        public int WordIndex;
        public long DueAfter;
    }
    private readonly System.Collections.Generic.List<HintReview> hintReviews =
        new System.Collections.Generic.List<HintReview>();
    private bool usedHint;
    private bool spellingHintVisible;
    private enum SpellingRating { Remembered = 1, Unsure, Forgotten }
    private readonly System.Collections.Generic.Dictionary<string, SpellingRating> spellingRatings =
        new System.Collections.Generic.Dictionary<string, SpellingRating>();
    private int spellingErrors;
    private SpellingRating? lastSpellingRating;
    private string[] CurrentWord { get { return WordAt(0); } }
    private string[] WordAt(int offset)
    {
        var schedule = ActiveSchedule;
        if (schedule != null)
        {
            string id = offset == 0 ? schedule.Current : schedule.Preview(offset).LastOrDefault();
            if (id == null) return CurrentDeck[0];
            if (!UsingGraduate)
            {
                var ids = UsingSentences ? SentenceIds.Value : WordIds.Value;
                return CurrentDeck[Array.IndexOf(ids, id)];
            }
            ReadingVocabulary word;
            if (readingWords.TryGetValue(id, out word))
            {
                int index;
                return GraduateIndexById.Value.TryGetValue(id, out index)
                    ? new[] { GraduateWords.Value[index][0], GraduateWords.Value[index][1], word.Meaning }
                    : new[] { word.Word, "", word.Meaning };
            }
            return GraduateWords.Value[GraduateIndexById.Value[id]];
        }
        return CurrentDeck[WordIndexAt(offset)];
    }

    private GraduateSchedule CreateSpellingSchedule(Deck deck, string saved = null)
    {
        string[] ranked = deck == Deck.Graduate ? RankedGraduateIds.Value :
            deck == Deck.Sentences ? SentenceIds.Value : WordIds.Value;
        var schedule = new GraduateSchedule(ranked, today(), isFamiliarInOtherMode: deck == Deck.Graduate
            ? (Func<string, bool>)(id => graduateSchedule != null && graduateSchedule.IsManuallyFamiliar(id))
            : null);
        if (deck == Deck.Graduate)
            foreach (string id in readingWords.Keys) schedule.RegisterReading(id, false);
        if (saved != null && schedule.Restore(saved))
        {
            schedule.Refresh(today());
            return schedule;
        }

        int checkedCount = deck == Deck.Graduate ? graduateSpelled :
            deck == Deck.Sentences ? sentencesCompleted : completed;
        int start = checkedCount % ranked.Length;
        schedule.Initialize(new string[0], ranked.Skip(start).Concat(ranked.Take(start)).Take(GraduateSchedule.PoolTarget),
            checkedCount / GraduateSchedule.GroupLimit + 1);
        if (deck == Deck.Graduate)
        {
            foreach (string id in readingWords.Keys) schedule.RegisterReading(id, true);
            schedule.ReplanReading(false);
        }
        foreach (var hint in hintReviews.Where(item => item.Deck == deck))
            schedule.RestoreLegacyHint(deck == Deck.Graduate ? GraduateIdAt(hint.WordIndex) : ranked[hint.WordIndex]);
        return schedule;
    }

    private void InitializeSpellingSchedules(string[] lines)
    {
        for (int i = 0; i < spellingSchedules.Length; i++)
            spellingSchedules[i] = CreateSpellingSchedule((Deck)i,
                lines.Length > 32 + i && lines[32 + i].Length > 0 ? lines[32 + i] : null);
    }

    internal string ImportReadingWords(string path, bool automaticImport = false)
    {
        string batch = automaticImport ? Path.GetFileName(path) : null;
        var previousReceipt = LatestAutomaticReading;
        if (batch != null && previousReceipt != null && previousReceipt.Batch == batch)
            return previousReceipt.Summary;
        var inputWords = ReadingVocabulary.ReadExport(path);
        string activeSpelling = UsingGraduate && UsingSpellingSchedule ? GraduateSpelling.Current : null;
        bool preserveSpelling = activeSpelling != null && (input.TextLength > 0 || usedHint || result != Result.Pending || Visible);
        var previous = readingWords;
        readingWords = new System.Collections.Generic.Dictionary<string, ReadingVocabulary>(previous);
        string saved = graduateSchedule.Serialize();
        string savedSpelling = GraduateSpelling.Serialize();
        var prioritized = new System.Collections.Generic.HashSet<string>();
        int boosted = 0, added = 0, merged = 0;
        foreach (var word in inputWords)
        {
            string id = GraduateWordId(new[] { word.Word });
            bool builtIn = GraduateIndexById.Value.ContainsKey(id) || Words.Any(entry => WordId(entry) == id);
            ReadingVocabulary prior;
            if (readingWords.TryGetValue(id, out prior))
            {
                if (!prior.KnowsMeaning(word.Meaning))
                {
                    word.Sentence = prior.Sentence;
                    word.Examples = prior.Examples;
                    word.Contexts = (prior.Contexts ?? new string[0]).Concat(new[] { prior.Meaning })
                        .Distinct().ToArray();
                    readingWords[id] = word;
                    prioritized.Add(id);
                }
                merged++;
            }
            else
            {
                readingWords.Add(id, word);
                prioritized.Add(id);
                if (builtIn) boosted++; else added++;
            }
        }
        string oldUndo = graduateUndo, oldUndoRevealed = graduateUndoRevealedId;
        foreach (string id in readingWords.Keys.Where(prioritized.Contains))
        {
            graduateSchedule.RegisterReading(id, false);
            GraduateSpelling.RegisterReading(id, true);
        }
        if (prioritized.Count != 0)
        {
            if (!preserveSpelling) GraduateSpelling.Refresh(today());
            GraduateSpelling.ReplanReading(preserveSpelling);
            if (oldUndo != null)
            {
                var beforeAnswer = new GraduateSchedule(RankedGraduateIds.Value, today(), NeedsMeaningReview);
                foreach (string id in readingWords.Keys) beforeAnswer.RegisterReading(id, false);
                if (beforeAnswer.Restore(oldUndo))
                {
                    graduateUndo = beforeAnswer.Serialize();
                }
                else graduateUndo = graduateUndoRevealedId = null;
            }
        }
        var details = new ReadingImportReceipt(batch, DateTime.UtcNow, boosted, added, merged);
        if (automaticImport) LatestAutomaticReading = details;
        if (!SaveProgress())
        {
            readingWords = previous;
            graduateSchedule = new GraduateSchedule(RankedGraduateIds.Value, today(), NeedsMeaningReview);
            foreach (string id in readingWords.Keys) graduateSchedule.RegisterReading(id, false);
            graduateSchedule.Restore(saved);
            spellingSchedules[(int)Deck.Graduate] = CreateSpellingSchedule(Deck.Graduate, savedSpelling);
            graduateUndo = oldUndo;
            graduateUndoRevealedId = oldUndoRevealed;
            LatestAutomaticReading = previousReceipt;
            throw new IOException("生词未保存，请检查词间进度文件是否可写。");
        }
        if (UsingGraduate && UsingSpellingSchedule && prioritized.Count != 0 &&
            (!preserveSpelling || activeSpelling != GraduateSpelling.Current))
            ShowWord(false);
        return details.Summary;
    }

    internal bool ReceiveReadingBatches(string directory = null)
    {
        bool changed = false;
        try
        {
            if (directory == null)
            {
                string config = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Cijian.ReadingInbox.txt");
                if (!File.Exists(config)) return false;
                directory = File.ReadAllText(config).Trim();
                if (directory.Length == 0 || !Path.IsPathRooted(directory)) return false;
            }
            if (!Directory.Exists(directory)) return false;
            var files = Directory.GetFiles(directory, "cijian-*.json");
            foreach (string file in files.OrderBy(path => path, StringComparer.Ordinal))
            {
                string receipt = file + ".imported";
                if (File.Exists(receipt)) continue;
                string summary;
                try { summary = ImportReadingWords(file, automaticImport: true); }
                catch (IOException) { continue; }
                catch (UnauthorizedAccessException) { continue; }
                catch (ArgumentException) { continue; }
                catch (InvalidOperationException) { continue; }
                catch (InvalidDataException) { continue; }
                changed = true;
                try
                {
                    string pending = receipt + ".tmp";
                    File.WriteAllText(pending, summary);
                    File.Move(pending, receipt);
                }
                // Keep the saved receipt for this batch until its marker can be written.
                catch (IOException) { break; }
                catch (UnauthorizedAccessException) { break; }
            }
            if (LatestAutomaticReading == null)
            {
                LatestAutomaticReading = files.Select(ReadingImportReceipt.FromMarker)
                    .Where(receipt => receipt != null).OrderByDescending(receipt => receipt.ReceivedAt).FirstOrDefault();
                if (LatestAutomaticReading != null)
                {
                    changed = true;
                    SaveProgress();
                }
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        catch (ArgumentException) { }
        return changed;
    }

    private int WordIndexAt(int offset)
    {
        var deck = CurrentDeck;
        int count = CurrentCount;
        return (count % deck.Length + offset) % deck.Length;
    }

    private string ScheduledProgress
    {
        get { return "第 " + ActiveSchedule.Group + " 组 · 已练 " + ActiveSchedule.Answered +
            " 题 · 待练 " + ActiveSchedule.PoolCount + " 词"; }
    }

    private string GraduateGroupSummary
    {
        get
        {
            var schedule = ActiveSchedule;
            if (schedule.Answered == 0) return "今天的题已练完";
            if (!schedule.GroupCountsKnown) return "本组完成 " + schedule.Answered + " 题";
            int retries = schedule.GroupRetries;
            if (retries == schedule.Answered) return "本组完成 " + retries + " 次返场";
            return "本组完成 " + (schedule.Answered - retries) + (UsingSentences ? " 句" : " 词") +
                (retries == 0 ? "" : " · 返场 " + retries + " 次");
        }
    }

    private void InitializeGraduateSchedule()
    {
        if (graduateSchedule != null) return;
        graduateSchedule = new GraduateSchedule(RankedGraduateIds.Value, today(), NeedsMeaningReview);
        var seen = GraduateIds.Value.Take(Math.Min(graduateGroupStart, GraduateIds.Value.Length))
            .Concat((graduateGroup ?? new int[0]).Take(GraduatePosition).Where(i => i >= 0).Select(GraduateIdAt));
        var upcoming = graduateGroup == null
            ? GraduateIds.Value.Skip(Math.Min(graduateCompleted, GraduateIds.Value.Length))
                .Take(graduateCompleted == 0 ? 0 : GraduateSchedule.PoolTarget)
            : graduateGroup.Skip(GraduatePosition).Where(i => i >= 0).Select(GraduateIdAt);
        graduateSchedule.Initialize(seen, upcoming, graduateCompleted / GraduateGroupSize + 1);
        foreach (string id in readingWords.Keys) graduateSchedule.RegisterReading(id, false);
        graduateSchedule.ReplanSupplement();
    }

    private void MarkGraduateFamiliar()
    {
        if (!UsingGraduateSchedule || result != Result.Pending || GraduateWaiting) return;
        CompleteGraduateWord(GraduateSchedule.Recall.Remembered, true);
    }

    private void MarkSpellingFamiliar()
    {
        if (GroupWaiting || result == Result.Correct) return;
        lastSpellingRating = null;
        CompleteSpellingWord(SpellingRating.Remembered, familiar: true);
        ShowWord(false);
        if (!SaveProgress()) return;
        if (!GroupWaiting) SetStatus("已标熟 · 已移出复习队列", isError: false);
        if (Visible && automatic.Checked) Speak();
    }

    private void UndoGraduateAnswer()
    {
        if (!UsingGraduateSchedule || result != Result.Pending || graduateUndo == null) return;
        string current = graduateSchedule.Serialize(), undo = graduateUndo;
        string currentRevealed = revealedGraduateId, undoRevealed = graduateUndoRevealedId;
        int completedBeforeUndo = graduateCompleted;
        int familiarBeforeUndo = graduateSchedule.ManuallyFamiliarCount;
        if (!graduateSchedule.Restore(graduateUndo)) return;
        graduateSchedule.ReplanSupplement();
        bool restoredFamiliarWord = graduateSchedule.ManuallyFamiliarCount != familiarBeforeUndo;
        if (restoredFamiliarWord) GraduateSpelling.ReplanFamiliar();
        graduateUndo = graduateUndoRevealedId = null;
        revealedGraduateId = undoRevealed;
        graduateCompleted = Math.Max(0, graduateCompleted - 1);
        graduateSchedule.Refresh(today());
        ShowWord(false);
        if (!SaveProgress())
        {
            graduateSchedule.Restore(current);
            if (restoredFamiliarWord) GraduateSpelling.ReplanFamiliar();
            graduateUndo = undo;
            graduateUndoRevealedId = undoRevealed;
            revealedGraduateId = currentRevealed;
            graduateCompleted = completedBeforeUndo;
            ShowWord(false);
            SetStatus("撤销未保存，请重试");
        }
    }

    private void ContinueGraduate()
    {
        var schedule = ActiveSchedule;
        if (schedule.Refresh(today()) && UsingGraduateSchedule) graduateSchedule.ReplanSupplement();
        if (!schedule.Continue()) return;
        lastSpellingRating = null;
        ShowWord(true);
        SaveProgress();
    }

    private void PrepareMeaningReview()
    {
        if (!UsingGraduateSchedule) return;
        if (graduateSchedule.Refresh(today())) graduateSchedule.ReplanSupplement();
        if (graduateSchedule.Waiting && graduateSchedule.CanContinue) graduateSchedule.Continue();
    }

    private void RevealGraduateRecall()
    {
        if (!GraduateRecall || GraduateRevealed) return;
        revealedGraduateId = graduateSchedule.Current;
        SetStatus();
        SaveProgress();
    }

    private void CompleteGraduateWord(GraduateSchedule.Recall recall, bool familiar = false, bool allowSpeech = true)
    {
        if (graduateSchedule.Current == null) return;
        string beforeAnswer = graduateSchedule.Serialize();
        if (!graduateSchedule.Answer(recall, familiar)) return;
        graduateUndo = beforeAnswer;
        graduateUndoRevealedId = revealedGraduateId;
        revealedGraduateId = null;
        graduateCompleted++;
        graduateSchedule.Refresh(today());
        if (familiar) GraduateSpelling.ReplanFamiliar();
        ShowWord(false);
        if (SaveProgress() && familiar && !GroupWaiting)
            SetStatus("已标熟 · 已移出复习队列", isError: false);
        if (allowSpeech && Visible && automatic.Checked) Speak();
    }
    private int CurrentCount
    {
        get
        {
            if (UsingGraduate) return IsBrushing ? graduateBrushed : UsingGraduateSchedule ? graduateCompleted : graduateSpelled;
            if (UsingSentences) return IsBrushing ? sentencesBrushed : sentencesCompleted;
            return IsBrushing ? brushed : completed;
        }
    }

    private static readonly System.Collections.Generic.Dictionary<string, string> GraduateGlossCorrections =
        new System.Collections.Generic.Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "be", "v. 是；在；存在。作助动词构成进行时或被动语态。" },
            { "do", "v. 做；进行；完成。作助动词构成疑问、否定或强调。" },
            { "use", "v. 使用；利用。n. 使用；用途；用法。" },
            { "write", "v. 写；写信；撰写。" },
            { "accord", "n. 协议；一致。v. 给予；与……一致。in accordance with 按照。" },
            { "number", "n. 数字；数量；号码。v. 编号；总计。a number of 许多。" },
            { "mean", "v. 意味着；意思是；打算。adj. 刻薄的；吝啬的；平均的。n. 平均值。" },
            { "pay", "v. 支付；偿还；值得。n. 工资；薪酬。pay attention to 注意。" },
            { "rule", "n. 规则；规定。v. 统治；裁定。rule out 排除。" },
            { "seem", "v. 似乎；好像。seem to do 似乎做……；it seems that… 似乎……。" },
            { "term", "n. 术语；期限；学期；任期；条件（常用复数）。v. 把……称为。in terms of 就……而言。" },
            { "account", "n. 账户；账目；叙述。v. 解释；占（见 account for）；认为。take into account 把……考虑在内。" },
            { "ai", "abbr. artificial intelligence，人工智能。" },
            { "suggest", "v. 建议；提出；表明；暗示。suggest doing 建议做某事。" },
            { "lose", "v. 失去；丢失；输掉。lose one's job 失业；lose weight 减重。" },
            { "rat", "n. 大鼠；老鼠。口语可指卑鄙的人或告密者。" },
            { "concern", "n. 担忧；关切；关切的事。v. 涉及；使担心。" },
            { "support", "v. 支持；支撑；供养；为观点提供证据。n. 支持；支撑。" },
            { "group", "n. 组；群体。v. 分组；聚集。" },
            { "parent", "n. 父亲或母亲；母体。parent company 母公司。" },
            { "power", "n. 力量；权力；能力；电力；功率；幂。v. 给……提供动力。" },
            { "publish", "v. 出版；发表；公布。publish a study 发表一项研究。" },
            { "digital", "adj. 数字的；数码的。" },
            { "call", "v. 打电话；呼叫；称呼；叫作。n. 电话；呼吁。call for 要求；需要。" },
            { "live", "v. 居住；生活；活着。adj. 活的；现场直播的。adv. 以直播方式。" },
            { "industry", "n. 行业；产业；工业；勤奋。" },
            { "list", "n. 清单；名单。v. 列出；把……列入名单。" },
            { "name", "n. 名字；名称；名声。v. 命名；说出名字；提名。" },
            { "report", "n. 报告；报道。v. 报告；报道；汇报；报到。" },
            { "spend", "v. 花费；度过。spend time doing 花时间做某事。n. 支出（尤用于商业）。" },
            { "tax", "n. 税；税款。v. 征税；使承受压力。" },
            { "price", "n. 价格；代价。v. 给……定价。" },
            { "age", "n. 年龄；时代；很长一段时间。v. 变老；使老化。" },
            { "design", "v. 设计；规划。n. 设计；图样。be designed to do 旨在做……" },
            { "limit", "n. 限度；上限；界限。v. 限制；限定。" },
            { "online", "adj. 在线的；通过网络提供的。adv. 在网上；在线。" },
            { "record", "n. 记录；纪录；档案；唱片。v. 记录；录音；录像。" },
            { "test", "n. 测试；试验；检验。v. 测试；检验；考验。" },
            { "advertise", "v. 做广告；宣传；登广告招聘。advertise for 登广告征求。" },
            { "train", "n. 火车；一连串。v. 训练；培训；接受训练。" },
            { "tend", "v. 倾向于；往往会；照料。tend to do 往往会做某事。" },
            { "happen", "v. 发生；碰巧。happen to do 碰巧做某事。" },
            { "ceo", "abbr. chief executive officer，首席执行官。" },
            { "park", "n. 公园；园区。v. 停车；停放。" },
            { "unite", "v. 联合；团结；统一。" },
            { "desire", "n. 愿望；渴望。v. 渴望；想要。" },
            { "tech", "n. 技术；科技行业（technology 的简称）。" },
            { "draw", "v. 画；拉；吸引；得出；抽取。n. 平局；抽签。draw a conclusion 得出结论。" },
            { "lack", "n. 缺乏；不足。v. 缺乏；缺少。" },
            { "graduate", "n. 毕业生。v. 毕业。adj. 研究生阶段的。" },
            { "sometimes", "adv. 有时；偶尔。" }
        };

    private static string[] LoadRankedGraduateIds()
    {
        var bands = new System.Collections.Generic.Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        using (var stream = typeof(PracticeWindow).Assembly.GetManifestResourceStream("GraduateRanks.txt"))
        {
            if (stream != null)
            {
                using (var reader = new StreamReader(stream))
                {
                    string line;
                    int rank = 0;
                    while ((line = reader.ReadLine()) != null)
                    {
                        string word = line.Trim();
                        if (word.Length == 0 || bands.ContainsKey(word)) continue;
                        rank++;
                        bands.Add(word, rank <= 2000 ? 0 : rank <= 5000 ? 1 : 2);
                    }
                }
            }
        }
        return GraduateWords.Value.Select((entry, index) => new { entry, id = GraduateIds.Value[index] })
            .OrderBy(item =>
            {
                int band;
                return bands.TryGetValue(item.entry[0], out band) ? band : 2;
            }).Select(item => item.id).ToArray();
    }

    private static string[][] LoadGraduateWords()
    {
        using (var reader = new StreamReader(typeof(PracticeWindow).Assembly.GetManifestResourceStream("GraduateFrequency.tsv")))
        {
            var words = new System.Collections.Generic.List<string[]>();
            string line;
            while ((line = reader.ReadLine()) != null)
            {
                int tab = line.IndexOf('\t');
                if (tab > 0 && tab < line.Length - 1)
                {
                    string word = line.Substring(0, tab);
                    string gloss = line.Substring(tab + 1);
                    string correction;
                    if (IsOriginalGraduateDeck.Value && GraduateGlossCorrections.TryGetValue(word, out correction))
                        gloss = correction;
                    words.Add(new[] { word, "", gloss });
                }
            }
            return words.ToArray();
        }
    }
    private string Answer { get { return CurrentWord[0]; } }

    public PracticeWindow(string path = null, Func<DateTime> clock = null)
    {
        today = clock ?? (() => DateTime.Today);
        statePath = path ?? Path.Combine(Environment.GetFolderPath(
            Environment.SpecialFolder.LocalApplicationData), Program.ProfileDirectory, "progress.txt");
        backUpOldProgress = path == null;
        int savedMode;
        bool speakAutomatically;
        LoadProgress(out savedMode, out speakAutomatically);
        InitializeGraduateSchedule();
        if (GraduateSpelling == null) InitializeSpellingSchedules(new string[0]);

        Text = Program.AppName;
        Icon = Program.AppIcon;
        Font = new Font("Microsoft YaHei UI", 10);
        ClientSize = new Size(640, DeckHeight);
        AutoScaleMode = AutoScaleMode.Dpi;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        TopMost = true;
        BackColor = Color.FromArgb(248, 249, 247);
        Opacity = 0.88;
        DoubleBuffered = true;
        KeyPreview = true;

        mode.DropDownStyle = ComboBoxStyle.DropDownList;
        mode.Items.AddRange(ModeNames);
        mode.SelectedIndex = savedMode;
        mode.SelectedIndexChanged += (sender, args) =>
        {
            lastSpellingRating = null;
            PrepareMeaningReview();
            ShowWord(false);
            SaveProgress();
            if (Visible) FocusInput();
        };

        automatic.Text = "自动朗读";
        automatic.Checked = speakAutomatically;
        automatic.CheckedChanged += (sender, args) =>
        {
            SaveProgress();
            if (automatic.Checked && Visible) Speak();
            if (!automatic.Checked) StopSpeech();
            if (Visible) FocusInput();
        };
        input.Bounds = new Rectangle(-100, -100, 80, 22);
        input.ImeMode = ImeMode.Disable;
        input.ShortcutsEnabled = false;
        input.AccessibleName = "输入英文";
        input.TextChanged += (sender, args) => CheckInput();
        input.KeyDown += (sender, args) =>
        {
            if (result != Result.Pending || args.KeyCode == Keys.Left || args.KeyCode == Keys.Right ||
                args.KeyCode == Keys.Home || args.KeyCode == Keys.End)
                args.SuppressKeyPress = true;
        };
        Controls.Add(input);
        feedback.Tick += (sender, args) => FinishFeedback();
        speechTimeout.Tick += (sender, args) =>
        {
            StopSpeech();
            if (Visible) SpeakLocally();
        };
        onlineSpeech.MediaOpened += (sender, args) => speechTimeout.Stop();
        onlineSpeech.MediaEnded += (sender, args) => StopSpeech();
        onlineSpeech.MediaFailed += (sender, args) =>
        {
            if (speechFile != null && Visible)
            {
                StopSpeech();
                SpeakLocally();
            }
        };
        ShowWord(false);
        if (upgradeLegacySave) SaveProgress();
    }

    public void InitializeShortcut()
    {
        if (!IsHandleCreated) CreateHandle();
    }

    public void SelectMode(int index)
    {
        if (mode.SelectedIndex == index) return;
        if (result != Result.Pending) FinishFeedback();
        mode.SelectedIndex = index;
    }

    private int DeckHeight { get { return UsingGraduate ? 160 : (UsingSentences ? 140 : 112); } }

    public void SelectDeck(Deck deck)
    {
        if (SelectedDeck != deck)
        {
            if (result != Result.Pending) FinishFeedback();
            SelectedDeck = deck;
            lastSpellingRating = null;
            ClientSize = new Size(ClientSize.Width, DeckHeight);
            PrepareMeaningReview();
            ShowWord(false);
            SaveProgress();
        }
    }

    public void SetAutomaticSpeech(bool enabled) { automatic.Checked = enabled; }

    public void SetTypingSound(bool enabled)
    {
        TypingSoundEnabled = enabled;
        SaveProgress();
    }

    private void PlayTypingSound()
    {
        PlaySound(ref typingSound, "TypingClick.wav");
    }

    private void PlaySound(ref SoundPlayer player, string resource)
    {
        if (!TypingSoundEnabled) return;
        try
        {
            if (player == null)
            {
                player = new SoundPlayer(typeof(PracticeWindow).Assembly.GetManifestResourceStream(resource));
                player.Load();
            }
            player.Play();
        }
        catch (InvalidOperationException) { }
    }

    private static GraphicsPath RoundedShape(Rectangle bounds, int diameter)
    {
        var shape = new GraphicsPath();
        shape.AddArc(bounds.X, bounds.Y, diameter, diameter, 180, 90);
        shape.AddArc(bounds.Right - diameter, bounds.Y, diameter, diameter, 270, 90);
        shape.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
        shape.AddArc(bounds.X, bounds.Bottom - diameter, diameter, diameter, 90, 90);
        shape.CloseFigure();
        return shape;
    }

    protected override void OnSizeChanged(EventArgs args)
    {
        base.OnSizeChanged(args);
        if (Width < 24 || Height < 24) return;
        using (var outline = RoundedShape(ClientRectangle, 24))
            Region = new Region(outline);
    }

    private static void FillPill(Graphics graphics, Rectangle bounds, Color color)
    {
        using (var shape = RoundedShape(bounds, 16))
        using (var brush = new SolidBrush(color))
            graphics.FillPath(brush, shape);
    }

    private void DrawText(Graphics graphics, string value, Font font, Rectangle box, Color color)
    {
        TextRenderer.DrawText(graphics, value, font, box, color,
            TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter |
            TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }

    private int TextWidth(Graphics graphics, string value, Font font)
    {
        // Measuring a trailing sentinel preserves spacing for a typed phrase.
        return TextRenderer.MeasureText(graphics, value + "|", font, Size.Empty, TextFormatFlags.NoPadding).Width -
            TextRenderer.MeasureText(graphics, "|", font, Size.Empty, TextFormatFlags.NoPadding).Width;
    }

    protected override void OnPaint(PaintEventArgs args)
    {
        base.OnPaint(args);
        Graphics graphics = args.Graphics;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        Color ink = Color.FromArgb(48, 55, 53);
        Color muted = Color.FromArgb(89, 98, 94);
        string ghost = GraduateRecall ? Answer : Mask(Answer, mode.SelectedIndex);
        string inputGuide = spellingHintVisible ? Answer : ghost;
        string typed = input.Text;
        DrawText(graphics, "×", smallFont, CloseButtonBounds, muted);
        firstPronunciationLine = Rectangle.Empty;
        secondPronunciationLine = Rectangle.Empty;
        familiarButton = undoButton = continueButton = revealButton = Rectangle.Empty;
        Array.Clear(recallButtons, 0, recallButtons.Length);
        var schedule = ActiveSchedule;
        if (schedule != null)
        {
            if (UsingGraduateSchedule && graduateUndo != null)
            {
                undoButton = new Rectangle(Width - 152, 10, 55, 27);
                DrawGraduateButton(graphics, undoButton, "撤销", ink);
            }
            if (GroupWaiting)
            {
                int headingTop = UsingGraduate || UsingSentences ? 42 : 22;
                int actionTop = UsingGraduate ? 80 : UsingSentences ? 75 : 50;
                bool meaningDone = UsingGraduateSchedule && !schedule.CanContinue;
                string summary = meaningDone ? "暂无待补练的词" : GraduateGroupSummary;
                DrawText(graphics, summary, queueFont, new Rectangle(20, headingTop, Width - 40, 28), ink);
                if (schedule.CanContinue)
                {
                    continueButton = new Rectangle(20, actionTop, 126, UsingGraduate ? 34 : 28);
                    DrawGraduateButton(graphics, continueButton, "继续 · Enter", ink);
                }
                else if (meaningDone)
                    DrawText(graphics, "在记忆模式中拼写评为「模糊」或「忘了」的词会在这里补练。",
                        smallFont, new Rectangle(20, actionTop, Width - 40, 28), muted);
                else if (schedule.Answered > 0)
                    DrawText(graphics, "今天的题已练完", smallFont, new Rectangle(20, actionTop, Width - 40, 28), muted);
                DrawStatus(graphics, UsingGraduate ? 132 : UsingSentences ? 111 : 83);
                return;
            }
            if (UsingGraduateSchedule)
            {
                familiarButton = new Rectangle(Width - 90, 10, 55, 27);
                DrawGraduateButton(graphics, familiarButton, "标熟", ink);
            }
        }
        if (UsingSentences)
        {
            int split = SentenceLineBreak(graphics, inputGuide);
            firstPronunciationLine = PronunciationBounds(graphics, inputGuide.Substring(0, split), 10);
            DrawSpellingLine(graphics, inputGuide, typed, 0, split, 10, Width - 100, ink, muted);
            if (split < inputGuide.Length)
            {
                secondPronunciationLine = PronunciationBounds(graphics, inputGuide.Substring(split), 39);
                DrawSpellingLine(graphics, inputGuide, typed, split, inputGuide.Length, 39, Width - 40, ink, muted);
            }
            var strip = new Rectangle(12, 76, Width - 24, 32);
            FillPill(graphics, strip, ContentSurface);
            int activeWidth = Math.Min(strip.Width - 8, TextWidth(graphics, CurrentWord[2], queueFont) + 24);
            var active = new Rectangle(strip.X + 4, strip.Y + 3, activeWidth, strip.Height - 6);
            FillPill(graphics, active, ActiveSurface);
            DrawText(graphics, CurrentWord[2], queueFont, Rectangle.Inflate(active, -10, 0), Color.White);
            DrawStatus(graphics, 111);
            return;
        }
        firstPronunciationLine = PronunciationBounds(graphics, inputGuide, 10);
        DrawSpellingLine(graphics, inputGuide, typed, 0, inputGuide.Length, 10,
            spellingHintVisible ? CloseButtonBounds.Left - 24 : 410, ink, muted);
        int ipaLeft = 32 + Math.Max(TextWidth(graphics, typed, spellingFont), TextWidth(graphics, inputGuide, spellingFont));
        if (ipaLeft < Width - 80)
            DrawText(graphics, CurrentWord[1], smallFont, new Rectangle(ipaLeft, 11, Width - ipaLeft - 80, 28), muted);
        DrawWordQueue(graphics, ghost, ink);
        if (UsingGraduate)
        {
            FillPill(graphics, new Rectangle(12, 82, Width - 24, 47), ContentSurface);
            if (GraduateRecall && !GraduateRevealed)
            {
                revealButton = new Rectangle(20, 88, Width - 40, 35);
                DrawText(graphics, "看英文想中文，按空格或点击核对释义", queueFont, revealButton, ink);
            }
            else
            {
                TextRenderer.DrawText(graphics, CurrentWord[2], smallFont,
                    new Rectangle(21, 86, Width - 42, 40), ink,
                    TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis);
            }
            if (GraduateRevealed)
            {
                string[] labels = { "1 记得", "2 模糊", "3 忘了" };
                for (int i = 0; i < labels.Length; i++)
                {
                    recallButtons[i] = new Rectangle(20 + 105 * i, 130, 96, 26);
                    DrawGraduateButton(graphics, recallButtons[i], labels[i], ink);
                }
                return;
            }
        }
        DrawStatus(graphics, UsingGraduate ? 132 : 83);
    }

    private void DrawGraduateButton(Graphics graphics, Rectangle bounds, string label, Color ink)
    {
        FillPill(graphics, bounds, ContentSurface);
        DrawText(graphics, label, smallFont, Rectangle.Inflate(bounds, -6, 0), ink);
    }

    private void DrawStatus(Graphics graphics, int top)
    {
        if (status.ForeColor == Color.Firebrick)
            FillPill(graphics, new Rectangle(12, top, Width - 24, 23), ContentSurface);
        DrawText(graphics, status.Text, smallFont,
            new Rectangle(20, top, Width - 40, 23), status.ForeColor);
    }

    private int SentenceLineBreak(Graphics graphics, string ghost)
    {
        int available = Width - 100;
        if (TextWidth(graphics, ghost, spellingFont) <= available) return ghost.Length;
        int split = ghost.LastIndexOf(' ');
        while (split > 0 && TextWidth(graphics, ghost.Substring(0, split), spellingFont) > available)
            split = ghost.LastIndexOf(' ', split - 1);
        return split > 0 ? split + 1 : ghost.Length;
    }

    private Rectangle PronunciationBounds(Graphics graphics, string spelling, int top)
    {
        return new Rectangle(15, top, Math.Max(22, TextWidth(graphics, spelling, spellingFont) + 10), 28);
    }

    private bool IsPronunciationPoint(Point point)
    {
        return firstPronunciationLine.Contains(point) || secondPronunciationLine.Contains(point);
    }

    private void DrawSpellingLine(Graphics graphics, string ghost, string answerInput,
        int start, int end, int y, int width, Color ink, Color muted)
    {
        bool lastLine = end == ghost.Length;
        string typed = answerInput.Length <= start ? "" :
            answerInput.Substring(start, (lastLine ? answerInput.Length : Math.Min(end, answerInput.Length)) - start);
        string lineHint = ghost.Substring(start, end - start);
        int remainingStart = Math.Min(typed.Length, lineHint.Length);
        string remainder = lineHint.Substring(remainingStart);
        int x = 20;
        int typedWidth = TextWidth(graphics, typed, spellingFont);
        int hintWidth = Math.Max(1, width - typedWidth);
        int measured = spellingHintVisible ? TextWidth(graphics, remainder, spellingFont) : 0;
        if (measured > hintWidth)
        {
            using (var font = new Font(spellingFont.FontFamily,
                Math.Max(1, spellingFont.Size * hintWidth / (measured + 1))))
                DrawText(graphics, remainder, font, new Rectangle(x + typedWidth, y, hintWidth, 28), muted);
        }
        else
            DrawText(graphics, remainder, spellingFont, new Rectangle(x + typedWidth, y, hintWidth, 28), muted);
        int matching = Math.Max(0, Math.Min(typed.Length, MatchingPrefixLength(answerInput) - start));
        int matchingWidth = TextWidth(graphics, typed.Substring(0, matching), spellingFont);
        Color green = Color.FromArgb(29, 116, 78);
        DrawText(graphics, typed.Substring(0, matching), spellingFont,
            new Rectangle(x, y, width, 28), result == Result.Correct ? green : ink);
        if (matching < typed.Length)
            DrawText(graphics, typed.Substring(matching), spellingFont,
                new Rectangle(x + matchingWidth, y, Math.Max(1, width - matchingWidth), 28), Color.Firebrick);
        bool caretOnLine = answerInput.Length >= start && (lastLine || answerInput.Length < end);
        if (result == Result.Correct || (input.Focused && caretOnLine))
        {
            using (var pen = new Pen(result == Result.Correct ? green : ink))
            {
                if (result == Result.Correct) graphics.DrawLine(pen, x, y + 25, x + typedWidth, y + 25);
                else graphics.DrawLine(pen, x + typedWidth, y + 4, x + typedWidth, y + 23);
            }
        }
    }

    private void DrawWordQueue(Graphics graphics, string ghost, Color ink)
    {
        var strip = new Rectangle(12, 42, Width - 24, 38);
        FillPill(graphics, strip, ContentSurface);
        string currentText = "1. " + ghost + (UsingGraduate ? "" : "  " + CurrentWord[2]);
        int currentWidth = Math.Min(238, Math.Max(153, TextWidth(graphics, currentText, queueFont) + 18));
        var current = new Rectangle(strip.X + 4, strip.Y + 4, currentWidth, strip.Height - 8);
        FillPill(graphics, current, ActiveSurface);
        DrawText(graphics, currentText, queueFont, Rectangle.Inflate(current, -8, 0), Color.White);
        int upcomingSpace = strip.Width - currentWidth - 12;
        var schedule = ActiveSchedule;
        int previewCount = schedule != null
            ? schedule.Preview(QueueLength - 1).Count() : QueueLength - 1;
        var upcoming = Enumerable.Range(1, previewCount)
            .Select(offset => (offset + 1) + ". " + WordAt(offset)[0]).ToArray();
        var naturalWidths = upcoming.Select(word => TextWidth(graphics, word, smallFont) + 16).ToArray();
        int naturalTotal = naturalWidths.Sum();
        int upcomingLeft = current.Right + 8;
        for (int offset = 1; offset <= previewCount; offset++)
        {
            int width = naturalTotal <= upcomingSpace
                ? naturalWidths[offset - 1] + (upcomingSpace - naturalTotal) / upcoming.Length
                : naturalWidths[offset - 1] * upcomingSpace / naturalTotal;
            DrawText(graphics, upcoming[offset - 1], smallFont,
                new Rectangle(upcomingLeft, strip.Y, width - 5, strip.Height), ink);
            upcomingLeft += width;
        }
    }

    protected override void OnMouseDown(MouseEventArgs args)
    {
        base.OnMouseDown(args);
        if (args.Button != MouseButtons.Left) return;
        if (GroupWaiting && continueButton.Contains(args.Location)) { ContinueGraduate(); FocusInput(); return; }
        if (UsingGraduateSchedule)
        {
            if (familiarButton.Contains(args.Location)) { MarkGraduateFamiliar(); FocusInput(); return; }
            if (undoButton.Contains(args.Location)) { UndoGraduateAnswer(); FocusInput(); return; }
            if (revealButton.Contains(args.Location)) { RevealGraduateRecall(); FocusInput(); return; }
            int rating = Array.FindIndex(recallButtons, bounds => bounds.Contains(args.Location));
            if (rating >= 0 && GraduateRevealed)
            {
                CompleteGraduateWord((GraduateSchedule.Recall)rating);
                FocusInput();
                return;
            }
        }
        if (CloseButtonBounds.Contains(args.Location)) { ClosePopup(); return; }
        dragStart = PointToScreen(args.Location);
        dragWindowOrigin = Location;
        playOnClick = IsPronunciationPoint(args.Location);
        FocusInput();
        Capture = true;
    }

    protected override void OnMouseMove(MouseEventArgs args)
    {
        base.OnMouseMove(args);
        if (dragStart.HasValue && Capture)
            MoveWithPointer(PointToScreen(args.Location));
        Cursor = dragging ? Cursors.SizeAll :
            (IsPronunciationPoint(args.Location) || CloseButtonBounds.Contains(args.Location) ||
             continueButton.Contains(args.Location) ||
             (UsingGraduateSchedule && (familiarButton.Contains(args.Location) || undoButton.Contains(args.Location) ||
                 revealButton.Contains(args.Location) ||
                 recallButtons.Any(bounds => bounds.Contains(args.Location))))) ? Cursors.Hand : Cursors.SizeAll;
    }

    private void MoveWithPointer(Point pointer)
    {
        Point start = dragStart.Value;
        int dx = pointer.X - start.X;
        int dy = pointer.Y - start.Y;
        Size threshold = SystemInformation.DragSize;
        if (!dragging && Math.Abs(dx) < Math.Max(3, threshold.Width / 2) &&
            Math.Abs(dy) < Math.Max(3, threshold.Height / 2)) return;
        dragging = true;
        Location = new Point(dragWindowOrigin.X + dx, dragWindowOrigin.Y + dy);
    }

    protected override void OnMouseUp(MouseEventArgs args)
    {
        base.OnMouseUp(args);
        if (args.Button != MouseButtons.Left || !dragStart.HasValue) return;
        bool play = !dragging && playOnClick && IsPronunciationPoint(args.Location);
        EndDrag();
        Capture = false;
        if (play) Speak();
    }

    protected override void OnMouseCaptureChanged(EventArgs args)
    {
        base.OnMouseCaptureChanged(args);
        if (!Capture) EndDrag();
    }

    private void EndDrag()
    {
        if (dragging)
        {
            wasMoved = true;
            Location = FitToScreen(Location, Screen.FromRectangle(Bounds).WorkingArea, Size);
        }
        dragging = false;
        dragStart = null;
        playOnClick = false;
    }

    protected override void OnHandleCreated(EventArgs args)
    {
        base.OnHandleCreated(args);
        hotkeyRegistered = RegisterHotKey(Handle, 1, 0x4006, (uint)Keys.O);
        usingAlternateHotkey = !hotkeyRegistered;
        if (usingAlternateHotkey)
            hotkeyRegistered = RegisterHotKey(Handle, 1, 0x4006, (uint)Keys.F10);
        SetStatus();
    }

    protected override void OnHandleDestroyed(EventArgs args)
    {
        if (hotkeyRegistered) UnregisterHotKey(Handle, 1);
        base.OnHandleDestroyed(args);
    }

    protected override void WndProc(ref Message message)
    {
        if (message.Msg == 0x0312 && message.WParam.ToInt32() == 1)
        {
            if (Visible) ClosePopup();
            else Open();
            return;
        }
        base.WndProc(ref message);
    }

    protected override bool ProcessCmdKey(ref Message message, Keys key)
    {
        if (key == Keys.Escape)
        {
            ClosePopup();
            return true;
        }
        if (GroupWaiting && key == Keys.Enter) { ContinueGraduate(); return true; }
        if (CanMarkFamiliar && key == (Keys.Control | Keys.S))
        {
            // Ignore auto-repeat so holding the keys only marks one word.
            if ((message.LParam.ToInt64() & 0x40000000) == 0)
            {
                if (UsingGraduateSchedule) MarkGraduateFamiliar();
                else MarkSpellingFamiliar();
            }
            return true;
        }
        if (UsingGraduateSchedule)
        {
            if (key == Keys.F2) { MarkGraduateFamiliar(); return true; }
            if (key == (Keys.Control | Keys.Z)) { UndoGraduateAnswer(); return true; }
            if (GraduateRecall && key == Keys.Space) { RevealGraduateRecall(); return true; }
            if (GraduateRevealed && (key == Keys.D1 || key == Keys.D2 || key == Keys.D3 ||
                key == Keys.NumPad1 || key == Keys.NumPad2 || key == Keys.NumPad3))
            {
                int firstKey = key >= Keys.NumPad1 ? (int)Keys.NumPad1 : (int)Keys.D1;
                CompleteGraduateWord((GraduateSchedule.Recall)((int)key - firstKey));
                return true;
            }
        }
        if (key == Keys.Tab && input.Focused && mode.SelectedIndex == MemoryMode)
        {
            ApplyHint();
            return true;
        }
        return base.ProcessCmdKey(ref message, key);
    }

    private void ApplyHint()
    {
        if (!UsingSpellingSchedule || GroupWaiting || result != Result.Pending || input.TextLength >= Answer.Length) return;
        usedHint = true;
        spellingHintVisible = true;
        lastSpellingRating = null;
        SetStatus();
    }

    protected override void OnFormClosing(FormClosingEventArgs args)
    {
        if (args.CloseReason == CloseReason.UserClosing)
        {
            args.Cancel = true;
            ClosePopup();
        }
        base.OnFormClosing(args);
    }

    public void Open()
    {
        if (UsingGraduateSchedule && !Visible)
        {
            PrepareMeaningReview();
            ShowWord(false);
            SaveProgress();
        }
        else if (ActiveSchedule != null && ActiveSchedule.Refresh(today()))
        {
            if (UsingGraduateSchedule) graduateSchedule.ReplanSupplement();
            ShowWord(false);
            SaveProgress();
        }
        if (!Visible) previousWindow = GetForegroundWindow();
        var pointer = Cursor.Position;
        var area = Screen.FromPoint(pointer).WorkingArea;
        if (wasMoved) Location = FitToScreen(Location, Screen.FromRectangle(Bounds).WorkingArea, Size);
        else if (!Visible) Location = PopupLocation(pointer, area, Size);
        Show();
        Activate();
        FocusInput();
        if (automatic.Checked) Speak();
    }

    private static Point PopupLocation(Point pointer, Rectangle area, Size size)
    {
        return FitToScreen(new Point(pointer.X + 12, pointer.Y + 12), area, size);
    }

    private static Point FitToScreen(Point position, Rectangle area, Size size)
    {
        return new Point(
            Math.Max(area.Left, Math.Min(position.X, area.Right - size.Width)),
            Math.Max(area.Top, Math.Min(position.Y, area.Bottom - size.Height)));
    }

    public void ClosePopup()
    {
        EndDrag();
        Capture = false;
        Hide();
        StopSpeech();
        if (result != Result.Pending) FinishFeedback();
        if (previousWindow != IntPtr.Zero) SetForegroundWindow(previousWindow);
        previousWindow = IntPtr.Zero;
    }

    private void FocusInput()
    {
        ActiveControl = input;
        input.Focus();
        input.SelectionStart = input.TextLength;
        Invalidate();
    }

    private void ShowWord(bool readAloud)
    {
        usedHint = false;
        spellingErrors = 0;
        ResetInput("");
        if (readAloud && automatic.Checked) Speak();
    }

    private void ResetInput(string retainedText)
    {
        updating = true;
        spellingHintVisible = false;
        feedback.Stop();
        result = Result.Pending;
        input.ReadOnly = GroupWaiting || GraduateRecall;
        input.Text = retainedText;
        input.Select(input.TextLength, 0);
        updating = false;
        SetStatus();
    }

    private int MatchingPrefixLength(string typed)
    {
        int matching = 0;
        while (matching < typed.Length && matching < Answer.Length &&
            char.ToUpperInvariant(typed[matching]) == char.ToUpperInvariant(Answer[matching]))
            matching++;
        return matching;
    }

    private string CompletedWords(string typed)
    {
        int matching = MatchingPrefixLength(typed);
        // A wrong separator should not erase the correctly spelled word before it.
        if (matching < Answer.Length && Answer[matching] == ' ')
            return typed.Substring(0, matching);
        int separator = typed.Substring(0, matching).LastIndexOf(' ');
        return typed.Substring(0, separator + 1);
    }

    private static string Mask(string word, int selectedMode)
    {
        if (selectedMode != MemoryMode) return word;
        return new string(word.Select(letter => char.IsLetter(letter) ? '_' : letter).ToArray());
    }

    private void SetStatus(string message = null, bool isError = true)
    {
        string shortcut = usingAlternateHotkey ? "Ctrl+Shift+F10" : "Ctrl+Shift+O";
        string keys = hotkeyRegistered ? shortcut + " 开关 · Esc 收起" : "快捷键被占用，可从托盘打开";
        string hint = mode.SelectedIndex == MemoryMode ? " · Tab 看拼写" : "";
        if (UsingSpellingSchedule && CanMarkFamiliar) hint += " · Ctrl+S 标熟";
        status.ForeColor = message != null && isError ? Color.Firebrick : Color.FromArgb(91, 101, 97);
        string deckName = UsingGraduate ? "考研词频" : (UsingSentences ? "句子" : "词库");
        string progress = UsingGraduateSchedule ? ScheduledProgress : deckName + " · 已完成 " + CurrentCount;
        if (ActiveSchedule != null && ActiveSchedule.IsRetry) progress += " · 返场";
        if (UsingGraduateSchedule)
        {
            if (GraduateWaiting)
            {
                status.Text = message ?? (graduateUndo != null ? "Ctrl+Z 撤销 · Esc 收起" : "Esc 收起");
                Invalidate();
                return;
            }
            string controls = "Ctrl+S 标熟 · Esc 收起";
            if (graduateUndo != null) controls += " · Ctrl+Z 撤销";
            status.Text = message ?? (progress + "  ·  " + controls);
        }
        else
        {
            string grade = "";
            if (mode.SelectedIndex == MemoryMode && lastSpellingRating.HasValue)
            {
                var rating = lastSpellingRating.Value;
                grade = (result == Result.Correct ? "拼写 " : "上题拼写 ") +
                    (rating == SpellingRating.Remembered ? "记得" :
                    rating == SpellingRating.Unsure ? "模糊" : "忘了") + " · ";
            }
            if (GroupWaiting) status.Text = message ?? (grade + "Esc 收起");
            else status.Text = message ?? (grade + progress + " 次  ·  " + keys + hint);
        }
        Invalidate();
    }

    private void CheckInput()
    {
        if (updating || GroupWaiting || GraduateRecall || result != Result.Pending) return;
        spellingHintVisible = false;
        lastSpellingRating = null;
        if (!Answer.StartsWith(input.Text, StringComparison.OrdinalIgnoreCase))
        {
            if (mode.SelectedIndex == MemoryMode && spellingErrors < 11) spellingErrors++;
            result = Result.Incorrect;
            input.ReadOnly = true;
            PlaySound(ref incorrectSound, "Incorrect.wav");
            if (automatic.Checked) Speak();
            SetStatus(CompletedWords(input.Text).Length == 0
                ? "输错了，稍后清空重试"
                : "输错了，稍后从当前单词重试");
            feedback.Interval = 520;
            feedback.Start();
            return;
        }
        if (input.TextLength != Answer.Length)
        {
            PlayTypingSound();
            SetStatus();
            return;
        }
        result = Result.Correct;
        if (mode.SelectedIndex == MemoryMode)
            lastSpellingRating = usedHint || spellingErrors > 10 ? SpellingRating.Forgotten :
                spellingErrors > 3 ? SpellingRating.Unsure : SpellingRating.Remembered;
        input.ReadOnly = true;
        PlaySound(ref correctSound, "Correct.wav");
        SetStatus();
        feedback.Interval = 230;
        feedback.Start();
    }

    private void FinishFeedback(bool allowSpeech = true)
    {
        if (result == Result.Incorrect)
        {
            ResetInput(CompletedWords(input.Text));
            return;
        }
        if (result != Result.Correct) return;
        if (UsingSpellingSchedule && lastSpellingRating.HasValue)
            CompleteSpellingWord(lastSpellingRating.Value);
        else AdvanceDeck();
        ShowWord(false);
        SaveProgress();
        if (allowSpeech && Visible && automatic.Checked) Speak();
    }

    private void CompleteSpellingWord(SpellingRating rating, bool familiar = false)
    {
        var schedule = SelectedSpelling;
        string id = schedule.Current;
        bool retry = schedule.IsRetry;
        var recall = rating == SpellingRating.Remembered ? GraduateSchedule.Recall.Remembered :
            rating == SpellingRating.Unsure ? GraduateSchedule.Recall.Unsure : GraduateSchedule.Recall.Forgotten;
        if (!schedule.Answer(recall, familiar)) return;
        if (!retry)
        {
            if (UsingGraduate) graduateSpelled++;
            else AdvanceDeck();
        }
        if (!retry || familiar)
        {
            bool neededMeaningReview = UsingGraduate && NeedsMeaningReview(id);
            spellingRatings[(int)SelectedDeck + "." + id] = rating;
            if (UsingGraduate && (neededMeaningReview || rating != SpellingRating.Remembered))
            {
                graduateSchedule.Refresh(today());
                string requested = rating == SpellingRating.Remembered ? null : id;
                graduateSchedule.ReplanSupplement(requested);
                if (graduateUndo != null)
                {
                    var beforeAnswer = new GraduateSchedule(RankedGraduateIds.Value, today(), NeedsMeaningReview);
                    foreach (string key in readingWords.Keys) beforeAnswer.RegisterReading(key, false);
                    if (beforeAnswer.Restore(graduateUndo))
                    {
                        beforeAnswer.ReplanSupplement(requested);
                        graduateUndo = beforeAnswer.Serialize();
                    }
                }
            }
        }
        schedule.Refresh(today());
    }

    private void AdvanceDeck()
    {
        if (UsingGraduate)
            graduateBrushed++;
        else if (UsingSentences)
        {
            if (IsBrushing) sentencesBrushed++;
            else sentencesCompleted++;
        }
        else if (IsBrushing) brushed++;
        else completed++;
    }

    private void Speak()
    {
        StopSpeech();
        if (GroupWaiting) return;
        string term = Answer;
        if (UsingSentences || !System.Text.RegularExpressions.Regex.IsMatch(term, @"^[a-z][a-z'’ -]{0,149}$",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant))
        {
            SpeakLocally();
            return;
        }

        int version = speechVersion;
        var request = new PronunciationClient();
        speechRequest = request;
        request.DownloadDataCompleted += (sender, args) =>
        {
            if (version != speechVersion || IsDisposed) return;
            speechRequest = null;
            request.Dispose();
            if (args.Cancelled || !Visible || Answer != term) return;
            if (args.Error == null && IsMp3(args.Result))
            {
                try
                {
                    speechFile = Path.Combine(Path.GetTempPath(), "MoyuSpeech-" + Guid.NewGuid().ToString("N") + ".mp3");
                    File.WriteAllBytes(speechFile, args.Result);
                    onlineSpeech.Open(new Uri(speechFile));
                    onlineSpeech.Play();
                    return;
                }
                catch (IOException) { StopSpeech(); }
                catch (UnauthorizedAccessException) { StopSpeech(); }
            }
            SpeakLocally();
        };
        try
        {
            request.DownloadDataAsync(new Uri("https://dict.youdao.com/dictvoice?type=2&audio=" + Uri.EscapeDataString(term)));
            speechTimeout.Start();
        }
        catch (System.Net.WebException)
        {
            StopSpeech();
            SpeakLocally();
        }
    }

    private sealed class PronunciationClient : System.Net.WebClient
    {
        protected override System.Net.WebRequest GetWebRequest(Uri address)
        {
            var request = (System.Net.HttpWebRequest)base.GetWebRequest(address);
            request.Accept = "audio/mpeg";
            request.Timeout = 4000;
            request.ReadWriteTimeout = 4000;
            return request;
        }
    }

    private static bool IsMp3(byte[] audio)
    {
        return audio.Length >= 4 && audio.Length <= 1024 * 1024 &&
            ((audio[0] == 'I' && audio[1] == 'D' && audio[2] == '3') ||
            (audio[0] == 255 && (audio[1] & 224) == 224));
    }

    private void StopSpeech()
    {
        speechTimeout.Stop();
        speechVersion++;
        if (speechRequest != null)
        {
            speechRequest.CancelAsync();
            speechRequest.Dispose();
            speechRequest = null;
        }
        if (speech != null) speech.SpeakAsyncCancelAll();
        onlineSpeech.Close();
        if (speechFile == null) return;
        try { File.Delete(speechFile); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        speechFile = null;
    }

    private void SpeakLocally()
    {
        try
        {
            if (speech == null)
            {
                speech = new SpeechSynthesizer();
                var voice = speech.GetInstalledVoices().FirstOrDefault(item =>
                    item.Enabled && item.VoiceInfo.Culture.TwoLetterISOLanguageName == "en");
                if (voice != null) speech.SelectVoice(voice.VoiceInfo.Name);
            }
            speech.SpeakAsyncCancelAll();
            speech.SpeakAsync(Answer);
        }
        catch (InvalidOperationException) { SetStatus("系统语音无法播放"); }
        catch (COMException) { SetStatus("系统语音无法播放"); }
    }

    private void LoadProgress(out int savedMode, out bool speakAutomatically)
    {
        savedMode = MemoryMode;
        speakAutomatically = true;
        TypingSoundEnabled = true;
        try
        {
            if (!File.Exists(statePath))
            {
                SelectedDeck = Deck.Graduate;
                return;
            }
            var lines = File.ReadAllLines(statePath);
            if (lines.Length > 31)
            {
                foreach (string entry in lines[31].Split(','))
                {
                    string[] fields = entry.Split(':');
                    int rating;
                    if (fields.Length == 2 && fields[0].Length > 2 && int.TryParse(fields[1], out rating) &&
                        rating >= (int)SpellingRating.Remembered && rating <= (int)SpellingRating.Forgotten)
                        spellingRatings[fields[0]] = (SpellingRating)rating;
                }
            }
            if (lines.Length > 30 && lines[30].Length > 0)
                LatestAutomaticReading = ReadingImportReceipt.Restore(lines[30]);
            if (lines.Length > 28 && lines[28] == "fsrs-6") backUpOldProgress = false;
            int spelling;
            if (lines.Length > 29 && int.TryParse(lines[29], out spelling) && spelling >= 0) graduateSpelled = spelling;
            int value;
            if (lines.Length > 0 && int.TryParse(lines[0], out value) && value >= 0)
                completed = value;
            if (lines.Length > 1 && int.TryParse(lines[1], out value) && value >= 0 && value <= 3)
                savedMode = value == 0 ? FollowMode : value == 3 ? BrowseMode : MemoryMode;
            bool enabled;
            if (lines.Length > 2 && bool.TryParse(lines[2], out enabled))
                speakAutomatically = enabled;
            if (lines.Length > 3 && bool.TryParse(lines[3], out enabled))
                TypingSoundEnabled = enabled;
            if (lines.Length > 4 && int.TryParse(lines[4], out value) && value >= 0)
                sentencesCompleted = value;
            if (lines.Length > 5 && bool.TryParse(lines[5], out enabled))
                SelectedDeck = enabled ? Deck.Sentences : Deck.Words;
            if (lines.Length > 6 && int.TryParse(lines[6], out value) && value >= 0)
                graduateCompleted = value;
            if (lines.Length > 7 && bool.TryParse(lines[7], out enabled) && enabled)
                SelectedDeck = Deck.Graduate;
            if (lines.Length < 35 && SelectedDeck == Deck.Graduate && savedMode == FollowMode)
                savedMode = MemoryMode;
            graduateGroupStart = graduateCompleted - GraduatePosition;
            if (lines.Length > 8)
                foreach (int index in ParseGraduateIndices(lines[8])) graduateFavorites.Add(index);
            if (lines.Length > 9 && int.TryParse(lines[9], out value) && value >= 0)
                graduateGroupStart = value;
            if (lines.Length > 11 && int.TryParse(lines[11], out value) && value > graduateGroupStart)
            {
                var saved = ParseGraduateIndices(lines[10]);
                if (saved.Length == GraduateGroupSize && saved.Distinct().Count() == GraduateGroupSize)
                {
                    graduateGroup = saved;
                    graduateNext = value;
                }
            }
            if (lines.Length > 12 && int.TryParse(lines[12], out value) && value >= 0)
                brushed = value;
            if (lines.Length > 13 && int.TryParse(lines[13], out value) && value >= 0)
                sentencesBrushed = value;
            if (lines.Length > 14 && int.TryParse(lines[14], out value) && value >= 0)
                graduateBrushed = value;
            if (lines.Length >= 21 && lines[15] == "graduate-ids-v1")
                RestoreGraduateIds(lines);
            else if (IsOriginalGraduateDeck.Value)
                upgradeLegacySave = true;
            else if (!IsOriginalGraduateDeck.Value &&
                (graduateCompleted != 0 || graduateBrushed != 0 || graduateFavorites.Count != 0))
            {
                // Preserve the legacy file before using a different word list.
                string backup = statePath + ".legacy";
                if (!File.Exists(backup)) File.Copy(statePath, backup);
                graduateFavorites.Clear();
                graduateGroup = null;
                graduateGroupStart = graduateNext = graduateCompleted = graduateBrushed = 0;
            }
            if (lines.Length > 21) RestoreHintReviews(lines[21]);
            if (lines.Length > 27 && lines[27].Length != 0)
            {
                try { readingWords = ReadingVocabulary.Restore(lines[27]) ?? readingWords; }
                catch (FormatException) { }
                catch (ArgumentException) { }
                catch (InvalidOperationException) { }
            }
            if (lines.Length > 23 && lines[22] == "graduate-schedule-v1")
            {
                var scheduler = new GraduateSchedule(RankedGraduateIds.Value, today(), NeedsMeaningReview);
                foreach (string id in readingWords.Keys) scheduler.RegisterReading(id, false);
                if (scheduler.Restore(lines[23]))
                {
                    graduateSchedule = scheduler;
                    if (lines.Length < 35)
                    {
                        foreach (string key in spellingRatings.Keys.Where(key => key.StartsWith("2.", StringComparison.Ordinal)))
                        {
                            string id = key.Substring(2);
                            if ((GraduateIndexById.Value.ContainsKey(id) || readingWords.ContainsKey(id)) && NeedsMeaningReview(id))
                                graduateSchedule.RegisterReading(id, true);
                        }
                    }
                    graduateSchedule.ReplanSupplement();
                    graduateSchedule.Refresh(today());
                    if (lines.Length > 24 && lines[24].Length > 0) graduateUndo = lines[24];
                    if (lines.Length > 25 && lines[25].Length > 0) revealedGraduateId = lines[25];
                    if (lines.Length > 26 && lines[26].Length > 0) graduateUndoRevealedId = lines[26];
                }
            }
            InitializeSpellingSchedules(lines);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private void RestoreHintReviews(string saved)
    {
        foreach (string item in saved.Split(','))
        {
            var parts = item.Split(':');
            int deckIndex;
            long due;
            if (parts.Length != 3 || !int.TryParse(parts[0], out deckIndex) ||
                deckIndex < 0 || deckIndex > (int)Deck.Graduate ||
                !long.TryParse(parts[2], out due) || due < 0) continue;
            Deck deck = (Deck)deckIndex;
            int index = deck == Deck.Graduate ? Array.IndexOf(GraduateIds.Value, parts[1]) :
                Array.FindIndex(EntriesFor(deck), entry => WordId(entry) == parts[1]);
            if (index >= 0 && !hintReviews.Any(review => review.Deck == deck && review.WordIndex == index))
                hintReviews.Add(new HintReview { Deck = deck, WordIndex = index, DueAfter = due });
        }
    }

    private static string GraduateIdAt(int index)
    {
        return GraduateIds.Value[index % GraduateIds.Value.Length];
    }

    private static int RestoreGraduateCursor(string id, int previous)
    {
        var ids = GraduateIds.Value;
        int index = Array.IndexOf(ids, id);
        return index < 0 ? previous : previous - previous % ids.Length + index;
    }

    private void RestoreGraduateIds(string[] lines)
    {
        var ids = GraduateIds.Value;
        var favorites = new System.Collections.Generic.HashSet<string>(lines[16].Split(','));
        graduateFavorites.Clear();
        for (int i = 0; i < ids.Length; i++)
            if (favorites.Contains(ids[i])) graduateFavorites.Add(i);

        int previousNext;
        if (int.TryParse(lines[11], out previousNext) && previousNext >= 0) graduateNext = previousNext;
        graduateGroupStart = RestoreGraduateCursor(lines[18], graduateGroupStart);
        graduateNext = RestoreGraduateCursor(lines[19], graduateNext);
        graduateBrushed = RestoreGraduateCursor(lines[20], graduateBrushed);
        graduateGroup = null;
        var queue = lines[17].Split(',').Select(id => Array.IndexOf(ids, id)).ToArray();
        if (queue.Length == GraduateGroupSize)
            graduateGroup = queue;
    }

    private static int[] ParseGraduateIndices(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return new int[0];
        int max = GraduateWords.Value.Length;
        var result = new System.Collections.Generic.List<int>();
        foreach (string piece in text.Split(','))
        {
            int index;
            if (int.TryParse(piece, out index) && index >= 0 && index < max) result.Add(index);
        }
        return result.ToArray();
    }

    private bool SaveProgress()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(statePath));
            string pending = statePath + ".tmp";
            File.WriteAllLines(pending, new[] { completed.ToString(), StoredMode.ToString(),
                automatic.Checked.ToString(), TypingSoundEnabled.ToString(),
                sentencesCompleted.ToString(), UsingSentences.ToString(),
                graduateCompleted.ToString(), UsingGraduate.ToString(),
                string.Join(",", graduateFavorites.OrderBy(index => index)), graduateGroupStart.ToString(),
                graduateGroup == null ? "" : string.Join(",", graduateGroup), graduateNext.ToString(),
                brushed.ToString(), sentencesBrushed.ToString(), graduateBrushed.ToString(),
                "graduate-ids-v1", string.Join(",", graduateFavorites.OrderBy(i => i).Select(GraduateIdAt)),
                graduateGroup == null ? "" : string.Join(",", graduateGroup.Select(i => i < 0 ? "" : GraduateIdAt(i))),
                GraduateIdAt(graduateGroupStart), GraduateIdAt(graduateNext), GraduateIdAt(graduateBrushed),
                string.Join(",", hintReviews.Select(review => (int)review.Deck + ":" +
                    WordId(EntriesFor(review.Deck)[review.WordIndex]) + ":" + review.DueAfter)),
                "graduate-schedule-v1", graduateSchedule.Serialize(), graduateUndo ?? "",
                revealedGraduateId ?? "", graduateUndo != null ? graduateUndoRevealedId ?? "" : "",
                readingWords.Count == 0 ? "" : ReadingVocabulary.Serialize(readingWords),
                "fsrs-6", graduateSpelled.ToString(),
                LatestAutomaticReading == null ? "" : LatestAutomaticReading.Serialize(),
                string.Join(",", spellingRatings.Select(pair => pair.Key + ":" + (int)pair.Value)),
                spellingSchedules[0].Serialize(), spellingSchedules[1].Serialize(), spellingSchedules[2].Serialize() });
            if (backUpOldProgress && File.Exists(statePath) && !File.Exists(statePath + ".pre-fsrs"))
                File.Copy(statePath, statePath + ".pre-fsrs");
            if (File.Exists(statePath)) File.Replace(pending, statePath, null);
            else File.Move(pending, statePath);
            backUpOldProgress = false;
            return true;
        }
        catch (IOException) { SetStatus("进度无法保存"); }
        catch (UnauthorizedAccessException) { SetStatus("进度无法保存"); }
        return false;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            if (result == Result.Correct) FinishFeedback(false);
            StopSpeech();
            speechTimeout.Dispose();
            feedback.Dispose();
            spellingFont.Dispose();
            queueFont.Dispose();
            smallFont.Dispose();
            mode.Dispose();
            automatic.Dispose();
            status.Dispose();
            if (speech != null) speech.Dispose();
            foreach (var player in new[] { typingSound, correctSound, incorrectSound })
            {
                if (player == null) continue;
                var soundStream = player.Stream;
                player.Dispose();
                if (soundStream != null) soundStream.Dispose();
            }
        }
        base.Dispose(disposing);
    }

    internal static int TestBrushRestart(string path, bool save)
    {
        using (var form = new PracticeWindow(path))
        {
            var words = GraduateWords.Value;
            if (!save)
                return form.SelectedDeck == Deck.Graduate && form.SelectedMode == BrowseMode &&
                    form.Answer == words[2][0] && form.graduateBrushed == 2 && form.graduateCompleted == 7 &&
                    form.graduateFavorites.Contains(1) ? 0 : 46;
            if (form.SelectedDeck != Deck.Graduate || form.SelectedMode != BrowseMode || form.Answer != words[0][0]) return 45;
            form.input.Text = words[0][0];
            form.FinishFeedback();
            form.input.Text = words[1][0];
        }
        return 0;
    }

    private static int TestReadingImport()
    {
        string state = Path.Combine(Path.GetTempPath(), "CijianReading-" + Guid.NewGuid().ToString("N") + ".txt");
        string export = Path.ChangeExtension(state, ".json");
        try
        {
            string builtIn = GraduateWords.Value[0][0];
            string fullwidth = new string(builtIn.Select(c => c >= '!' && c <= '~' ? (char)(c + 0xFEE0) : c).ToArray());
            const string example = "It’s used here — in the original sentence.";
            var file = new ReadingVocabulary.Export
            {
                Format = "cijian-reading-v1",
                Words = new[]
                {
                    new ReadingVocabulary { Word = "　**" + fullwidth + "**　",
                        Meaning = "**v．**文中释义;<br>2. 补充用法", Sentence = example },
                    new ReadingVocabulary { Word = "new   reading fixture", Meaning = "新词组", Sentence = "One passage." },
                    new ReadingVocabulary { Word = "NEW reading fixture", Meaning = "新词组", Sentence = "Another passage." }
                }
            };
            File.WriteAllText(export, new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(file));
            using (var form = new PracticeWindow(state))
            {
                form.SelectDeck(Deck.Graduate);
                form.SelectMode(MemoryMode);
                string summary = form.ImportReadingWords(export);
                if (summary != "提高优先级 1 个，新增 1 个，合并 1 个。" || form.GraduateRecall ||
                    form.Answer != builtIn || form.CurrentWord[2] != "v. 文中释义；补充用法。" ||
                    form.readingWords[GraduateWordId(new[] { builtIn })].Sentence != null) return 105;
                form.input.Text = form.Answer;
                form.FinishFeedback(false);
                if (form.graduateSchedule.CanContinue) return 106;
            }
            using (var resumed = new PracticeWindow(state))
            {
                if (resumed.GraduateSpelling.ReadingPending != 1 || resumed.graduateSpelled != 1) return 107;
                file.Words[0].Sentence = new string('a', 4100);
                File.WriteAllText(export, new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(file));
                string summary = resumed.ImportReadingWords(export);
                if (summary != "提高优先级 0 个，新增 0 个，合并 3 个。" ||
                    resumed.GraduateSpelling.ReadingPending != 1 ||
                    resumed.readingWords[EncodeWordId("new reading fixture")].Examples != null) return 108;
                string inbox = Path.Combine(Path.GetDirectoryName(state), Path.GetFileNameWithoutExtension(state));
                Directory.CreateDirectory(inbox);
                string batch = Path.Combine(inbox, "cijian-test.json");
                string pendingReceipt = batch + ".imported.tmp";
                try
                {
                    file.Words = new[]
                    {
                        new ReadingVocabulary { Word = GraduateWords.Value[1][0], Meaning = "另一个内置词" },
                        new ReadingVocabulary { Word = "automatic reading fixture", Meaning = "自动导入生词" }
                    };
                    File.WriteAllText(batch, new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(file));
                    Directory.CreateDirectory(pendingReceipt);
                    if (!resumed.ReceiveReadingBatches(inbox) || File.Exists(batch + ".imported") ||
                        resumed.LatestAutomaticReading == null || resumed.LatestAutomaticReading.Boosted != 1 ||
                        resumed.LatestAutomaticReading.Added != 1 || resumed.GraduateSpelling.ReadingPending != 3) return 109;
                    DateTime receivedAt = resumed.LatestAutomaticReading.ReceivedAt;
                    Directory.Delete(pendingReceipt);
                    using (var afterRestart = new PracticeWindow(state))
                    {
                        if (!afterRestart.ReceiveReadingBatches(inbox) || !File.Exists(batch + ".imported") ||
                            afterRestart.ReceiveReadingBatches(inbox) ||
                            afterRestart.LatestAutomaticReading.ReceivedAt != receivedAt ||
                            File.ReadAllText(batch + ".imported") != "提高优先级 1 个，新增 1 个，合并 0 个。") return 120;
                        if (afterRestart.GraduateSpelling.ReadingPending != 3 || afterRestart.graduateSpelled != 1 ||
                            afterRestart.graduateSchedule.CanContinue ||
                            afterRestart.LatestAutomaticReading.ReceivedAt != receivedAt) return 121;
                    }
                }
                finally
                {
                    if (Directory.Exists(pendingReceipt)) Directory.Delete(pendingReceipt);
                    else File.Delete(pendingReceipt);
                    File.Delete(batch);
                    File.Delete(batch + ".imported");
                    Directory.Delete(inbox);
                }
            }
            file.Words[1].Meaning = "<b> </b>";
            File.WriteAllText(export, new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(file));
            try { ReadingVocabulary.ReadExport(export); return 126; }
            catch (InvalidDataException error) { if (!error.Message.Contains("第 2 条")) return 127; }
            return 0;
        }
        finally
        {
            File.Delete(export);
            File.Delete(state);
        }
    }

    private static int TestSpellingRatings()
    {
        string state = Path.Combine(Path.GetTempPath(), "CijianSpelling-" + Guid.NewGuid().ToString("N") + ".txt");
        try
        {
            File.WriteAllLines(state, new[] { "0", "2", "False", "False" });
            var ratings = new[] { SpellingRating.Remembered, SpellingRating.Remembered,
                SpellingRating.Unsure, SpellingRating.Unsure, SpellingRating.Forgotten, SpellingRating.Forgotten };
            using (var form = new PracticeWindow(state))
            {
                var errors = new[] { 0, 3, 4, 10, 11, 0 };
                for (int i = 0; i < errors.Length; i++)
                {
                    string answer = form.Answer;
                    for (int attempt = 0; attempt < errors[i]; attempt++)
                    {
                        form.input.Text = "@";
                        if (form.result != Result.Incorrect) return 128;
                        form.FinishFeedback();
                    }
                    if (i == 5) form.ApplyHint();
                    form.input.Text = answer;
                    if (form.lastSpellingRating != ratings[i]) return 129;
                    form.FinishFeedback();
                    if (form.Answer == answer || form.CompletedCount != i + 1 ||
                        form.spellingRatings["0." + EncodeWordId(answer)] != ratings[i]) return 130;
                }
                form.SelectMode(FollowMode);
                form.input.Text = form.Answer;
                form.FinishFeedback();
                if (form.spellingRatings.Count != ratings.Length) return 131;
            }
            using (var resumed = new PracticeWindow(state))
            {
                if (resumed.spellingRatings.Count != ratings.Length) return 132;
                for (int i = 0; i < ratings.Length; i++)
                    if (resumed.spellingRatings["0." + WordId(Words[i])] != ratings[i]) return 133;
            }
            return 0;
        }
        finally { File.Delete(state); }
    }

    public static int SelfTest(string screenshot)
    {
        int scheduleTest = GraduateSchedule.SelfTest();
        if (scheduleTest != 0) return scheduleTest;
        int readingTest = GraduateSchedule.TestReadingQuota();
        if (readingTest != 0) return readingTest;
        int spellingTest = TestSpellingRatings();
        if (spellingTest != 0) return spellingTest;
        int migrationTest = GraduateSchedule.TestLegacyMigration();
        if (migrationTest != 0) return migrationTest;
        readingTest = TestReadingImport();
        if (readingTest != 0) return readingTest;
        int bern = Array.FindIndex(GraduateWords.Value, row => row[0] == "Bern");
        if (bern >= 0 && !HasLegacyBernHeadword.Value && (!GraduateIndexById.Value.ContainsKey(EncodeWordId("berning")) ||
            GraduateIndexById.Value[EncodeWordId("berning")] != bern)) return 94;
        if (!IsMp3(new byte[] { 73, 68, 51, 4 }) || IsMp3(new byte[] { 60, 104, 116, 109 }))
            return 35;
        if (Mask("account for", MemoryMode) != "_______ ___" || Mask("test", FollowMode) != "test" ||
            Mask("test", BrowseMode) != "test" || ModeNames.Length != 3)
            return 1;
        var location = PopupLocation(new Point(998, 798), new Rectangle(0, 0, 1000, 800), new Size(445, 230));
        if (location != new Point(555, 570)) return 2;
        var path = Path.Combine(Path.GetTempPath(), "MoyuPracticeTest-" + Guid.NewGuid() + ".txt");
        try
        {
            File.WriteAllLines(path, new[] { "0", "1", "True" });
            using (var form = new PracticeWindow(path))
            {
                if (!form.TypingSoundEnabled || form.SelectedMode != MemoryMode || form.StoredMode != 2) return 18;
                form.PlayTypingSound();
                if (form.typingSound == null || !form.typingSound.IsLoadCompleted) return 19;
                form.automatic.Checked = false;
                form.mode.SelectedIndex = MemoryMode;
                form.input.Text = "ax";
                if (form.incorrectSound == null || !form.incorrectSound.IsLoadCompleted) return 22;
                if (form.result != Result.Incorrect || form.input.Text != "ax") return 9;
                form.FinishFeedback();
                if (form.input.TextLength != 0 || form.completed != 0) return 10;
                form.input.Text = "ACCOUNT fx";
                form.FinishFeedback();
                if (form.input.Text != "ACCOUNT " || form.input.SelectionStart != 8 ||
                    form.completed != 0 || form.input.ReadOnly) return 14;
                form.input.AppendText("FOR");
                if (form.correctSound == null || !form.correctSound.IsLoadCompleted) return 23;
                form.SetTypingSound(false);
                if (form.result != Result.Correct || form.Answer != "account for") return 11;
                form.FinishFeedback();
                if (form.completed != 1 || form.input.TextLength != 0 || form.Answer != "substantial")
                    return 3;
                if (form.WordAt(4)[0] != "in contrast") return 12;
            }
            using (var form = new PracticeWindow(path))
            {
                if (form.completed != 1 || form.mode.SelectedIndex != MemoryMode || form.automatic.Checked)
                    return 4;
                if (form.TypingSoundEnabled) return 20;
                form.PlayTypingSound();
                if (form.typingSound != null) return 21;
                form.mode.SelectedIndex = BrowseMode;
                form.input.Text = "account for";
                form.FinishFeedback();
                if (form.brushed != 1 || form.completed != 1 || form.Answer != "substantial")
                    return 5;
                form.Open();
                Application.DoEvents();
                if (!form.Visible || !form.hotkeyRegistered)
                    return 6;
                Point originalLocation = form.Location;
                form.OnMouseDown(new MouseEventArgs(MouseButtons.Left, 1, 25, 95, 0));
                Point? start = form.dragStart;
                if (!start.HasValue) return 48;
                Point pointer = start.Value;
                form.MoveWithPointer(new Point(pointer.X + 1, pointer.Y + 1));
                if (form.Location != originalLocation) return 49;
                form.MoveWithPointer(new Point(pointer.X + 40, pointer.Y + 30));
                if (form.Location != new Point(originalLocation.X + 40, originalLocation.Y + 30))
                    return 50;
                form.OnMouseUp(new MouseEventArgs(MouseButtons.Left, 1, 25, 95, 0));
                Point movedLocation = form.Location;
                form.ClosePopup();
                form.Open();
                if (form.Location != movedLocation || form.dragStart != null) return 51;
                if (form.Opacity >= 1 || form.Region == null ||
                    form.Region.IsVisible(0, 0) || !form.Region.IsVisible(320, 56))
                    return 24;
                form.input.Text = "x";
                var wait = System.Diagnostics.Stopwatch.StartNew();
                while (form.result != Result.Pending && wait.ElapsedMilliseconds < 2000)
                {
                    Application.DoEvents();
                    System.Threading.Thread.Sleep(10);
                }
                if (form.result != Result.Pending || form.input.TextLength != 0) return 13;
                if (screenshot != null)
                {
                    form.input.Text = "sub";
                    using (var bitmap = new Bitmap(form.Width, form.Height))
                    {
                        form.DrawToBitmap(bitmap, form.ClientRectangle);
                        bitmap.Save(screenshot, System.Drawing.Imaging.ImageFormat.Png);
                    }
                }
                var hotkey = Message.Create(form.Handle, 0x0312, new IntPtr(1), IntPtr.Zero);
                form.WndProc(ref hotkey);
                if (form.Visible) return 7;
                form.WndProc(ref hotkey);
                if (!form.Visible) return 8;
                form.ClosePopup();
                form.mode.SelectedIndex = MemoryMode;
                form.completed = 3;
                form.spellingSchedules[(int)Deck.Words] = form.CreateSpellingSchedule(Deck.Words);
                form.ShowWord(false);
                form.input.Text = "take ix";
                form.FinishFeedback();
                if (form.input.Text != "take " || form.completed != 3) return 15;
                form.input.AppendText("into ax");
                form.FinishFeedback();
                if (form.input.Text != "take into " || form.completed != 3) return 16;
                form.input.AppendText("account");
                form.FinishFeedback();
                if (form.completed != 4 || form.Answer != "contribute") return 17;
                form.SelectDeck(Deck.Sentences);
                form.Open();
                if (!form.UsingSentences || form.sentencesCompleted != 0) return 25;
                form.mode.SelectedIndex = FollowMode;
                form.input.Text = "Small firms can no longx";
                form.FinishFeedback();
                if (form.input.Text != "Small firms can no ") return 26;
                form.input.AppendText("longer operate independently of major platforms");
                if (form.result != Result.Correct) return 27;
                form.FinishFeedback();
                if (form.sentencesCompleted != 1 || form.completed != 4 || form.Answer != Sentences[1][0])
                    return 28;
                using (var graphics = form.CreateGraphics())
                {
                    foreach (var sentence in Sentences)
                    {
                        int split = form.SentenceLineBreak(graphics, sentence[0]);
                        if (form.TextWidth(graphics, sentence[0].Substring(split), form.spellingFont) > form.Width - 40)
                            return 29;
                    }
                }
                if (screenshot != null)
                {
                    form.input.Text = "The report";
                    using (var bitmap = new Bitmap(form.Width, form.Height))
                    {
                        form.DrawToBitmap(bitmap, form.ClientRectangle);
                        bitmap.Save(Path.ChangeExtension(screenshot, ".sentence.png"), System.Drawing.Imaging.ImageFormat.Png);
                    }
                    if (!form.IsPronunciationPoint(new Point(20, 20)) ||
                        !form.IsPronunciationPoint(new Point(20, 50)) ||
                        form.IsPronunciationPoint(new Point(20, 90))) return 43;
                }
                form.ClosePopup();
            }
            using (var form = new PracticeWindow(path))
            {
                if (!form.UsingSentences || form.Answer != Sentences[1][0] || form.ClientSize.Height != 140)
                    return 30;
                form.SelectDeck(Deck.Words);
                if (form.Answer != "contribute" || form.sentencesCompleted != 1) return 31;
                form.SelectDeck(Deck.Graduate);
                foreach (string id in RankedGraduateIds.Value.Take(40))
                    form.spellingRatings["2." + id] = SpellingRating.Unsure;
                form.graduateSchedule.ReplanSupplement();
                form.SelectMode(FollowMode);
                form.Open();
                if (GraduateWords.Value.Length < 51 || WordId(form.CurrentWord) != RankedGraduateIds.Value[0] ||
                    form.CurrentWord[2].Length == 0 || form.graduateSchedule.PoolCount != 40)
                    return 32;
                form.RevealGraduateRecall();
                form.CompleteGraduateWord(GraduateSchedule.Recall.Remembered, allowSpeech: false);
                if (WordId(form.CurrentWord) != RankedGraduateIds.Value[1] || form.graduateCompleted != 1 ||
                    form.completed != 4 || form.sentencesCompleted != 1) return 33;
                if (screenshot != null)
                {
                    using (var bitmap = new Bitmap(form.Width, form.Height))
                    {
                        form.DrawToBitmap(bitmap, form.ClientRectangle);
                        bitmap.Save(Path.ChangeExtension(screenshot, ".graduate.png"), System.Drawing.Imaging.ImageFormat.Png);
                    }
                    Rectangle starBounds = form.familiarButton;
                    if (!form.IsPronunciationPoint(new Point(20, 20)) ||
                        form.IsPronunciationPoint(starBounds.Location) ||
                        form.IsPronunciationPoint(form.CloseButtonBounds.Location)) return 44;
                }
                form.ClosePopup();
            }
            using (var form = new PracticeWindow(path))
            {
                if (!form.UsingGraduate || WordId(form.CurrentWord) != RankedGraduateIds.Value[1] || form.ClientSize.Height != 160)
                    return 34;
                form.InitializeShortcut();
                if (!form.hotkeyRegistered || form.Visible) return 36;
                using (var management = new ManagementWindow(form))
                {
                    management.Show();
                    Application.DoEvents();
                    if (!management.VerifyControls()) return 37;
                    if (screenshot != null)
                    {
                        using (var bitmap = new Bitmap(management.Width, management.Height))
                        {
                            management.DrawToBitmap(bitmap, new Rectangle(Point.Empty, management.Size));
                            bitmap.Save(Path.ChangeExtension(screenshot, ".management.png"), System.Drawing.Imaging.ImageFormat.Png);
                        }
                    }
                }
            }
            using (var form = new PracticeWindow(path))
            {
                if (form.SelectedDeck != Deck.Sentences || form.SelectedMode != MemoryMode ||
                    !form.AutomaticSpeech || !form.TypingSoundEnabled || form.graduateCompleted != 1)
                    return 38;
                form.SetAutomaticSpeech(false);
                form.SetTypingSound(false);
                form.SelectDeck(Deck.Graduate);
                form.SelectMode(FollowMode);
                var key = new Message();
                if (!form.ProcessCmdKey(ref key, Keys.Control | Keys.S)) return 141;
                if (form.graduateSchedule.FamiliarCount != 1 || WordId(form.CurrentWord) != RankedGraduateIds.Value[2])
                    return 39;
            }
            using (var form = new PracticeWindow(path))
            {
                if (form.graduateSchedule.FamiliarCount != 1 || form.GraduateSpelling.FamiliarCount != 1 ||
                    WordId(form.CurrentWord) != RankedGraduateIds.Value[2] ||
                    form.graduateCompleted != 2)
                    return 41;
                form.UndoGraduateAnswer();
                if (form.graduateSchedule.FamiliarCount != 0 || form.GraduateSpelling.FamiliarCount != 0 ||
                    WordId(form.CurrentWord) != RankedGraduateIds.Value[1] ||
                    form.graduateCompleted != 1) return 42;
            }
            // Simulate an older deck whose first two words were in the opposite order.
            var reordered = File.ReadAllLines(path).Take(22).ToArray();
            reordered[6] = "0";
            reordered[8] = "0";
            reordered[10] = string.Join(",", Enumerable.Range(0, GraduateGroupSize));
            reordered[16] = GraduateIdAt(1);
            reordered[17] = string.Join(",", new[] { GraduateIdAt(1), GraduateIdAt(0) }
                .Concat(Enumerable.Range(2, GraduateGroupSize - 2).Select(GraduateIdAt)));
            File.WriteAllLines(path, reordered);
            using (var form = new PracticeWindow(path))
            {
                if (!form.graduateFavorites.Contains(1) || form.graduateFavorites.Contains(0) ||
                    form.graduateSchedule.FamiliarCount != 0) return 63;
            }
            using (var form = new PracticeWindow(path))
            {
                form.SelectDeck(Deck.Words);
                form.SelectMode(MemoryMode);
                string hinted = form.Answer;
                string prefix = hinted.Substring(0, 1);
                form.input.Text = prefix;
                int beforeHint = form.CompletedCount;
                string statusBeforeHint = form.status.Text;
                form.ApplyHint();
                form.ApplyHint();
                if (!form.spellingHintVisible || form.input.Text != prefix ||
                    form.CompletedCount != beforeHint || form.result != Result.Pending) return 116;
                using (var bitmap = new Bitmap(form.Width, form.Height))
                using (var graphics = Graphics.FromImage(bitmap))
                    form.OnPaint(new PaintEventArgs(graphics, form.ClientRectangle));
                Rectangle spellingLine = form.firstPronunciationLine;
                if (spellingLine.Top != 10 || spellingLine.Height != 28 ||
                    form.status.Text != statusBeforeHint) return 119;
                form.input.AppendText(hinted.Substring(1));
                if (form.spellingHintVisible || form.result != Result.Correct) return 117;
                form.FinishFeedback();
                if (form.SelectedSpelling.IsRetry) return 65;
                for (int i = 0; i < GraduateSchedule.RetryDelay; i++)
                {
                    if (form.SelectedSpelling.IsRetry) return 66;
                    form.input.Text = form.Answer;
                    form.FinishFeedback();
                }
                if (form.Answer != hinted || !form.SelectedSpelling.IsRetry) return 67;
            }
            using (var form = new PracticeWindow(path))
            {
                int beforeReview = form.CompletedCount;
                if (!form.SelectedSpelling.IsRetry || !form.status.Text.Contains("返场")) return 68;
                form.input.Text = form.Answer;
                form.FinishFeedback();
                if (form.CompletedCount != beforeReview || form.SelectedSpelling.IsRetry) return 69;
            }
            File.WriteAllLines(path, new[] { "0", "2", "False", "False" });
            DateTime testDay = new DateTime(2026, 1, 1);
            string firstId = RankedGraduateIds.Value[0];
            using (var form = new PracticeWindow(path, () => testDay))
            {
                form.SelectDeck(Deck.Graduate);
                string spellingKey = "2." + form.SelectedSpelling.Current;
                form.ApplyHint();
                if (!form.spellingHintVisible || form.input.TextLength != 0) return 118;
                form.input.Text = form.Answer;
                form.FinishFeedback();
                if (form.graduateSpelled != 1 || form.GraduateSpelling.DueCount(testDay) != 0 ||
                    form.GraduateSpelling.DueCount(testDay.AddDays(1)) != 1 ||
                    form.spellingRatings[spellingKey] != SpellingRating.Forgotten ||
                    form.graduateSchedule.Current != firstId) return 110;
                form.SelectMode(FollowMode);
                string before = form.GraduateSpelling.Serialize();
                form.RevealGraduateRecall();
                form.CompleteGraduateWord(GraduateSchedule.Recall.Remembered, allowSpeech: false);
                if (form.GraduateSpelling.Serialize() != before) return 134;
            }
            using (var form = new PracticeWindow(path, () => testDay.AddDays(2)))
            {
                if (form.GraduateWaiting) form.ContinueGraduate();
                if (!form.GraduateRecall || form.GraduateRevealed || WordId(form.CurrentWord) != firstId ||
                    !form.input.ReadOnly) return 81;
                var key = new Message();
                if (!form.ProcessCmdKey(ref key, Keys.Space) || !form.GraduateRevealed) return 82;
            }
            using (var form = new PracticeWindow(path, () => testDay.AddDays(2)))
            {
                if (!form.GraduateRevealed) return 83;
                var key = new Message();
                if (!form.ProcessCmdKey(ref key, Keys.D1) || !form.GraduateWaiting || form.graduateSpelled != 1)
                    return 84;
                form.UndoGraduateAnswer();
                if (WordId(form.CurrentWord) != firstId || !form.GraduateRevealed) return 122;
                string before = form.graduateSchedule.Serialize();
                foreach (var rating in new[] { Keys.D2, Keys.D3 })
                {
                    if (!form.ProcessCmdKey(ref key, rating) ||
                        !form.ProcessCmdKey(ref key, Keys.Control | Keys.Z) ||
                        !form.GraduateRevealed || form.graduateSchedule.Serialize() != before) return 123;
                }
                form.RevealGraduateRecall();
                string beforeGroupEnd = form.graduateSchedule.Serialize();
                form.CompleteGraduateWord(GraduateSchedule.Recall.Remembered, allowSpeech: false);
                if (!form.GraduateWaiting || !form.GraduateGroupSummary.StartsWith("本组完成 1 词")) return 124;
                if (!form.ProcessCmdKey(ref key, Keys.Control | Keys.Z) || form.GraduateWaiting ||
                    !form.GraduateRevealed || form.graduateSchedule.Serialize() != beforeGroupEnd) return 125;
                form.SelectMode(MemoryMode);
                if (form.GraduateSpelling.Current != firstId || form.GraduateSpelling.IsRetry) return 135;
                form.input.Text = form.Answer;
                form.FinishFeedback(false);
                if (form.NeedsMeaningReview(firstId) || form.graduateSchedule.CanContinue ||
                    form.spellingRatings["2." + firstId] != SpellingRating.Remembered) return 136;
                for (int i = 0; i < 4; i++)
                {
                    form.input.Text = "@";
                    form.FinishFeedback(false);
                }
                string unsureId = form.GraduateSpelling.Current;
                form.input.Text = form.Answer;
                form.FinishFeedback(false);
                if (form.spellingRatings["2." + unsureId] != SpellingRating.Unsure ||
                    form.graduateSchedule.Current != unsureId) return 137;
                form.RevealGraduateRecall();
                form.CompleteGraduateWord(GraduateSchedule.Recall.Remembered, allowSpeech: false);
                if (!form.graduateSchedule.Waiting || form.graduateSchedule.CanContinue) return 138;
                for (int i = 0; i < 4; i++)
                {
                    form.input.Text = "@";
                    form.FinishFeedback(false);
                }
                string nextSupplement = form.GraduateSpelling.Current;
                form.input.Text = form.Answer;
                form.FinishFeedback(false);
                if (!form.graduateSchedule.Waiting || !form.graduateSchedule.CanContinue) return 139;
                form.SelectMode(FollowMode);
                if (!form.GraduateRecall || form.GraduateRevealed || WordId(form.CurrentWord) != nextSupplement) return 140;
            }
            File.WriteAllLines(path, new[] { "0", "2", "False", "False" });
            using (var form = new PracticeWindow(path, () => testDay))
            {
                form.SelectDeck(Deck.Graduate);
                var key = new Message();
                var repeatedKey = new Message { LParam = new IntPtr(0x40000000) };
                if (!form.ProcessCmdKey(ref key, Keys.Control | Keys.S) ||
                    !form.ProcessCmdKey(ref repeatedKey, Keys.Control | Keys.S) ||
                    form.graduateSpelled != 1 || form.GraduateSpelling.FamiliarCount != 1 ||
                    !form.GraduateSpelling.IsManuallyFamiliar(firstId) ||
                    form.GraduateSpelling.DueCount(testDay.AddYears(1)) != 0) return 142;

                string missedId = form.GraduateSpelling.Current;
                form.ApplyHint();
                for (int i = 0; i <= GraduateSchedule.RetryDelay; i++)
                {
                    form.input.Text = form.Answer;
                    form.FinishFeedback(false);
                }
                if (!form.GraduateSpelling.IsRetry || form.GraduateSpelling.Current != missedId ||
                    !form.NeedsMeaningReview(missedId)) return 143;
                int completedBeforeRetry = form.graduateSpelled;
                if (!form.ProcessCmdKey(ref key, Keys.Control | Keys.S) ||
                    form.GraduateSpelling.FamiliarCount != 2 || form.graduateSpelled != completedBeforeRetry ||
                    form.GraduateSpelling.IsRetry || form.NeedsMeaningReview(missedId)) return 144;
            }
            using (var form = new PracticeWindow(path, () => testDay))
            {
                if (form.GraduateSpelling.FamiliarCount != 2 ||
                    !form.GraduateSpelling.IsManuallyFamiliar(firstId) ||
                    form.GraduateSpelling.DueCount(testDay.AddYears(1)) != form.graduateSpelled - 2) return 145;
            }
            return 0;
        }
        finally
        {
            File.Delete(path);
        }
    }
}

