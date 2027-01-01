// Icone na area de notificacao e o painel que aparece ao passar o mouse.
using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

static class Programa
{
    [STAThread]
    static void Main(string[] args)
    {
        ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
        Application.EnableVisualStyles();
        // "AIBar.exe --imagem arquivo.png" desenha o painel num arquivo, para conferir sem abrir nada.
        if (args.Length == 2 && args[0] == "--imagem")
        {
            using (var p = new Painel()) { p.Mostrar(new Coletor().Coletar()); p.Salvar(args[1]); }
            return;
        }
        bool novo;
        using (new Mutex(true, "AIBar-instancia-unica", out novo))
        {
            if (!novo) return;
            using (var b = new Bandeja()) Application.Run(b);
        }
    }
}

static class Tema
{
    public static bool Claro(string valor)
    {
        object v = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", valor, 0);
        return v is int && (int)v == 1;
    }
    public static Color Nivel(double pct, bool claro)
    {
        if (pct >= 90) return claro ? Color.FromArgb(196, 43, 28) : Color.FromArgb(255, 110, 100);
        if (pct >= 70) return claro ? Color.FromArgb(170, 95, 0) : Color.FromArgb(255, 190, 70);
        return claro ? Color.FromArgb(15, 123, 80) : Color.FromArgb(80, 210, 150);
    }
}

// Cabeca de robo. A cor dos olhos e da antena segue a janela mais gasta entre todas as IAs.
static class Robo
{
    public static Bitmap Desenhar(int n, double? pct, bool claro)
    {
        var bmp = new Bitmap(n, n);
        using (var g = Graphics.FromImage(bmp))
        using (var corpo = new SolidBrush(claro ? Color.FromArgb(30, 30, 30) : Color.White))
        using (var luz = new SolidBrush(pct.HasValue ? Tema.Nivel(pct.Value, claro) : Color.Gray))
        {
            // Medidas numa grade de 16x16, encaixadas em pixels inteiros para ficar nitido.
            Func<int, int, int, int, Rectangle> r = (x1, y1, x2, y2) => Rectangle.FromLTRB(P(x1, n), P(y1, n), P(x2, n), P(y2, n));
            g.FillRectangle(luz, r(6, 0, 10, 2));     // ponta da antena
            g.FillRectangle(corpo, r(7, 2, 9, 4));    // haste
            g.FillRectangle(corpo, r(0, 7, 1, 12));   // orelhas
            g.FillRectangle(corpo, r(15, 7, 16, 12));
            g.FillRectangle(corpo, r(3, 4, 13, 15));  // cabeca com cantos chanfrados
            g.FillRectangle(corpo, r(2, 5, 14, 14));
            g.CompositingMode = CompositingMode.SourceCopy;
            g.FillRectangle(Brushes.Transparent, r(4, 6, 12, 12)); // visor
            g.FillRectangle(luz, r(5, 7, 7, 11));     // olhos
            g.FillRectangle(luz, r(9, 7, 11, 11));
        }
        return bmp;
    }
    // A metade direita espelha a esquerda, para continuar simetrico em 125% e 150%.
    static int P(int v, int n) { return v > 8 ? n - P(16 - v, n) : (int)Math.Round(v * n / 16.0, MidpointRounding.AwayFromZero); }
}

class Bandeja : ApplicationContext
{
    const string ChaveRun = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const int IntervaloMs = 5 * 60 * 1000; // as consultas de uso bloqueiam quem pergunta demais

