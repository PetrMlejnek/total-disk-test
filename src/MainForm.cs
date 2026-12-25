using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace TotalDiskTest
{
    internal sealed class MainForm : Form
    {
        const int MapCells = 2500;

        readonly Options opt;
        readonly bool isAdmin;
        float k = 1f;

        ComboBox cbDisk, cbLang;
        string startPath;                    // disk, který se má vybrat po znovuotevření okna
        public SessionState RestartState;    // vyplněno, když se okno zavírá kvůli přepnutí jazyka
        Button btnRefresh, btnReport;
        ThemedButton btnTheme;
        Label lblInfo, banner;
        Tile tileHealth, tileTemp, tileCycles, tileHours, tileLife;
        TableLayoutPanel tilePanel;
        bool tilesForSsd;
        Label lblTempHdr, lblLoadHdr, lblSpeedHdr;
        ChartControl chTemp, chLoad, chSpeed;
        TabControl tabs;
        RadioButton rbQuick, rbFull, rbMapRead, rbMapWrite;
        Button btnRead, btnWrite, btnBoth, btnStop, btnRetest;
        bool autoRetestDone;                 // vývojová pomůcka --autoretest už proběhla
        Label lblNote;
        StatusLabel lblStatus;
        string busyNeighbour;           // disk ve stejném rámečku USB, který právě pracuje (null = žádný)
        SpeedVerdict speedShown;        // naposledy zobrazené posouzení rychlosti běžícího testu
        SpeedLevel speedPending;        // úroveň, na kterou se posouzení chystá přejít, a kolikrát po sobě už vyšla
        int speedPendingTicks;
        string statusTip = "";
        ThemedProgress progress;
        BlockMapControl map;
        LegendControl legend;
        BufferedListView lvSmart;
        List<Health> smartStates = new List<Health>();     // stav jednotlivých řádků tabulky SMART, pro barevný příznak
        const int SmartStatusColumn = 6;
        Label lblSmartHdr;
        TextBox txtLog;
        System.Windows.Forms.Timer uiTimer;
        Font statusFont, statusBoldFont;

        List<DiskInfo> disks = new List<DiskInfo>();
        DiskInfo current;
        bool suppressSelect;
        volatile int monGeneration;
        volatile bool closing;
        bool forceClose;
        bool verdictPending;        // zobrazený verdikt vznikl bez údajů SMART a doplní se, až se načtou
        SmartData smart;
        DateTime monStart;
        readonly List<PointF> tempPts = new List<PointF>();
        readonly List<float> loadHist = new List<float>();
        int tempMin = int.MaxValue, tempMax = int.MinValue;
        string lastTitle = "";

        SurfaceTester tester;
        TestResult readResult, writeResult;
        readonly List<TestResult> runResults = new List<TestResult>();
        readonly ToolTip tip = NewTip();
        string healthHint = "";
        bool runQuick;
        TestKind? pendingKind;      // oba testy po sobě: test, který se spustí po právě běžícím; null = žádný
        int tick;

        public MainForm(Options options, bool admin, SessionState restored)
        {
            opt = options;
            isAdmin = admin;
            Text = App.Title;
            Font = new Font("Segoe UI", 9f);
            AutoScaleMode = AutoScaleMode.None;
            // Ne CreateGraphics(): to by vytvořilo okno dřív, než se nastaví jeho poloha a velikost, a Windows by ho pak
            // neumístily na střed (na nízké obrazovce mohl spodek okna vyjet mimo ni).
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) k = g.DpiX / 96f;
            BackColor = Theme.Back;
            ForeColor = Theme.Text;
            Theme.DarkTitleBar(this);
            StartPosition = FormStartPosition.CenterScreen;
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            if (options != null && options.ScreenW > 0) wa = new Rectangle(wa.X, wa.Y, Math.Min(wa.Width, options.ScreenW), Math.Min(wa.Height, options.ScreenH));
            Size = new Size(Math.Min(S(1220), wa.Width), Math.Min(S(920), wa.Height));
            MinimumSize = new Size(Math.Min(S(1000), wa.Width), Math.Min(S(720), wa.Height));
            statusFont = new Font("Segoe UI", 9f);
            statusBoldFont = new Font("Segoe UI Semibold", 9.75f);
            BuildUi();
            ClientSizeChanged += delegate { ApplyCompactLayout(); };
            Shown += delegate { ApplyCompactLayout(); };
            // Kdo prochází jeden disk za druhým a zajímá ho hlavně SMART, najde příště otevřenou kartu, kterou si sám zvolil.
            // Neplatí pro vývojářské běhy (soubor místo disku, zadaná karta) ani po přepnutí jazyka, kde se karta přenáší.
            bool ownRun = options == null || (options.Tab < 0 && options.Image == null && options.AutoStart == null);
            int savedTab;
            if (ownRun && restored == null && int.TryParse(Settings.Get("tab"), out savedTab) && savedTab > 0 && savedTab < tabs.TabCount)
                tabs.SelectedIndex = savedTab;
            tabs.SelectedIndexChanged += delegate
            {
                ApplyCompactLayout();
                if (ownRun && !tabByProgram) userTab = tabs.SelectedIndex;
            };
            KeyPreview = true;
            ApplyCompactLayout();
            rbMapRead.CheckedChanged += delegate { UpdateButtons(); };     // tlačítko pro opakování patří k testu, který je vidět v mapě

            uiTimer = new System.Windows.Forms.Timer();
            uiTimer.Interval = 250;
            uiTimer.Tick += delegate { OnUiTick(); UpdateTaskbar(); };
            if (restored != null)
            {
                // Okno se znovu otevírá po přepnutí jazyka: na stejném místě a ve stejné velikosti.
                StartPosition = FormStartPosition.Manual;
                Bounds = restored.Bounds;
                WindowState = restored.WindowState;
                startPath = restored.DiskPath;
            }
            Load += delegate
            {
                RefreshDisks();
                if (restored != null)
                {
                    Restore(restored);
                    opt.AutoStart = null;      // automatické spuštění testu se po přepnutí jazyka neopakuje
                }
                uiTimer.Start();
                StartAutomation();
            };
            FormClosing += OnClosing;
            FormClosed += delegate { ShutDown(); };
        }

        int S(int px) { return (int)Math.Round(px * k); }

        TableLayoutPanel rootTable, testTable;
        bool compactLayout;

        /// <summary>
        /// V nízkém okně (monitor 1024 × 768) ubere výšku grafům nahoře i grafu rychlosti, aby zbylo místo na mapu povrchu.
        /// Bez toho na mapu zbyl jen úzký proužek.
        /// </summary>
        void ApplyCompactLayout()
        {
            if (rootTable == null || testTable == null || WindowState == FormWindowState.Minimized) return;
            bool compact = ClientSize.Height < S(800);
            // Mapa povrchu je na kartě testu to hlavní. Když by na ni kvůli nízké obrazovce nebo upozorněním nad kartami
            // zbyl jen proužek, grafy se ještě sníží a nakonec se graf rychlosti skryje (rychlost dál ukazuje řádek nad ním).
            // Výška mapy je známá jen tehdy, když je karta testu vidět; jinak zůstává poslední rozvržení.
            if (map == null || !map.Visible)
            {
                if (rowLevel < 0 || compact != compactLayout) SetChartRows(compact, 0);
                return;
            }
            SetChartRows(compact, 0);
            if (map.Height < S(80)) SetChartRows(compact, 1);
            if (map.Height < S(80)) SetChartRows(compact, 2);
        }

        int rowLevel = -1;      // jak moc jsou grafy stlačené: 0 = běžně, 1 = nižší, 2 = graf rychlosti je skrytý

        void SetChartRows(bool compact, int level)
        {
            compactLayout = compact;
            rowLevel = level;
            rootTable.RowStyles[4].Height = S(level >= 1 ? 80 : compact ? 112 : 150);
            testTable.RowStyles[7].Height = S(level >= 2 ? 0 : level == 1 ? 60 : compact ? 78 : 100);
        }

        protected override void CreateHandle()
        {
            base.CreateHandle();
            AppIcon.Apply(Handle);       // ikona programu místo výchozí ikony Windows Forms
        }

        // ------------------------------------------------------------------ sestavení okna

        TableLayoutPanel NewTable(int cols, int rows)
        {
            TableLayoutPanel t = new TableLayoutPanel();
            t.ColumnCount = cols;
            t.RowCount = rows;
            t.Margin = Padding.Empty;
            t.Dock = DockStyle.Fill;
            return t;
        }

        Label NewLabel(string text)
        {
            Label l = new Label();
            l.Text = text;
            l.AutoSize = true;
            l.Anchor = AnchorStyles.Left;
            l.Margin = new Padding(0, 0, S(6), 0);
            return l;
        }

        Button NewButton(string text)
        {
            Button b = new ThemedButton();
            b.Text = text;
            b.AutoSize = true;
            b.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            b.Padding = new Padding(S(8), S(2), S(8), S(2));
            b.Margin = new Padding(0, 0, S(6), 0);
            b.Anchor = AnchorStyles.Left;
            b.UseVisualStyleBackColor = true;
            return b;
        }

        RadioButton NewRadio(string text)
        {
            RadioButton r = new ThemedRadio();
            r.Text = text;
            r.AutoSize = true;
            r.Anchor = AnchorStyles.Left;
            r.Margin = new Padding(0, 0, S(12), 0);
            return r;
        }

        FlowLayoutPanel NewFlow()
        {
            FlowLayoutPanel f = new FlowLayoutPanel();
            f.Dock = DockStyle.Fill;
            f.WrapContents = false;
            f.Margin = Padding.Empty;
            return f;
        }

        void BuildUi()
        {
            TableLayoutPanel root = rootTable = NewTable(1, 7);
            root.Padding = new Padding(S(10), S(8), S(10), S(4));
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, S(34)));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, S(96)));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, S(150)));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, S(26)));
            Controls.Add(root);

            // --- výběr disku
            TableLayoutPanel bar = NewTable(6, 1);
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            bar.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            cbDisk = new ThemedCombo(false);
            cbDisk.DropDownStyle = ComboBoxStyle.DropDownList;
            cbDisk.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            cbDisk.Margin = new Padding(0, 0, S(8), 0);
            // Před názvem každého disku je barevná značka jeho stavu SMART, takže je přehled o všech discích bez proklikávání.
            cbDisk.DrawMode = DrawMode.OwnerDrawFixed;
            cbDisk.ItemHeight = Font.Height + S(2);
            cbDisk.DrawItem += DiskItemDraw;
            cbDisk.SelectedIndexChanged += delegate
            {
                if (suppressSelect) return;
                int i = cbDisk.SelectedIndex;
                SelectDisk(i >= 0 && i < disks.Count ? disks[i] : null);
            };
            btnRefresh = NewButton(L.T("Načíst disky znovu", "Reload disks"));
            btnRefresh.Click += delegate { RefreshDisks(); };
            btnReport = NewButton(L.T("Uložit zprávu…", "Save report…"));
            btnReport.Click += delegate { SaveReport(); };
            cbLang = new ThemedCombo(true);
            if (Theme.Dark) cbLang.ItemHeight = Font.Height + S(2);
            cbLang.DropDownStyle = ComboBoxStyle.DropDownList;
            foreach (Language lang in L.Languages)
            {
                cbLang.Items.Add(lang.Name);        // názvy jazyků se nepřekládají
                if (lang.Code == L.Code) cbLang.SelectedIndex = cbLang.Items.Count - 1;
            }
            cbLang.Width = S(104);
            cbLang.DropDownWidth = S(150);
            cbLang.MaxDropDownItems = 20;
            cbLang.Anchor = AnchorStyles.Left;
            cbLang.Margin = new Padding(0, 0, S(6), 0);
            cbLang.SelectedIndexChanged += delegate
            {
                int i = cbLang.SelectedIndex;
                if (i >= 0 && i < L.Languages.Count) ChangeLanguage(L.Languages[i].Code);
            };
            bar.Controls.Add(NewLabel(L.T("Disk:", "Disk:")), 0, 0);
            bar.Controls.Add(cbDisk, 1, 0);
            bar.Controls.Add(btnRefresh, 2, 0);
            bar.Controls.Add(btnReport, 3, 0);
            bar.Controls.Add(cbLang, 4, 0);
            // Přepínač vzhledu: světlý, tmavý, nebo podle nastavení Windows. Je to malé tlačítko se značkou, aby neubíralo místo názvu disku.
            btnTheme = new ThemedButton();
            btnTheme.HalfCircle = true;
            btnTheme.UseVisualStyleBackColor = true;
            btnTheme.Anchor = AnchorStyles.Left;
            btnTheme.Margin = Padding.Empty;
            btnTheme.Size = new Size(S(28), S(25));
            btnReport.SizeChanged += delegate { btnTheme.Size = new Size(btnReport.Height + S(2), btnReport.Height); };
            btnTheme.AccessibleName = L.T("Vzhled okna: světlý, tmavý nebo podle systému", "Window appearance: light, dark, or the same as the system");
            tip.SetToolTip(btnTheme, btnTheme.AccessibleName);
            btnTheme.Click += delegate { ShowThemeMenu(); };
            bar.Controls.Add(btnTheme, 5, 0);
            root.Controls.Add(bar, 0, 0);

            // --- podrobnosti o disku a upozornění
            lblInfo = new Label();
            lblInfo.AutoSize = true;
            lblInfo.Dock = DockStyle.Fill;
            lblInfo.ForeColor = Theme.Muted;
            lblInfo.Margin = new Padding(0, S(2), 0, S(6));
            root.Controls.Add(lblInfo, 0, 1);

            banner = new Label();
            banner.AutoSize = true;
            banner.Dock = DockStyle.Fill;
            banner.BackColor = Theme.BannerBack;
            banner.ForeColor = Theme.BannerText;
            banner.Padding = new Padding(S(8), S(6), S(8), S(6));
            banner.Margin = new Padding(0, 0, 0, S(8));
            banner.Visible = false;
            root.Controls.Add(banner, 0, 2);

            // --- dlaždice
            // Pátá dlaždice (životnost) se ukazuje jen u SSD, u plotnových disků má její sloupec nulovou šířku.
            TableLayoutPanel tiles = NewTable(5, 1);
            for (int i = 0; i < 5; i++) tiles.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, i < 4 ? 25f : 0f));
            tiles.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            tileHealth = new Tile(); tileTemp = new Tile(); tileCycles = new Tile(); tileHours = new Tile(); tileLife = new Tile();
            Tile[] all = { tileHealth, tileTemp, tileCycles, tileHours, tileLife };
            for (int i = 0; i < 5; i++)
            {
                all[i].Dock = DockStyle.Fill;
                all[i].Margin = new Padding(i == 0 ? 0 : S(4), 0, i >= 3 ? 0 : S(4), S(8));
                tiles.Controls.Add(all[i], i, 0);
            }
            // Zalomí-li se na některé dlaždici poznámka na dva řádky, je celý řádek dlaždic o řádek textu vyšší.
            EventHandler fitTiles = delegate
            {
                bool two = false;
                foreach (Tile tile in all) two |= tile.Visible && tile.TwoLines;
                int h = S(two ? 110 : 96);
                if ((int)rootTable.RowStyles[3].Height == h) return;
                rootTable.RowStyles[3].Height = h;
                ApplyCompactLayout();
            };
            foreach (Tile tile in all) tile.TwoLinesChanged += fitTiles;
            tileLife.Visible = false;
            tilePanel = tiles;
            root.Controls.Add(tiles, 0, 3);

            // --- grafy teploty a vytížení
            TableLayoutPanel charts = NewTable(2, 1);
            charts.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
            charts.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
            charts.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            chTemp = new ChartControl();
            chTemp.AutoY = true; chTemp.AutoYMinSpan = 10; chTemp.LineColor = Theme.TempLine;
            chTemp.EmptyText = L.T("teplota není k dispozici", "temperature not available");
            chLoad = new ChartControl();
            chLoad.YMin = 0; chLoad.YMax = 100; chLoad.XMin = 0; chLoad.XMax = 59; chLoad.LineColor = Theme.Good;
            lblTempHdr = new Label();
            lblLoadHdr = new Label();
            charts.Controls.Add(ChartPanel(lblTempHdr, chTemp, new Padding(0, 0, S(4), S(6))), 0, 0);
            charts.Controls.Add(ChartPanel(lblLoadHdr, chLoad, new Padding(S(4), 0, 0, S(6))), 1, 0);
            root.Controls.Add(charts, 0, 4);

            // --- záložky
            tabs = new ThemedTabs();
            tabs.Dock = DockStyle.Fill;
            tabs.Margin = Padding.Empty;
            TabPage tpTest = new TabPage(L.T("Test povrchu", "Surface test"));
            TabPage tpSmart = new TabPage("SMART");
            TabPage tpLog = new TabPage(L.T("Protokol", "Log"));
            foreach (TabPage tp in new TabPage[] { tpTest, tpSmart, tpLog })
            {
                tp.UseVisualStyleBackColor = false;
                tp.BackColor = Theme.Card;
                tp.Padding = new Padding(S(8));
                tabs.TabPages.Add(tp);
            }
            root.Controls.Add(tabs, 0, 5);
            BuildTestTab(tpTest);
            BuildSmartTab(tpSmart);

            txtLog = new TextBox();
            txtLog.Multiline = true;
            txtLog.ReadOnly = true;
            txtLog.ScrollBars = ScrollBars.Vertical;
            txtLog.Dock = DockStyle.Fill;
            txtLog.BackColor = Theme.Card;
            if (Theme.Dark) txtLog.ForeColor = Theme.Text;
            Theme.DarkScrollBars(txtLog);
            txtLog.BorderStyle = BorderStyle.None;
            txtLog.Font = new Font("Consolas", 9f);
            tpLog.Controls.Add(txtLog);

            // --- patička: verze, autor a odkazy na stránku projektu
            TableLayoutPanel foot = NewTable(2, 1);
            foot.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            foot.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            foot.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            foot.Margin = new Padding(0, S(4), 0, 0);
            Label about = NewLabel(App.NameVersion + "   ·   © " + App.Year + " " + App.Author + "   ·   " +
                                   L.T("svobodný software (licence MIT), bez záruky", "free software (MIT license), no warranty"));
            about.ForeColor = Theme.Muted;
            // Levý text vyplní zbytek řádku: na úzkém okně se zkrátí on (s výpustkou), odkazy zůstanou celé.
            about.AutoSize = false;
            about.Dock = DockStyle.Fill;
            about.AutoEllipsis = true;
            about.TextAlign = ContentAlignment.MiddleLeft;
            FlowLayoutPanel links = new FlowLayoutPanel();
            links.AutoSize = true;
            links.WrapContents = false;
            links.Margin = Padding.Empty;
            links.Anchor = AnchorStyles.Right;
            links.Controls.Add(NewLink(L.T("Aktualizace ke stažení", "Download updates"), App.Releases));
            links.Controls.Add(NewLink(L.T("Web projektu (GitHub)", "Project page (GitHub)"), App.Website));
            // Dobrovolný příspěvek: jen obyčejný odkaz. Program na něj nikdy sám neupozorňuje a nic se za něj neodemyká.
            if (App.Donate.Length > 0) links.Controls.Add(NewLink(L.T("Podpořit autora", "Support the author"), App.Donate));
            foot.Controls.Add(about, 0, 0);
            foot.Controls.Add(links, 1, 0);
            root.Controls.Add(foot, 0, 6);
        }

        LinkLabel NewLink(string text, string url)
        {
            LinkLabel l = new LinkLabel();
            l.Text = text;
            l.AutoSize = true;
            l.Anchor = AnchorStyles.Left;
            l.Margin = new Padding(S(16), 0, 0, 0);
            l.LinkColor = Theme.Accent;
            l.ActiveLinkColor = Theme.Accent;
            l.LinkBehavior = LinkBehavior.HoverUnderline;
            l.LinkClicked += delegate { OpenUrl(url); };
            tip.SetToolTip(l, url);
            return l;
        }

        /// <summary>
        /// Otevře adresu ve výchozím prohlížeči. Program obvykle běží s právy správce a prohlížeč spuštěný
        /// přímo z něj by je zdědil. Odkaz proto otevře Průzkumník: požadavek převezme jeho už běžící
        /// proces s právy přihlášeného uživatele.
        /// </summary>
        void OpenUrl(string url)
        {
            try
            {
                System.Diagnostics.ProcessStartInfo psi = isAdmin
                    ? new System.Diagnostics.ProcessStartInfo("explorer.exe", "\"" + url + "\"")
                    : new System.Diagnostics.ProcessStartInfo(url);
                psi.UseShellExecute = !isAdmin;
                System.Diagnostics.Process.Start(psi);
            }
            catch (Exception)
            {
                string copied = "";
                try { Clipboard.SetText(url); copied = L.T("\n\nAdresa je zkopírovaná do schránky.", "\n\nThe address has been copied to the clipboard."); }
                catch (Exception) { }
                MessageBox.Show(this, L.T("Odkaz se nepodařilo otevřít:\n", "The link could not be opened:\n") + url + copied,
                                App.Name, MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        Panel ChartPanel(Label header, ChartControl chart, Padding margin)
        {
            Panel p = new Panel();
            p.Dock = DockStyle.Fill;
            p.Margin = margin;
            chart.Dock = DockStyle.Fill;
            header.Dock = DockStyle.Top;
            header.Height = S(20);
            header.AutoEllipsis = true;
            p.Controls.Add(chart);     // vyplní zbytek
            p.Controls.Add(header);    // přidaný později = ukotvený dřív (nahoře)
            return p;
        }

        /// <summary>Řádek, jehož obsah se v úzkém okně zalomil, dostane potřebnou výšku.</summary>
        void FitFlowRow(FlowLayoutPanel f, int row, int min)
        {
            if (testTable == null || f.Width <= 0) return;
            int h = Math.Max(min, f.GetPreferredSize(new Size(f.Width, 0)).Height);
            if ((int)testTable.RowStyles[row].Height == h) return;
            testTable.RowStyles[row].Height = h;
            ApplyCompactLayout();       // vyšší řádek ubral místo mapě
        }

        /// <summary>
        /// Řádek s výsledkem testu má běžně dva řádky textu. Delší verdikt, hlavně v jiných jazycích, dostane víc místa
        /// (nejvýš čtyři řádky), aby neskončil třemi tečkami.
        /// </summary>
        void FitStatusRow()
        {
            if (testTable == null || lblStatus == null || testTable.RowStyles.Count < 4) return;
            int h = Math.Max(S(40), Math.Min(S(76), lblStatus.PlainHeight(lblStatus.Width) + S(4)));
            if ((int)testTable.RowStyles[3].Height == h) return;
            testTable.RowStyles[3].Height = h;
            ApplyCompactLayout();
        }

        void BuildTestTab(TabPage page)
        {
            TableLayoutPanel t = testTable = NewTable(1, 8);
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            t.RowStyles.Add(new RowStyle(SizeType.Absolute, S(28)));
            t.RowStyles.Add(new RowStyle(SizeType.Absolute, S(38)));
            t.RowStyles.Add(new RowStyle(SizeType.Absolute, S(18)));
            t.RowStyles.Add(new RowStyle(SizeType.Absolute, S(40)));     // dva řádky: verdikt po testu bývá delší
            t.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            t.RowStyles.Add(new RowStyle(SizeType.Absolute, S(26)));
            t.RowStyles.Add(new RowStyle(SizeType.Absolute, S(20)));
            t.RowStyles.Add(new RowStyle(SizeType.Absolute, S(100)));
            page.Controls.Add(t);

            FlowLayoutPanel scope = NewFlow();
            rbQuick = NewRadio(L.T("Rychlý – vzorky rozložené po celém disku (minuty)", "Quick – samples spread across the whole disk (minutes)"));
            rbFull = NewRadio(L.T("Úplný – celý povrch (hodiny)", "Full – entire surface (hours)"));
            rbQuick.Checked = true;
            scope.Controls.Add(NewLabel(L.T("Rozsah testu:", "Test scope:")));
            scope.Controls.Add(rbQuick);
            scope.Controls.Add(rbFull);
            // Poznámka, proč disk nejde testovat zápisem. Je tady, aby řádek tlačítek zůstal i v nejužším okně celý vidět.
            lblNote = NewLabel("");
            lblNote.ForeColor = Theme.Muted;
            lblNote.Margin = new Padding(S(14), 0, 0, 0);
            scope.Controls.Add(lblNote);
            t.Controls.Add(scope, 0, 0);

            FlowLayoutPanel buttons = NewFlow();
            btnRead = NewButton(L.T("▶  Test čtení", "▶  Read test"));
            btnWrite = NewButton(L.T("▶  Test zápisu", "▶  Write test"));
            btnBoth = NewButton(L.T("▶  Oba testy po sobě (čtení, pak zápis)", "▶  Both tests in sequence (read, then write)"));
            btnStop = NewButton(L.T("■  Zastavit", "■  Stop"));
            btnRetest = NewButton(RetestText(0));
            btnRetest.Margin = new Padding(S(12), 0, S(6), 0);
            btnRetest.Enabled = false;
            tip.SetToolTip(btnRetest, L.T("Znovu otestuje jen bloky, které test zobrazený v mapě označil jako pomalé nebo chybné.\r\nKaždý blok zkusí třikrát a počítá se nejhorší výsledek.",
                                          "Tests again only the blocks that the test shown in the map marked as slow or bad.\r\nEach block is tried three times and the worst result counts."));
            btnRead.Click += delegate { StartTest(TestKind.Read, false, false); };
            btnWrite.Click += delegate { StartTest(TestKind.Write, false, false); };
            btnBoth.Click += delegate { StartTest(BothFirst(), true, false); };
            btnStop.Click += delegate { StopTest(); };
            btnRetest.Click += delegate { StartRetest(false); };
            buttons.Controls.Add(btnRead);
            buttons.Controls.Add(btnWrite);
            buttons.Controls.Add(btnBoth);
            buttons.Controls.Add(btnStop);
            buttons.Controls.Add(btnRetest);
            t.Controls.Add(buttons, 0, 1);
            // V některých jazycích jsou popisky delší a v úzkém okně by se řádek nevešel: pak se zalomí
            // a řádek tabulky se zvýší, místo aby poslední tlačítko zmizelo za okrajem.
            foreach (Control c in buttons.Controls) c.Margin = new Padding(c.Margin.Left, 0, c.Margin.Right, S(6));
            buttons.WrapContents = true;
            scope.WrapContents = true;
            buttons.Layout += delegate { FitFlowRow(buttons, 1, S(38)); };
            scope.Layout += delegate { FitFlowRow(scope, 0, S(28)); };

            progress = new ThemedProgress();
            progress.Minimum = 0; progress.Maximum = 1000;
            progress.Dock = DockStyle.Fill;
            progress.Margin = new Padding(0, S(2), 0, S(2));
            t.Controls.Add(progress, 0, 2);

            lblStatus = new StatusLabel();
            lblStatus.Dock = DockStyle.Fill;
            lblStatus.TextAlign = ContentAlignment.MiddleLeft;
            lblStatus.AutoEllipsis = true;
            lblStatus.Margin = Padding.Empty;
            t.Controls.Add(lblStatus, 0, 3);
            lblStatus.TextChanged += delegate { FitStatusRow(); };
            lblStatus.SizeChanged += delegate { FitStatusRow(); };

            map = new BlockMapControl();
            map.PlaceholderCells = MapCells;
            map.Dock = DockStyle.Fill;
            map.Margin = new Padding(0, S(4), 0, 0);
            map.HoverChanged += OnMapHover;
            t.Controls.Add(map, 0, 4);

            // Pod mapou: vlevo legenda, vpravo volba, čí mapa je vidět (testu čtení, nebo zápisu).
            Panel legendRow = new Panel();
            legendRow.Dock = DockStyle.Fill;
            legendRow.Margin = Padding.Empty;
            legend = new LegendControl();
            legend.Dock = DockStyle.Fill;
            legend.Margin = Padding.Empty;
            FlowLayoutPanel mapSel = new FlowLayoutPanel();
            mapSel.AutoSize = true;
            mapSel.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            mapSel.WrapContents = false;
            mapSel.Dock = DockStyle.Right;
            mapSel.Margin = Padding.Empty;
            mapSel.Padding = new Padding(0, S(3), 0, 0);
            Label mapLabel = NewLabel(L.T("Zobrazit mapu:", "Show map:"));
            mapLabel.Margin = new Padding(0, 0, S(6), 0);
            rbMapRead = NewRadio(L.T("čtení", "read"));
            rbMapWrite = NewRadio(L.T("zápisu", "write"));
            rbMapWrite.Margin = new Padding(rbMapWrite.Margin.Left, rbMapWrite.Margin.Top, 0, rbMapWrite.Margin.Bottom);
            rbMapRead.Checked = true;
            mapSel.Controls.Add(mapLabel);
            mapSel.Controls.Add(rbMapRead);
            mapSel.Controls.Add(rbMapWrite);
            legendRow.Controls.Add(legend);       // vyplní zbytek řádku
            legendRow.Controls.Add(mapSel);       // ukotvený vpravo
            t.Controls.Add(legendRow, 0, 5);

            lblSpeedHdr = new Label();
            lblSpeedHdr.Dock = DockStyle.Fill;
            lblSpeedHdr.TextAlign = ContentAlignment.BottomLeft;
            lblSpeedHdr.ForeColor = Theme.Muted;
            lblSpeedHdr.AutoEllipsis = true;
            lblSpeedHdr.Margin = Padding.Empty;
            t.Controls.Add(lblSpeedHdr, 0, 6);

            chSpeed = new ChartControl();
            chSpeed.Dock = DockStyle.Fill;
            chSpeed.Margin = Padding.Empty;
            chSpeed.XMin = 0; chSpeed.XMax = 100;
            chSpeed.AutoY = true; chSpeed.AutoYFromZero = true; chSpeed.AutoYMinSpan = 0.5f;     // i disk, který dá jen 0,4 MB/s (Maxtor 7080AT z roku 1991), má mít křivku vidět
            chSpeed.EmptyText = L.T("graf se vykreslí během testu", "the chart is drawn during the test");
            t.Controls.Add(chSpeed, 0, 7);
        }

        void BuildSmartTab(TabPage page)
        {
            TableLayoutPanel t = NewTable(1, 4);
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            t.RowStyles.Add(new RowStyle(SizeType.Absolute, S(24)));
            t.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            page.Controls.Add(t);

            lblSmartHdr = new Label();
            lblSmartHdr.Dock = DockStyle.Fill;
            lblSmartHdr.TextAlign = ContentAlignment.MiddleLeft;
            lblSmartHdr.AutoEllipsis = true;
            lblSmartHdr.Margin = Padding.Empty;
            t.Controls.Add(lblSmartHdr, 0, 0);

            lvSmart = new BufferedListView();
            lvSmart.ShowItemToolTips = true;        // vysvětlení údaje po najetí myší na řádek
            lvSmart.View = View.Details;
            lvSmart.FullRowSelect = true;
            lvSmart.HideSelection = true;
            lvSmart.HeaderStyle = ColumnHeaderStyle.Nonclickable;
            lvSmart.Dock = DockStyle.Fill;
            lvSmart.Margin = Padding.Empty;
            if (Theme.Dark)
            {
                lvSmart.BackColor = Theme.Card;
                lvSmart.ForeColor = Theme.Text;
                lvSmart.BorderStyle = BorderStyle.FixedSingle;
                Theme.DarkScrollBars(lvSmart);
            }
            lvSmart.Columns.Add("ID", S(44));
            lvSmart.Columns.Add(L.T("Atribut", "Attribute"), S(460));
            lvSmart.Columns.Add(L.T("Hodnota", "Value"), S(76), HorizontalAlignment.Right);
            lvSmart.Columns.Add(L.T("Nejhorší", "Worst"), S(76), HorizontalAlignment.Right);
            lvSmart.Columns.Add(L.T("Práh", "Thresh."), S(64), HorizontalAlignment.Right);
            lvSmart.Columns.Add(L.T("Naměřený údaj", "Raw value"), S(170), HorizontalAlignment.Right);
            lvSmart.Columns.Add(L.T("Stav", "Status"), S(120));
            // Sloupec Stav má před textem barevný čtvereček ve stejných barvách jako mapa povrchu. Ostatní sloupce kreslí Windows.
            lvSmart.OwnerDraw = true;
            lvSmart.DrawColumnHeader += SmartHeaderDraw;
            lvSmart.DrawItem += SmartItemDraw;
            lvSmart.DrawSubItem += SmartCellDraw;
            lvSmart.ClientSizeChanged += delegate { FitSmartColumns(); };
            t.Controls.Add(lvSmart, 0, 1);

            // Vlastní test disku: vlevo stav nebo poslední výsledek, vpravo tlačítka.
            TableLayoutPanel self = new TableLayoutPanel();
            self.ColumnCount = 2;
            self.RowCount = 1;
            self.AutoSize = true;
            self.Dock = DockStyle.Fill;
            self.Margin = new Padding(0, S(6), 0, 0);
            self.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            self.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            self.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            lblSelf = new Label();
            lblSelf.AutoSize = true;
            lblSelf.Dock = DockStyle.Fill;
            lblSelf.TextAlign = ContentAlignment.MiddleLeft;
            lblSelf.Margin = new Padding(0, 0, S(8), 0);
            self.Controls.Add(lblSelf, 0, 0);
            FlowLayoutPanel selfButtons = new FlowLayoutPanel();
            selfButtons.AutoSize = true;
            selfButtons.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            selfButtons.WrapContents = false;
            selfButtons.Margin = Padding.Empty;
            selfButtons.Anchor = AnchorStyles.Right;
            btnSelfShort = NewButton(SelfTestText.ShortButton(null));
            btnSelfExt = NewButton(SelfTestText.ExtendedButton(null));
            btnSelfStop = NewButton(L.T("Zastavit", "Stop"));
            btnSelfStop.Margin = Padding.Empty;
            btnSelfShort.Click += delegate { SelfTestClick(1); };
            btnSelfExt.Click += delegate { SelfTestClick(2); };
            btnSelfStop.Click += delegate { SelfTestClick(0); };
            selfButtons.Controls.Add(btnSelfShort);
            selfButtons.Controls.Add(btnSelfExt);
            selfButtons.Controls.Add(btnSelfStop);
            self.Controls.Add(selfButtons, 1, 0);
            string selfTip = Fmt.Wrap(SelfTestText.Explain(), 90);
            tip.SetToolTip(lblSelf, selfTip);
            tip.SetToolTip(btnSelfShort, selfTip);
            tip.SetToolTip(btnSelfExt, selfTip);
            tip.SetToolTip(btnSelfStop, L.T("Zastaví vlastní test, který na disku právě běží.", "Stops the self-test that is running on the disk."));
            t.Controls.Add(self, 0, 2);
            UpdateSelfTest();

            Label help = lblSmartHelp = new Label();
            help.AutoSize = true;
            help.Dock = DockStyle.Fill;
            help.ForeColor = Theme.Muted;
            help.Margin = new Padding(0, S(6), 0, 0);
            help.Text = L.T("Hodnota a Nejhorší jsou přepočtené body výrobce – čím vyšší, tím lépe. Klesne-li Hodnota na Práh, disk sám hlásí selhání. ", "Value and Worst are the manufacturer's normalized scores – the higher, the better. When Value drops to Threshold, the disk itself reports a failure. ") +
                        L.T("U plotnových disků jsou nejdůležitější atributy 05, C5 a C6: jejich naměřený údaj má být 0.", "For hard disks the most important attributes are 05, C5 and C6: their raw value should be 0.") + " " +
                        L.T("Kliknutím na řádek zobrazíte vysvětlení údaje.", "Click a row to see what it means.");
            t.Controls.Add(help, 0, 3);
            smartHelpText = help.Text;
            lvSmart.SelectedIndexChanged += delegate { ShowSmartHelp(); };
        }

        Label lblSmartHelp;
        string smartHelpText = "";

        // ------------------------------------------------------------------ vlastní test disku (self-test)

        Label lblSelf;
        Button btnSelfShort, btnSelfExt, btnSelfStop;
        SmartReader monReader;          // čtečka SMART právě sledovaného disku; posílá i příkazy vlastního testu
        bool selfBusy;                  // příkaz je na cestě k disku
        bool selfWasRunning;            // při minulém čtení test běžel (pro zápis výsledku do protokolu)
        string selfError;               // proč se poslední příkaz nepovedl

        static string SelfPrefix { get { return L.T("Vlastní test disku: ", "Disk self-test: "); } }

        /// <summary>Řádek vlastního testu na záložce SMART: stav nebo poslední výsledek a která tlačítka jdou použít.</summary>
        void UpdateSelfTest()
        {
            if (lblSelf == null) return;
            SmartData s = smart;
            SelfTestInfo st = s != null && s.Available ? s.SelfTest : null;
            bool known = current != null && s != null;
            string text = !known ? "" : SelfPrefix + (selfError ?? SelfTestText.Status(st, s.PowerOnHours));
            if (lblSelf.Text != text) lblSelf.Text = text;
            bool bad = selfError != null || (st != null && !st.Running && st.Last == SelfTestOutcome.Failed);
            Color fore = bad ? Theme.Bad : st != null && st.Supported ? Theme.Text : Theme.Muted;
            if (lblSelf.ForeColor != fore) lblSelf.ForeColor = fore;
            string a = SelfTestText.ShortButton(st), b = SelfTestText.ExtendedButton(st);
            if (btnSelfShort.Text != a) btnSelfShort.Text = a;
            if (btnSelfExt.Text != b) btnSelfExt.Text = b;
            // Během testu povrchu se vlastní test nespouští: oba by četly disk zároveň a zdržovaly se.
            bool can = st != null && st.Supported && isAdmin && monReader != null && !selfBusy && tester == null;
            btnSelfShort.Enabled = can && !st.Running;
            btnSelfExt.Enabled = can && !st.Running;
            btnSelfStop.Enabled = st != null && st.Supported && st.Running && isAdmin && monReader != null && !selfBusy;
        }

        /// <summary>Do protokolu zapíše, jak dopadl vlastní test, který právě doběhl.</summary>
        void NoteSelfTest(SmartData s)
        {
            SelfTestInfo st = s.Available ? s.SelfTest : null;
            if (st == null || !st.Supported) return;
            if (selfWasRunning && !st.Running) Log(SelfPrefix + SelfTestText.Status(st, s.PowerOnHours) + (st.Note != null ? " [" + st.Note + "]" : ""));
            selfWasRunning = st.Running;
        }

        /// <param name="kind">1 krátký, 2 rozšířený, 0 zastavit.</param>
        void SelfTestClick(int kind)
        {
            SmartReader reader = monReader;
            if (reader == null || current == null || selfBusy || (kind != 0 && tester != null)) return;
            int gen = monGeneration;
            selfBusy = true;
            selfError = null;
            UpdateSelfTest();
            Thread t = new Thread(delegate()
            {
                string err = reader.SelfTestCommand(kind);
                if (err == null) Thread.Sleep(1500);        // disk potřebuje chvilku, než nový stav ohlásí
                SmartData s = null;
                try { s = reader.Read(); } catch (Exception) { }
                Post(delegate
                {
                    if (gen != monGeneration) return;
                    selfBusy = false;
                    if (err != null)
                    {
                        selfError = (kind == 0 ? L.T("Test se nepodařilo zastavit. ", "The test could not be stopped. ") : L.T("Test se nepodařilo spustit. ", "The test could not be started. ")) + err;
                        Log(SelfPrefix + selfError);
                    }
                    else
                        Log(SelfPrefix + (kind == 1 ? L.T("spuštěn krátký test. Běží uvnitř disku, data se nemění.", "short test started. It runs inside the disk, the data is not changed.")
                                        : kind == 2 ? L.T("spuštěn rozšířený test. Běží uvnitř disku, data se nemění.", "extended test started. It runs inside the disk, the data is not changed.")
                                        : L.T("test zastaven.", "test stopped.")));
                    if (s != null) OnSmart(gen, s); else UpdateSelfTest();
                });
            });
            t.IsBackground = true;
            L.Apply(t);
            t.Name = "Vlastní test disku";
            t.Start();
        }
        List<string> smartHelps = new List<string>();

        /// <summary>Pod tabulkou je vysvětlení vybraného řádku; není-li vybraný žádný, obecný návod ke sloupcům.</summary>
        void ShowSmartHelp()
        {
            string text = smartHelpText;
            if (lvSmart.SelectedIndices.Count == 1)
            {
                int i = lvSmart.SelectedIndices[0];
                if (i < smartHelps.Count && smartHelps[i].Length > 0)
                {
                    ListViewItem it = lvSmart.Items[i];
                    text = (it.SubItems[0].Text.Length > 0 ? it.SubItems[0].Text + "  " : "") + it.SubItems[1].Text + ": " + smartHelps[i];
                }
            }
            if (lblSmartHelp.Text != text) lblSmartHelp.Text = text;
        }

        // ------------------------------------------------------------------ disky

        void RefreshDisks()
        {
            ApplyDisks(DiskEnumerator.Enumerate(), null);
        }

        /// <summary>Ukáže nově načtený seznam disků. Vybraný zůstane dosavadní disk, není-li určen jiný.</summary>
        void ApplyDisks(List<DiskInfo> list, DiskInfo select)
        {
            string prevPath = select != null ? select.DevicePath : current != null ? current.DevicePath : startPath;
            DiskInfo prev = current;
            TestResult keepRead = readResult, keepWrite = writeResult;
            List<TestResult> keepRun = new List<TestResult>(runResults);
            disks = list;
            if (opt.FakeUsb2)
                foreach (DiskInfo d in disks)
                    if (d.Usb != null) d.Usb.Speed = 2;      // vývojová pomůcka: předstírat pomalé USB 2.0
            if (opt.Image != null)
            {
                DiskInfo img = DiskInfo.FromImage(opt.Image);
                if (img != null)
                {
                    if (opt.FakeSsd) img.Rotational = false;     // vývojová pomůcka: zacházet se souborem jako s SSD
                    if (opt.FakeFlash) img.RemovableMedia = true; // vývojová pomůcka: zacházet se souborem jako s flash diskem
                    if (opt.FakeNoCache) img.WriteCache = false; // vývojová pomůcka: ukázat upozornění na vypnutou paměť zápisu
                    if (opt.FakeUsb2) { img.Usb = new UsbLink(); img.Usb.Speed = 2; }   // vývojová pomůcka: soubor jako disk na USB 2.0
                    disks.Add(img);
                }
            }
            int sel = -1;
            for (int i = 0; i < disks.Count; i++)
                if (disks[i].DevicePath == prevPath) sel = i;
            if (sel < 0 && opt.Image != null && disks.Count > 0 && disks[disks.Count - 1].IsImageFile) sel = disks.Count - 1;
            if (sel < 0 && opt.Disk >= 0)
                for (int i = 0; i < disks.Count; i++)
                    if (disks[i].Number == opt.Disk) sel = i;
            if (sel < 0 && disks.Count > 0) sel = 0;

            suppressSelect = true;
            cbDisk.BeginUpdate();
            cbDisk.Items.Clear();
            foreach (DiskInfo d in disks) cbDisk.Items.Add(d.Title);
            cbDisk.EndUpdate();
            cbDisk.SelectedIndex = sel;
            suppressSelect = false;
            SelectDisk(sel >= 0 ? disks[sel] : null);
            ScanHealth();
            // Nové načtení seznamu nesmí smazat výsledky testu, když je vybraný pořád tentýž disk na tomtéž místě.
            if (prev != null && current != null && tester == null && keepRun.Count > 0 && DiskIdentity.SamePlace(prev, current))
            {
                readResult = keepRead;
                writeResult = keepWrite;
                runResults.AddRange(keepRun);
                TestResult last = runResults[runResults.Count - 1];
                progress.Value = Math.Max(0, Math.Min(1000, (int)(last.Progress * 1000)));
                verdictPending = true;      // verdikt se doplní o stav SMART, až se údaje načtou
                ShowVerdict(last);
                UpdateButtons();
            }
        }

        // ------------------------------------------------------------------ nově připojený disk

        const int WM_DEVICECHANGE = 0x0219;
        System.Windows.Forms.Timer deviceTimer;
        bool deviceScan;

        /// <summary>
        /// Windows tuto zprávu posílá všem oknům, když se připojí nebo odpojí nějaké zařízení. Program na ni
        /// znovu načte seznam disků, takže nově připojený disk se ukáže sám, bez tlačítka „Načíst disky znovu“.
        /// </summary>
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_DEVICECHANGE)
            {
                long w = m.WParam.ToInt64();
                if (w == 0x0007 || w == 0x8000 || w == 0x8004) DeviceChanged();     // změna zařízení, připojení, odpojení
            }
            if (m.Msg == 0x001A && m.LParam != IntPtr.Zero && Theme.Mode == "system" && !closing && IsHandleCreated)      // WM_SETTINGCHANGE
            {
                string what = null;
                try { what = System.Runtime.InteropServices.Marshal.PtrToStringUni(m.LParam); } catch (Exception) { }
                if (what == "ImmersiveColorSet") BeginInvoke((MethodInvoker)delegate { FollowWindowsTheme(); });
            }
            base.WndProc(ref m);
        }

        /// <summary>Windows přepnuly světlý a tmavý režim a program se jimi řídí: okno se postaví znovu. Během testu se nic nemění.</summary>
        void FollowWindowsTheme()
        {
            if (closing || forceClose || tester != null || !CanFocus || Theme.Mode != "system") return;
            if (Theme.SystemDark() == Theme.Dark) return;
            Theme.Init("system");
            Rebuild();
        }

        /// <summary>Uloží zvolený vzhled ("system", "light", "dark") a je-li jiný než dosud, postaví okno znovu.</summary>
        void ChangeTheme(string mode)
        {
            if (closing || forceClose || tester != null) return;
            Settings.Set("theme", mode);
            bool was = Theme.Dark;
            Theme.Init(mode);
            if (Theme.Dark != was) Rebuild();
        }

        void ShowThemeMenu()
        {
            ContextMenuStrip menu = ThemeMenu.Build(delegate(string mode)
            {
                if (IsHandleCreated && !closing) BeginInvoke((MethodInvoker)delegate { ChangeTheme(mode); });
            });
            menu.Closed += delegate
            {
                if (IsHandleCreated && !IsDisposed) BeginInvoke((MethodInvoker)delegate { menu.Dispose(); });
            };
            menu.Show(btnTheme, new Point(btnTheme.Width, btnTheme.Height), ToolStripDropDownDirection.BelowLeft);
        }

        void DeviceChanged()
        {
            if (closing || disks == null) return;
            if (deviceTimer == null)
            {
                deviceTimer = new System.Windows.Forms.Timer();
                deviceTimer.Interval = 2000;       // připojení jednoho disku vyvolá zpráv několik a disk se chvíli hlásí
                deviceTimer.Tick += delegate { deviceTimer.Stop(); ScanDisks(); };
            }
            deviceTimer.Stop();
            deviceTimer.Start();
        }

        /// <summary>Načte seznam disků na pozadí, aby okno nezamrzlo, kdyby některý disk neodpovídal.</summary>
        void ScanDisks()
        {
            if (closing || disks == null) return;
            if (tester != null) return;                         // během testu se seznam disků nemění
            if (deviceScan || !CanFocus) { deviceTimer.Start(); return; }      // otevřený dialog: zkusit to později
            deviceScan = true;
            Thread t = new Thread(delegate()
            {
                List<DiskInfo> now = null;
                try { now = DiskEnumerator.Enumerate(); }
                catch (Exception) { }
                Post(delegate { deviceScan = false; if (now != null) DisksScanned(now); });
            });
            t.IsBackground = true;
            L.Apply(t);
            t.Start();
        }

        void DisksScanned(List<DiskInfo> now)
        {
            if (closing || tester != null || disks == null) return;
            if (!CanFocus) { deviceTimer.Start(); return; }
            List<DiskInfo> added = new List<DiskInfo>(), removed = new List<DiskInfo>();
            DiskInfo same = null;
            foreach (DiskInfo d in now)
            {
                bool known = false;
                foreach (DiskInfo o in disks)
                    if (!o.IsImageFile && DiskIdentity.SamePlace(o, d)) { known = true; break; }
                if (!known) added.Add(d);
                if (current != null && !current.IsImageFile && DiskIdentity.SamePlace(current, d)) same = d;
            }
            foreach (DiskInfo o in disks)
            {
                if (o.IsImageFile) continue;
                bool still = false;
                foreach (DiskInfo d in now)
                    if (DiskIdentity.SamePlace(o, d)) { still = true; break; }
                if (!still) removed.Add(o);
            }
            if (added.Count == 0 && removed.Count == 0) return;
            // Výsledky testu patří vybranému disku. Když ten disk právě není vidět (vypadl, nebo ho uživatel odpojil),
            // zůstane okno, jak je: jinak by výsledky zmizely.
            bool results = runResults.Count > 0;
            if (results && current != null && !current.IsImageFile && same == null) return;
            foreach (DiskInfo d in removed) Log(L.T("Disk odpojen: ", "Disk disconnected: ") + d.Title);
            foreach (DiskInfo d in added) Log(L.T("Připojen nový disk: ", "New disk connected: ") + d.Title);
            // Jediný nový disk se rovnou vybere, pokud tím uživatel o nic nepřijde.
            DiskInfo pick = added.Count == 1 && !results && (current == null || !current.IsImageFile) ? added[0] : null;
            ApplyDisks(now, pick);
        }

        void RefreshComboText()
        {
            if (current == null) return;
            int i = disks.IndexOf(current);
            if (i < 0 || i >= cbDisk.Items.Count) return;
            string title = current.Title;
            if ((string)cbDisk.Items[i] == title) return;
            suppressSelect = true;
            cbDisk.Items[i] = title;
            cbDisk.SelectedIndex = i;
            suppressSelect = false;
        }

        void SelectDisk(DiskInfo d)
        {
            current = d;
            smart = null;
            monReader = null;
            selfBusy = false;
            selfWasRunning = false;
            selfError = null;
            tempPts.Clear();
            loadHist.Clear();
            tempMin = int.MaxValue; tempMax = int.MinValue;
            chTemp.SetPoints(null);
            chLoad.SetPoints(null);
            readResult = null; writeResult = null;
            runResults.Clear();
            map.Result = null; map.ActiveCell = -1; map.Invalidate();
            UpdateSpeedChart(null);
            progress.Value = 0;
            lblTempHdr.Text = L.T("Teplota disku", "Disk temperature");
            lblLoadHdr.Text = L.T("Vytížení disku", "Disk load");
            lastTitle = d != null ? d.Signature : "";
            UpdateInfo();
            UpdateTiles();
            UpdateSmartList();
            UpdateSelfTest();
            UpdateButtons();
            SetStatus(d == null ? L.T("Nebyl nalezen žádný disk.", "No disk was found.") : L.T("Zvolte rozsah a spusťte test.", "Choose the scope and start a test."), Theme.Muted, false);

            monStart = DateTime.Now;
            int gen = ++monGeneration;
            busyNeighbour = null;
            speedShown = null;
            if (d != null)
            {
                DiskInfo[] near = Neighbours(d);
                Thread t = new Thread(delegate() { MonitorLoop(d, gen, near); });
                t.IsBackground = true;
                L.Apply(t);
                t.Name = "Sledování disku";
                t.Start();
            }
        }

        void UpdateInfo()
        {
            DiskInfo d = current;
            if (d == null) { lblInfo.Text = ""; banner.Visible = false; return; }
            List<string> p = new List<string>();
            if (d.IsImageFile)
            {
                p.Add(L.T("Zkušební soubor: ", "Test file: ") + d.DevicePath);
                p.Add(L.T("velikost ", "size ") + Fmt.Bytes(d.Size));
            }
            else
            {
                p.Add(L.T("Typ: ", "Type: ") + d.KindName);
                p.Add(L.T("rozhraní: ", "interface: ") + d.InterfaceName);
                p.Add(L.T("kapacita: ", "capacity: ") + Fmt.Bytes(d.Size));
                if (d.Serial.Length > 0) p.Add(L.T("sériové číslo: ", "serial number: ") + d.Serial);
                if (d.Firmware.Length > 0) p.Add(L.T("firmware: ", "firmware: ") + d.Firmware);
                p.Add(L.T("sektor: ", "sector: ") + d.LogicalSector + " B" + (d.PhysicalSector != d.LogicalSector ? L.T(" (fyzicky ", " (physical ") + d.PhysicalSector + " B)" : ""));
                if (d.IsSsd && d.TrimSupported.HasValue) p.Add("TRIM: " + (d.TrimSupported.Value ? L.T("ano", "yes") : L.T("ne", "no")));
                p.Add(L.T("svazky: ", "volumes: ") + d.VolumeList);
                // Dva disky v jednom rámečku se dělí o jeden čip; je dobré to vědět dřív, než se pustí testy obou naráz.
                DiskInfo[] near = Neighbours(d);
                if (near.Length > 0)
                {
                    List<string> names = new List<string>();
                    foreach (DiskInfo x in near) names.Add(NeighbourName(x));
                    p.Add(L.T("rámeček sdílí s: ", "shares its enclosure with: ") + string.Join(", ", names.ToArray()));
                }
            }
            lblInfo.Text = string.Join("   ·   ", p.ToArray());

            List<string> warn = new List<string>();
            if (!isAdmin && !d.IsImageFile && Program.ElevationError != null)
                warn.Add(L.T("⚠  Program se nepodařilo spustit jako správce (", "⚠  The program could not be started as administrator (") + Program.ElevationError +
                         L.T("), proto nemůže spouštět testy povrchu a u většiny disků ani číst SMART data. Zkopírujte jej na místní disk a spusťte odtud.", "), so it cannot run surface tests or, for most disks, read SMART data. Copy it to a local disk and start it from there."));
            else if (!isAdmin && !d.IsImageFile)
                warn.Add(L.T("⚠  Program neběží jako správce, proto nemůže spouštět testy povrchu a u většiny disků ani číst SMART data. ", "⚠  The program is not running as administrator, so it cannot run surface tests or, for most disks, read SMART data. ") +
                         L.T("Zavřete jej, spusťte znovu a potvrďte dotaz Windows na oprávnění.", "Close it, start it again and confirm the Windows permission prompt."));
            string usb = UsbWarning(d);
            if (usb != null) warn.Add("⚠  " + usb);
            if ((d.WriteCache == false && !d.KnownFlash) || opt.FakeNoCache) warn.Add("⚠  " + WriteCacheWarning(d));
            banner.Text = string.Join("\r\n", warn.ToArray());
            banner.Visible = warn.Count > 0;
            ApplyCompactLayout();       // upozornění ubírají výšku kartám pod sebou
        }

        static string HoursText(double hours)
        {
            if (hours < 1) return Math.Max(1, Math.Round(hours * 60)).ToString("0") + " min";
            if (hours < 72) return Math.Round(hours).ToString("0") + " h";
            return Math.Round(hours).ToString("0") + " h (" + (hours / 24).ToString("0.0") + L.T(" dne)", " days)");
        }

        /// <summary>Disk má vypnutou vlastní vyrovnávací paměť zápisu. Není to závada, ale vysvětluje to pomalý zápis.</summary>
        static string WriteCacheWarning(DiskInfo d)
        {
            string s = L.T("Disk má vypnutou vyrovnávací paměť zápisu, proto zapisuje výrazně pomaleji, než čte, a testy zápisu potrvají déle. ",
                           "The disk has its write cache turned off, so it writes much more slowly than it reads and write tests will take longer. ");
            // Popisky voleb odpovídají kartě Zásady ve vlastnostech disku ve Správci zařízení (Windows 11).
            if (d.BusType == 7 || d.Usb != null)
                return s + L.T("Není to závada, ale nastavení: na USB ji může vypínat výchozí zásada Windows „Rychlé odebrání“. Zapnete ji ve Správci zařízení (disk → Vlastnosti → Zásady → „Lepší výkon“ a „Povolit ukládání do mezipaměti na disku“); disk pak před odpojením vždy bezpečně odeberte.",
                               "This is a setting, not a fault: on USB it can be turned off by the default Windows policy \"Quick removal\". To turn it on, open Device Manager → the disk → Properties → Policies and choose \"Better performance\" with \"Enable write caching on the device\"; after that always remove the disk safely before unplugging it.");
            return s + L.T("Není to závada, ale nastavení. Zapnete ji ve Správci zařízení (disk → Vlastnosti → Zásady → „Povolit ukládání do mezipaměti na disku“).",
                           "This is a setting, not a fault. To turn it on, open Device Manager → the disk → Properties → Policies and tick \"Enable write caching on the device\".");
        }

        static string UsbWarning(DiskInfo d)
        {
            UsbLink u = d.Usb;
            if (u == null || !u.IsSlow) return null;
            double sp = u.PracticalSpeed;
            if (d.KnownFlash)
            {
                // Flash disk nebo čtečka pro USB 2.0 rychlejší být nemůže, upozornění by jen mátlo. Smysl má jen tehdy,
                // když zařízení USB 3 umí a je zapojené do pomalejšího portu.
                if (!u.CapabilityKnown || !u.SuperSpeedCapable) return null;
                return L.T("Flash disk nebo čtečka karet umí USB 3, ale je zapojen přes pomalejší ", "The flash drive or card reader supports USB 3, but it is connected through the slower ") + u.Name +
                       L.T(". Zapojte jej do portu USB 3 (obvykle modrý), testy poběží rychleji.", ". Plug it into a USB 3 port (usually blue) and the tests will run faster.");
            }
            StringBuilder s = new StringBuilder();
            s.Append(L.T("Disk je připojen přes pomalé rozhraní ", "The disk is connected through the slow interface ") + u.Name + L.T(", které v praxi přenese jen kolem ", ", which in practice transfers only around ") + Fmt.Speed(sp) +
                     L.T(". Samotný disk bývá rychlejší, často několikanásobně, testy proto potrvají zbytečně dlouho", ". The disk itself is usually faster, often several times, so the tests will take needlessly long"));
            if (sp > 0) s.Append(L.T(" – úplný test čtení přibližně ", " – a full read test about ") + HoursText(d.Size / sp / 3600.0));
            s.Append(". ");
            if (u.CapabilityKnown && u.SuperSpeedCapable)
                s.Append(L.T("Rámeček nebo adaptér přitom USB 3 umí: zapojte jej do portu USB 3 (obvykle modrý) kabelem pro USB 3.", "The enclosure or adapter does support USB 3: plug it into a USB 3 port (usually blue) with a USB 3 cable."));
            else
                s.Append(L.T("Doporučujeme připojení přes USB 3 (modrý port, rámeček i kabel pro USB 3) nebo přímo přes SATA.", "We recommend connecting through USB 3 (blue port, USB 3 enclosure and cable) or directly through SATA."));
            return s.ToString();
        }

        // ------------------------------------------------------------------ sledování (SMART, teplota, vytížení)

        void Post(MethodInvoker a)
        {
            if (closing) return;
            try { if (IsHandleCreated) BeginInvoke(a); }
            catch (InvalidOperationException) { }
        }

        /// <summary>Najde disk, který se odpojil a znovu připojil, a převezme jeho novou adresu. False = připojený není.</summary>
        static bool FindAgain(DiskInfo d)
        {
            bool ambiguous;
            DiskInfo found = DiskIdentity.Find(d, out ambiguous);
            if (found == null) return false;
            DiskIdentity.Adopt(d, found);
            return true;
        }

        /// <summary>Disky, které visí na stejném čipu rámečku USB jako daný disk (například druhá pozice dokovací stanice).</summary>
        DiskInfo[] Neighbours(DiskInfo d)
        {
            List<DiskInfo> list = new List<DiskInfo>();
            if (d != null && d.Usb != null && !string.IsNullOrEmpty(d.Usb.DeviceId) && disks != null)
                foreach (DiskInfo x in disks)
                    if (x != d && !x.IsImageFile && x.Usb != null && string.Equals(x.Usb.DeviceId, d.Usb.DeviceId, StringComparison.OrdinalIgnoreCase))
                        list.Add(x);
            return list.ToArray();
        }

        static string NeighbourName(DiskInfo x)
        {
            return L.T("disk ", "disk ") + x.Number + (x.Model.Length > 0 ? " (" + x.Model + ")" : "");
        }

        /// <summary>Soused se bere jako pracující od tohoto přenosu (bajty za sekundu); pod ním jde o běžný provoz systému.</summary>
        const double NeighbourBusyBps = 3e6;

        void MonitorLoop(DiskInfo d, int gen, DiskInfo[] near)
        {
            SmartReader reader = new SmartReader(d);
            Post(delegate { if (gen == monGeneration) { monReader = reader; UpdateSelfTest(); } });
            LoadSampler load = new LoadSampler(d);
            LoadSampler[] nearLoad = new LoadSampler[near.Length];
            int[] nearBusy = new int[near.Length];      // kolik posledních měření soused pracoval (0–3)
            for (int n = 0; n < near.Length; n++) nearLoad[n] = new LoadSampler(near[n]);
            bool missing = false;       // disk se odpojil a zatím není znovu připojený
            try
            {
                int i = 0;
                while (gen == monGeneration && !closing)
                {
                    // Dokud je disk pryč, nic se z jeho adresy nečte: jeho číslo mezitím mohl dostat jiný disk.
                    if (missing && i % 3 == 0) missing = !FindAgain(d);
                    bool ok = false;
                    if (!missing)
                    {
                        ok = load.Sample();
                        if (load.Lost && !DiskIdentity.StillThere(d)) missing = !FindAgain(d);
                    }
                    if (!missing && i % 5 == 0)
                    {
                        SmartData s = reader.Read();
                        Post(delegate { OnSmart(gen, s); });
                    }
                    bool lost = missing || load.Lost;
                    float pct = load.ActivePercent;
                    double rb = load.ReadBps, wb = load.WriteBps;
                    Post(delegate { OnLoad(gen, ok, lost, pct, rb, wb); });
                    // Druhý disk ve stejném rámečku: když pracuje, oba se dělí o jeden čip a test běží pomaleji.
                    string busy = null;
                    for (int n = 0; n < near.Length; n++)
                    {
                        bool working = nearLoad[n].Sample() && nearLoad[n].ReadBps + nearLoad[n].WriteBps >= NeighbourBusyBps;
                        nearBusy[n] = working ? Math.Min(3, nearBusy[n] + 1) : Math.Max(0, nearBusy[n] - 1);
                        if (nearBusy[n] >= 2 && busy == null) busy = NeighbourName(near[n]);
                    }
                    if (near.Length > 0) Post(delegate { if (gen == monGeneration) busyNeighbour = busy; });
                    i++;
                    for (int w = 0; w < 10 && gen == monGeneration && !closing; w++) Thread.Sleep(100);
                }
            }
            catch (Exception) { }
            finally
            {
                load.Dispose();
                foreach (LoadSampler s in nearLoad) s.Dispose();
            }
        }

        // ------------------------------------------------------------------ stav všech disků v seznamu

        readonly Dictionary<string, Health> listHealth = new Dictionary<string, Health>();
        volatile int healthGeneration;

        static string HealthKey(DiskInfo d) { return d.DevicePath + "|" + d.Model + "|" + d.Serial + "|" + d.Size; }

        void NoteHealth(DiskInfo d, Health h)
        {
            string key = HealthKey(d);
            Health old;
            if (listHealth.TryGetValue(key, out old) && old == h) return;
            listHealth[key] = h;
            cbDisk.Invalidate();
        }

        /// <summary>
        /// Přečte na pozadí stav SMART ostatních disků v seznamu, jeden po druhém. Vybraný disk hlídá jeho vlastní
        /// sledování. Během testu se nečte nic: test nemá nic rušit, ani na sousedním disku ve stejném rámečku.
        /// </summary>
        void ScanHealth()
        {
            if (disks == null || closing) return;
            // Zkušební běhy se souborem místo disku se skutečných disků nedotýkají.
            if (opt != null && (opt.Image != null || opt.AutoStart != null)) return;
            int gen = ++healthGeneration;
            List<string> keep = new List<string>();
            List<DiskInfo> list = new List<DiskInfo>();
            foreach (DiskInfo d in disks)
            {
                keep.Add(HealthKey(d));
                if (!d.IsImageFile && d != current) list.Add(d);
            }
            foreach (string key in new List<string>(listHealth.Keys))
                if (!keep.Contains(key)) listHealth.Remove(key);
            if (list.Count == 0 || tester != null) return;
            Thread t = new Thread(delegate ()
            {
                foreach (DiskInfo d in list)
                {
                    if (gen != healthGeneration || closing || tester != null) return;
                    Health h = Health.Unknown;
                    try
                    {
                        SmartReader quick = new SmartReader(d);
                        quick.WithSelfTest = false;         // přehled stavu vlastní test nepotřebuje
                        SmartData s = quick.Read();
                        if (s.Available) h = s.Health;
                    }
                    catch (Exception) { }
                    DiskInfo disk = d;
                    Post(delegate
                    {
                        if (gen != healthGeneration || closing) return;
                        NoteHealth(disk, h);
                        if (opt != null && opt.Shot != null) Log("[scan] " + disk.Title + ": " + h);     // jen při vývojářském snímku okna
                    });
                }
            });
            t.IsBackground = true;
            t.Priority = ThreadPriority.BelowNormal;
            L.Apply(t);
            t.Start();
        }

        void DiskItemDraw(object sender, DrawItemEventArgs e)
        {
            // Zavřený seznam se nekreslí modře, ani když na něm stojí klávesnice: po spuštění programu by vybraný disk
            // vypadal jako označený k nějaké akci. Kde klávesnice je, ukáže tečkovaný rámeček na konci.
            bool closed = (e.State & DrawItemState.ComboBoxEdit) != 0;
            bool selected = (e.State & DrawItemState.Selected) != 0 && !closed;
            if (closed)
                using (SolidBrush bg = new SolidBrush(cbDisk.BackColor)) e.Graphics.FillRectangle(bg, e.Bounds);
            else e.DrawBackground();
            if (e.Index < 0 || e.Index >= cbDisk.Items.Count) return;
            int side = S(10);
            Rectangle box = new Rectangle(e.Bounds.Left + S(3), e.Bounds.Top + (e.Bounds.Height - side) / 2, side, side);
            DiskInfo d = disks != null && e.Index < disks.Count ? disks[e.Index] : null;
            Health h;
            if (d != null && listHealth.TryGetValue(HealthKey(d), out h))
            {
                // Neznámý stav (disk bez SMART, chybějící oprávnění) je prázdný rámeček, aby se nepletl s dobrým.
                if (h == Health.Unknown)
                    using (Pen p = new Pen(Theme.Gray)) e.Graphics.DrawRectangle(p, box.X, box.Y, side - 1, side - 1);
                else
                    using (SolidBrush b = new SolidBrush(h == Health.Bad ? Theme.CellBad : h == Health.Caution ? Theme.CellSlow : Theme.CellOk))
                        e.Graphics.FillRectangle(b, box);
            }
            Color fore = (e.State & DrawItemState.Disabled) != 0 ? (Theme.Dark ? Theme.Gray : SystemColors.GrayText) : selected ? SystemColors.HighlightText : cbDisk.ForeColor;
            Rectangle text = new Rectangle(box.Right + S(5), e.Bounds.Top, Math.Max(0, e.Bounds.Right - box.Right - S(5)), e.Bounds.Height);
            TextRenderer.DrawText(e.Graphics, (string)cbDisk.Items[e.Index], e.Font, text, fore,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
            e.DrawFocusRectangle();
        }

        void OnSmart(int gen, SmartData s)
        {
            if (gen != monGeneration || current == null) return;
            NoteHealth(current, s.Available ? s.Health : Health.Unknown);
            NoteSelfTest(s);
            // Přechodný výpadek čtení nesmí smazat už zobrazená data.
            if (s.Available || smart == null || !smart.Available) smart = s;
            else if (s.HasTemperature) smart.Temperature = s.Temperature;

            SmartData cur = smart;
            if (cur.HasTemperature)
            {
                int t = cur.Temperature;
                if (t < tempMin) tempMin = t;
                if (t > tempMax) tempMax = t;
                float minutes = (float)(DateTime.Now - monStart).TotalMinutes;
                tempPts.Add(new PointF(minutes, t));
                if (tempPts.Count > 4000)
                    for (int i = tempPts.Count - 2; i > 0; i -= 2) tempPts.RemoveAt(i);
                chTemp.XMin = 0;
                chTemp.XMax = Math.Max(1f, minutes);
                chTemp.SetPoints(tempPts.ToArray());
                lblTempHdr.Text = L.T("Teplota disku: ", "Disk temperature: ") + t + " °C   (min " + tempMin + " °C, max " + tempMax + L.T(" °C za ", " °C over ") +
                                  Fmt.Duration(DateTime.Now - monStart) + ")";
            }
            else lblTempHdr.Text = L.T("Teplota disku: není k dispozici", "Disk temperature: not available");

            UpdateTiles();
            UpdateSmartList();
            UpdateSelfTest();
            if (current.Signature != lastTitle)
            {
                lastTitle = current.Signature;
                RefreshComboText();
                UpdateInfo();
                UpdateButtons();      // druh disku se mohl upřesnit (flash disk), a s ním pořadí obou testů
            }
            // Verdikt obnovený po přepnutí jazyka nebo po novém načtení disků vznikl dřív, než byly údaje SMART.
            // Teď se doplní, jinak by z něj vypadlo upozornění na špatný stav disku.
            if (verdictPending && tester == null && runResults.Count > 0)
            {
                verdictPending = false;
                ShowVerdict(runResults[runResults.Count - 1]);
            }
        }

        void OnLoad(int gen, bool ok, bool lost, float pct, double readBps, double writeBps)
        {
            if (gen != monGeneration || current == null) return;
            if (!ok)
            {
                // Bez tohoto by po odpojení disku zůstal viset poslední změřený údaj.
                if (lost && !current.IsImageFile) lblLoadHdr.Text = L.T("Vytížení disku: disk teď není připojen", "Disk load: the disk is not connected right now");
                else if (loadHist.Count == 0) lblLoadHdr.Text = current.IsImageFile ? L.T("Vytížení disku: u souboru se neměří", "Disk load: not measured for a file") : L.T("Vytížení disku: měřím…", "Disk load: measuring…");
                return;
            }
            loadHist.Add(pct);
            while (loadHist.Count > 60) loadHist.RemoveAt(0);
            PointF[] pts = new PointF[loadHist.Count];
            for (int i = 0; i < pts.Length; i++) pts[i] = new PointF(60 - pts.Length + i, loadHist[i]);
            chLoad.SetPoints(pts);
            lblLoadHdr.Text = L.T("Vytížení disku: ", "Disk load: ") + pct.ToString("0") + L.T(" %   (čtení ", " %   (read ") + Fmt.Speed(readBps) + L.T(", zápis ", ", write ") + Fmt.Speed(writeBps) + ")";
        }

        static ToolTip NewTip()
        {
            ToolTip t = new ToolTip();
            Theme.Style(t);
            t.AutoPopDelay = 30000;      // bublina u stavu disku může mít několik řádků vysvětlení, 5 s na přečtení nestačí
            return t;
        }

        /// <summary>Čtyři dlaždice u plotnového disku, pět (navíc životnost) u SSD.</summary>
        void LayoutTiles(bool ssd)
        {
            if (tilesForSsd == ssd) return;
            tilesForSsd = ssd;
            tilePanel.SuspendLayout();
            for (int i = 0; i < 5; i++) tilePanel.ColumnStyles[i].Width = ssd ? 20f : (i < 4 ? 25f : 0f);
            tileHours.Margin = new Padding(S(4), 0, ssd ? S(4) : 0, S(8));
            tileLife.Margin = new Padding(S(4), 0, 0, S(8));
            tileLife.Visible = ssd;
            tilePanel.ResumeLayout();
        }

        void UpdateLifeTile(SmartData s)
        {
            string title = L.T("Zbývající životnost SSD", "SSD life remaining");
            if (s == null) { tileLife.Set(title, "…", L.T("načítám…", "loading…"), Theme.Gray, Theme.Muted); return; }
            string sub = s.BytesWritten >= 0 ? L.T("zapsáno celkem ", "total written ") + Fmt.Bytes(s.BytesWritten)
                       : s.LifePercent >= 0 ? L.T("podle údajů disku", "as reported by the disk")
                       : !s.Available ? L.T("SMART není k dispozici", "SMART is not available")
                       : L.T("u tohoto disku ji program nezná", "not known for this disk model");
            if (s.LifePercent >= 0)
            {
                Color c = s.LifePercent > 20 ? Theme.Good : s.LifePercent > 10 ? Theme.Warn : Theme.Bad;
                tileLife.Set(title, s.LifePercent + " %", sub, c, Theme.Text);
            }
            else tileLife.Set(title, "—", sub, Theme.Gray, Theme.Muted);
        }

        void UpdateTiles()
        {
            SmartData s = smart;
            bool ssd = current != null && current.IsSsd && !current.IsFlash;     // flash disk údaj o životnosti nemá
            LayoutTiles(ssd);
            if (ssd) UpdateLifeTile(s);
            if (current == null || s == null)
            {
                string wait = current == null ? "" : L.T("načítám…", "loading…");
                tileHealth.Set(L.T("Stav disku (SMART)", "Disk status (SMART)"), "…", wait, Theme.Gray, Theme.Muted);
                tileTemp.Set(L.T("Teplota", "Temperature"), "…", wait, Theme.Gray, Theme.Muted);
                tileCycles.Set(L.T("Počet zapnutí", "Power-on count"), "…", wait, Theme.Gray, Theme.Muted);
                tileHours.Set(L.T("Hodiny provozu", "Power-on hours"), "…", wait, Theme.Gray, Theme.Muted);
                return;
            }

            Color hc = s.Health == Health.Good ? Theme.Good : s.Health == Health.Caution ? Theme.Warn : s.Health == Health.Bad ? Theme.Bad : Theme.Gray;
            string hs, more = "", hint = "";
            if (!s.Available) { hs = s.Error ?? L.T("SMART není k dispozici", "SMART is not available"); hint = hs; }
            else if (s.Notes.Count > 0)
            {
                // Na dlaždici se vejde jeden důvod; ostatní jsou v bublině po najetí myší a na kartě SMART.
                hs = s.Notes[0];
                if (s.Notes.Count > 1) more = "(+" + (s.Notes.Count - 1) + L.T(" další)", " more)");
                hint = string.Join("\r\n", s.Notes.ToArray());
                foreach (string detail in s.Details) hint += "\r\n\r\n" + Fmt.Wrap(detail, 78);
            }
            else hs = L.T("SMART nehlásí žádný problém", "SMART reports no problem");
            tileHealth.Set(L.T("Stav disku (SMART)", "Disk status (SMART)"), SmartData.HealthText(s.Health), hs, more, hc, hc);
            if (hint != healthHint) { healthHint = hint; tip.SetToolTip(tileHealth, hint); }

            if (s.HasTemperature)
            {
                int t = s.Temperature;
                bool hdd = current.Rotational != false;
                int warm = hdd ? 50 : 60, hot = hdd ? 60 : 70;
                Color tc = t >= hot ? Theme.Bad : t >= warm ? Theme.Warn : Theme.Good;
                string ts = t >= hot ? L.T("příliš vysoká – zajistěte chlazení", "too high – provide cooling") : t >= warm ? L.T("zvýšená", "elevated") : L.T("v normě", "normal");
                tileTemp.Set(L.T("Teplota", "Temperature"), t + " °C", ts, tc, Theme.Text);
            }
            else tileTemp.Set(L.T("Teplota", "Temperature"), "—", L.T("není k dispozici", "not available"), Theme.Gray, Theme.Muted);

            if (s.PowerCycles >= 0) tileCycles.Set(L.T("Počet zapnutí", "Power-on count"), s.PowerCycles.ToString("N0"), L.T("kolikrát byl disk zapnut", "number of power-ups"), Theme.Accent, Theme.Text);
            else tileCycles.Set(L.T("Počet zapnutí", "Power-on count"), "—", L.T("není k dispozici", "not available"), Theme.Gray, Theme.Muted);

            if (s.PowerOnHours >= 0)
            {
                double days = s.PowerOnHours / 24.0;
                string sub = days >= 365 ? "≈ " + (days / 365.0).ToString("0.0") + L.T(" roku nepřetržitého provozu", " years of continuous use") : "≈ " + days.ToString("0") + L.T(" dní nepřetržitého provozu", " days of continuous use");
                tileHours.Set(L.T("Hodiny provozu", "Power-on hours"), s.PowerOnHours.ToString("N0") + " h", sub, Theme.Accent, Theme.Text);
            }
            else tileHours.Set(L.T("Hodiny provozu", "Power-on hours"), "—", L.T("není k dispozici", "not available"), Theme.Gray, Theme.Muted);
        }

        /// <summary>Záhlaví tabulky SMART: ve světlém vzhledu ho kreslí Windows, v tmavém program.</summary>
        void SmartHeaderDraw(object sender, DrawListViewColumnHeaderEventArgs e)
        {
            if (!Theme.Dark) { e.DrawDefault = true; return; }
            Rectangle r = e.Bounds;
            using (SolidBrush b = new SolidBrush(Theme.Input)) e.Graphics.FillRectangle(b, r);
            using (Pen p = new Pen(Theme.Border))
            {
                e.Graphics.DrawLine(p, r.Right - 1, r.Top + S(4), r.Right - 1, r.Bottom - S(5));
                e.Graphics.DrawLine(p, r.Left, r.Bottom - 1, r.Right, r.Bottom - 1);
            }
            bool right = e.Header != null && e.Header.TextAlign == HorizontalAlignment.Right;
            TextRenderer.DrawText(e.Graphics, e.Header != null ? e.Header.Text : "", lvSmart.Font, Rectangle.Inflate(r, -S(4), 0), Theme.Text,
                (right ? TextFormatFlags.Right : TextFormatFlags.Left) | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }

        bool fittingSmart;

        /// <summary>
        /// Přizpůsobí šířku sloupce s názvem atributu tak, aby tabulka SMART přesně vyplnila svou šířku.
        /// Na úzkém monitoru (1024 bodů) se jinak sloupec Stav nevešel a tabulka dostala vodorovný posuvník.
        /// </summary>
        void FitSmartColumns()
        {
            if (fittingSmart || lvSmart == null || lvSmart.Columns.Count < 7) return;
            fittingSmart = true;
            try
            {
                int others = 0;
                for (int i = 0; i < lvSmart.Columns.Count; i++) if (i != 1) others += lvSmart.Columns[i].Width;
                int w = Math.Max(S(240), lvSmart.ClientSize.Width - others);
                if (lvSmart.Columns[1].Width != w) lvSmart.Columns[1].Width = w;
            }
            finally { fittingSmart = false; }
        }

        void SmartItemDraw(object sender, DrawListViewItemEventArgs e) { }      // řádek se kreslí po buňkách

        /// <summary>Buňka sloupce Stav: barevný čtvereček (zelený, oranžový, červený jako v mapě povrchu) a za ním text.</summary>
        void SmartCellDraw(object sender, DrawListViewSubItemEventArgs e)
        {
            bool status = e.ColumnIndex == SmartStatusColumn && e.ItemIndex >= 0 && e.ItemIndex < smartStates.Count;
            if (!status && !Theme.Dark) { e.DrawDefault = true; return; }      // ve světlém vzhledu kreslí ostatní sloupce Windows
            Health h = status ? smartStates[e.ItemIndex] : Health.Unknown;
            bool selected = e.Item.Selected && lvSmart.Focused;
            Color back = selected ? (Theme.Dark ? Theme.Select : SystemColors.Highlight) : e.SubItem.BackColor;
            Color fore = selected ? (Theme.Dark ? Theme.Text : SystemColors.HighlightText) : e.SubItem.ForeColor;
            Rectangle cell = e.Bounds;
            if (e.ColumnIndex == 0 && e.Header != null) cell.Width = Math.Min(cell.Width, e.Header.Width);
            using (SolidBrush b = new SolidBrush(back)) e.Graphics.FillRectangle(b, cell);
            if (!status)        // jen tmavý vzhled: obyčejná buňka s textem
            {
                bool right = e.Header != null && e.Header.TextAlign == HorizontalAlignment.Right;
                TextRenderer.DrawText(e.Graphics, e.SubItem.Text, lvSmart.Font, Rectangle.Inflate(cell, -S(4), 0), fore,
                    (right ? TextFormatFlags.Right : TextFormatFlags.Left) | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                return;
            }
            int side = S(11);
            Rectangle box = new Rectangle(cell.Left + S(6), cell.Top + (cell.Height - side) / 2, side, side);
            Color mark = h == Health.Bad ? Theme.CellBad : h == Health.Caution ? Theme.CellSlow : Theme.CellOk;
            using (SolidBrush b = new SolidBrush(mark)) e.Graphics.FillRectangle(b, box);
            Rectangle text = new Rectangle(box.Right + S(5), cell.Top, Math.Max(0, cell.Right - box.Right - S(7)), cell.Height);
            TextRenderer.DrawText(e.Graphics, e.SubItem.Text, lvSmart.Font, text, fore,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
        }

        void UpdateSmartList()
        {
            SmartData s = smart;
            List<string[]> rows = new List<string[]>();
            List<Health> states = new List<Health>();
            List<string> helps = new List<string>();
            if (s != null && s.Available)
            {
                foreach (SmartAttr a in s.Attrs)
                {
                    helps.Add(a.Help ?? "");
                    rows.Add(new string[]
                    {
                        a.Id >= 0 ? a.Id.ToString("X2") : "",
                        a.Name,
                        a.Value >= 0 ? a.Value.ToString() : "",
                        a.Worst >= 0 ? a.Worst.ToString() : "",
                        a.Threshold >= 0 ? a.Threshold.ToString() : "",
                        a.RawText,
                        a.Status == Health.Good ? L.T("v pořádku", "OK") : a.Status == Health.Caution ? L.T("pozor", "caution") : L.T("špatný", "bad")
                    });
                    states.Add(a.Status);
                }
            }

            smartStates = states;
            smartHelps = helps;
            lvSmart.BeginUpdate();
            if (lvSmart.Items.Count != rows.Count)
            {
                lvSmart.Items.Clear();
                foreach (string[] r in rows) lvSmart.Items.Add(new ListViewItem(r));
            }
            for (int i = 0; i < rows.Count; i++)
            {
                ListViewItem it = lvSmart.Items[i];
                for (int c = 0; c < rows[i].Length; c++)
                    if (it.SubItems[c].Text != rows[i][c]) it.SubItems[c].Text = rows[i][c];
                string tipText = helps[i].Length > 0 ? Fmt.Wrap(helps[i], 78) : "";
                if (it.ToolTipText != tipText) it.ToolTipText = tipText;
                Color back = states[i] == Health.Bad ? Theme.RowBad : states[i] == Health.Caution ? Theme.RowWarn : Theme.Card;
                if (it.BackColor != back) it.BackColor = back;
                // Při vlastním kreslení bere tabulka barvu z každé buňky zvlášť, ne z celého řádku.
                for (int c = 1; c < it.SubItems.Count; c++)
                    if (it.SubItems[c].BackColor != back) it.SubItems[c].BackColor = back;
            }
            lvSmart.EndUpdate();
            ShowSmartHelp();
            FitSmartColumns();     // po naplnění může přibýt svislý posuvník, který tabulku zúží

            if (s == null) lblSmartHdr.Text = current == null ? "" : L.T("Načítám SMART data…", "Loading SMART data…");
            else if (!s.Available) lblSmartHdr.Text = L.T("SMART data nejsou k dispozici: ", "SMART data is not available: ") + (s.Error ?? L.T("neznámý důvod", "unknown reason"));
            else lblSmartHdr.Text = L.T("Celkový stav: ", "Overall status: ") + SmartData.HealthText(s.Health) + L.T("   ·   zdroj dat: ", "   ·   data source: ") + s.Source + L.T("   ·   obnovuje se každých 5 s", "   ·   refreshed every 5 s");
        }

        // ------------------------------------------------------------------ testy

        void UpdateButtons()
        {
            bool running = tester != null;
            bool can = current != null && (isAdmin || current.IsImageFile);
            bool writable = can && !current.WriteLocked;
            btnRead.Enabled = can && !running;
            btnWrite.Enabled = writable && !running;
            btnBoth.Enabled = writable && !running;
            string bothText = BothText();
            if (btnBoth.Text != bothText) btnBoth.Text = bothText;
            btnStop.Enabled = running;
            UpdateSelfTest();
            // Opakování se týká testu, který je právě vidět v mapě.
            TestResult shown = rbMapWrite.Checked ? writeResult : readResult;
            int spots = shown != null && shown.Finished ? shown.ProblemSpotCount : 0;
            btnRetest.Enabled = !running && spots > 0 && (shown.Kind == TestKind.Read ? can : writable);
            string retestText = RetestText(spots);
            if (btnRetest.Text != retestText) btnRetest.Text = retestText;
            rbQuick.Enabled = !running;
            rbFull.Enabled = !running;
            cbDisk.Enabled = !running;
            btnRefresh.Enabled = !running;
            cbLang.Enabled = !running;
            btnTheme.Enabled = !running;
            string note = "";
            if (current != null && can)
            {
                if (current.IsSystem) note = L.T("Na disku je systém Windows – lze jej testovat jen čtením.", "This disk holds Windows – it can only be tested by reading.");
                else if (current.IsBoot) note = L.T("Z tohoto disku počítač startuje (je na něm spouštěcí oddíl) – lze jej testovat jen čtením.", "The computer starts from this disk (it holds the boot partition) – it can only be tested by reading.");
                else if (current.HostsProgram) note = L.T("Z tohoto disku běží program – lze jej testovat jen čtením.", "The program runs from this disk – it can only be tested by reading.");
            }
            lblNote.Text = note;
        }

        static string RetestText(int spots)
        {
            return L.T("↻  Zopakovat pomalé a chybné bloky", "↻  Retest slow and bad blocks") + (spots > 0 ? " (" + spots + ")" : "");
        }

        void SetStatus(string text, Color color, bool bold)
        {
            Font f = bold ? statusBoldFont : statusFont;
            if (lblStatus.Font != f) lblStatus.Font = f;
            if (lblStatus.ForeColor != color) lblStatus.ForeColor = color;
            lblStatus.SetPlain(text);
            // Dlouhý verdikt se do dvou řádků nemusí vejít; pak je celý v bublině.
            bool clipped = lblStatus.Width > 0 && TextRenderer.MeasureText(text, f, new Size(lblStatus.Width, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height > lblStatus.Height;
            SetStatusTip(clipped ? text : "");
        }

        /// <summary>Bublina u stavového řádku: celé vysvětlení rychlosti, kdyby se do řádku nevešlo.</summary>
        void SetStatusTip(string text)
        {
            if (statusTip == text) return;
            statusTip = text;
            tip.SetToolTip(lblStatus, text);
        }

        /// <summary>Průběh testu: stavový řádek s barevně podloženou rychlostí a s vysvětlením pod ním.</summary>
        void SetStatusRunning(TestResult r)
        {
            int at, len;
            string line = StatusLine(r, out at, out len);
            SpeedVerdict v = len > 0 ? JudgeSpeed(r) : null;
            if (v != null) r.NoteSpeed(v, busyNeighbour);
            Color color = r.Hopeless ? Theme.Bad : Theme.Text;
            if (lblStatus.Font != statusFont) lblStatus.Font = statusFont;
            if (lblStatus.ForeColor != color) lblStatus.ForeColor = color;
            lblStatus.SetRunning(line, at, len, v != null ? v.Level : SpeedLevel.Unknown, v != null ? v.Text : null);
            SetStatusTip(v != null && v.Text != null ? v.Text : "");
        }

        /// <summary>
        /// Posoudí rychlost běžícího testu. Úroveň (v pořádku / pomalejší) se změní, až když nová vyjde dvakrát po sobě,
        /// aby barva při rychlosti kolem hranice neposkakovala.
        /// </summary>
        SpeedVerdict JudgeSpeed(TestResult r)
        {
            DiskInfo d = current;
            if (d == null) return null;
            if (speedShown != null && tick % 4 != 0) return speedShown;     // jednou za sekundu stačí, jinak by čísla poskakovala
            double frac = r.TotalBytes > 0 ? r.Position / (double)r.TotalBytes : 0;
            string nb = opt.SimNeighbour ? L.T("disk 9 (ukázka)", "disk 9 (demo)") : busyNeighbour;
            SpeedVerdict v = SpeedJudge.Judge(r.Kind, !r.Ssd, r.RecentSpeed, r.RefAt(frac), d.Usb, d.KnownFlash ? (bool?)null : d.WriteCache, nb);
            if (speedShown == null || v.Level == speedShown.Level) { speedShown = v; speedPendingTicks = 0; return v; }
            if (v.Level != speedPending) { speedPending = v.Level; speedPendingTicks = 0; }
            if (++speedPendingTicks >= 2) { speedShown = v; speedPendingTicks = 0; }
            return speedShown;
        }

        void Log(string text)
        {
            txtLog.AppendText(DateTime.Now.ToString("HH:mm:ss") + "  " + text + "\r\n");
        }

        string SmartSummary()
        {
            SmartData s = smart;
            if (s == null || !s.Available) return L.T("SMART není k dispozici", "SMART is not available");
            List<string> p = new List<string>();
            p.Add(L.T("stav ", "status ") + SmartData.HealthText(s.Health));
            if (s.HasTemperature) p.Add(L.T("teplota ", "temperature ") + s.Temperature + " °C");
            int[] ids = { 0x05, 0xC5, 0xC6 };
            string[] names = { L.T("přemapované sektory", "reallocated sectors"), L.T("sektory čekající na přemapování", "pending sectors"), L.T("neopravitelné sektory", "uncorrectable sectors") };
            for (int i = 0; i < ids.Length; i++)
            {
                SmartAttr a = s.Find(ids[i]);
                if (a != null) p.Add(names[i] + " " + a.Count);
            }
            return string.Join(", ", p.ToArray());
        }

        /// <summary>
        /// Počitadla chyb ze SMART, která se u zdravého disku během testu nemají zvýšit.
        /// Klíč je číslo atributu, -1 jsou chyby integrity dat u NVMe.
        /// </summary>
        Dictionary<int, long> SmartCounters()
        {
            Dictionary<int, long> d = new Dictionary<int, long>();
            SmartData s = smart;
            if (s == null || !s.Available) return d;
            bool ssd = current != null && current.IsSsd;
            foreach (int id in new int[] { 0x05, 0xC5, 0xC6, 0xBB })
            {
                if (id == 0xC5 && ssd) continue;      // u některých SSD tento údaj falešně kolísá
                SmartAttr a = s.Find(id);
                if (a != null) d[id] = a.Count;
            }
            if (s.MediaErrors >= 0) d[-1] = s.MediaErrors;
            return d;
        }

        static string CounterName(int id)
        {
            switch (id)
            {
                case 0x05: return L.T("přemapované sektory", "reallocated sectors");
                case 0xC5: return L.T("sektory čekající na přemapování", "pending sectors");
                case 0xC6: return L.T("neopravitelné sektory", "uncorrectable sectors");
                case 0xBB: return L.T("neopravitelné chyby", "uncorrectable errors");
                default: return L.T("chyby integrity dat", "data integrity errors");
            }
        }

        /// <summary>Co se mezi dvěma stavy počitadel zhoršilo, například „přemapované sektory 1 → 6“; null = nic.</summary>
        static string SmartChange(Dictionary<int, long> before, Dictionary<int, long> after)
        {
            if (before == null || after == null) return null;
            List<string> p = new List<string>();
            foreach (KeyValuePair<int, long> kv in after)
            {
                long b;
                if (before.TryGetValue(kv.Key, out b) && kv.Value > b) p.Add(CounterName(kv.Key) + " " + b + " → " + kv.Value);
            }
            return p.Count > 0 ? string.Join(", ", p.ToArray()) : null;
        }

        /// <summary>
        /// Ověří těsně před testem, že vybraný disk je pořád tam, kde ho program naposledy viděl. Po odpojení a připojení
        /// disku mohou Windows čísla disků přidělit jinak; bez této kontroly by pak test mohl běžet – nebo zapisovat –
        /// na jiný disk, než jaký je v okně vybraný.
        /// </summary>
        bool DiskStillInPlace()
        {
            if (current == null) return false;
            if (current.IsImageFile) return true;
            for (int i = 0; i < 3; i++)
            {
                if (i > 0) Thread.Sleep(300);       // čtení údajů z disku se občas napoprvé nepovede
                if (DiskIdentity.StillThere(current)) return true;
            }
            return false;
        }

        /// <summary>První řádky protokolu každého běhu: o jaký disk jde a jestli program neběží s vývojovými přepínači.</summary>
        void LogRunHeader()
        {
            Log("――― " + current.Title);
            if (opt.DevSwitches.Length > 0)
                Log(L.T("Program běží s vývojovými přepínači (", "The program is running with development switches (") + opt.DevSwitches +
                    L.T("); výsledek nemusí odpovídat běžnému testu.", "); the result may differ from a normal test."));
        }

        /// <summary>
        /// Počká, až proběhne první čtení SMART vybraného disku (běží ve sledovacím vlákně hned po výběru disku). Teprve po
        /// něm je jisté, o jaký disk jde: jestli je z doby před LBA a nesmí dostat velký požadavek, nebo jestli je to flash
        /// disk. Test spuštěný vteřinu po výběru disku by se jinak řídil neúplnými údaji.
        /// </summary>
        void WaitForFirstSmart()
        {
            if (current == null || current.IsImageFile || current.SmartProbed) return;
            Cursor old = Cursor;
            Cursor = Cursors.WaitCursor;
            try { for (int i = 0; i < 80 && !current.SmartProbed; i++) Thread.Sleep(100); }
            finally { Cursor = old; }
        }

        /// <summary>Znovu zjistí, které svazky na vybraném disku leží a jestli se na něj smí zapisovat.</summary>
        void RefreshVolumes()
        {
            if (current == null || current.IsImageFile) return;
            DiskEnumerator.AssignVolumes(disks);
            if (current.Signature != lastTitle)
            {
                lastTitle = current.Signature;
                RefreshComboText();
                UpdateInfo();
            }
            UpdateButtons();
        }

        /// <summary>Totéž jako DiskStillInPlace, ale když disk na místě není, řekne to uživateli a načte seznam disků znovu.</summary>
        bool ConfirmDiskInPlace(bool automatic)
        {
            if (DiskStillInPlace()) return true;
            string moved = L.T("Vybraný disk už není tam, kde ho program naposledy viděl. Nejspíš se odpojil a znovu připojil a Windows mu daly jiné číslo. Test se proto nespustil.",
                               "The selected disk is no longer where the program last saw it. It was probably disconnected and reconnected, and Windows gave it a different number. The test was therefore not started.");
            if (automatic) { AutomationFailed(moved); return false; }
            MessageBox.Show(this, moved + L.T("\r\n\r\nSeznam disků se teď načte znovu. Zkontrolujte, že je vybraný správný disk, a test spusťte ještě jednou.",
                                              "\r\n\r\nThe list of disks will now be loaded again. Check that the right disk is selected and start the test once more."),
                            App.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            RefreshDisks();
            return false;
        }

        /// <summary>
        /// Zopakuje test jen na místech, která test zobrazený v mapě označil jako pomalá nebo chybná. Je to stejný
        /// druh testu jako původní: po testu čtení se čte, po testu zápisu se zapisuje (se stejným potvrzením).
        /// </summary>
        void StartRetest(bool automatic)
        {
            if (current == null || tester != null) return;
            TestResult src = rbMapWrite.Checked ? writeResult : readResult;
            if (src == null || !src.Finished) return;
            int spots = src.ProblemSpotCount;
            if (spots == 0) return;
            if (!ConfirmDiskInPlace(automatic)) return;
            WaitForFirstSmart();
            if (src.Kind == TestKind.Write)
            {
                RefreshVolumes();
                if (current.WriteLocked) return;
                if (!automatic)   // automatické spuštění navazuje na test, který pojistkou už prošel
                {
                    using (WriteConfirmDialog dlg = new WriteConfirmDialog(current, true, null, k, spots))
                        if (dlg.ShowDialog(this) != DialogResult.OK) return;
                    // Dokud bylo potvrzení otevřené, mohl se disk odpojit a jeho číslo mohl dostat jiný disk.
                    if (!ConfirmDiskInPlace(false)) return;
                }
            }

            runQuick = src.Quick;
            pendingKind = null;
            runResults.Clear();
            TestResult r = new TestResult(src);
            LogRunHeader();
            Log(L.T("SMART před testem: ", "SMART before the test: ") + SmartSummary());
            if (src.ProblemsMissed > 0)
                Log(L.T("Pomalých a chybných bloků bylo víc, než kolik si program pamatuje. Opakuje se prvních ", "There were more slow and bad blocks than the program remembers. The first ") +
                    spots + L.T(".", " are tested again."));
            string line = L.T("Spuštěn ", "Started ") + r.TitleLower + " – " + L.T("bloků: ", "blocks: ") + spots +
                          L.T(" (v předchozím testu pomalé: ", " (in the previous test slow: ") + r.RetestWasSlow + L.T(", chybné: ", ", bad: ") + r.RetestWasBad +
                          L.T("), celkem ", "), ") + Fmt.Bytes(r.WorkBytes / TestResult.RetestPasses) +
                          L.T("; každý se zkusí ", " in total; each is tried ") + TestResult.RetestPasses + L.T("×", " times");
            if (r.Verify) line += L.T("; zapisují se náhodná data, která se poté přečtou a porovnají", "; random data is written, then read back and compared");
            Launch(r, line);
        }

        /// <summary>
        /// Kterým testem začínají oba testy po sobě. Na plotnovém disku zápisem: po něm jsou data na všech místech,
        /// takže navazující test čtení opravdu přečte celý povrch (disk, který umí TRIM, na prázdná místa odpovídá bez
        /// čtení). Na SSD čtením: test zápisu tam zapsaná data sám přečte a porovná a nakonec disk uvolní příkazem TRIM,
        /// takže čtení po něm by nemělo co číst.
        /// </summary>
        TestKind BothFirst()
        {
            return current != null && !current.IsSsd ? TestKind.Write : TestKind.Read;
        }

        string BothText()
        {
            return BothFirst() == TestKind.Write
                ? L.T("▶  Oba testy po sobě (zápis, pak čtení)", "▶  Both tests in sequence (write, then read)")
                : L.T("▶  Oba testy po sobě (čtení, pak zápis)", "▶  Both tests in sequence (read, then write)");
        }

        /// <param name="both">Po testu <paramref name="first"/> se sám spustí i ten druhý.</param>
        void StartTest(TestKind first, bool both, bool automatic)
        {
            if (current == null || tester != null) return;
            bool quick = rbQuick.Checked;
            bool willWrite = first == TestKind.Write || both;

            if (!ConfirmDiskInPlace(automatic)) return;
            WaitForFirstSmart();
            bool asked = false;         // uživatel odpovídal na dotaz; disk se mezitím mohl odpojit

            string usbWarn = UsbWarning(current);
            if (!automatic && !quick && usbWarn != null)
            {
                asked = true;
                string msg = usbWarn + L.T("\r\n\r\nChcete úplný test přesto spustit?", "\r\n\r\nDo you want to start the full test anyway?");
                if (MessageBox.Show(this, msg, L.T("Pomalé připojení disku", "Slow disk connection"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
                        MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            }
            if (willWrite)
            {
                RefreshVolumes();           // potvrzení má ukázat svazky, které na disku jsou teď, ne při jeho výběru
                if (current.WriteLocked) return;
                if (!automatic)   // automatické spuštění má vlastní pojistku (zkušební soubor, nebo shoda sériového čísla)
                {
                    asked = true;
                    using (WriteConfirmDialog dlg = new WriteConfirmDialog(current, quick, both ? first : (TestKind?)null, k))
                        if (dlg.ShowDialog(this) != DialogResult.OK) return;
                }
            }
            // Dokud byl dotaz otevřený, mohl se disk odpojit a jeho číslo mohl dostat jiný disk. Potvrzení by pak
            // platilo pro disk, který v okně vybraný není, proto se totožnost disku ověří ještě jednou.
            if (asked && !ConfirmDiskInPlace(false)) return;

            runQuick = quick;
            pendingKind = both ? (first == TestKind.Read ? TestKind.Write : TestKind.Read) : (TestKind?)null;
            runResults.Clear();
            if (first == TestKind.Read || both) readResult = null;
            if (willWrite) writeResult = null;
            LogRunHeader();
            Log(L.T("SMART před testem: ", "SMART before the test: ") + SmartSummary());
            if (willWrite && current.WriteCache == false && !current.KnownFlash)
                Log(L.T("Disk má vypnutou vyrovnávací paměť zápisu, zápis proto poběží výrazně pomaleji než čtení.", "The disk has its write cache turned off, so writing will be much slower than reading."));
            BeginPhase(first);
        }

        void BeginPhase(TestKind kind)
        {
            TestResult r = new TestResult(kind, runQuick, current.Size, MapCells, current.LogicalSector, current.IsSsd, current.IsFlash);
            string scope = r.Quick
                ? r.TitleLower + " – " + MapCells + L.T(" vzorků po ", " samples of ") + Fmt.Bytes(r.SampleBytes) + L.T(" (celkem ", " (total ") + Fmt.Bytes(r.WorkBytes) + ")"
                : r.TitleLower + L.T(" – celý povrch, ", " – entire surface, ") + Fmt.Bytes(r.WorkBytes);
            if (r.Verify) scope += L.T("; zapisují se náhodná data, která se poté přečtou a porovnají", "; random data is written, then read back and compared");
            if (runQuick && !r.Quick)
                Log(L.T("Disk je tak malý, že by rychlý test nebyl rychlejší než úplný. Testuje se proto celý povrch.", "The disk is so small that a quick test would not be faster than a full one. The whole surface is tested instead."));
            Launch(r, L.T("Spuštěn ", "Started ") + scope);
        }

        /// <summary>Spustí připravený test (běžný i opakovaný) a zapíše o tom řádek do protokolu.</summary>
        void Launch(TestResult r, string startLine)
        {
            TestKind kind = r.Kind;
            if (kind == TestKind.Read) readResult = r; else writeResult = r;
            runResults.Add(r);
            r.SmartBefore = SmartCounters();
            SurfaceTester t = new SurfaceTester(current, r);
            t.Simulate = opt.Simulate && (!r.IsRetest || opt.SimRetest);   // opakování je bez umělých chyb, pokud si je vývojář nevyžádá
            t.ThrottleMs = opt.ThrottleMs;
            if (opt.SlowMs >= 0) t.SlowMs = opt.SlowMs;
            if (opt.SimDrop != null)
            {
                // Vývojová pomůcka: předstírat odpojení disku na zadaných místech (v procentech kapacity).
                List<long> at = new List<long>();
                foreach (double pct in opt.SimDrop) at.Add((long)(current.Size * Math.Max(0, Math.Min(99.9, pct)) / 100.0));
                t.SimDropAt = at.ToArray();
                t.SimDropTwice = opt.SimDropTwice;
                t.SimDropGone = opt.SimDropGone;
            }
            if (opt.ReturnWait > 0) t.ReturnWaitSeconds = opt.ReturnWait;
            t.SimEmptyMs = opt.SimEmptyMs;
            t.SimDataMs = opt.SimDataMs;
            t.SimRefMbps = opt.SimRefMbps;
            t.SimMbps = opt.SimMbps;
            t.SimMaxRequest = opt.SimMaxRequest;
            t.SimCylinderBytes = opt.SimCylinderBytes;
            t.TrackBytes = opt.SimTrackBytes;
            t.SimFakeBytes = opt.SimFakeBytes;
            t.SimFakeDrop = opt.SimFakeDrop;
            verdictPending = false;
            speedShown = null;
            speedPendingTicks = 0;
            tester = t;
            if (kind == TestKind.Read) rbMapRead.Checked = true; else rbMapWrite.Checked = true;
            tabByProgram = true;        // na kartu testu přepnul program, ne uživatel: jeho volba karty se nemění
            tabs.SelectedIndex = opt.Tab >= 0 ? opt.Tab : 0;
            tabByProgram = false;
            Log(startLine);
            UpdateButtons();
            t.Start();
        }

        void StopTest()
        {
            SurfaceTester t = tester;
            if (t == null) return;
            pendingKind = null;
            t.Stop();
            SetStatus(L.T("Zastavuji test…", "Stopping the test…"), Theme.Muted, false);
        }

        /// <summary>Stavový řádek běžícího testu; markAt a markLen říkají, kde v něm stojí údaj o rychlosti (markLen 0 = nikde).</summary>
        string StatusLine(TestResult r, out int markAt, out int markLen)
        {
            markAt = 0; markLen = 0;
            string name = r.Title;
            if (r.Phase != null) return name + ": " + r.Phase;
            if (r.IsRetest)
                return name + L.T(":  blok ", ":  block ") + r.RetestIndex + L.T(" z ", " of ") + r.RetestSpots.Length +
                       L.T(", pokus ", ", attempt ") + r.RetestPass + L.T(" z ", " of ") + TestResult.RetestPasses +
                       L.T("   ·   pozice ", "   ·   position ") + Fmt.Bytes(r.Position) +
                       L.T("   ·   uplynulo ", "   ·   elapsed ") + Fmt.Duration(r.Elapsed) +
                       L.T("   ·   chybné: ", "   ·   bad: ") + r.BadChunks + L.T("   ·   pomalé: ", "   ·   slow: ") + r.SlowChunks +
                       (r.DropoutCount > 0 ? L.T("   ·   odpojení disku: ", "   ·   disconnections: ") + r.DropoutCount : "");
            double frac = r.PassFraction;
            StringBuilder s = new StringBuilder();
            s.Append(name + ":  " + (100.0 * frac).ToString("0.0") + " %");
            s.Append(L.T("   ·   pozice ", "   ·   position ") + Fmt.Bytes(r.Position) + L.T(" z ", " of ") + Fmt.Bytes(r.TotalBytes));
            s.Append("   ·   ");
            markAt = s.Length;
            s.Append(Fmt.Speed(r.CurrentSpeed));
            markLen = s.Length - markAt;
            s.Append(L.T("   ·   uplynulo ", "   ·   elapsed ") + Fmt.Duration(r.Elapsed));
            if (frac > 0.0005 && r.Elapsed.TotalSeconds > 1)
            {
                // Odhad podle dosavadního tempa – počítá i s úseky, které rychlý test přeskočil.
                double left = Math.Min(r.Elapsed.TotalSeconds * (1 - frac) / frac, 999 * 3600.0);
                s.Append(L.T("   ·   zbývá asi ", "   ·   remaining about ") + Fmt.Duration(TimeSpan.FromSeconds(left)));
            }
            if (r.Verify) s.Append(L.T(" + ověření čtením", " + read-back check"));
            s.Append(L.T("   ·   chybné bloky: ", "   ·   bad blocks: ") + r.BadChunks + L.T("   ·   pomalé: ", "   ·   slow: ") + r.SlowChunks);
            if (r.DropoutCount > 0) s.Append(L.T("   ·   odpojení disku: ", "   ·   disconnections: ") + r.DropoutCount);
            if (r.Hopeless) s.Append(L.T("   ·   ⚠ disk je zjevně poškozený, test můžete zastavit", "   ·   ⚠ the disk is clearly damaged, you can stop the test"));
            return s.ToString();
        }

        void OnUiTick()
        {
            tick++;
            TestResult shown = rbMapWrite.Checked ? writeResult : readResult;
            if (map.Result != shown)
            {
                map.Result = shown;
                map.ActiveCell = -1;
                map.Invalidate();
                UpdateSpeedChart(shown);
            }
            SurfaceTester t = tester;
            if (t == null)
            {
                // Typ disku se může upřesnit až po načtení SMART (otáčky), a s ním i pořadí obou testů.
                string bothText = BothText();
                if (btnBoth.Text != bothText) btnBoth.Text = bothText;
                return;
            }
            TestResult r = t.Result;
            int pv = (int)(r.Progress * 1000);
            progress.Value = Math.Max(0, Math.Min(1000, pv));
            LogMessages(r);
            if (!r.Finished) SetStatusRunning(r);
            if (r.Hopeless && !r.HopelessLogged)
            {
                r.HopelessLogged = true;
                Log(L.T("Disk je zjevně poškozený (mnoho pomalých nebo chybných bloků). Úplný test běží dál, ale můžete ho zastavit – výsledek už je jasný.",
                        "The disk is clearly damaged (many slow or bad blocks). The full test keeps running, but you can stop it – the result is already clear."));
            }
            if (shown == r)
            {
                map.ActiveCell = r.Finished ? -1 : r.CurrentCell;
                map.Invalidate();
                if (tick % 4 == 0) UpdateSpeedChart(r);
            }
            if (r.Finished) PhaseFinished(t);
        }

        void UpdateSpeedChart(TestResult r)
        {
            if (r == null)
            {
                chSpeed.SetPoints(null);
                chSpeed.SetReference(null);
                lblSpeedHdr.Text = L.T("Rychlost podél disku (MB/s) – vlevo začátek disku, vpravo konec", "Speed along the disk (MB/s) – start of the disk on the left, end on the right");
                return;
            }
            List<PointF> pts = new List<PointF>();
            List<Color> cols = new List<Color>();
            for (int i = 0; i < r.CellCount; i++)
            {
                float sp = r.CellSpeed[i];
                if (float.IsNaN(sp)) continue;
                pts.Add(new PointF((i + 0.5f) * 100f / r.CellCount, sp));
                cols.Add(r.CellSlowed[i] ? Theme.Warn : chSpeed.LineColor);     // oranžově: pomaleji, než disk umí
            }
            chSpeed.SetPoints(pts.ToArray(), r.SlowedCells > 0 ? cols.ToArray() : null);
            // U zápisu na pevný disk čárkovaně rychlost, jakou disk na stejných místech čte.
            double[] refPos = r.RefPos, refMbps = r.RefMbps;
            PointF[] refLine = null;
            if (refPos != null && refMbps != null && refPos.Length == refMbps.Length && refPos.Length >= 2)
            {
                refLine = new PointF[refPos.Length];
                for (int i = 0; i < refLine.Length; i++) refLine[i] = new PointF((float)(100 * refPos[i]), (float)refMbps[i]);
                refLine[0].X = 0;
                refLine[refLine.Length - 1].X = 100;
            }
            chSpeed.SetReference(refLine);
            lblSpeedHdr.Text = (r.Kind == TestKind.Read ? L.T("Rychlost čtení", "Read speed") : L.T("Rychlost zápisu", "Write speed")) +
                               L.T(" podél disku (MB/s) – vlevo začátek disku, vpravo konec", " along the disk (MB/s) – start of the disk on the left, end on the right") +
                               (r.AverageSpeed > 0 ? L.T("   ·   průměr ", "   ·   average ") + Fmt.Speed(r.AverageSpeed) : "") +
                               (refLine != null ? L.T("   ·   čárkovaně: čtení pro srovnání", "   ·   dashed: reading, for comparison") : "") +
                               (r.SlowedCells > 0 ? L.T("   ·   oranžově: pomaleji, než disk umí", "   ·   orange: slower than the disk can go") : "");
        }

        void OnMapHover(int idx)
        {
            if (idx < 0 || current == null) { legend.HoverText = ""; return; }
            TestResult r = map.Result;
            int cells = r != null ? r.CellCount : map.PlaceholderCells;
            long total = r != null ? r.TotalBytes : current.Size;
            // V malém okně zastupuje jeden čtvereček mapy několik sousedních bloků.
            int first, last;
            map.BlocksOf(idx, out first, out last);
            if (last >= cells) last = cells - 1;
            if (first > last) first = last;
            long from = total / cells * first;
            long to = last == cells - 1 ? total : total / cells * (last + 1);
            string s = (first == last ? L.T("Blok ", "Block ") + (first + 1) : L.T("Bloky ", "Blocks ") + (first + 1) + "–" + (last + 1)) +
                       L.T(" z ", " of ") + cells + ":  " + Fmt.Bytes(from) + " – " + Fmt.Bytes(to);
            if (r != null)
            {
                byte worst = BlockState.None;
                bool untested = false;
                float slowest = float.NaN, fastest = float.NaN;
                for (int i = first; i <= last; i++)
                {
                    byte c = r.Cells[i];
                    if (c == BlockState.None) untested = true;
                    if (c > worst) worst = c;
                    float v = r.CellSpeed[i];
                    if (float.IsNaN(v)) continue;
                    if (float.IsNaN(slowest) || v < slowest) slowest = v;
                    if (float.IsNaN(fastest) || v > fastest) fastest = v;
                }
                switch (worst)
                {
                    case BlockState.Ok: s += L.T(", v pořádku", ", OK"); break;
                    case BlockState.Slow: s += L.T(", pomalá odezva", ", slow response"); break;
                    case BlockState.Bad: s += L.T(", CHYBA", ", ERROR"); break;
                    default: s += L.T(", netestováno", ", not tested"); break;
                }
                if (worst != BlockState.None && untested) s += L.T(" (zčásti netestováno)", " (partly not tested)");
                if (!float.IsNaN(slowest))
                {
                    string lo = slowest.ToString("0"), hi = fastest.ToString("0");
                    s += ", " + (lo == hi ? lo : lo + "–" + hi) + " MB/s";
                }
            }
            legend.HoverText = s;
        }

        /// <summary>Přepíše do protokolu, co test mezitím ohlásil (odpojení disku a jeho návrat).</summary>
        void LogMessages(TestResult r)
        {
            string[] msgs = r.TakeMessages();
            if (msgs == null) return;
            foreach (string m in msgs) Log(m);
        }

        /// <summary>Věta do verdiktu o tom, kolikrát se disk během testu odpojil; prázdná, když se neodpojil.</summary>
        static string DropNote(int drops)
        {
            if (drops <= 0) return "";
            return L.T(" Disk se navíc během testu ", " In addition, the disk was disconnected and reconnected ") + drops +
                   (drops == 1 ? L.T("× odpojil a znovu připojil.", " time during the test.") : L.T("× odpojil a znovu připojil.", " times during the test."));
        }

        /// <summary>Nastaví ukazatel průběhu hned. Windows ho jinak na novou hodnotu posouvají plynule a se zpožděním,
        /// takže po krátkém testu zůstal viditelně nedotažený; krok zpět se vykreslí okamžitě.</summary>
        void ShowProgressNow(double fraction)
        {
            int v = Math.Max(0, Math.Min(1000, (int)Math.Round(fraction * 1000)));
            progress.Maximum = 1001;
            progress.Value = v + 1;
            progress.Value = v;
            progress.Maximum = 1000;
        }

        int taskbarIdle;        // kolik tiků po sobě neběží žádný test (mezi dvěma testy po sobě je to jen okamžik)
        bool taskbarShown;

        /// <summary>
        /// Dlouhý test je vidět i bez okna: tlačítko programu v hlavním panelu ukazuje průběh (červeně, když se našly
        /// chybné bloky) a po doběhnutí bliká, dokud se k oknu nevrátíte.
        /// </summary>
        void UpdateTaskbar()
        {
            if (closing || !IsHandleCreated) return;
            SurfaceTester t = tester;
            if (t != null)
            {
                taskbarIdle = 0;
                taskbarShown = true;
                Taskbar.Progress(Handle, t.Result.BadCells > 0 ? 4 : 2, progress.Value);
            }
            else if (taskbarShown && ++taskbarIdle >= 3)
            {
                taskbarShown = false;
                Taskbar.Progress(Handle, 0, 0);
                if (Form.ActiveForm != this) Taskbar.Flash(Handle);
            }
        }

        void PhaseFinished(SurfaceTester t)
        {
            TestResult r = t.Result;
            tester = null;
            LogMessages(r);
            ShowProgressNow(r.Progress);
            map.ActiveCell = -1;
            map.Invalidate();
            if (map.Result == r) UpdateSpeedChart(r);

            int sector = Math.Max(1, current.LogicalSector);
            string errName = r.Kind == TestKind.Read ? L.T("  chyba čtení", "  read error") : L.T("  chyba zápisu", "  write error");
            lock (r.Errors)
            {
                foreach (TestError e in r.Errors)
                {
                    string where = L.T(" na pozici ", " at position ") + Fmt.Bytes(e.Offset) + " (LBA " + (e.Offset / sector) + L.T(", délka ", ", length ") + (e.Length / 1024) + " kB): ";
                    if (!e.Verify) Log(errName + where + Native.ErrorText(e.Code));
                    else if (e.Code == 0) Log(L.T("  chyba ověření", "  verification error") + where + L.T("přečtená data nesouhlasí se zapsanými", "the data read back does not match the data written"));
                    else Log(L.T("  chyba ověření", "  verification error") + where + L.T("zapsaná data nejdou přečíst – ", "the written data cannot be read – ") + Native.ErrorText(e.Code));
                }
                if (r.BadChunks > r.Errors.Count) Log(L.T("  … a dalších ", "  … and ") + (r.BadChunks - r.Errors.Count) + L.T(" chyb", " more errors"));
            }
            string what = r.Title;
            string head;
            string doneAt = (100.0 * r.PassFraction).ToString("0.0") + " %";
            if (r.FatalError != null) head = what + L.T(" selhal: ", " failed: ") + r.FatalError;
            else if (r.GaveUp) head = what + L.T(" ukončen předčasně po ", " ended early at ") + doneAt + L.T(", protože disk je zjevně vadný", " because the disk is clearly faulty");
            else if (r.Aborted) head = what + L.T(" přerušen po ", " aborted at ") + doneAt;
            else head = what + L.T(" dokončen", " finished");
            string dropLog = r.DropoutCount > 0 ? L.T(", odpojení disku: ", ", disconnections: ") + r.DropoutCount + L.T(" (pozice: ", " (positions: ") + r.DropoutPlaces + ")" : "";
            if (r.IsRetest)
                Log(head + " – " + RetestCounts(r) + dropLog + L.T(", čas ", ", time ") + Fmt.Duration(r.Elapsed));
            else
                Log(head + L.T(" – chybné bloky: ", " – bad blocks: ") + r.BadChunks + L.T(", pomalé bloky: ", ", slow blocks: ") + r.SlowChunks + dropLog +
                    L.T(", průměrná rychlost ", ", average speed ") + Fmt.Speed(r.AverageSpeed) + L.T(", čas ", ", time ") + Fmt.Duration(r.Elapsed));
            if (r.Verify && r.VerifyBytes > 0)
                Log(L.T("Ověření zpětným čtením: porovnáno ", "Read-back check: compared ") + Fmt.Bytes(r.VerifyBytes) + L.T(" z ", " of ") + Fmt.Bytes(r.WorkBytes) +
                    L.T(", neshody a chyby čtení: ", ", mismatches and read errors: ") + r.VerifyErrors + L.T(", průměrná rychlost ", ", average speed ") + Fmt.Speed(r.VerifySpeed));
            if (r.FakeCapacity) Log(FakeText(r));
            if (r.Note != null) Log(r.Note);
            string speedText = r.SpeedText;
            if (speedText != null) Log(L.T("Rychlost: ", "Speed: ") + speedText);
            string emptyText = r.EmptyText;
            if (emptyText != null) Log(L.T("Prázdná místa: ", "Empty space: ") + emptyText);
            Log(L.T("SMART po testu: ", "SMART after the test: ") + SmartSummary());
            r.SmartAfter = SmartCounters();
            string worse = SmartChange(r.SmartBefore, r.SmartAfter);
            if (worse != null) Log(L.T("POZOR: během testu se zhoršily údaje SMART – ", "CAUTION: SMART data got worse during the test – ") + worse);

            if (r.Kind == TestKind.Write && !current.IsImageFile)
            {
                DiskEnumerator.AssignVolumes(disks);
                lastTitle = current.Signature;
                RefreshComboText();
                UpdateInfo();
            }

            bool ok = r.FatalError == null && !r.Aborted && !r.GaveUp;    // po vzdaném testu se ten druhý nespouští
            if (r.GaveUp && pendingKind != null)
                Log(pendingKind == TestKind.Write ? L.T("Test zápisu se proto nespustil.", "The write test was therefore not started.")
                                                  : L.T("Test čtení se proto nespustil.", "The read test was therefore not started."));
            if (ok && pendingKind != null)
            {
                TestKind next = pendingKind.Value;
                pendingKind = null;
                if (DiskStillInPlace())
                {
                    BeginPhase(next);
                    return;
                }
                Log(next == TestKind.Write
                    ? L.T("Test zápisu se nespustil: disk už není tam, kde ho program naposledy viděl.", "The write test was not started: the disk is no longer where the program last saw it.")
                    : L.T("Test čtení se nespustil: disk už není tam, kde ho program naposledy viděl.", "The read test was not started: the disk is no longer where the program last saw it."));
            }
            pendingKind = null;
            ShowVerdict(r);
            UpdateButtons();
            if (opt.AutoRetest && opt.AutoStart != null && !autoRetestDone && !r.IsRetest && btnRetest.Enabled)
            {
                // Vývojová pomůcka: po automaticky spuštěném testu hned zopakovat jeho pomalé a chybné bloky.
                // Jen po testu spuštěném přepínačem --autostart, který u skutečného disku prošel pojistkou --erase-serial.
                autoRetestDone = true;
                StartRetest(true);
                if (tester != null) return;
            }
            if (opt.DoneShot != null)
            {
                // Vývojová pomůcka: po dokončení uložit snímek okna a zprávu.
                Refresh();
                SaveShot(opt.DoneShot);
                try { File.WriteAllText(opt.DoneShot + ".txt", Report.BuildOne(current, smart, readResult, writeResult, txtLog.Text), new UTF8Encoding(true)); }
                catch (Exception) { }
            }
            if (opt.ExitWhenDone) { forceClose = true; Close(); }
        }

        void SaveShot(string path)
        {
            try
            {
                using (Bitmap bmp = new Bitmap(Width, Height))
                {
                    DrawToBitmap(bmp, new Rectangle(0, 0, Width, Height));
                    bmp.Save(path, ImageFormat.Png);
                }
            }
            catch (Exception) { }
        }

        /// <summary>Jak dopadly opakované bloky, například „bloků: 3, v pořádku 2, pomalé 1, chybné 0“.</summary>
        static string RetestCounts(TestResult r)
        {
            int untried = r.RetestCount(BlockState.None);
            return L.T("bloků: ", "blocks: ") + r.RetestSpots.Length + L.T(", v pořádku ", ", OK ") + r.RetestCount(BlockState.Ok) +
                   L.T(", pomalé ", ", slow ") + r.RetestCount(BlockState.Slow) + L.T(", chybné ", ", bad ") + r.RetestCount(BlockState.Bad) +
                   (untried > 0 ? L.T(", nezkoušené ", ", not tried ") + untried : "");
        }

        /// <summary>
        /// Verdikt po opakování pomalých a chybných bloků. Říká, co opakování ukázalo, a nezamlčuje, co našel
        /// předchozí test: blok, který jednou selže a podruhé projde, není totéž co blok bez nálezu.
        /// </summary>
        void ShowRetestVerdict(TestResult r, string notes)
        {
            int n = r.RetestSpots.Length;
            int bad = r.RetestCount(BlockState.Bad), slow = r.RetestCount(BlockState.Slow);
            string times = TestResult.RetestPasses + "×";
            string head = L.T("Opakování pomalých a chybných bloků (", "Retest of slow and bad blocks (") + n + "): ";
            if (r.Aborted)
            {
                SetStatus((bad > 0 ? "✖  " : "⚠  ") + L.T("Opakování bylo přerušeno – ", "The retest was aborted – ") + RetestCounts(r) + "." + notes, bad > 0 ? Theme.Bad : Theme.Warn, true);
                return;
            }
            if (bad > 0)
                SetStatus("✖  " + head + L.T("chybné ", "bad ") + bad + L.T(", pomalé ", ", slow ") + slow +
                          L.T(". Chyba se na stejném místě opakuje, disk není spolehlivý.", ". The error repeats at the same place; the disk is not reliable.") + notes, Theme.Bad, true);
            else if (slow > 0)
                SetStatus("⚠  " + head + L.T("znovu pomalé ", "slow again ") + slow + L.T(", chybné žádné. Pomalá odezva se na stejném místě opakuje, disk tam má nejspíš slabé místo. Sledujte SMART a důležitá data mějte zálohovaná.",
                                                                                         ", none bad. The slow response repeats at the same place, so the disk probably has a weak spot there. Keep an eye on SMART and keep important data backed up.") + notes, Theme.Warn, true);
            else if (r.RetestWasBad > 0)
                SetStatus("⚠  " + head + L.T("tentokrát prošly všechny (každý ", "all passed this time (each ") + times + L.T("), i ty, které předtím hlásily chybu (", "), including those that reported an error before (") + r.RetestWasBad +
                          L.T("). Blok, který jednou selže a jindy projde, je nestabilní – na disk se nespoléhejte a sledujte SMART.", "). A block that fails once and passes another time is unstable – do not rely on the disk and keep an eye on SMART.") + notes, Theme.Warn, true);
            else if (notes.Length > 0)
                SetStatus("⚠  " + head + L.T("tentokrát prošly všechny bez zpoždění (každý ", "all passed without delay this time (each ") + times + ")." + notes, Theme.Warn, true);
            else
                SetStatus("✔  " + head + L.T("tentokrát prošly všechny bez zpoždění (každý ", "all passed without delay this time (each ") + times +
                          L.T("). Pomalá odezva v předchozím testu byla nejspíš chvilkové zdržení, ne vadné místo na disku.", "). The slow response in the previous test was most likely a momentary delay, not a faulty spot on the disk."), Theme.Good, true);
        }

        void ShowVerdict(TestResult last)
        {
            if (last.FatalError != null)
            {
                SetStatus("✖  " + last.Title + L.T(" selhal: ", " failed: ") + last.FatalError, Theme.Bad, true);
                return;
            }
            int bad = 0, slow = 0, drops = 0;
            bool heavy = false;     // aspoň desetina prošlých bloků je pomalá nebo chybná
            foreach (TestResult r in runResults) { bad += r.BadChunks; slow += r.SlowChunks; drops += r.DropoutCount; if (r.HeavilyDamaged) heavy = true; }
            string counts = L.T("chybné bloky: ", "bad blocks: ") + bad + L.T(", pomalé: ", ", slow: ") + slow;
            string dropNote = DropNote(drops);
            string worse = runResults.Count > 0 ? SmartChange(runResults[0].SmartBefore, last.SmartAfter) : null;
            string smartNote = worse != null ? L.T(" Během testu se navíc zhoršily údaje SMART: ", " In addition, SMART data got worse during the test: ") + worse + "." : "";
            string cause = L.T(" Disk je vadný, nebo je špatně připojený (kabel, rámeček, port).", " The disk is faulty or badly connected (cable, enclosure, port).");
            // Údaje SMART hlásí špatný stav disku: test, který sám nic nenašel, to musí říct, jinak působí jako zdravý disk.
            string badReason = SmartBadReason(smart);
            string alsoBad = badReason != null ? L.T(" Navíc je stav disku podle SMART ", " In addition, the disk status according to SMART is ") + SmartData.HealthText(Health.Bad) + badReason + "." : "";

            if (last.IsRetest)
            {
                // Kde opakování samo našlo chybu, verdikt už říká, že disk není spolehlivý.
                ShowRetestVerdict(last, dropNote + smartNote + (last.RetestCount(BlockState.Bad) > 0 ? "" : alsoBad));
                return;
            }
            // Disk s nepravdivou kapacitou: to je jiný nález než vadná místa a musí zaznít jako první.
            TestResult fake = null;
            foreach (TestResult r in runResults) if (r.FakeCapacity) fake = r;
            if (fake != null)
            {
                SetStatus("✖  " + FakeText(fake) + L.T(" Na takový disk nic neukládejte.", " Do not store anything on such a disk."), Theme.Bad, true);
                return;
            }
            if (last.GaveUp)
            {
                string why = last.BadCells >= TestResult.GiveUpBadCells
                    ? L.T("✖  Disk má příliš mnoho nečitelných míst", "✖  The disk has too many unreadable places")
                    : L.T("✖  Disk odpovídá extrémně pomalu", "✖  The disk responds extremely slowly");
                SetStatus(why + " (" + counts + L.T("), test proto skončil předčasně.", "), so the test ended early.") + cause + dropNote + smartNote, Theme.Bad, true);
                return;
            }
            if (last.Aborted)
            {
                string head = L.T("Test byl přerušen.", "The test was aborted.");
                if (bad > 0)
                    SetStatus("✖  " + head + L.T(" Do té doby našel chyby (", " Until then it found errors (") + counts + L.T("). Disk není spolehlivý.", "). The disk is not reliable.") + dropNote + smartNote, Theme.Bad, true);
                else if (heavy)
                    SetStatus("✖  " + head + L.T(" Do té doby disk odpovídal velmi pomalu (", " Until then the disk responded very slowly (") + counts + ")." + cause + dropNote + smartNote, Theme.Bad, true);
                else if (slow > 0 || worse != null || drops > 0)
                    SetStatus("⚠  " + head + "   (" + counts + ")" + dropNote + smartNote + alsoBad, Theme.Warn, true);
                else
                    SetStatus(head + "   (" + counts + ")", Theme.Muted, true);
                return;
            }
            string quickNote = !last.Quick ? ""
                             : last.Flash && last.Verify ? L.T(" Rychlý test prošel jen vzorky. Jistotu, že disk má opravdu udávanou kapacitu, dá až úplný test zápisu.", " The quick test only checked samples. Only the full write test makes sure the disk really has the capacity it reports.")
                             : L.T(" Rychlý test prošel jen vzorky – pro jistotu spusťte i úplný test.", " The quick test only checked samples – to be sure, run the full test as well.");
            // Prázdná místa, na která disk při testu čtení odpověděl bez čtení, a jak je prověřit.
            TestResult unread = UncheckedRead();
            string empty = unread != null ? EmptyPhrase(unread) : null;
            bool wrote = false;
            foreach (TestResult x in runResults) if (x.Kind == TestKind.Write) wrote = true;
            // Na disku se systémem nebo s tímto programem test zápisu spustit nejde, rada by tam jen mátla.
            bool noWrite = current != null && current.WriteLocked;
            // Na SSD s oddíly jsou prázdná místa prostě volné místo; radit tam test, který disk smaže, nedává smysl.
            bool ssdInUse = unread != null && unread.Ssd && !unread.EmptyMostly && current != null && current.Volumes.Count > 0;
            string advice = unread == null || wrote || noWrite || ssdInUse ? ""
                          : unread.Ssd ? L.T(" Celý disk prověří test zápisu, ten ho ale smaže.", " The write test checks the whole disk, but it erases it.")
                                       : L.T(" Celý povrch prověří oba testy po sobě (zápis, pak čtení); zápis ale disk smaže.", " Both tests in sequence (write, then read) check the whole surface, but the write erases the disk.");
            if (bad > 0)
                SetStatus(L.T("✖  Test našel chyby – ", "✖  The test found errors – ") + counts + L.T(". Disk není spolehlivý.", ". The disk is not reliable.") + dropNote + smartNote, Theme.Bad, true);
            else if (slow > 0 && heavy)
                SetStatus(L.T("✖  Bez chyb, ale disk odpovídá velmi pomalu (pomalé bloky: ", "✖  No errors, but the disk responds very slowly (slow blocks: ") + slow + ")." + cause + dropNote + smartNote, Theme.Bad, true);
            else if (drops > 0)
                // Odpojení nejde přičíst jen disku: stejně se projeví kabel, rámeček, port i jiný disk ve stejném rámečku.
                SetStatus(L.T("⚠  Disk se během testu ", "⚠  The disk was disconnected and reconnected ") + drops +
                          (drops == 1 ? L.T("× odpojil a znovu připojil. Všechna místa nakonec prošla bez chyby", " time during the test. Every place passed without an error in the end") : L.T("× odpojil a znovu připojil. Všechna místa nakonec prošla bez chyby", " times during the test. Every place passed without an error in the end")) +
                          (slow > 0 ? L.T(" (pomalé bloky: ", " (slow blocks: ") + slow + ")" : "") +
                          L.T(", za bezchybný ale takový test brát nejde. Příčinou může být disk, ale i jeho připojení: kabel, rámeček, port nebo jiný disk ve stejném rámečku. Zopakujte test s jiným připojením.",
                              ", but such a test cannot be taken as clean. The cause may be the disk, but also its connection: the cable, enclosure, port or another disk in the same enclosure. Repeat the test with a different connection.") +
                          smartNote + alsoBad, Theme.Warn, true);
            else if (slow > 0)
                SetStatus(L.T("⚠  Bez chyb, ale s pomalou odezvou (pomalé bloky: ", "⚠  No errors, but slow response (slow blocks: ") + slow + (last.Flash ? L.T("). U flash disků a karet občasné zdržení nemusí být vada. Zopakujte pomalé bloky: když zůstanou pomalé tytéž, médium na nich slábne.", "). On flash drives and cards an occasional delay need not be a fault. Retest the slow blocks: if the same ones stay slow, the medium is weakening there.")
                                       : L.T("). Sledujte SMART a test zopakujte.", "). Keep an eye on SMART and repeat the test.")) + smartNote + alsoBad +
                          (empty != null ? " " + empty + L.T("; ta test neprověřil.", "; the test did not check it.") : "") + quickNote, Theme.Warn, true);
            else if (worse != null)
                SetStatus(L.T("⚠  Test proběhl bez chyb, ale během něj se zhoršily údaje SMART: ", "⚠  The test found no errors, but SMART data got worse during it: ") + worse + L.T(". Disk sledujte a test zopakujte.", ". Keep an eye on the disk and repeat the test.") + alsoBad, Theme.Warn, true);
            else if (unread != null && unread.EmptyMostly)
                // Verdikt „bez chyb“ by tu říkal víc, než test zjistil: většinu disku vůbec nečetl.
                SetStatus(L.T("⚠  Test nenašel chyby, ale většinu ", "⚠  The test found no errors, but it did not check most ") +
                          (unread.Quick ? L.T("vzorků", "of the sampled area") : L.T("disku", "of the disk")) + L.T(" neprověřil: ", ": ") + empty + "." + advice + alsoBad + quickNote, Theme.Warn, true);
            else
            {
                bool verified = last.Verify && last.VerifyBytes >= last.WorkBytes;
                bool wroteThenRead = unread == null && !last.IsRetest && last.Kind == TestKind.Read && runResults.Count == 2 && runResults[0].Kind == TestKind.Write;
                string how = verified ? L.T(", zapsaná data se přečetla správně.", ", the written data was read back correctly.")
                           : !wroteThenRead ? "."
                           : last.Quick ? L.T(": vzorky se zapsaly a pak přečetly.", ": the samples were written and then read.")
                                        : L.T(": celý disk se zapsal a pak přečetl.", ": the whole disk was written and then read.");
                // Disk je v pořádku, ale test běžel pomaleji, než disk umí: stojí za to říct, že důvod je v protokolu.
                bool slowed = false;
                foreach (TestResult x in runResults) if (x.SlowedMostly) slowed = true;
                string slowNote = slowed ? L.T(" Rychlost testu ale něco brzdilo; co, je v protokolu.", " However, something held the test speed back; the log says what.") : "";
                // Bezchybný test na disku, jehož stav podle SMART je Špatný, nesmí vypadat jako zdravý disk (viděno na opotřebovaném
                // SSD se 2 % životnosti: zápis s ověřením prošel bez chyby, stará data ale disk před tím přečíst nedokázal).
                bool smartBad = badReason != null;
                string badNote = !smartBad ? "" : L.T(" Stav disku podle SMART je ale ", " However, the disk status according to SMART is ") + SmartData.HealthText(Health.Bad) + badReason +
                                 L.T(". Bezchybný test to nemění: na disk se nespoléhejte a důležitá data mějte zálohovaná.", ". A clean test does not change that: do not rely on the disk and keep important data backed up.");
                SetStatus((smartBad ? "⚠  " : "✔  ") + L.T("Test dokončen bez chyb", "Test finished without errors") + how + badNote +
                          (empty != null ? (smartBad ? L.T(" Navíc ", " In addition, ") : L.T(" Ale ", " However, ")) + empty + L.T("; ta test neprověřil.", "; the test did not check it.") + advice : "") + slowNote + quickNote,
                          smartBad ? Theme.Warn : Theme.Good, true);
            }
        }

        /// <summary>Věta o disku s nepravdivou kapacitou: co udává, kolik opravdu má a podle čeho se to poznalo.</summary>
        internal static string FakeText(TestResult r)
        {
            long real = r.RealCapacity;
            string s = L.T("Disk má nepravdivou kapacitu: udává ", "The disk reports a false capacity: it claims ") + Fmt.Bytes(r.TotalBytes) +
                       (real > 0 && real < r.TotalBytes ? L.T(", ale data udrží jen asi na ", ", but it keeps data on only about ") + Fmt.Bytes(real) + "."
                                                        : L.T(", ale zapsaná data na něm nezůstávají tam, kam patří.", ", but written data does not stay where it belongs."));
            if (r.AliasCount >= 3)
                return s + L.T(" Na pozici ", " At position ") + Fmt.Bytes(r.AliasPos) + L.T(" vrátil data, která program zapsal na pozici ", " it returned the data the program had written at position ") + Fmt.Bytes(r.AliasGot) +
                       L.T(" (takových míst: ", " (such places: ") + r.AliasCount + ").";
            return s + L.T(" Od pozice ", " From position ") + Fmt.Bytes(r.LostFrom) + L.T(" do konce disku se zapsaná data nevrátila.", " to the end of the disk the written data did not come back.");
        }

        /// <summary>
        /// Důvod špatného stavu SMART do verdiktu testu, v závorce a s mezerou na začátku: první důvod, stejný jako na
        /// dlaždici stavu. Prázdný text, když disk důvod neuvádí; null, když údaje SMART špatný stav nehlásí.
        /// </summary>
        internal static string SmartBadReason(SmartData s)
        {
            if (s == null || !s.Available || s.Health != Health.Bad) return null;
            if (s.Notes.Count == 0) return "";
            return " (" + s.Notes[0] + (s.Notes.Count > 1 ? L.T(" a další", " and more") : "") + ")";
        }

        /// <summary>
        /// Test čtení z tohoto běhu, který část disku neprověřil, protože na ni disk odpověděl bez čtení. Null, když takový
        /// není, nebo když celý disk ve stejném běhu prověřil test zápisu s ověřením zpětným čtením.
        /// </summary>
        TestResult UncheckedRead()
        {
            TestResult found = null;
            foreach (TestResult r in runResults)
            {
                if (r.EmptyUnchecked) found = r;
                if (r.Kind == TestKind.Write && r.Verify && !r.IsRetest && r.VerifyBytes >= r.WorkBytes) return null;
            }
            return found;
        }

        /// <summary>Část věty verdiktu: jak velkou část disku tvoří prázdná místa a proč je test neprověřil.</summary>
        static string EmptyPhrase(TestResult r)
        {
            string of = r.Quick ? L.T("vzorků", "of the sampled area") : L.T("disku", "of the disk");
            string why = r.EmptyMeasured ? L.T("na která disk odpověděl bez čtení ploten", "that the disk answered for without reading its platters")
                       : r.Ssd ? L.T("která SSD zpravidla vrací bez čtení paměti", "that an SSD normally returns without reading its memory cells")
                               : L.T("která disk zpravidla vrací, aniž by je četl", "that the disk normally returns without reading it");
            return r.EmptyPercent + " % " + of + L.T(" jsou prázdná místa, ", " is empty space ") + why;
        }

        // ------------------------------------------------------------------ zpráva, zavření, vývojové pomůcky

        void SaveReport()
        {
            if (current == null) return;
            using (SaveFileDialog dlg = new SaveFileDialog())
            {
                dlg.Filter = L.T("Textový soubor (*.txt)|*.txt", "Text file (*.txt)|*.txt");
                string name = current.IsImageFile ? L.T("soubor", "file") : current.Model;
                foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
                dlg.FileName = App.Name + " - " + name + " - " + DateTime.Now.ToString("yyyy-MM-dd") + ".txt";
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    string text = Report.BuildOne(current, smart, readResult, writeResult, txtLog.Text);
                    File.WriteAllText(dlg.FileName, text, new UTF8Encoding(true));
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, L.T("Zprávu se nepodařilo uložit: ", "The report could not be saved: ") + ex.Message, App.Name, MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        void OnClosing(object sender, FormClosingEventArgs e)
        {
            // Při vypínání nebo odhlašování Windows se program neptá: dotaz by vypnutí jen zdržel a Windows by program
            // po chvíli ukončily samy.
            if (tester != null && !forceClose && e.CloseReason != CloseReason.WindowsShutDown)
            {
                DialogResult dr = MessageBox.Show(this, L.T("Probíhá test disku. Opravdu jej chcete ukončit a zavřít program?", "A disk test is running. Do you really want to stop it and close the program?"),
                    App.Name, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
                if (dr != DialogResult.Yes) { e.Cancel = true; return; }
            }
            // Vypnutí Windows může ještě někdo zrušit; okno pak zůstane otevřené a musí fungovat dál. Úklid se proto
            // v tom případě udělá až ve chvíli, kdy se okno opravdu zavře (viz FormClosed v konstruktoru).
            if (e.CloseReason != CloseReason.WindowsShutDown) ShutDown();
        }

        int userTab = -1;           // karta, kterou si uživatel sám zvolil; -1 = nezměnil ji
        bool tabByProgram;

        /// <summary>F5 načte disky znovu, Ctrl+S uloží zprávu, Ctrl+1 až Ctrl+3 přepínají karty.</summary>
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.F5) { if (btnRefresh.Enabled) RefreshDisks(); return true; }
            if (keyData == (Keys.Control | Keys.S)) { if (btnReport.Enabled) SaveReport(); return true; }
            int tab = keyData == (Keys.Control | Keys.D1) ? 0 : keyData == (Keys.Control | Keys.D2) ? 1 : keyData == (Keys.Control | Keys.D3) ? 2 : -1;
            if (tab >= 0 && tab < tabs.TabCount) { tabs.SelectedIndex = tab; return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        void ShutDown()
        {
            if (closing) return;
            closing = true;
            if (userTab >= 0) Settings.Set("tab", userTab.ToString());
            monGeneration++;
            if (tester != null) tester.Stop();
            if (uiTimer != null) uiTimer.Stop();
        }

        /// <summary>
        /// Přepnutí jazyka: okno se zavře a hned otevře znovu v novém jazyce. Vybraný disk,
        /// výsledky testů i protokol se předají dál, takže se o ně nepřijde.
        /// </summary>
        void ChangeLanguage(string code)
        {
            if (code == L.Code || tester != null) return;
            L.Set(code);
            L.Save();
            Rebuild();
        }

        /// <summary>Zavře okno a nechá ho otevřít znovu se stejným diskem, výsledky a protokolem (jiný jazyk nebo vzhled).</summary>
        void Rebuild()
        {
            SessionState st = new SessionState();
            st.DiskPath = current != null ? current.DevicePath : null;
            st.Log = txtLog.Text;
            st.Read = readResult;
            st.Write = writeResult;
            st.Run = new List<TestResult>(runResults);
            st.WindowState = WindowState;
            st.Bounds = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
            st.Quick = rbQuick.Checked;
            st.MapWrite = rbMapWrite.Checked;
            st.Tab = tabs.SelectedIndex;
            RestartState = st;
            forceClose = true;
            Close();
        }

        void Restore(SessionState st)
        {
            txtLog.Text = st.Log ?? "";
            if (st.Quick) rbQuick.Checked = true; else rbFull.Checked = true;
            if (st.Tab >= 0 && st.Tab < tabs.TabCount) tabs.SelectedIndex = st.Tab;
            if (current == null || current.DevicePath != st.DiskPath) return;     // disk mezitím zmizel
            readResult = st.Read;
            writeResult = st.Write;
            runResults.AddRange(st.Run);
            if (st.MapWrite) rbMapWrite.Checked = true; else rbMapRead.Checked = true;
            if (runResults.Count > 0)
            {
                TestResult last = runResults[runResults.Count - 1];
                progress.Value = Math.Max(0, Math.Min(1000, (int)(last.Progress * 1000)));
                verdictPending = true;      // údaje SMART ještě nejsou načtené; verdikt se o ně doplní v OnSmart
                ShowVerdict(last);
            }
            UpdateButtons();      // výsledky jsou zpět, takže může být k dispozici i opakování pomalých a chybných bloků
        }

        void AutomationFailed(string reason)
        {
            Log(reason);
            SetStatus(reason, Theme.Bad, true);
            if (opt.DoneShot != null)
            {
                try { File.WriteAllText(opt.DoneShot + ".txt", L.T("AUTOMATICKÉ SPUŠTĚNÍ ZRUŠENO: ", "AUTOMATIC START CANCELLED: ") + reason + "\r\n", new UTF8Encoding(true)); }
                catch (Exception) { }
            }
            if (opt.ExitWhenDone) { forceClose = true; Close(); }
        }

        void StartAutomation()
        {
            if (opt.Tab >= 0 && opt.Tab < tabs.TabCount) tabs.SelectedIndex = opt.Tab;
            if (opt.AutoStart != null)
            {
                System.Windows.Forms.Timer t = new System.Windows.Forms.Timer();
                t.Interval = 700;
                int tries = 0;
                t.Tick += delegate
                {
                    string a = opt.AutoStart.ToLowerInvariant();
                    bool wantsWrite = a == "write" || a == "both";
                    if (current == null) { t.Stop(); AutomationFailed(L.T("Nebyl nalezen žádný disk.", "No disk was found.")); return; }
                    if (wantsWrite && !current.IsImageFile)
                    {
                        // Automatický zápis na skutečný disk jen tehdy, když sériové číslo přečtené přímo z disku
                        // souhlasí se zadaným (--erase-serial). Chrání to před záměnou disku při změně číslování.
                        if (string.IsNullOrEmpty(opt.EraseSerial))
                        {
                            t.Stop();
                            AutomationFailed(L.T("Automatický zápis na skutečný disk vyžaduje parametr --erase-serial.", "Automatic writing to a real disk requires the --erase-serial parameter."));
                            return;
                        }
                        if (smart == null || !smart.Available)
                        {
                            if (++tries > 40) { t.Stop(); AutomationFailed(L.T("SMART data disku se nepodařilo načíst, sériové číslo nelze ověřit.", "The disk's SMART data could not be read, so the serial number cannot be verified.")); }
                            return;
                        }
                        if (!string.Equals(current.Serial, opt.EraseSerial, StringComparison.Ordinal))
                        {
                            t.Stop();
                            AutomationFailed(L.T("Sériové číslo vybraného disku (", "The serial number of the selected disk (") + current.Serial + L.T(") nesouhlasí se zadaným (", ") does not match the one given (") + opt.EraseSerial + L.T("). Nic nebylo zapsáno.", "). Nothing was written."));
                            return;
                        }
                    }
                    t.Stop();
                    if (opt.Full) rbFull.Checked = true; else rbQuick.Checked = true;
                    if (a == "read") StartTest(TestKind.Read, false, true);
                    else if (a == "write") StartTest(TestKind.Write, false, true);
                    else if (a == "both") StartTest(BothFirst(), true, true);
                    if (tester == null) AutomationFailed(L.T("Test se nepodařilo spustit.", "The test could not be started."));
                };
                t.Start();
            }
            if (opt.SelfTest != null)
            {
                // Vývojová pomůcka: po prvních údajích SMART poslat disku příkaz vlastního testu (watch = jen sledovat).
                System.Windows.Forms.Timer st = new System.Windows.Forms.Timer();
                st.Interval = 1000;
                st.Tick += delegate
                {
                    if (monReader == null || smart == null) return;
                    st.Stop();
                    if (opt.SelfTest == "short") SelfTestClick(1);
                    else if (opt.SelfTest == "extended") SelfTestClick(2);
                    else if (opt.SelfTest == "stop") SelfTestClick(0);
                };
                st.Start();
            }
            if (opt.Shot != null)
            {
                System.Windows.Forms.Timer t = new System.Windows.Forms.Timer();
                t.Interval = Math.Max(500, opt.ShotDelayMs);
                t.Tick += delegate
                {
                    t.Stop();
                    if (opt.SwitchTheme)
                    {
                        // Vývojová pomůcka: přepnout vzhled bez uložení; snímek pořídí až znovu otevřené okno.
                        opt.SwitchTheme = false;
                        Theme.Init(Theme.Dark ? "light" : "dark");
                        Rebuild();
                        return;
                    }
                    if (opt.SwitchLang)
                    {
                        // Vývojová pomůcka: místo snímku přepnout jazyk; snímek pořídí až znovu otevřené okno.
                        opt.SwitchLang = false;
                        ChangeLanguage(L.Czech ? "en" : "cs");
                        return;
                    }
                    SaveShot(opt.Shot);
                    if (opt.SelfTest != null)
                        try { File.WriteAllText(opt.Shot + ".txt", lblSelf.Text + "\r\n" + btnSelfShort.Text + " | " + btnSelfExt.Text + "\r\n" + (smart != null && smart.SelfTest != null && smart.SelfTest.Note != null ? "note: " + smart.SelfTest.Note + "\r\n" : "") + txtLog.Text, new UTF8Encoding(false)); }
                        catch (Exception) { }
                    if (opt.ExitAfterShot) { forceClose = true; Close(); }
                };
                t.Start();
            }
        }
    }

    /// <summary>Co se přenáší do znovu otevřeného okna při přepnutí jazyka.</summary>
    internal sealed class SessionState
    {
        public string DiskPath;
        public string Log;
        public TestResult Read, Write;
        public List<TestResult> Run;
        public Rectangle Bounds;
        public FormWindowState WindowState;
        public bool Quick, MapWrite;
        public int Tab;
    }
}
