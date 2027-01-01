// Descobre os logins das IAs (Windows e WSL) e consulta os limites de uso.
// Os tokens sao apenas lidos: nunca sao gravados, renovados ou enviados a terceiros.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Web.Script.Serialization;
using Obj = System.Collections.Generic.Dictionary<string, object>;

class Janela
{
    public string Nome;
    public double Pct;
    public DateTime? Reinicia; // UTC
    public bool JaReiniciou { get { return Reinicia.HasValue && Reinicia.Value <= DateTime.UtcNow; } }
    public double PctAtual { get { return JaReiniciou ? 0 : Pct; } }
}

class Fonte
{
    public string Provedor, Origem, Arquivo, Plano, Erro, Conta;
    public List<Janela> Janelas = new List<Janela>();
    public DateTime? LidoEm; // UTC
    public string TokenRecusado;
    public DateTime NaoAntesDe; // UTC
    public Fonte Copia() { return (Fonte)MemberwiseClone(); }
}

class Leitura
{
    public List<Fonte> Fontes = new List<Fonte>();
    public List<string> Outras = new List<string>();
    public DateTime Quando = DateTime.Now;
}

class LoginVencido : Exception { }

class Coletor
{
    class Casa { public string Dir, Origem; public bool Wsl; }

    readonly Dictionary<string, Fonte> fontes = new Dictionary<string, Fonte>();
    readonly Dictionary<string, string> textos = new Dictionary<string, string>();

    public Leitura Coletar()
    {
        var r = new Leitura();
        foreach (var casa in Casas())
        {
            string claude = Path.Combine(casa.Dir, ".claude"), codex = Path.Combine(casa.Dir, ".codex");
            if (!casa.Wsl)
            {
                claude = Ambiente("CLAUDE_CONFIG_DIR", claude);
                codex = Ambiente("CODEX_HOME", codex);
            }
            Registrar("Claude", casa.Origem, Path.Combine(claude, ".credentials.json"));
            Registrar("ChatGPT / Codex", casa.Origem, Path.Combine(codex, "auth.json"));

            Detectar(r, casa, "Gemini CLI", @".gemini\oauth_creds.json");
            Detectar(r, casa, "GitHub Copilot", ".copilot", @".config\github-copilot", @"AppData\Local\github-copilot");
            Detectar(r, casa, "Cursor", ".cursor", @"AppData\Roaming\Cursor");
            Detectar(r, casa, "opencode", @".local\share\opencode\auth.json");
        }

        foreach (var f in fontes.Values) Atualizar(f);
        r.Fontes = Juntar(fontes.Values.Select(f => f.Copia()).ToList());
        return r;
    }

    static string Ambiente(string nome, string padrao)
    {
        string v = Environment.GetEnvironmentVariable(nome);
        return string.IsNullOrEmpty(v) ? padrao : v;
    }

    // ---------- descoberta ----------