    readonly NotifyIcon icone = new NotifyIcon();
    readonly Painel painel = new Painel();
    readonly Coletor coletor = new Coletor();
    readonly System.Windows.Forms.Timer relogio = new System.Windows.Forms.Timer { Interval = IntervaloMs };
    readonly System.Windows.Forms.Timer vigia = new System.Windows.Forms.Timer { Interval = 120 };
    Point ultimo; int foraDesde; bool ocupado; double? maior;

    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);

    public Bandeja()
    {
        IntPtr forcar = painel.Handle; // permite BeginInvoke antes de o painel aparecer
        var menu = new ContextMenuStrip();
        menu.Items.Add("Atualizar agora", null, delegate { Atualizar(); });
        var iniciar = new ToolStripMenuItem("Iniciar com o Windows");
        iniciar.Click += delegate { AlternarInicio(); };
        menu.Items.Add(iniciar);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Sair", null, delegate { icone.Visible = false; ExitThread(); });
        menu.Opening += delegate { painel.Hide(); vigia.Stop(); iniciar.Checked = InicioLigado(); };
        icone.ContextMenuStrip = menu;

        icone.MouseMove += delegate { Abrir(); };
        icone.MouseClick += delegate(object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) Abrir(); };
        vigia.Tick += delegate { FecharSeSaiu(); };
        relogio.Tick += delegate { Atualizar(); };
        SystemEvents.UserPreferenceChanged += MudouTema;

        DesenharIcone();
        icone.Visible = true;
        relogio.Start();
        Atualizar();
    }

    void MudouTema(object s, UserPreferenceChangedEventArgs e) { painel.BeginInvoke((Action)DesenharIcone); }

    void Atualizar()
    {
        if (ocupado) return;
        ocupado = true;
        ThreadPool.QueueUserWorkItem(delegate
        {
            Leitura l = null;
            try { l = coletor.Coletar(); } catch { }
            try
            {
                painel.BeginInvoke((Action)delegate
                {
                    ocupado = false;
                    if (l == null) return;
                    var js = l.Fontes.SelectMany(f => f.Janelas).ToList();
                    maior = js.Count == 0 ? (double?)null : js.Max(j => j.PctAtual);
                    painel.Mostrar(l);
                    DesenharIcone();
                });
            }
            catch (InvalidOperationException) { } // o app esta fechando
        });
    }

    void Abrir()
    {
        ultimo = Cursor.Position; foraDesde = 0;
        if (painel.Visible || icone.ContextMenuStrip.Visible) return;
        painel.Posicionar(ultimo);
        painel.Show();
        vigia.Start();
    }

    // O Windows avisa quando o mouse anda sobre o icone, mas nao quando sai dele.
    void FecharSeSaiu()
    {
        Point p = Cursor.Position;
        if (p == ultimo || painel.Bounds.Contains(p)) { foraDesde = 0; return; }
        if (foraDesde == 0) { foraDesde = Environment.TickCount | 1; return; }
        if (Environment.TickCount - foraDesde < 350) return;
        painel.Hide(); vigia.Stop();
    }

    void DesenharIcone()
    {
        using (var bmp = Robo.Desenhar(SystemInformation.SmallIconSize.Width, maior, Tema.Claro("SystemUsesLightTheme")))
        {
            IntPtr h = bmp.GetHicon();
            Icon antigo = icone.Icon;
            using (var temp = Icon.FromHandle(h)) icone.Icon = (Icon)temp.Clone();
            DestroyIcon(h);
            if (antigo != null) antigo.Dispose();
        }
    }

    static string Comando { get { return "\"" + Application.ExecutablePath + "\""; } }
    static bool InicioLigado()
    {
        using (var k = Registry.CurrentUser.OpenSubKey(ChaveRun)) return k != null && (k.GetValue("AIBar") as string) == Comando;
    }
    static void AlternarInicio()
    {
        bool ligado = InicioLigado();
        using (var k = Registry.CurrentUser.CreateSubKey(ChaveRun))
            if (ligado) k.DeleteValue("AIBar", false); else k.SetValue("AIBar", Comando);
    }

    protected override void Dispose(bool d)
    {
        if (d) { SystemEvents.UserPreferenceChanged -= MudouTema; relogio.Dispose(); vigia.Dispose(); icone.Dispose(); painel.Dispose(); }
        base.Dispose(d);
    }
}

