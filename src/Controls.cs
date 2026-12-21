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
            if (subSuffix.Length == 0)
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
            points = p ?? new PointF[0];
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

            TextFormatFlags rf = TextFormatFlags.Right | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
            int lw = left - (int)(4 * k), lh = (int)(14 * k);
            TextRenderer.DrawText(g, ymax.ToString("0.#"), labelFont, new Rectangle(0, plot.Top - 2, lw, lh), Theme.Muted, rf | TextFormatFlags.Top);
            TextRenderer.DrawText(g, ((ymin + ymax) / 2).ToString("0.#"), labelFont, new Rectangle(0, plot.Top + plot.Height / 2 - lh / 2, lw, lh), Theme.Muted, rf | TextFormatFlags.VerticalCenter);
            TextRenderer.DrawText(g, ymin.ToString("0.#"), labelFont, new Rectangle(0, plot.Bottom - lh + 2, lw, lh), Theme.Muted, rf | TextFormatFlags.Bottom);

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

                PointF[] area = new PointF[line.Length + 2];
                Array.Copy(line, area, line.Length);
                area[line.Length] = new PointF(line[line.Length - 1].X, plot.Bottom);
                area[line.Length + 1] = new PointF(line[0].X, plot.Bottom);
                SmoothingMode old = g.SmoothingMode;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (SolidBrush fill = new SolidBrush(Color.FromArgb(38, LineColor))) g.FillPolygon(fill, area);
                using (Pen pen = new Pen(LineColor, 1.6f * k)) { pen.LineJoin = LineJoin.Round; g.DrawLines(pen, line); }
                g.SmoothingMode = old;
            }
            else if (EmptyText.Length > 0)
            {
                TextRenderer.DrawText(g, EmptyText, Font, plot, Theme.Muted,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            }

            using (Pen border = new Pen(Theme.Border)) g.DrawRectangle(border, plot.Left, plot.Top, plot.Width, plot.Height);
        }
    }

    /// <summary>Mapa povrchu disku: každý čtvereček je jeden blok.</summary>
    internal sealed class BlockMapControl : Control
    {
        public TestResult Result;
        public int ActiveCell = -1;
        public int PlaceholderCells = 2500;
        public event Action<int> HoverChanged;

        int cols = 1, rows = 1, size = 8, originX, originY, hover = -1;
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

        void Layout2()
        {
            int n = Math.Max(1, CellCount);
            int w = Math.Max(1, Width), h = Math.Max(1, Height);
            int s = (int)Math.Floor(Math.Sqrt((double)w * h / n));
            if (s < 2) s = 2;
            while (s > 2 && (w / s) * (h / s) < n) s--;
            size = s;
            cols = Math.Max(1, w / s);
            rows = (n + cols - 1) / cols;
            originX = (w - cols * s) / 2;
            originY = 0;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Card);
            Layout2();
            int n = CellCount;
            byte[] cells = Result != null ? Result.Cells : null;
            int gap = size >= 6 ? 1 : 0;
            int d = size - gap;
            for (int i = 0; i < n; i++)
            {
                int x = originX + (i % cols) * size, y = originY + (i / cols) * size;
                Brush b;
                if (i == ActiveCell) b = nowBrush;
                else b = brushes[cells != null ? Math.Min((int)cells[i], 3) : 0];
                g.FillRectangle(b, x, y, d, d);
            }
            if (hover >= 0 && hover < n)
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
            return i < CellCount ? i : -1;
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

    /// <summary>Tabulka bez problikávání při obnovování.</summary>
    internal sealed class BufferedListView : ListView
    {
        public BufferedListView() { DoubleBuffered = true; }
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
            BackColor = Color.White;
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
            if (d.IsSsd)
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
            info.SetBounds((int)(66 * k), (int)(56 * k), (int)(476 * k), (int)((196 + extra) * k));

            CheckBox chk = new CheckBox();
            chk.Text = L.T("Rozumím, všechna data na tomto disku budou nenávratně smazána.", "I understand that all data on this disk will be permanently erased.");
            chk.AutoSize = true;
            chk.Location = new Point((int)(66 * k), (int)((258 + extra) * k));

            Button ok = new Button();
            ok.Text = L.T("Smazat disk a spustit test", "Erase the disk and start the test");
            ok.Enabled = false;
            ok.DialogResult = DialogResult.OK;
            ok.SetBounds((int)(238 * k), (int)((300 + extra) * k), (int)(190 * k), (int)(30 * k));

            Button cancel = new Button();
            cancel.Text = L.T("Zrušit", "Cancel");
            cancel.DialogResult = DialogResult.Cancel;
            cancel.SetBounds((int)(438 * k), (int)((300 + extra) * k), (int)(104 * k), (int)(30 * k));

            chk.CheckedChanged += delegate { ok.Enabled = chk.Checked; };
            Controls.Add(pic); Controls.Add(title); Controls.Add(info); Controls.Add(chk); Controls.Add(ok); Controls.Add(cancel);
            CancelButton = cancel;
            ActiveControl = cancel;
        }
    }
}
