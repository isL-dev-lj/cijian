using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

internal sealed class ManagementWindow : Form
{
    private static readonly Color Canvas = Color.FromArgb(246, 247, 250);
    private static readonly Color Sidebar = Color.FromArgb(233, 236, 244);
    private static readonly Color Ink = Color.FromArgb(28, 36, 54);
    private static readonly Color Muted = Color.FromArgb(80, 91, 112);
    private static readonly Color Accent = Color.FromArgb(51, 91, 218);
    private static readonly Color LightAccent = Color.FromArgb(222, 230, 255);
    private readonly PracticeWindow practice;
    private readonly RadioButton[] decks;
    private readonly RadioButton[] modes;
    private readonly CheckBox speech = new CheckBox();
    private readonly CheckBox sounds = new CheckBox();
    private readonly Label[] metrics = new Label[4];
    private readonly Label deckProgress;
    private readonly Label modeHelp;
    private readonly Label readingSummary;
    private readonly Label readingBatch;
    private readonly Label readingPlan;
    private readonly Label shortcut;
    private readonly Label date;
    private readonly Label progress;
    private readonly Label chartSubtitle;
    private readonly PlanBar progressBar;
    private readonly ActivityChart chart;
    private readonly Button start;
    private bool syncing;
    private static readonly string[] ModeHelp = {
        "看完整拼写，熟悉单词或句子。",
        "按释义回忆拼写。Tab 看完整拼写，继续输入时收起。",
        "连续跟打，单独保存进度。"
    };

    public ManagementWindow(PracticeWindow practice, Action showUpdates = null)
    {
        this.practice = practice;
        Text = "词间 · 学习概览";
        Icon = Program.AppIcon;
        Font = new Font("Microsoft YaHei UI", 9);
        AutoScaleMode = AutoScaleMode.Font;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(930, 665);
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        BackColor = Canvas;
        ForeColor = Ink;

        var rail = new Panel { Bounds = new Rectangle(0, 0, 220, 665), BackColor = Sidebar };
        Controls.Add(rail);
        LabelAt(rail, "词间", 24, 25, 172, 40, Ink, 22, true);
        LabelAt(rail, "词库", 25, 94, 176, 22, Muted, 9, true);
        decks = AddChoices(rail, 24, 122, 176, 3,
            new object[] { "六级词库", "六级句子库", "考研大纲词频" },
            index => practice.SelectDeck((PracticeWindow.Deck)index));
        deckProgress = LabelAt(rail, "", 25, 233, 170, 18, Muted, 8);
        LabelAt(rail, "练习模式", 25, 254, 176, 22, Muted, 9, true);
        modes = AddChoices(rail, 24, 280, 176, 1, PracticeWindow.ModeNames, practice.SelectMode);
        modeHelp = LabelAt(rail, "", 25, 321, 173, 45, Muted);
        var importReading = new LinkLabel { Text = "导入阅读生词",
            Bounds = new Rectangle(25, 370, 166, 23), LinkColor = Accent, VisitedLinkColor = Accent };
        importReading.LinkClicked += (sender, args) => ImportReading();
        rail.Controls.Add(importReading);
        readingSummary = LabelAt(rail, "", 25, 394, 180, 20, Muted, 8);
        LabelAt(rail, "声音", 25, 420, 176, 25, Muted, 9, true);
        AddCheck(rail, speech, "自动朗读", 449);
        AddCheck(rail, sounds, "练习提示音", 480);
        if (showUpdates != null)
        {
            var updates = new LinkLabel { Text = "软件更新",
                Bounds = new Rectangle(25, 563, 166, 23), LinkColor = Accent, VisitedLinkColor = Accent };
            updates.LinkClicked += (sender, args) => showUpdates();
            rail.Controls.Add(updates);
        }

        LabelAt(this, "学习概览", 250, 27, 360, 42, Ink, 25, true);
        date = LabelAt(this, "", 252, 78, 370, 25, Muted, 10);
        start = new Button
        {
            Text = "开始练习", BackColor = Accent, ForeColor = Color.White,
            Bounds = new Rectangle(763, 42, 138, 38), FlatStyle = FlatStyle.Flat, UseVisualStyleBackColor = false
        };
        start.FlatAppearance.BorderSize = 0;
        start.FlatAppearance.MouseOverBackColor = Color.FromArgb(39, 76, 195);
        start.SizeChanged += (sender, args) => RoundButton(start);
        RoundButton(start);
        start.Click += (sender, args) => { Hide(); practice.Open(); };
        Controls.Add(start);
        AcceptButton = start;

        string[] labels = { "今日完成题数", "到期词", "已熟悉", "未学词" };
        for (int i = 0; i < metrics.Length; i++)
        {
            var card = new Card(251 + 165 * i, 119, 155, 87);
            Controls.Add(card);
            LabelAt(card, labels[i], 15, 12, 124, 21, Muted);
            metrics[i] = LabelAt(card, "", 14, 36, 125, 39, i == 0 ? Accent : Ink, 22, true);
        }

        var plan = new Card(251, 222, 650, 108);
        Controls.Add(plan);
        LabelAt(plan, "掌握进度", 17, 13, 200, 24, Ink, 12, true);
        progress = LabelAt(plan, "", 18, 74, 614, 24, Muted);
        progressBar = new PlanBar { Bounds = new Rectangle(18, 49, 614, 12) };
        plan.Controls.Add(progressBar);

        var week = new Card(251, 347, 650, 202);
        Controls.Add(week);
        LabelAt(week, "近 7 天练习", 17, 13, 280, 25, Ink, 12, true);
        chartSubtitle = LabelAt(week, "", 18, 44, 610, 24, Muted);
        chart = new ActivityChart { Bounds = new Rectangle(17, 73, 616, 110) };
        week.Controls.Add(chart);
        var reading = new Card(251, 563, 650, 59);
        Controls.Add(reading);
        LabelAt(reading, "阅读生词", 17, 16, 96, 25, Ink, 11, true);
        readingBatch = LabelAt(reading, "", 122, 8, 512, 21, Ink);
        readingPlan = LabelAt(reading, "", 122, 31, 512, 21, Muted);
        shortcut = LabelAt(this, "", 252, 633, 649, 26, Muted);

        speech.CheckedChanged += (sender, args) => { if (!syncing) practice.SetAutomaticSpeech(speech.Checked); };
        sounds.CheckedChanged += (sender, args) => { if (!syncing) practice.SetTypingSound(sounds.Checked); };
        Activated += (sender, args) => RefreshSettings();
        RefreshSettings();
    }