class Painel : Form
{
    static readonly CultureInfo Pt = new CultureInfo("pt-BR");
    Leitura leitura;
    readonly float e;
    readonly Font titulo, normal, pequena;

    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int t);

    public Painel()
    {
        using (var g = Graphics.FromHwnd(IntPtr.Zero)) e = g.DpiX / 96f;
        titulo = new Font("Segoe UI Semibold", 14 * e, GraphicsUnit.Pixel);
        normal = new Font("Segoe UI", 12.5f * e, GraphicsUnit.Pixel);
        pequena = new Font("Segoe UI", 11.5f * e, GraphicsUnit.Pixel);
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false; TopMost = true; DoubleBuffered = true;
        StartPosition = FormStartPosition.Manual;
        Text = "AIBar";
        Ajustar();
    }

    protected override bool ShowWithoutActivation { get { return true; } }
    protected override CreateParams CreateParams
    {
        get { var c = base.CreateParams; c.ExStyle |= 0x08000000 | 0x80 | 0x8; return c; } // sem foco, fora do Alt+Tab, no topo
    }
    protected override void OnHandleCreated(EventArgs a)
    {
        base.OnHandleCreated(a);
        int v = 2; try { DwmSetWindowAttribute(Handle, 33, ref v, 4); } catch { } // cantos arredondados no Windows 11
    }

    public void Mostrar(Leitura l)
    {
        leitura = l;
        int fundo = Bottom;
        Ajustar();
        if (Visible) Top = fundo - Height;
        Invalidate();
    }

    void Ajustar()
    {
        using (var b = new Bitmap(1, 1))
        using (var g = Graphics.FromImage(b)) Size = new Size(S(360), Desenhar(g));
    }

    public void Posicionar(Point p)
    {
        Ajustar();
        var t = Screen.FromPoint(p).WorkingArea;
        int x = Math.Max(t.Left + S(8), Math.Min(p.X - Width / 2, t.Right - Width - S(8)));
        int y = Math.Min(t.Bottom, p.Y - S(14)) - Height - S(8);
        if (y < t.Top) y = Math.Max(t.Top, p.Y + S(22)); // barra de tarefas em cima
        Location = new Point(x, y);
    }

    public void Salvar(string arquivo)
    {
        using (var b = new Bitmap(Width, Height))
        using (var g = Graphics.FromImage(b)) { Desenhar(g); b.Save(arquivo); }
    }

    protected override void OnPaint(PaintEventArgs a) { Desenhar(a.Graphics); }

    int S(float v) { return (int)Math.Round(v * e); }

    // Desenha tudo e devolve a altura usada (o mesmo codigo serve para medir).
    int Desenhar(Graphics g)
    {
        bool claro = Tema.Claro("AppsUseLightTheme");
        Color texto = claro ? Color.FromArgb(28, 28, 28) : Color.FromArgb(245, 245, 245);
        Color fraco = claro ? Color.FromArgb(96, 96, 96) : Color.FromArgb(170, 170, 170);
        Color trilho = claro ? Color.FromArgb(222, 222, 222) : Color.FromArgb(70, 70, 70);
        g.Clear(claro ? Color.FromArgb(249, 249, 249) : Color.FromArgb(40, 40, 40));
        g.SmoothingMode = SmoothingMode.AntiAlias;

        int m = S(16), w = S(360) - 2 * m, y = S(14);
        if (leitura == null) { Linha(g, "Consultando os limites…", normal, fraco, m, y, w, false); return y + S(34); }
        if (leitura.Fontes.Count == 0) { Linha(g, "Nenhum login do Claude ou do Codex encontrado.", normal, fraco, m, y, w, false); y += S(26); }

        foreach (var f in leitura.Fontes)
        {
            string nome = f.Provedor + (f.Plano == null ? "" : " " + Pt.TextInfo.ToTitleCase(f.Plano));
            Linha(g, nome, titulo, texto, m, y, w, false);
            Linha(g, f.Origem, pequena, fraco, m, y + S(2), w, true);
            y += S(25);
            foreach (var j in f.Janelas)
            {
                double p = j.PctAtual;
                Linha(g, j.Nome + "  " + Math.Round(p) + "% usado", normal, texto, m, y, w, false);
                Linha(g, Quando(j), pequena, fraco, m, y + S(1), w, true);
                y += S(20);
                Barra(g, trilho, m, y, w);
                if (p > 0) Barra(g, Tema.Nivel(p, claro), m, y, Math.Max(S(6), (int)(w * Math.Min(100, p) / 100)));
                y += S(14);
            }
            if (f.Erro != null)
            {
                Linha(g, char.ToUpper(f.Erro[0]) + f.Erro.Substring(1), pequena, Tema.Nivel(75, claro), m, y, w, false);
                y += S(18);
                if (f.Janelas.Count > 0 && f.LidoEm.HasValue)
                {
                    Linha(g, "Números de " + f.LidoEm.Value.ToLocalTime().ToString("dd/MM HH:mm"), pequena, fraco, m, y, w, false);
                    y += S(18);
                }
            }
            y += S(10);
        }

        if (leitura.Outras.Count > 0)
        {
            Linha(g, "Instaladas, ainda sem leitura de limite:", pequena, fraco, m, y, w, false); y += S(17);
            foreach (string o in leitura.Outras) { Linha(g, o, pequena, fraco, m, y, w, false); y += S(17); }
            y += S(6);
        }
        Linha(g, "Atualizado às " + leitura.Quando.ToString("HH:mm"), pequena, fraco, m, y, w, false);
        return y + S(28);
    }

    static string Quando(Janela j)
    {
        if (!j.Reinicia.HasValue) return "";
        if (j.JaReiniciou) return "já reiniciou";
        TimeSpan d = j.Reinicia.Value - DateTime.UtcNow;
        if (d.TotalHours < 24) return "reinicia em " + (d.TotalHours >= 1 ? (int)d.TotalHours + " h " : "") + d.Minutes + " min";
        return "reinicia " + j.Reinicia.Value.ToLocalTime().ToString("ddd dd/MM HH:mm", Pt);
    }

    static void Linha(Graphics g, string t, Font f, Color c, int x, int y, int w, bool direita)
    {
        TextRenderer.DrawText(g, t, f, new Rectangle(x, y, w, f.Height + 2), c,
            TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | (direita ? TextFormatFlags.Right : 0));
    }

    void Barra(Graphics g, Color c, int x, int y, int w)
    {
        int h = S(5);
        using (var p = new GraphicsPath())
        using (var b = new SolidBrush(c))
        {
            p.AddArc(x, y, h, h, 90, 180); p.AddArc(x + w - h, y, h, h, 270, 180); p.CloseFigure();
            g.FillPath(b, p);
        }
    }
}
