using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace TotalDiskTest
{
    /// <summary>Dlaždice s jedním velkým údajem (stav, teplota, počet zapnutí, hodiny provozu).</summary>
    internal sealed class Tile : Control
    {
        string title = "", value = "", sub = "";
        Color accent = Theme.Gray, valueColor = Theme.Text;
        readonly Font valueFont = new Font("Segoe UI Semibold", 19f);
        readonly Font smallFont = new Font("Segoe UI", 8.25f);

        public Tile()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        }

        string subSuffix = "";

        /// <summary>Spodní text se nevešel na jeden řádek a zalomil se na dva: řádek s dlaždicemi má být o řádek vyšší.</summary>
        public bool TwoLines { get; private set; }
        public event EventHandler TwoLinesChanged;

        public void Set(string newTitle, string newValue, string newSub, Color newAccent, Color newValueColor)
        {
            Set(newTitle, newValue, newSub, "", newAccent, newValueColor);
        }

        /// <summary>
        /// Jako Set, navíc s dovětkem za spodním řádkem (například „(+2 další)“). Když se řádek nevejde,
        /// zkrátí se jen jeho hlavní část a dovětek zůstane vidět celý.
        /// </summary>
        public void Set(string newTitle, string newValue, string newSub, string newSubSuffix, Color newAccent, Color newValueColor)
        {
            if (newTitle == title && newValue == value && newSub == sub && newSubSuffix == subSuffix && newAccent == accent && newValueColor == valueColor) return;
            title = newTitle; value = newValue; sub = newSub; subSuffix = newSubSuffix; accent = newAccent; valueColor = newValueColor;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            float k = g.DpiX / 96f;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Back);
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (SolidBrush b = new SolidBrush(Theme.Card)) g.FillRectangle(b, r);
            using (Pen p = new Pen(Theme.Border)) g.DrawRectangle(p, r);
            using (SolidBrush b = new SolidBrush(accent)) g.FillRectangle(b, 0, 0, (int)(5 * k), Height);

            int x = (int)(16 * k);
            int w = Width - x - (int)(8 * k);
            TextFormatFlags f = TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.NoPadding |
                                TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
            TextRenderer.DrawText(g, title, smallFont, new Rectangle(x, (int)(7 * k), w, (int)(18 * k)), Theme.Muted, f);
            TextRenderer.DrawText(g, value, valueFont, new Rectangle(x - (int)(1 * k), (int)(22 * k), w, (int)(42 * k)), valueColor, f);
            int subY = Height - (int)(24 * k), subH = (int)(18 * k);
            // Delší vysvětlení (disk bez SMART, chybějící oprávnění) se neusekne třemi tečkami, ale zalomí na dva řádky.
            bool two = subSuffix.Length == 0 && sub.Length > 0 &&
                       TextRenderer.MeasureText(g, sub, smallFont, new Size(int.MaxValue, subH), TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine).Width > w;
            if (two != TwoLines)
            {
                TwoLines = two;
                // Výšku řádku nejde měnit uprostřed kreslení: okno se o změně dozví hned po něm.
                if (IsHandleCreated) BeginInvoke(new MethodInvoker(delegate { if (TwoLinesChanged != null) TwoLinesChanged(this, EventArgs.Empty); }));
            }
            if (two)
            {
                int top = Math.Max((int)(56 * k), Height - (int)(40 * k));
                TextRenderer.DrawText(g, sub, smallFont, new Rectangle(x, top, w, Math.Max(subH, Height - top - (int)(4 * k))), Theme.Muted,
                    TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix |
                    TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.TextBoxControl);
            }
            else if (subSuffix.Length == 0)
                TextRenderer.DrawText(g, sub, smallFont, new Rectangle(x, subY, w, subH), Theme.Muted, f);
            else
            {
                Size big = new Size(int.MaxValue, subH);
                TextFormatFlags mf = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
                int gap = (int)(4 * k);
                int sw = TextRenderer.MeasureText(g, subSuffix, smallFont, big, mf).Width;
                int mainW = Math.Min(TextRenderer.MeasureText(g, sub, smallFont, big, mf).Width, Math.Max(0, w - sw - gap));
                TextRenderer.DrawText(g, sub, smallFont, new Rectangle(x, subY, mainW, subH), Theme.Muted, f);
                TextRenderer.DrawText(g, subSuffix, smallFont, new Rectangle(x + mainW + gap, subY, sw, subH), Theme.Muted, f);
            }
        }
    }

    /// <summary>Jednoduchý čárový graf s výplní, podobný grafům ve Správci úloh.</summary>
    internal sealed class ChartControl : Control
    {
        PointF[] points = new PointF[0];
        Color[] pointColors;            // barva úseku křivky za každým bodem; null = celá křivka barvou LineColor
        PointF[] refPoints = new PointF[0];     // srovnávací čárkovaná křivka
        readonly Font labelFont = new Font("Segoe UI", 7.5f);

        public float XMin = 0, XMax = 60, YMin = 0, YMax = 100;
        public bool AutoY;              // rozsah osy Y podle dat
        public bool AutoYFromZero;      // osa Y vždy od nuly
        public float AutoYMinSpan = 10;
        public Color LineColor = Theme.Accent;
        public string Unit = "";
        public string EmptyText = "";

        public ChartControl()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Card;
        }

        public void SetPoints(PointF[] p)
        {
            SetPoints(p, null);
        }

        /// <summary>Body křivky a ke každému barva úseku, který za ním následuje.</summary>
        public void SetPoints(PointF[] p, Color[] colors)
        {
            points = p ?? new PointF[0];
            pointColors = colors != null && colors.Length == points.Length ? colors : null;
            Invalidate();
        }

        /// <summary>Srovnávací křivka kreslená čárkovaně (například rychlost čtení u grafu zápisu); null = žádná.</summary>
        public void SetReference(PointF[] p)
        {
            refPoints = p ?? new PointF[0];
            Invalidate();
        }

        static float NiceCeil(float v)
        {
            if (v <= 0) return 1;
            double p = Math.Pow(10, Math.Floor(Math.Log10(v)));
            double m = v / p;
            double n = m <= 1 ? 1 : m <= 2 ? 2 : m <= 2.5 ? 2.5 : m <= 5 ? 5 : 10;
            return (float)(n * p);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            float k = g.DpiX / 96f;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Back);
            int left = (int)(38 * k), pad = (int)(5 * k);
            Rectangle plot = new Rectangle(left, pad, Width - left - pad, Height - 2 * pad);
            if (plot.Width < 20 || plot.Height < 20) return;
            using (SolidBrush b = new SolidBrush(Theme.Card)) g.FillRectangle(b, plot);

            float ymin = YMin, ymax = YMax;
            PointF[] pts = points;
            if (AutoY && pts.Length > 0)
            {
                float lo = float.MaxValue, hi = float.MinValue;
                foreach (PointF p in pts) { if (p.Y < lo) lo = p.Y; if (p.Y > hi) hi = p.Y; }
                foreach (PointF p in refPoints) { if (p.Y < lo) lo = p.Y; if (p.Y > hi) hi = p.Y; }
                if (AutoYFromZero)
                {
                    ymin = 0;
                    ymax = NiceCeil(Math.Max(hi * 1.1f, AutoYMinSpan));
                }
                else
                {
                    float span = Math.Max(hi - lo + 4, AutoYMinSpan);
                    ymin = (float)Math.Floor((lo + hi) / 2 - span / 2);
                    ymax = ymin + (float)Math.Ceiling(span);
                }
            }
            float xspan = Math.Max(1e-6f, XMax - XMin), yspan = Math.Max(1e-6f, ymax - ymin);

            using (Pen grid = new Pen(Theme.Grid))
            {
                for (int i = 1; i < 4; i++)
                {
                    int y = plot.Top + plot.Height * i / 4;
                    g.DrawLine(grid, plot.Left, y, plot.Right, y);
                }
                for (int i = 1; i < 6; i++)
                {
                    int x = plot.Left + plot.Width * i / 6;
                    g.DrawLine(grid, x, plot.Top, x, plot.Bottom);
                }
            }

            string nf = yspan < 10 ? "0.##" : "0.#";      // u úzkého rozsahu by jedno desetinné místo popisky zkreslilo (0,25 jako 0,3)
            TextFormatFlags rf = TextFormatFlags.Right | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
            int lw = left - (int)(4 * k), lh = (int)(14 * k);
            TextRenderer.DrawText(g, ymax.ToString(nf), labelFont, new Rectangle(0, plot.Top - 2, lw, lh), Theme.Muted, rf | TextFormatFlags.Top);
            TextRenderer.DrawText(g, ((ymin + ymax) / 2).ToString(nf), labelFont, new Rectangle(0, plot.Top + plot.Height / 2 - lh / 2, lw, lh), Theme.Muted, rf | TextFormatFlags.VerticalCenter);
            TextRenderer.DrawText(g, ymin.ToString(nf), labelFont, new Rectangle(0, plot.Bottom - lh + 2, lw, lh), Theme.Muted, rf | TextFormatFlags.Bottom);

            if (pts.Length >= 1)
            {
                PointF[] line = new PointF[Math.Max(2, pts.Length)];
                for (int i = 0; i < pts.Length; i++)
                {
                    float x = plot.Left + (pts[i].X - XMin) / xspan * plot.Width;
                    float y = plot.Bottom - (pts[i].Y - ymin) / yspan * plot.Height;
                    if (x < plot.Left) x = plot.Left;
                    if (x > plot.Right) x = plot.Right;
                    if (y < plot.Top) y = plot.Top;
                    if (y > plot.Bottom) y = plot.Bottom;
                    line[i] = new PointF(x, y);
                }
                if (pts.Length == 1) line[1] = new PointF(line[0].X + 1, line[0].Y);

                SmoothingMode old = g.SmoothingMode;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                // Křivka se kreslí po souvislých částech stejné barvy; každá část sahá až k prvnímu bodu té další.
                Color[] cols = pointColors;
                int from = 0;
                while (from < line.Length - 1 || from == 0)
                {
                    Color c = cols != null && from < cols.Length ? cols[from] : LineColor;
                    int to = from + 1;
                    while (to < line.Length - 1 && (cols == null || to >= cols.Length || cols[to] == c)) to++;
                    int n = to - from + 1;
                    PointF[] part = new PointF[n];
                    Array.Copy(line, from, part, 0, n);
                    PointF[] area = new PointF[n + 2];
                    Array.Copy(part, area, n);
                    area[n] = new PointF(part[n - 1].X, plot.Bottom);
                    area[n + 1] = new PointF(part[0].X, plot.Bottom);
                    using (SolidBrush fill = new SolidBrush(Color.FromArgb(c == LineColor ? 38 : 70, c))) g.FillPolygon(fill, area);
                    using (Pen pen = new Pen(c, 1.6f * k)) { pen.LineJoin = LineJoin.Round; g.DrawLines(pen, part); }
                    from = to;
                    if (from >= line.Length - 1) break;
                }
                g.SmoothingMode = old;
            }
            else if (EmptyText.Length > 0)
            {
                TextRenderer.DrawText(g, EmptyText, Font, plot, Theme.Muted,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            }

            if (refPoints.Length >= 2)
            {
                PointF[] rl = new PointF[refPoints.Length];
                for (int i = 0; i < rl.Length; i++)
                {
                    float x = plot.Left + (refPoints[i].X - XMin) / xspan * plot.Width;
                    float y = plot.Bottom - (refPoints[i].Y - ymin) / yspan * plot.Height;
                    rl[i] = new PointF(Math.Max(plot.Left, Math.Min(plot.Right, x)), Math.Max(plot.Top, Math.Min(plot.Bottom, y)));
                }
                SmoothingMode old = g.SmoothingMode;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (Pen pen = new Pen(Theme.Gray, 1.2f * k)) { pen.DashStyle = DashStyle.Dash; g.DrawLines(pen, rl); }
                g.SmoothingMode = old;
            }

            using (Pen border = new Pen(Theme.Border)) g.DrawRectangle(border, plot.Left, plot.Top, plot.Width, plot.Height);
        }
    }

    /// <summary>
    /// Mapa povrchu disku ze čtverečků. Ve velkém okně je každý čtvereček jeden blok. Kde by se všechny bloky vešly
    /// jen jako tečky slité do pruhu (malý monitor), spojí mapa několik sousedních bloků do jednoho čtverečku,
    /// který ukazuje nejhorší z nich. Čtverečky tak zůstávají zřetelné v každé velikosti okna.
    /// </summary>
    internal sealed class BlockMapControl : Control
    {
        public TestResult Result;
        public int ActiveCell = -1;
        public int PlaceholderCells = 2500;
        /// <summary>Pořadí čtverečku pod kurzorem, nebo -1. Které bloky k němu patří, říká BlocksOf.</summary>
        public event Action<int> HoverChanged;

        /// <summary>Nejmenší rozteč čtverečků v bodech při 100% měřítku: čtvereček 8 bodů a mezera.</summary>
        public const int MinPitch = 9;

        int cols = 1, rows = 1, size = 8, originX, originY, hover = -1, group = 1, shown = 1;
        float dpiScale = 1f;
        readonly SolidBrush[] brushes;
        readonly SolidBrush nowBrush = new SolidBrush(Theme.CellNow);

        public BlockMapControl()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            brushes = new SolidBrush[]
            {
                new SolidBrush(Theme.CellNone), new SolidBrush(Theme.CellOk),
                new SolidBrush(Theme.CellSlow), new SolidBrush(Theme.CellBad)
            };
        }

        int CellCount { get { return Result != null ? Result.CellCount : PlaceholderCells; } }

        /// <summary>Kolik bloků připadá na jeden čtvereček (1 = každý blok má svůj).</summary>
        public int Group { get { return group; } }

        /// <summary>První a poslední blok (počítáno od nuly), které patří ke čtverečku s daným pořadím.</summary>
        public void BlocksOf(int square, out int first, out int last)
        {
            int n = Math.Max(1, CellCount);
            first = Math.Max(0, Math.Min(n - 1, square * group));
            last = Math.Max(first, Math.Min(n, (square + 1) * group) - 1);
        }

        /// <summary>
        /// Rozvrhne n bloků do plochy w × h bodů. Čtvereček nesmí být menší než minPitch: když se všechny bloky
        /// v této velikosti nevejdou, spojí se jich do jednoho čtverečku několik (group). Vrací počet čtverečků
        /// (shown), jejich rozteč (size) a počet sloupců.
        /// </summary>
        public static void Plan(int n, int w, int h, int minPitch, out int group, out int shown, out int size, out int cols)
        {
            n = Math.Max(1, n);
            w = Math.Max(1, w);
            h = Math.Max(1, h);
            minPitch = Math.Max(2, minPitch);
            long cap = (long)Math.Max(1, w / minPitch) * Math.Max(1, h / minPitch);
            group = (int)Math.Max(1, (n + cap - 1) / cap);
            shown = (n + group - 1) / group;
            int s = (int)Math.Floor(Math.Sqrt((double)w * h / shown));
            if (s < 2) s = 2;
            while (s > 2 && (long)(w / s) * (h / s) < shown) s--;
            size = s;
            cols = Math.Max(1, w / s);
        }

        void Layout2()
        {
            int w = Math.Max(1, Width);
            Plan(CellCount, w, Height, (int)Math.Round(MinPitch * dpiScale), out group, out shown, out size, out cols);
            rows = (shown + cols - 1) / cols;
            originX = (w - cols * size) / 2;
            originY = 0;
        }

        /// <summary>Nejhorší stav mezi bloky from až to (to už ne): chyba, pak pomalá odezva, pak v pořádku, pak netestováno.</summary>
        static int Worst(byte[] cells, int from, int to)
        {
            int worst = 0;
            for (int i = from; i < to; i++)
            {
                int c = Math.Min((int)cells[i], 3);
                if (c > worst) worst = c;
            }
            return worst;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Card);
            dpiScale = g.DpiX / 96f;
            Layout2();
            int n = CellCount;
            byte[] cells = Result != null ? Result.Cells : null;
            int gap = size >= 6 ? 1 : 0;
            int d = size - gap;
            int active = ActiveCell >= 0 ? ActiveCell / group : -1;
            for (int j = 0; j < shown; j++)
            {
                int x = originX + (j % cols) * size, y = originY + (j / cols) * size;
                Brush b;
                if (j == active) b = nowBrush;
                else b = brushes[cells != null ? Worst(cells, j * group, Math.Min(n, (j + 1) * group)) : 0];
                g.FillRectangle(b, x, y, d, d);
            }
            if (hover >= 0 && hover < shown)
            {
                int x = originX + (hover % cols) * size, y = originY + (hover / cols) * size;
                using (Pen p = new Pen(Theme.Text)) g.DrawRectangle(p, x - 1, y - 1, d + 1, d + 1);
            }
        }

        int HitTest(Point p)
        {
            if (size <= 0) return -1;
            int cx = (p.X - originX) / size, cy = (p.Y - originY) / size;
            if (p.X < originX || cx >= cols || cy < 0 || cy >= rows) return -1;
            int i = cy * cols + cx;
            return i < shown ? i : -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            SetHover(HitTest(e.Location));
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            SetHover(-1);
        }

        void SetHover(int i)
        {
            if (i == hover) return;
            hover = i;
            Invalidate();
            if (HoverChanged != null) HoverChanged(i);
        }

        public int HoverCell { get { return hover; } }
    }

    /// <summary>Legenda barev mapy a popis bloku pod kurzorem.</summary>
    internal sealed class LegendControl : Control
    {
        string hoverText = "";

        public LegendControl()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        }

        public string HoverText
        {
            get { return hoverText; }
            set { if (value != hoverText) { hoverText = value ?? ""; Invalidate(); } }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            float k = g.DpiX / 96f;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Card);
            string[] names = { L.T("netestováno", "not tested"), L.T("v pořádku", "OK"), L.T("pomalá odezva", "slow response"), L.T("chyba", "error"), L.T("právě se testuje", "being tested now") };
            Color[] colors = { Theme.CellNone, Theme.CellOk, Theme.CellSlow, Theme.CellBad, Theme.CellNow };
            int box = (int)(11 * k), x = 0, cy = Height / 2;
            TextFormatFlags f = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
            for (int i = 0; i < names.Length; i++)
            {
                using (SolidBrush b = new SolidBrush(colors[i])) g.FillRectangle(b, x, cy - box / 2, box, box);
                x += box + (int)(5 * k);
                Size sz = TextRenderer.MeasureText(g, names[i], Font, new Size(1000, Height), f);
                TextRenderer.DrawText(g, names[i], Font, new Rectangle(x, 0, sz.Width + 4, Height), Theme.Muted, f);
                x += sz.Width + (int)(16 * k);
            }
            if (hoverText.Length > 0 && Width - x > 60)
            {
                TextRenderer.DrawText(g, hoverText, Font, new Rectangle(x, 0, Width - x, Height), Theme.Text,
                    TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding |
                    TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
            }
        }
    }

    /// <summary>
    /// Stavový řádek testu. Mimo test je to obyčejný popisek. Během testu umí barevně podložit údaj o rychlosti
    /// (zeleně = odpovídá tomu, co disk umí, oranžově = pomalejší) a pod něj dát řádek s vysvětlením.
    /// Vlastnost Text přitom drží celý text i s vysvětlením, aby ho viděly čtečky obrazovky.
    /// </summary>
    internal sealed class StatusLabel : Label
    {
        bool running;
        string before = "", mark = "", after = "", note;
        SpeedLevel level;

        public StatusLabel() { DoubleBuffered = true; }

        /// <summary>Obyčejný text (výzva před testem, verdikt po něm).</summary>
        public void SetPlain(string text)
        {
            bool was = running;
            running = false;
            if (Text != text) Text = text;
            else if (was) Invalidate();
        }

        /// <summary>Výška, kterou obyčejný text (verdikt) potřebuje při dané šířce. Při běhu testu 0: tam stačí dva řádky.</summary>
        public int PlainHeight(int width)
        {
            if (running || width <= 0 || Text.Length == 0) return 0;
            return TextRenderer.MeasureText(Text, Font, new Size(width, 0), TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl).Height;
        }

        /// <summary>Průběh testu: v textu je od pozice markAt vyznačen údaj o rychlosti, pod ním může být řádek s vysvětlením.</summary>
        public void SetRunning(string text, int markAt, int markLen, SpeedLevel lvl, string noteText)
        {
            if (markAt < 0 || markLen < 0 || markAt + markLen > text.Length) { markAt = 0; markLen = 0; }
            string b = text.Substring(0, markAt), m = text.Substring(markAt, markLen), a = text.Substring(markAt + markLen);
            bool same = running && b == before && m == mark && a == after && note == noteText && level == lvl;
            running = true;
            before = b; mark = m; after = a; note = noteText; level = lvl;
            string full = noteText != null ? text + "\r\n" + noteText : text;
            if (Text != full) Text = full;
            else if (!same) Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (!running) { base.OnPaint(e); return; }
            Graphics g = e.Graphics;
            float k = g.DpiX / 96f;
            const TextFormatFlags Flags = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter;
            int lh = Font.Height;
            int gap = (int)(3 * k);
            bool two = note != null;
            int y = Math.Max(0, two ? (Height - 2 * lh - gap) / 2 : (Height - lh) / 2);
            Size room = new Size(int.MaxValue, lh);

            int x = 0;
            if (before.Length > 0)
            {
                int w = TextRenderer.MeasureText(g, before, Font, room, Flags).Width;
                TextRenderer.DrawText(g, before, Font, new Rectangle(x, y, w, lh), ForeColor, Flags);
                x += w;
            }
            if (mark.Length > 0)
            {
                int w = TextRenderer.MeasureText(g, mark, Font, room, Flags).Width;
                int pad = level == SpeedLevel.Unknown ? 0 : (int)(5 * k);
                if (pad > 0)
                    using (SolidBrush b = new SolidBrush(level == SpeedLevel.Slow ? Theme.SpeedSlowBack : Theme.SpeedOkBack))
                        g.FillRectangle(b, new Rectangle(x, y - 1, w + 2 * pad, lh + 2));
                TextRenderer.DrawText(g, mark, Font, new Rectangle(x + pad, y, w, lh), level == SpeedLevel.Unknown ? ForeColor : Theme.Text, Flags);
                x += w + 2 * pad;
            }
            if (after.Length > 0 && x < Width)
                TextRenderer.DrawText(g, after, Font, new Rectangle(x, y, Width - x, lh), ForeColor, Flags | TextFormatFlags.EndEllipsis);

            if (two)
            {
                int y2 = y + lh + gap;
                int side = (int)(10 * k);
                using (SolidBrush b = new SolidBrush(level == SpeedLevel.Slow ? Theme.CellSlow : level == SpeedLevel.Ok ? Theme.CellOk : Theme.CellNone))
                    g.FillRectangle(b, new Rectangle(0, y2 + (lh - side) / 2, side, side));
                int tx = side + (int)(6 * k);
                if (tx < Width)
                    TextRenderer.DrawText(g, note, Font, new Rectangle(tx, y2, Width - tx, lh), level == SpeedLevel.Slow ? Theme.Text : Theme.Muted, Flags | TextFormatFlags.EndEllipsis);
            }
        }
    }

    /// <summary>Tabulka bez problikávání při obnovování.</summary>
    internal sealed class BufferedListView : ListView
    {
        public BufferedListView() { DoubleBuffered = true; }

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        struct Edges { public int Left, Top, Right, Bottom; }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool GetWindowRect(IntPtr hwnd, out Edges r);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr w, IntPtr l);

        /// <summary>
        /// Tmavé posuvníky dává seznamu motiv Windows, který ale pod posledním řádkem kreslí svislé linky sloupců.
        /// Řádky je nemají, proto se prázdné místo pod nimi po každém překreslení přemaluje.
        /// </summary>
        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (!Theme.Dark || View != View.Details || !IsHandleCreated) return;
            try
            {
                if (m.Msg == 0x000F) using (Graphics g = Graphics.FromHwnd(Handle)) CoverEmpty(g);                                  // WM_PAINT
                else if (m.Msg == 0x0318 && m.WParam != IntPtr.Zero) using (Graphics g = Graphics.FromHdc(m.WParam)) CoverEmpty(g);    // WM_PRINTCLIENT
            }
            catch (Exception) { }
        }

        void CoverEmpty(Graphics g)
        {
            int top = 0;
            if (Items.Count > 0) top = GetItemRect(Items.Count - 1).Bottom;
            else
            {
                IntPtr header = SendMessage(Handle, 0x101F, IntPtr.Zero, IntPtr.Zero);     // LVM_GETHEADER
                Edges r;
                if (header != IntPtr.Zero && GetWindowRect(header, out r)) top = r.Bottom - r.Top;
            }
            if (top <= 0 || top >= ClientSize.Height) return;
            using (SolidBrush b = new SolidBrush(BackColor)) g.FillRectangle(b, 0, top, ClientSize.Width, ClientSize.Height - top);
        }
    }

    /// <summary>Potvrzení testu zápisu, který smaže data.</summary>
    internal sealed class WriteConfirmDialog : Form
    {
        /// <param name="bothFirst">Oba testy po sobě: kterým se začíná; null = jen test zápisu.</param>
        /// <param name="retestSpots">Opakovaný test: kolik pomalých a chybných bloků se přepíše; 0 = běžný test zápisu.</param>
        public WriteConfirmDialog(DiskInfo d, bool quick, TestKind? bothFirst, float k, int retestSpots = 0)
        {
            Text = L.T("Test zápisu – potvrzení", "Write test – confirmation");
            Font = new Font("Segoe UI", 9f);
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = Theme.Card;
            if (Theme.Dark) ForeColor = Theme.Text;
            Theme.DarkTitleBar(this);
            int extra = d.IsSsd ? 48 : 0;      // u SSD je vysvětlení delší
            ClientSize = new Size((int)(560 * k), (int)((346 + extra) * k));

            PictureBox pic = new PictureBox();
            pic.Image = SystemIcons.Warning.ToBitmap();
            pic.SizeMode = PictureBoxSizeMode.Zoom;
            pic.SetBounds((int)(18 * k), (int)(18 * k), (int)(36 * k), (int)(36 * k));

            Label title = new Label();
            title.Text = L.T("Test zápisu smaže všechna data na disku", "The write test erases all data on the disk");
            title.Font = new Font("Segoe UI Semibold", 12f);
            title.ForeColor = Theme.Bad;
            title.AutoSize = true;
            title.Location = new Point((int)(66 * k), (int)(20 * k));

            Label info = new Label();
            string text = d.IsImageFile
                ? L.T("Soubor: ", "File: ") + d.DevicePath + L.T("\r\nVelikost: ", "\r\nSize: ") + Fmt.Bytes(d.Size)
                : "Disk " + d.Number + ": " + d.Model + L.T("\r\nKapacita: ", "\r\nCapacity: ") + Fmt.Bytes(d.Size) +
                  (d.Serial.Length > 0 ? L.T("   ·   sériové číslo: ", "   ·   serial number: ") + d.Serial : "") +
                  L.T("\r\nSvazky na disku: ", "\r\nVolumes on the disk: ") + d.VolumeList;
            text += "\r\n\r\n";
            string partial = retestSpots > 0
                ? L.T("Opakovaný test přepíše jen bloky, které byly při předchozím testu pomalé nebo chybné (", "The retest overwrites only the blocks that were slow or bad in the previous test (") + retestSpots +
                  L.T("), ale i tak zruší všechny oddíly a souborový systém. Data na disku budou ztracena.", "), but it still removes all partitions and the file system. The data on the disk will be lost.")
                : L.T("Rychlý test přepíše jen vzorky rozložené po celém disku, ale i tak zruší všechny oddíly a souborový systém. Data na disku budou ztracena.", "The quick test overwrites only samples spread across the whole disk, but it still removes all partitions and the file system. The data on the disk will be lost.");
            if (d.IsFlash)
                // Flash disk, karta nebo zařízení na USB neznámého druhu: TRIM se u nich nepoužívá a smyslem ověření je
                // i odhalit disk, který udává větší kapacitu, než jakou má.
                text += (quick
                    ? partial
                    : L.T("Budou zrušeny všechny oddíly a celý disk bude přepsán. Data nepůjde obnovit. Úplný zápis spotřebuje jeden přepisovací cyklus paměti z několika set až tisíců, které vydrží.", "All partitions will be removed and the whole disk will be overwritten. The data cannot be recovered. A full write uses up one of the several hundred to several thousand rewrite cycles the memory can take.")) +
                    (quick ? L.T("\r\n\r\nZapisují se náhodná data, která se pak přečtou a porovnají. Jestli má disk opravdu udávanou kapacitu, ověří spolehlivě až úplný test.", "\r\n\r\nRandom data is written and then read back and compared. Only the full test reliably checks that the disk really has the capacity it reports.")
                           : L.T("\r\n\r\nZapisují se náhodná data, která se po zápisu celého disku přečtou a porovnají. Tak se pozná i disk, který udává větší kapacitu, než jakou má.", "\r\n\r\nRandom data is written and, once the whole disk has been written, read back and compared. This also reveals a disk that reports more capacity than it has."));
            else if (d.IsSsd)
                text += (quick
                    ? partial
                    : L.T("Budou zrušeny všechny oddíly a celý disk bude přepsán. Data nepůjde obnovit. Úplný zápis spotřebuje jeden přepisovací cyklus SSD z několika set až tisíců, které disk vydrží.", "All partitions will be removed and the whole disk will be overwritten. The data cannot be recovered. A full write uses up one of the several hundred to several thousand rewrite cycles an SSD can take.")) +
                    L.T("\r\n\r\nNa SSD se zapisují náhodná data, která se hned poté přečtou a porovnají. Nakonec se celý disk uvolní příkazem TRIM.", "\r\n\r\nOn an SSD, random data is written and then immediately read back and compared. Finally the whole disk is released with the TRIM command.");
            else
                text += quick
                    ? partial
                    : L.T("Budou zrušeny všechny oddíly a celý povrch disku bude přepsán nulami. Data nepůjde obnovit.", "All partitions will be removed and the entire disk surface will be overwritten with zeros. The data cannot be recovered.");
            text += L.T("\r\n\r\nPo testu bude disk prázdný. Před dalším použitím jej inicializujte a naformátujte ve Správě disků.", "\r\n\r\nAfter the test the disk will be empty. Before using it again, initialize and format it in Disk Management.");
            if (bothFirst == TestKind.Read) text += L.T("\r\n\r\nNejprve proběhne test čtení, zápis začne automaticky po něm.", "\r\n\r\nThe read test runs first; the write test starts automatically after it.");
            else if (bothFirst == TestKind.Write)
                text += quick
                    ? L.T("\r\n\r\nPo zápisu se sám spustí test čtení, který zapsané vzorky přečte.", "\r\n\r\nAfter the write, the read test starts on its own and reads the written samples.")
                    : L.T("\r\n\r\nPo zápisu se sám spustí test čtení, který zapsaný disk celý přečte.", "\r\n\r\nAfter the write, the read test starts on its own and reads the whole written disk.");
            info.Text = text;

            CheckBox chk = new ThemedCheck();
            chk.Text = L.T("Rozumím, všechna data na tomto disku budou nenávratně smazána.", "I understand that all data on this disk will be permanently erased.");
            chk.AutoSize = true;
            // Texty jsou v každém jazyce jinak dlouhé: dialog se jim přizpůsobí, aby nic nezůstalo uříznuté.
            int wide = Math.Max((int)(476 * k), Math.Min((int)(720 * k), TextRenderer.MeasureText(chk.Text, Font).Width + (int)(30 * k)));
            int infoH = Math.Max((int)((196 + extra) * k),
                TextRenderer.MeasureText(text, Font, new Size(wide, 0), TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl).Height + (int)(8 * k));
            int grow = infoH - (int)((196 + extra) * k);
            ClientSize = new Size(wide + (int)(84 * k), (int)((346 + extra) * k) + grow);
            info.SetBounds((int)(66 * k), (int)(56 * k), wide, infoH);
            chk.Location = new Point((int)(66 * k), (int)((258 + extra) * k) + grow);

            Button ok = new ThemedButton();
            ok.Text = L.T("Smazat disk a spustit test", "Erase the disk and start the test");
            ok.Enabled = false;
            ok.DialogResult = DialogResult.OK;

            Button cancel = new ThemedButton();
            cancel.Text = L.T("Zrušit", "Cancel");
            cancel.DialogResult = DialogResult.Cancel;
            int cancelW = Math.Max((int)(104 * k), TextRenderer.MeasureText(cancel.Text, Font).Width + (int)(28 * k));
            int okW = Math.Max((int)(190 * k), TextRenderer.MeasureText(ok.Text, Font).Width + (int)(28 * k));
            cancel.SetBounds(ClientSize.Width - (int)(18 * k) - cancelW, (int)((300 + extra) * k) + grow, cancelW, (int)(30 * k));
            ok.SetBounds(cancel.Left - (int)(10 * k) - okW, cancel.Top, okW, (int)(30 * k));

            chk.CheckedChanged += delegate { ok.Enabled = chk.Checked; };
            Controls.Add(pic); Controls.Add(title); Controls.Add(info); Controls.Add(chk); Controls.Add(ok); Controls.Add(cancel);
            CancelButton = cancel;
            ActiveControl = cancel;
        }
    }
}