    private static Label LabelAt(Control parent, string text, int x, int y, int width, int height,
        Color foreground, float size = 9, bool bold = false)
    {
        var label = new Label
        {
            Text = text, Bounds = new Rectangle(x, y, width, height),
            BackColor = Color.Transparent, ForeColor = foreground,
            Font = new Font("Microsoft YaHei UI", size, bold ? FontStyle.Bold : FontStyle.Regular)
        };
        parent.Controls.Add(label);
        return label;
    }

    private static void AddCheck(Control parent, CheckBox check, string text, int y)
    {
        check.Text = text;
        check.Bounds = new Rectangle(25, y, 175, 27);
        parent.Controls.Add(check);
    }

    private RadioButton[] AddChoices(Control parent, int x, int y, int width, int rows,
        object[] choices, Action<int> onSelect)
    {
        int columns = (choices.Length + rows - 1) / rows;
        int tile = width / columns;
        var group = new Panel { Bounds = new Rectangle(x, y, width, rows * 37) };
        parent.Controls.Add(group);
        var buttons = new RadioButton[choices.Length];
        for (int i = 0; i < choices.Length; i++)
        {
            int index = i;
            var button = new RadioButton
            {
                Text = choices[i].ToString(), Appearance = Appearance.Button,
                TextAlign = ContentAlignment.MiddleCenter, FlatStyle = FlatStyle.Flat,
                Bounds = new Rectangle(i % columns * tile, i / columns * 37, tile - 4, 32)
            };
            button.FlatAppearance.BorderSize = 0;
            button.FlatAppearance.CheckedBackColor = LightAccent;
            button.FlatAppearance.MouseOverBackColor = Color.FromArgb(227, 232, 246);
            button.CheckedChanged += (sender, args) =>
            {
                button.ForeColor = button.Checked ? Accent : Ink;
                if (syncing || !button.Checked) return;
                onSelect(index);
                RefreshSummary();
            };
            group.Controls.Add(button);
            buttons[i] = button;
        }
        return buttons;
    }

    internal void RefreshSettings()
    {
        syncing = true;
        decks[(int)practice.SelectedDeck].Checked = true;
        modes[practice.SelectedMode].Checked = true;
        speech.Checked = practice.AutomaticSpeech;
        sounds.Checked = practice.TypingSoundEnabled;
        syncing = false;
        RefreshSummary();
    }

