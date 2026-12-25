using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace TotalDiskTest
{
    /// <summary>
    /// Barvy rozhraní ve světlém a v tmavém vzhledu. Vzhled se volí před vytvořením okna (Theme.Init);
    /// při přepnutí se okno postaví znovu, stejně jako při změně jazyka.
    /// </summary>
    internal static class Theme
    {
        public static bool Dark { get; private set; }

        /// <summary>Co si uživatel zvolil: "system" (podle Windows), "light" nebo "dark".</summary>
        public static string Mode { get; private set; }

        public static Color Back, Card, Border, Grid, Text, Muted, Good, Warn, Bad, Gray, Accent;
        public static Color CellNone, CellOk, CellSlow, CellBad, CellNow, RowWarn, RowBad;
        public static Color SpeedOkBack;       // podklad údaje o rychlosti: v pořádku
        public static Color SpeedSlowBack;     // pomalejší, než disk umí
        public static Color Input, Hover, Pressed, Select;      // tlačítka a seznamy kreslené programem (tmavý vzhled)
        public static Color BannerBack, BannerText, TempLine;

        static Theme() { Mode = "system"; Use(false); }

        /// <summary>Nastaví vzhled: výslovně zadaný (přepínač --theme nebo volba uživatele), jinak uložený, jinak podle Windows.</summary>
        public static void Init(string wanted)
        {
            string m = wanted ?? Settings.Get("theme");
            Mode = m == "light" || m == "dark" ? m : "system";
            Use(Mode == "dark" || (Mode == "system" && SystemDark()));
        }

        /// <summary>Mají aplikace ve Windows nastavený tmavý režim? Windows 7 a 8 takové nastavení nemají: světlý.</summary>
        public static bool SystemDark()
        {
            try
            {
                object v = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", null);
                return v is int && (int)v == 0;
            }
            catch (Exception) { return false; }
        }

        public static void Use(bool dark)
        {
            Dark = dark;
            if (!dark)
            {
                Back = Color.FromArgb(243, 245, 248);
                Card = Color.White;
                Border = Color.FromArgb(208, 214, 221);
                Grid = Color.FromArgb(232, 235, 239);
                Text = Color.FromArgb(32, 36, 42);
                Muted = Color.FromArgb(100, 108, 119);
                Good = Color.FromArgb(43, 150, 64);
                Warn = Color.FromArgb(214, 143, 0);
                Bad = Color.FromArgb(208, 44, 45);
                Gray = Color.FromArgb(134, 142, 150);
                Accent = Color.FromArgb(28, 126, 214);
                CellNone = Color.FromArgb(225, 229, 234);
                CellOk = Color.FromArgb(64, 192, 87);
                CellSlow = Color.FromArgb(250, 176, 5);
                CellBad = Color.FromArgb(224, 49, 49);
                CellNow = Color.FromArgb(28, 126, 214);
                RowWarn = Color.FromArgb(255, 244, 204);
                RowBad = Color.FromArgb(255, 221, 221);
                SpeedOkBack = Color.FromArgb(211, 242, 217);
                SpeedSlowBack = Color.FromArgb(255, 221, 140);
                Input = Color.White;
                Hover = Color.FromArgb(229, 241, 251);
                Pressed = Color.FromArgb(204, 228, 247);
                Select = Color.FromArgb(0, 120, 215);
                BannerBack = Color.FromArgb(255, 243, 205);
                BannerText = Color.FromArgb(102, 77, 3);
                TempLine = Color.FromArgb(232, 89, 12);
            }
            else
            {
                Back = Color.FromArgb(22, 24, 28);
                Card = Color.FromArgb(32, 35, 41);
                Border = Color.FromArgb(64, 69, 78);
                Grid = Color.FromArgb(46, 50, 57);
                Text = Color.FromArgb(226, 229, 234);
                Muted = Color.FromArgb(154, 162, 174);
                Good = Color.FromArgb(76, 190, 100);
                Warn = Color.FromArgb(240, 176, 48);
                Bad = Color.FromArgb(244, 96, 96);
                Gray = Color.FromArgb(128, 136, 147);
                Accent = Color.FromArgb(96, 170, 245);
                CellNone = Color.FromArgb(56, 61, 70);
                CellOk = Color.FromArgb(64, 192, 87);
                CellSlow = Color.FromArgb(250, 176, 5);
                CellBad = Color.FromArgb(236, 70, 70);
                CellNow = Color.FromArgb(80, 160, 245);
                RowWarn = Color.FromArgb(74, 58, 16);
                RowBad = Color.FromArgb(92, 36, 38);
                SpeedOkBack = Color.FromArgb(28, 74, 42);
                SpeedSlowBack = Color.FromArgb(96, 68, 8);
                Input = Color.FromArgb(44, 48, 56);
                Hover = Color.FromArgb(58, 63, 73);
                Pressed = Color.FromArgb(36, 39, 46);
                Select = Color.FromArgb(38, 79, 120);
                BannerBack = Color.FromArgb(70, 56, 18);
                BannerText = Color.FromArgb(250, 218, 130);
                TempLine = Color.FromArgb(255, 128, 64);
            }
        }

        // --- části okna, které kreslí Windows: tmavý záhlaví okna a posuvníky umí až Windows 10 od verze 1809

        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
        static extern int SetWindowTheme(IntPtr hwnd, string subApp, string subIdList);

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

        [DllImport("user32.dll")]
        static extern IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr w, IntPtr l);

        static int build = -1;

        /// <summary>Číslo sestavení Windows (7601 = Windows 7 SP1, 17763 = Windows 10 1809, 22000 a víc = Windows 11).</summary>
        static int Build
        {
            get
            {
                if (build < 0)
                {
                    build = 0;
                    try
                    {
                        object v = Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion", "CurrentBuildNumber", null);
                        int n;
                        if (v != null && int.TryParse(v.ToString(), out n)) build = n;
                    }
                    catch (Exception) { }
                }
                return build;
            }
        }

        /// <summary>Tmavé posuvníky v seznamu a v protokolu. Starší Windows je nechají světlé.</summary>
        public static void DarkScrollBars(Control c)
        {
            if (!Dark || Build < 17763) return;
            EventHandler apply = delegate
            {
                try
                {
                    SetWindowTheme(c.Handle, "DarkMode_Explorer", null);
                    if (c is ListView)      // bublina s vysvětlením řádku je samostatné okno seznamu
                    {
                        IntPtr tips = SendMessage(c.Handle, 0x104E, IntPtr.Zero, IntPtr.Zero);     // LVM_GETTOOLTIPS
                        if (tips != IntPtr.Zero) SetWindowTheme(tips, "DarkMode_Explorer", null);
                    }
                }
                catch (Exception) { }
            };
            if (c.IsHandleCreated) apply(c, EventArgs.Empty);
            c.HandleCreated += apply;
        }

        /// <summary>Tmavé záhlaví okna. Starší Windows ho nechají světlé.</summary>
        public static void DarkTitleBar(Form f)
        {
            if (!Dark || Build < 17763) return;
            EventHandler apply = delegate
            {
                try
                {
                    int on = 1;
                    if (DwmSetWindowAttribute(f.Handle, 20, ref on, 4) != 0) DwmSetWindowAttribute(f.Handle, 19, ref on, 4);
                }
                catch (Exception) { }
            };
            if (f.IsHandleCreated) apply(f, EventArgs.Empty);
            f.HandleCreated += apply;
        }

        /// <summary>Bublina s nápovědou v barvách vzhledu. Ve světlém vzhledu ji kreslí Windows.</summary>
        public static void Style(ToolTip t)
        {
            if (!Dark) return;
            t.OwnerDraw = true;
            t.BackColor = Input;
            t.ForeColor = Text;
            t.Draw += delegate(object sender, DrawToolTipEventArgs e)
            {
                e.DrawBackground();
                using (Pen p = new Pen(Border)) e.Graphics.DrawRectangle(p, 0, 0, e.Bounds.Width - 1, e.Bounds.Height - 1);
                TextRenderer.DrawText(e.Graphics, e.ToolTipText, e.Font, Rectangle.Inflate(e.Bounds, -2, 0), Text,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            };
        }
    }

    /// <summary>
    /// Tlačítko. Ve světlém vzhledu ho kreslí Windows, v tmavém program sám:
    /// tmavá tlačítka Windows 7 až 11 jednotně neumějí a zakázané by na tmavém podkladu nebylo čitelné.
    /// </summary>
    internal class ThemedButton : Button
    {
        bool hover, down;

        /// <summary>Místo textu nakreslí značku vzhledu: kruh z poloviny vyplněný.</summary>
        public bool HalfCircle;

        protected override void OnMouseEnter(EventArgs e) { hover = true; base.OnMouseEnter(e); if (Theme.Dark) Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; down = false; base.OnMouseLeave(e); if (Theme.Dark) Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) down = true; base.OnMouseDown(e); if (Theme.Dark) Invalidate(); }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; base.OnMouseUp(e); if (Theme.Dark) Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Rectangle r = ClientRectangle;
            if (!Theme.Dark) base.OnPaint(e);
            else
            {
                Color back = !Enabled ? Theme.Card : down ? Theme.Pressed : hover ? Theme.Hover : Theme.Input;
                using (SolidBrush b = new SolidBrush(back)) g.FillRectangle(b, r);
                bool cue = Focused && ShowFocusCues;
                using (Pen p = new Pen(Enabled && (cue || IsDefault) ? Theme.Accent : Theme.Border)) g.DrawRectangle(p, 0, 0, r.Width - 1, r.Height - 1);
                if (!HalfCircle)
                {
                    TextFormatFlags f = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine;
                    if (!ShowKeyboardCues) f |= TextFormatFlags.HidePrefix;
                    TextRenderer.DrawText(g, Text, Font, r, Enabled ? Theme.Text : Theme.Gray, f);
                }
            }
            if (!HalfCircle) return;
            float d = Math.Min(r.Width, r.Height) * 0.46f;
            RectangleF c = new RectangleF((r.Width - d) / 2f, (r.Height - d) / 2f, d, d);
            Color ink = !Enabled ? Theme.Gray : Theme.Dark ? Theme.Text : SystemColors.ControlText;
            SmoothingMode old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (SolidBrush b = new SolidBrush(ink)) g.FillPie(b, c.X, c.Y, c.Width, c.Height, 270f, 180f);
            using (Pen p = new Pen(ink, Math.Max(1f, d / 9f))) g.DrawEllipse(p, c);
            g.SmoothingMode = old;
        }
    }

    /// <summary>Značka přepínače nebo zaškrtávacího políčka s textem v tmavém vzhledu.</summary>
    internal static class Glyphs
    {
        public static void Draw(ButtonBase c, Graphics g, bool round, bool on)
        {
            float k = g.DpiX / 96f;
            Rectangle r = c.ClientRectangle;
            using (SolidBrush b = new SolidBrush(c.BackColor)) g.FillRectangle(b, r);
            int side = (int)Math.Round(13 * k);
            Rectangle box = new Rectangle(r.Left + (int)k, r.Top + (r.Height - side) / 2, side, side);
            Color mark = c.Enabled ? Theme.Accent : Theme.Gray;
            SmoothingMode old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (SolidBrush b = new SolidBrush(Theme.Input))
            {
                if (round) g.FillEllipse(b, box.X, box.Y, side - 1, side - 1);
                else g.FillRectangle(b, box.X, box.Y, side - 1, side - 1);
            }
            using (Pen p = new Pen(!c.Enabled ? Theme.Border : on || c.Focused ? Theme.Accent : Theme.Muted))      // fokus ukazuje barva rámečku
            {
                if (round) g.DrawEllipse(p, box.X, box.Y, side - 1, side - 1);
                else g.DrawRectangle(p, box.X, box.Y, side - 1, side - 1);
            }
            if (on && round)
            {
                float d = side * 0.46f;
                using (SolidBrush b = new SolidBrush(mark)) g.FillEllipse(b, box.X + (side - 1 - d) / 2f, box.Y + (side - 1 - d) / 2f, d, d);
            }
            else if (on)
                using (Pen p = new Pen(mark, 1.7f * k))
                    g.DrawLines(p, new PointF[] { new PointF(box.X + side * 0.20f, box.Y + side * 0.48f),
                                                  new PointF(box.X + side * 0.40f, box.Y + side * 0.68f),
                                                  new PointF(box.X + side * 0.74f, box.Y + side * 0.26f) });
            g.SmoothingMode = old;
            Rectangle text = new Rectangle(box.Right + (int)(3 * k), r.Top, Math.Max(0, r.Right - box.Right - (int)(3 * k)), r.Height);
            TextRenderer.DrawText(g, c.Text, c.Font, text, c.Enabled ? Theme.Text : Theme.Gray,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
        }
    }

    internal sealed class ThemedRadio : RadioButton
    {
        protected override void OnPaint(PaintEventArgs e)
        {
            if (!Theme.Dark) base.OnPaint(e); else Glyphs.Draw(this, e.Graphics, true, Checked);
        }
    }

    internal sealed class ThemedCheck : CheckBox
    {
        protected override void OnPaint(PaintEventArgs e)
        {
            if (!Theme.Dark) base.OnPaint(e); else Glyphs.Draw(this, e.Graphics, false, Checked);
        }
    }

    /// <summary>Rozbalovací seznam. V tmavém vzhledu kreslí program i jeho zavřenou podobu.</summary>
    internal sealed class ThemedCombo : ComboBox
    {
        readonly bool dark = Theme.Dark;
        readonly bool plain;

        /// <param name="plainItems">Položky jsou jen text a v tmavém vzhledu je kreslí tato třída; jinak je kreslí událost DrawItem.</param>
        public ThemedCombo(bool plainItems)
        {
            plain = plainItems;
            DropDownStyle = ComboBoxStyle.DropDownList;
            if (!dark) return;
            DrawMode = DrawMode.OwnerDrawFixed;
            BackColor = Theme.Input;
            ForeColor = Theme.Text;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            // Zavřený seznam se v tmavém vzhledu nevybarvuje modře; že má fokus, ukazuje jeho rámeček.
            if (dark && (e.State & DrawItemState.ComboBoxEdit) != 0)
                e = new DrawItemEventArgs(e.Graphics, e.Font, e.Bounds, e.Index, e.State & ~(DrawItemState.Selected | DrawItemState.Focus),
                                          Enabled ? Theme.Text : Theme.Gray, Enabled ? Theme.Input : Theme.Card);
            if (!dark || !plain) { base.OnDrawItem(e); return; }
            e.DrawBackground();
            if (e.Index < 0 || e.Index >= Items.Count) return;
            TextRenderer.DrawText(e.Graphics, GetItemText(Items[e.Index]), e.Font, e.Bounds, e.ForeColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
        }

        protected override void OnPaint(PaintEventArgs e)      // jen v tmavém vzhledu; ve světlém kreslí Windows
        {
            Graphics g = e.Graphics;
            Rectangle r = ClientRectangle;
            Color back = Enabled ? Theme.Input : Theme.Card;
            using (SolidBrush b = new SolidBrush(back)) g.FillRectangle(b, r);
            int arrow = SystemInformation.VerticalScrollBarWidth;
            Rectangle item = new Rectangle(r.Left + 3, r.Top + 3, Math.Max(0, r.Width - arrow - 6), Math.Max(0, r.Height - 6));
            if (SelectedIndex >= 0)
                OnDrawItem(new DrawItemEventArgs(g, Font, item, SelectedIndex,
                    DrawItemState.ComboBoxEdit | (Enabled ? DrawItemState.None : DrawItemState.Disabled), Enabled ? Theme.Text : Theme.Gray, back));
            float cx = r.Right - arrow / 2f - 2f, cy = r.Height / 2f, a = Math.Max(3f, r.Height / 7f);
            SmoothingMode old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (Pen p = new Pen(Enabled ? Theme.Muted : Theme.Border, Math.Max(1.4f, r.Height / 16f)))
                g.DrawLines(p, new PointF[] { new PointF(cx - a, cy - a / 2f), new PointF(cx, cy + a / 2f), new PointF(cx + a, cy - a / 2f) });
            g.SmoothingMode = old;
            using (Pen p = new Pen(Focused && Enabled ? Theme.Accent : Theme.Border)) g.DrawRectangle(p, 0, 0, r.Width - 1, r.Height - 1);
        }

        protected override void OnSelectedIndexChanged(EventArgs e) { base.OnSelectedIndexChanged(e); if (dark) Invalidate(); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); if (dark) Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); if (dark) Invalidate(); }
        protected override void OnDropDownClosed(EventArgs e) { base.OnDropDownClosed(e); if (dark) Invalidate(); }
        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); if (dark) Invalidate(); }
    }

    /// <summary>Záložky. V tmavém vzhledu kreslí program i jejich ouška a rámeček stránky.</summary>
    internal sealed class ThemedTabs : TabControl
    {
        readonly bool dark = Theme.Dark;

        public ThemedTabs()
        {
            if (dark) SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (!dark) { base.OnPaint(e); return; }
            Graphics g = e.Graphics;
            using (SolidBrush b = new SolidBrush(Parent != null ? Parent.BackColor : Theme.Back)) g.FillRectangle(b, ClientRectangle);
            if (TabCount == 0) return;
            int top = GetTabRect(0).Bottom;
            Rectangle page = new Rectangle(0, top, Width - 1, Math.Max(0, Height - top - 1));
            using (SolidBrush card = new SolidBrush(Theme.Card))
            using (SolidBrush accent = new SolidBrush(Theme.Accent))
            using (Pen p = new Pen(Theme.Border))
            {
                g.FillRectangle(card, page);
                g.DrawRectangle(p, page);
                for (int i = 0; i < TabCount; i++)
                {
                    Rectangle t = GetTabRect(i);
                    bool sel = i == SelectedIndex;
                    if (sel)
                    {
                        // Vybrané ouško splývá se stránkou: zakryje kus jejího horního okraje a nahoře má barevnou linku.
                        Rectangle s = Rectangle.FromLTRB(t.Left - 1, t.Top, t.Right + 1, top + 1);
                        g.FillRectangle(card, s);
                        g.DrawLine(p, s.Left, s.Top, s.Left, s.Bottom - 1);
                        g.DrawLine(p, s.Right - 1, s.Top, s.Right - 1, s.Bottom - 1);
                        g.FillRectangle(accent, s.Left, s.Top, s.Width, 2);
                    }
                    TextRenderer.DrawText(g, TabPages[i].Text, Font, t, sel ? Theme.Text : Theme.Muted,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
                }
            }
        }
    }

    /// <summary>Ukazatel průběhu testu. V tmavém vzhledu ho kreslí program.</summary>
    internal sealed class ThemedProgress : ProgressBar
    {
        readonly bool dark = Theme.Dark;

        public ThemedProgress()
        {
            if (dark) SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        public new int Value
        {
            get { return base.Value; }
            set
            {
                if (base.Value == value) return;
                base.Value = value;
                if (dark) Invalidate();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (!dark) { base.OnPaint(e); return; }
            Graphics g = e.Graphics;
            Rectangle r = ClientRectangle;
            using (SolidBrush b = new SolidBrush(Theme.Input)) g.FillRectangle(b, r);
            int span = Maximum - Minimum;
            int w = span > 0 ? (int)((long)(r.Width - 2) * (base.Value - Minimum) / span) : 0;
            if (w > 0) using (SolidBrush b = new SolidBrush(Theme.CellOk)) g.FillRectangle(b, 1, 1, w, r.Height - 2);
            using (Pen p = new Pen(Theme.Border)) g.DrawRectangle(p, 0, 0, r.Width - 1, r.Height - 1);
        }
    }

    /// <summary>Nabídka se třemi volbami vzhledu.</summary>
    internal static class ThemeMenu
    {
        /// <param name="pick">Dostane zvolený vzhled: "system", "light" nebo "dark".</param>
        public static ContextMenuStrip Build(Action<string> pick)
        {
            ContextMenuStrip menu = new ContextMenuStrip();
            if (Theme.Dark) { menu.Renderer = new DarkMenuRenderer(); menu.BackColor = Theme.Card; menu.ForeColor = Theme.Text; }
            string[] modes = { "system", "light", "dark" };     // první je výchozí volba
            string[] names = { L.T("Podle systému", "Same as the system"), L.T("Světlý", "Light"), L.T("Tmavý", "Dark") };
            for (int i = 0; i < modes.Length; i++)
            {
                string mode = modes[i];
                ToolStripMenuItem it = new ToolStripMenuItem(names[i]);
                it.Checked = Theme.Mode == mode;
                it.Click += delegate { pick(mode); };
                menu.Items.Add(it);
            }
            return menu;
        }
    }

    /// <summary>Nabídka volby vzhledu v tmavých barvách.</summary>
    internal sealed class DarkMenuRenderer : ToolStripProfessionalRenderer
    {
        sealed class Colors : ProfessionalColorTable
        {
            public override Color ToolStripDropDownBackground { get { return Theme.Card; } }
            public override Color ImageMarginGradientBegin { get { return Theme.Card; } }
            public override Color ImageMarginGradientMiddle { get { return Theme.Card; } }
            public override Color ImageMarginGradientEnd { get { return Theme.Card; } }
            public override Color MenuBorder { get { return Theme.Border; } }
            public override Color MenuItemBorder { get { return Theme.Border; } }
            public override Color MenuItemSelected { get { return Theme.Hover; } }
        }

        public DarkMenuRenderer() : base(new Colors()) { RoundedEdges = false; }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = Theme.Text;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            Rectangle r = e.ImageRectangle;
            float d = Math.Min(r.Width, r.Height) * 0.42f;
            SmoothingMode old = e.Graphics.SmoothingMode;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (SolidBrush b = new SolidBrush(Theme.Accent))
                e.Graphics.FillEllipse(b, r.Left + (r.Width - d) / 2f, r.Top + (r.Height - d) / 2f, d, d);
            e.Graphics.SmoothingMode = old;
        }
    }
}