    static List<Casa> Casas()
    {
        var l = new List<Casa>();
        l.Add(new Casa { Dir = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), Origem = "Windows" });
        foreach (string distro in DistrosLigadas())
        {
            string raiz = @"\\wsl.localhost\" + distro;
            var dirs = new List<string>();
            try { dirs.AddRange(Directory.GetDirectories(raiz + @"\home")); } catch { }
            dirs.Add(raiz + @"\root");
            foreach (string d in dirs) l.Add(new Casa { Dir = d, Origem = "WSL " + distro, Wsl = true });
        }
        return l;
    }

    // So as distros ja ligadas: abrir os arquivos de uma desligada faria o WSL iniciar.
    static IEnumerable<string> DistrosLigadas()
    {
        try
        {
            var i = new ProcessStartInfo("wsl.exe", "--list --running --quiet");
            i.UseShellExecute = false; i.CreateNoWindow = true;
            i.RedirectStandardOutput = true; i.StandardOutputEncoding = Encoding.UTF8;
            i.EnvironmentVariables["WSL_UTF8"] = "1";
            using (var p = Process.Start(i))
            {
                var leitura = p.StandardOutput.ReadToEndAsync();
                if (!p.WaitForExit(10000)) { p.Kill(); return new string[0]; }
                if (p.ExitCode != 0) return new string[0];
                return leitura.Result.Split('\n').Select(s => s.Trim())
                    .Where(s => s.Length > 0 && !s.StartsWith("docker-desktop")).ToArray();
            }
        }
        catch { return new string[0]; }
    }

    void Registrar(string provedor, string origem, string arquivo)
    {
        try
        {
            if (!File.Exists(arquivo)) return;
            textos[arquivo] = File.ReadAllText(arquivo);
            if (!fontes.ContainsKey(arquivo))
                fontes[arquivo] = new Fonte { Provedor = provedor, Origem = origem, Arquivo = arquivo };
        }
        catch { } // pasta de outro usuario, ou WSL desligando
    }

    static void Detectar(Leitura r, Casa casa, string nome, params string[] caminhos)
    {
        foreach (string c in caminhos)
        {
            string p = Path.Combine(casa.Dir, c);
            if (!File.Exists(p) && !Directory.Exists(p)) continue;
            string t = nome + " (" + casa.Origem + ")";
            if (!r.Outras.Contains(t)) r.Outras.Add(t);
            return;
        }
    }

    // O limite e da assinatura, nao do computador: Windows e WSL viram uma linha so.
    // Nada e somado, porque cada lado ja informa o total da conta; vale a melhor leitura.
    // So ficam separados logins que comprovadamente sao de contas diferentes.
    static List<Fonte> Juntar(List<Fonte> todas)
    {
        var saida = new List<Fonte>();
        foreach (var f in todas.OrderBy(x => x.Erro != null).ThenBy(x => x.Janelas.Count == 0)
            .ThenByDescending(x => x.LidoEm ?? DateTime.MinValue))
        {
            var igual = saida.FirstOrDefault(o => o.Provedor == f.Provedor && (o.Conta == null || f.Conta == null || o.Conta == f.Conta));
            if (igual == null) { saida.Add(f); continue; }
            if (igual.Conta == null) igual.Conta = f.Conta;
            if (!igual.Origem.Split(new[] { " + " }, StringSplitOptions.None).Contains(f.Origem)) igual.Origem += " + " + f.Origem;
        }
        return saida.OrderBy(f => f.Provedor).ToList();
    }

    // ---------- consultas ----------

    void Atualizar(Fonte f)
    {
        if (DateTime.UtcNow < f.NaoAntesDe) return;
        string token = null;
        try
        {
            var cred = Ler(textos[f.Arquivo]);
            if (f.Provedor == "Claude")
            {
                var o = Sub(cred, "claudeAiOauth");
                token = Txt(o, "accessToken");
                if (token == null) { f.Erro = "sem login de assinatura"; return; }
                f.Plano = Txt(o, "subscriptionType");
                f.Conta = Txt(o, "organizationUuid") ?? Txt(cred, "organizationUuid");
                double? exp = Num(o, "expiresAt");
                if (token == f.TokenRecusado || (exp.HasValue && Unix(exp.Value / 1000) <= DateTime.UtcNow)) throw new LoginVencido();
                var h = new Dictionary<string, string> { { "anthropic-beta", "oauth-2025-04-20" } };
                Guardar(f, JanelasClaude(Ler(Get("https://api.anthropic.com/api/oauth/usage", token, h))));
            }
            else
            {
                var o = Sub(cred, "tokens");
                token = Txt(o, "access_token");
                if (token == null) { f.Erro = "usa chave de API, sem limite de assinatura"; return; }
                f.Conta = Txt(o, "account_id");
                if (token == f.TokenRecusado) throw new LoginVencido();
                var h = new Dictionary<string, string>();
                if (Txt(o, "account_id") != null) h["ChatGPT-Account-Id"] = Txt(o, "account_id");
                var j = Ler(Get("https://chatgpt.com/backend-api/wham/usage", token, h));
                f.Plano = Txt(j, "plan_type");
                Guardar(f, JanelasCodex(Sub(j, "rate_limit"), "primary_window", "secondary_window"));
            }
        }
        catch (LoginVencido)
        {
            f.TokenRecusado = token;
            f.Erro = "login vencido: abra o " + (f.Provedor == "Claude" ? "claude" : "codex") + " no " + f.Origem;
            if (f.Provedor != "Claude") UsarRegistroLocal(f);
        }
        catch (WebException e)
        {
            var resp = e.Response as HttpWebResponse;
            int codigo = resp == null ? 0 : (int)resp.StatusCode;
            if (codigo == 429)
            {
                int s; if (!int.TryParse(resp.Headers["Retry-After"], out s)) s = 900;
                f.NaoAntesDe = DateTime.UtcNow.AddSeconds(Math.Max(60, Math.Min(s, 3600)));
                f.Erro = "muitas consultas, aguardando";
            }
            else f.Erro = codigo == 0 ? "sem conexão" : "o servidor respondeu " + codigo;
            if (resp != null) resp.Close();
        }
        catch (Exception) { f.Erro = "resposta em formato desconhecido"; }
    }

    static void Guardar(Fonte f, List<Janela> js)
    {
        f.Janelas = js; f.LidoEm = DateTime.UtcNow; f.TokenRecusado = null;
        f.Erro = js.Count == 0 ? "nenhum limite informado" : null;
    }

    static string Get(string url, string token, Dictionary<string, string> cab)
    {
        var q = (HttpWebRequest)WebRequest.Create(url);
        q.Timeout = q.ReadWriteTimeout = 20000;
        q.AllowAutoRedirect = false; // o token nunca segue para outro endereco
        q.UserAgent = "aibar/1.0"; q.Accept = "application/json";
        q.Headers["Authorization"] = "Bearer " + token;
        foreach (var c in cab) q.Headers[c.Key] = c.Value;
        try
        {
            using (var r = (HttpWebResponse)q.GetResponse())
            using (var s = new StreamReader(r.GetResponseStream(), Encoding.UTF8)) return s.ReadToEnd();
        }
        catch (WebException e)
        {
            var r = e.Response as HttpWebResponse;
            if (r != null && r.StatusCode == HttpStatusCode.Unauthorized) { r.Close(); throw new LoginVencido(); }
            throw;
        }
    }

    static List<Janela> JanelasClaude(Obj j)
    {
        var l = new List<Janela>();
        object lim;
        if (j.TryGetValue("limits", out lim) && lim is IEnumerable)
            foreach (object i in (IEnumerable)lim)
            {
                var o = i as Obj;
                double? p = Num(o, "percent");
                if (!p.HasValue) continue;
                string nome = Txt(o, "group") == "session" ? "Sessão (5 h)" : "Semana";
                string modelo = Txt(Sub(Sub(o, "scope"), "model"), "display_name");
                if (modelo != null) nome += " " + modelo;
                l.Add(new Janela { Nome = nome, Pct = p.Value, Reinicia = Data(Txt(o, "resets_at")) });
            }
        if (l.Count > 0) return l;

        string[,] campos = { { "five_hour", "Sessão (5 h)" }, { "seven_day", "Semana" }, { "seven_day_opus", "Semana Opus" }, { "seven_day_sonnet", "Semana Sonnet" } };
        for (int i = 0; i < campos.GetLength(0); i++)
        {
            var o = Sub(j, campos[i, 0]);
            double? p = Num(o, "utilization");
            if (p.HasValue) l.Add(new Janela { Nome = campos[i, 1], Pct = p.Value, Reinicia = Data(Txt(o, "resets_at")) });
        }
        return l;
    }

    // A duracao identifica a janela: a posicao (primaria/secundaria) muda conforme o plano.
    static List<Janela> JanelasCodex(Obj limites, string a, string b)
    {
        var l = new List<Janela>();
        foreach (string nome in new[] { a, b })
        {
            var o = Sub(limites, nome);
            double? p = Num(o, "used_percent");
            if (!p.HasValue) continue;
            double min = Num(o, "window_minutes") ?? (Num(o, "limit_window_seconds") ?? 0) / 60;
            double? r = Num(o, "reset_at") ?? Num(o, "resets_at");
            string rotulo = min == 10080 ? "Semana" : min == 300 ? "Sessão (5 h)" : min == 1440 ? "Dia"
                : min == 0 ? "Limite" : min < 1440 ? "Sessão (" + Math.Round(min / 60) + " h)" : Math.Round(min / 1440) + " dias";
            l.Add(new Janela { Nome = rotulo, Pct = p.Value, Reinicia = r.HasValue ? Unix(r.Value) : (DateTime?)null });
        }
        return l;
    }

    // Com o login vencido, aproveita o ultimo limite que o Codex anotou na conversa mais recente.
    static void UsarRegistroLocal(Fonte f)
    {
        if (f.LidoEm.HasValue) return;
        try
        {
            string dir = Path.Combine(Path.GetDirectoryName(f.Arquivo), "sessions");
            for (int i = 0; i < 3; i++) dir = Directory.GetDirectories(dir).OrderBy(d => d, StringComparer.Ordinal).Last();
            string arq = Directory.GetFiles(dir, "*.jsonl").OrderBy(d => d, StringComparer.Ordinal).Last();
            string linha = null;
            using (var fs = new FileStream(arq, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var s = new StreamReader(fs, Encoding.UTF8))
            {
                string x;
                while ((x = s.ReadLine()) != null) if (x.Contains("\"rate_limits\":{")) linha = x;
            }
            if (linha == null) return;
            var ev = Ler(linha);
            var lim = Sub(Sub(ev, "payload"), "rate_limits");
            var js = JanelasCodex(lim, "primary", "secondary");
            if (!js.Any(j => !j.JaReiniciou)) return; // antigo demais para dizer algo
            f.Janelas = js; f.Plano = Txt(lim, "plan_type"); f.LidoEm = Data(Txt(ev, "timestamp"));
        }
        catch { }
    }

    // ---------- JSON ----------

    static Obj Ler(string s)
    {
        var o = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.DeserializeObject(s) as Obj;
        if (o == null) throw new FormatException();
        return o;
    }
    static object Val(Obj o, string k) { object v; return o != null && o.TryGetValue(k, out v) ? v : null; }
    static Obj Sub(Obj o, string k) { return Val(o, k) as Obj; }
    static string Txt(Obj o, string k) { var s = Val(o, k) as string; return string.IsNullOrEmpty(s) ? null : s; }
    static double? Num(Obj o, string k)
    {
        object v = Val(o, k);
        return v is int || v is long || v is decimal || v is double ? Convert.ToDouble(v) : (double?)null;
    }
    static DateTime Unix(double s) { return new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(s); }
    static DateTime? Data(string s)
    {
        DateTimeOffset d;
        return s != null && DateTimeOffset.TryParse(s, System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.None, out d) ? d.UtcDateTime : (DateTime?)null;
    }
}