    private void RefreshSummary()
    {
        bool graduate = practice.SelectedDeck == PracticeWindow.Deck.Graduate;
        bool meaningReview = graduate && practice.SelectedMode == PracticeWindow.FollowMode;
        var schedule = practice.GraduateSpelling;
        DateTime today = practice.PracticeToday;
        int[] history = schedule.RecentAnswers(today);
        int familiar = schedule.FamiliarCount;
        int unseen = schedule.UnseenCount;
        int studying = schedule.TotalCount - unseen - familiar;
        date.Text = "考研词库  ·  " + today.ToString("M 月 d 日 dddd", CultureInfo.GetCultureInfo("zh-CN"));
        metrics[0].Text = Math.Max(0, history[6]).ToString("N0");
        metrics[1].Text = schedule.DueCount(today).ToString("N0");
        metrics[2].Text = familiar.ToString("N0");
        metrics[3].Text = unseen.ToString("N0");
        progress.Text = string.Format("已熟悉 {0:N0}  ·  学习中 {1:N0}  ·  全部 {2:N0} 词",
            familiar, studying, schedule.TotalCount);
        progressBar.SetProgress(familiar, studying, schedule.TotalCount);
        chartSubtitle.Text = history.Any(value => value >= 0)
            ? "每日完成题数  ·  — 表示暂无记录"
            : "完成第一道考研练习后，这里会显示每日题数。";
        chart.SetHistory(today, history);
        deckProgress.Text = practice.SelectedPracticeProgress;
        modes[0].Text = graduate ? "词义复习" : "跟打";
        modeHelp.Text = meaningReview
            ? "拼写模糊或忘了的词在这里补练。看英文想中文。"
            : ModeHelp[practice.SelectedMode];
        var readingSchedule = practice.GraduateSpelling;
        readingSummary.Text = string.Format("排队 {0} · 今日可引入 {1}", readingSchedule.ReadingPending, readingSchedule.NewReadingAvailable(today));
        var batch = practice.LatestAutomaticReading;
        readingBatch.Text = batch == null ? "暂无自动接收记录" : string.Format(
            "最近接收 {0:M月d日 HH:mm}  ·  提高优先级 {1}  ·  新增 {2}  ·  合并 {3}",
            batch.ReceivedAt.ToLocalTime(), batch.Boosted, batch.Added, batch.Merged);
        readingPlan.Text = (readingSchedule.Waiting ? "下组预排 " : "本组剩余 ") + readingSchedule.ReadingInQueue + " 个阅读词";
        if (readingSchedule.ReadingInQueue == 0 && readingSchedule.ReadingPending > 0 &&
            readingSchedule.DueCount(today) >= GraduateSchedule.PoolTarget)
            readingPlan.Text += "  ·  优先复习到期词";
        shortcut.Text = practice.PracticeShortcut;
        start.AccessibleDescription = "当前选择：" + decks[(int)practice.SelectedDeck].Text + "，" +
            modes[practice.SelectedMode].Text;
    }

    private void ImportReading()
    {
        using (var picker = new OpenFileDialog { Title = "导入 Reading Desk 生词",
            Filter = "词间生词文件 (*.json)|*.json", CheckFileExists = true })
        {
            if (picker.ShowDialog(this) != DialogResult.OK) return;
            try
            {
                string summary = practice.ImportReadingWords(picker.FileName);
                practice.SelectDeck(PracticeWindow.Deck.Graduate);
                practice.SelectMode(PracticeWindow.MemoryMode);
                RefreshSettings();
                MessageBox.Show(this, summary, "导入完成");
            }
            catch (Exception error)
            {
                if (!(error is System.IO.IOException ||
                error is UnauthorizedAccessException || error is ArgumentException ||
                error is InvalidOperationException || error is System.IO.InvalidDataException)) throw;
                MessageBox.Show(this, error.Message, "生词导入失败");
            }
        }
    }

    internal bool VerifyControls()
    {
        decks[(int)PracticeWindow.Deck.Sentences].Checked = true;
        modes[PracticeWindow.MemoryMode].Checked = true;
        speech.Checked = true;
        sounds.Checked = true;
        return !practice.Visible && practice.SelectedDeck == PracticeWindow.Deck.Sentences &&
            practice.SelectedMode == PracticeWindow.MemoryMode && practice.AutomaticSpeech && practice.TypingSoundEnabled &&
            metrics[3].Text == practice.GraduateSpelling.UnseenCount.ToString("N0") &&
            date.Text.StartsWith("考研词库", StringComparison.Ordinal) &&
            modes[PracticeWindow.FollowMode].Left < modes[PracticeWindow.MemoryMode].Left;
    }

    private static void RoundButton(Button button)
    {
        using (var path = RoundedPath(button.ClientRectangle, 14))
        {
            Region previous = button.Region;
            button.Region = new Region(path);
            if (previous != null) previous.Dispose();
        }
    }

    private static GraphicsPath RoundedPath(Rectangle bounds, int diameter)
    {
        var path = new GraphicsPath();
        diameter = Math.Min(diameter, Math.Min(bounds.Width, bounds.Height));
        path.AddArc(bounds.Left, bounds.Top, diameter, diameter, 180, 90);
        path.AddArc(bounds.Right - diameter, bounds.Top, diameter, diameter, 270, 90);
        path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
        path.AddArc(bounds.Left, bounds.Bottom - diameter, diameter, diameter, 90, 90);
        path.CloseFigure();
        return path;
    }

    private static void RoundedFill(Graphics graphics, Color color, Rectangle bounds, int diameter)
    {
        if (bounds.Width <= 0 || bounds.Height <= 0) return;
        using (var path = RoundedPath(bounds, diameter))
        using (var brush = new SolidBrush(color))
            graphics.FillPath(brush, path);
    }

    private sealed class Card : Panel
    {
        internal Card(int x, int y, int width, int height)
        {
            Bounds = new Rectangle(x, y, width, height);
            BackColor = Canvas;
            DoubleBuffered = true;
        }

        protected override void OnPaintBackground(PaintEventArgs args)
        {
            base.OnPaintBackground(args);
            args.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            RoundedFill(args.Graphics, Color.FromArgb(225, 229, 238), ClientRectangle, 23);
            RoundedFill(args.Graphics, Color.White, Rectangle.Inflate(ClientRectangle, -1, -1), 22);
        }
    }

    private sealed class PlanBar : Control
    {
        private int familiar;
        private int studying;
        private int total = 1;

        internal PlanBar()
        {
            BackColor = Color.White;
            DoubleBuffered = true;
            AccessibleName = "考研词库掌握进度";
        }

        internal void SetProgress(int familiar, int studying, int total)
        {
            this.familiar = familiar;
            this.studying = studying;
            this.total = Math.Max(1, total);
            AccessibleDescription = "已熟悉 " + familiar + "，正在学习 " + studying;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs args)
        {
            args.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            RoundedFill(args.Graphics, Color.FromArgb(235, 238, 245), ClientRectangle, Height);
            RoundedFill(args.Graphics, Color.FromArgb(156, 175, 241),
                new Rectangle(0, 0, (int)((long)Width * (familiar + studying) / total), Height), Height);
            RoundedFill(args.Graphics, Accent,
                new Rectangle(0, 0, (int)((long)Width * familiar / total), Height), Height);
        }
    }

    private sealed class ActivityChart : Control
    {
        private DateTime ending = DateTime.Today;
        private int[] counts = new int[7];

        internal ActivityChart()
        {
            BackColor = Color.White;
            DoubleBuffered = true;
            AccessibleName = "考研词库近七天练习";
        }

        internal void SetHistory(DateTime date, int[] history)
        {
            ending = date;
            counts = history;
            AccessibleDescription = string.Join("，", counts.Select((n, i) =>
                ending.AddDays(i - 6).ToString("M/d") + (n < 0 ? " 暂无记录" : " 完成 " + n + " 题")));
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs args)
        {
            var graphics = args.Graphics;
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            int column = Width / counts.Length;
            int baseline = Height - 24;
            int maximum = Math.Max(1, counts.Max());
            int barWidth = Math.Max(8, column / 3);
            int labelHeight = Font.Height + 3;
            using (var pen = new Pen(Color.FromArgb(230, 234, 242)))
                graphics.DrawLine(pen, 0, baseline, Width, baseline);
            var center = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding;
            for (int i = 0; i < counts.Length; i++)
            {
                int x = i * column;
                int height = counts[i] <= 0 ? 0 : Math.Max(3, (int)((long)(baseline - labelHeight - 2) * counts[i] / maximum));
                RoundedFill(graphics, i == 6 ? Accent : Color.FromArgb(149, 172, 243),
                    new Rectangle(x + (column - barWidth) / 2, baseline - height, barWidth, height), 8);
                TextRenderer.DrawText(graphics, counts[i] < 0 ? "—" : counts[i].ToString(), Font,
                    new Rectangle(x, baseline - height - labelHeight, column, labelHeight), Muted, center);
                TextRenderer.DrawText(graphics, i == 6 ? "今天" : ending.AddDays(i - 6).ToString("M/d"), Font,
                    new Rectangle(x, baseline + 4, column, labelHeight), i == 6 ? Accent : Muted, center);
            }
        }
    }
}
