using AfmHsa.Data;
using Microsoft.AspNetCore.Builder;

namespace AfmHsa.Desktop;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        // Ambiente "Desktop": o servidor lê o appsettings.json principal (pasta
        // de dados, login) + o appsettings.Desktop.json (sem abrir navegador).
        Environment.SetEnvironmentVariable("ASPNETCORE_ENVIRONMENT", "Desktop");
        // a pasta do programa é a do .exe (wwwroot e appsettings ficam ao lado)
        Directory.SetCurrentDirectory(AppContext.BaseDirectory);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        // o padrão é abrir no navegador; "Abrir": "janela" no appsettings.Desktop.json (ou --janela) volta à janela própria
        if (ModoNavegador.Escolhido(args)) Application.Run(new ModoNavegador(args));
        else Application.Run(new AppContexto(args));
    }
}

/// <summary>
/// A abertura: tela com a % → servidor (Kestrel) no próprio processo → janela
/// com o WebView2 → a tela de abertura some quando o sistema carrega.
/// Fechar a janela para o servidor e encerra o processo inteiro.
/// </summary>
internal sealed class AppContexto : ApplicationContext
{
    private readonly SplashForm _splash = new();
    private WebApplication? _backend;
    private MainForm? _janela;
    private bool _encerrando;

    public AppContexto(string[] args)
    {
        MainForm = _splash;
        _splash.Shown += async (_, _) => await IniciarAsync(args);
    }

    private async Task IniciarAsync(string[] args)
    {
        try
        {
            _splash.Reportar(5, "Iniciando…");
            _splash.Reportar(15, "Subindo o servidor interno…");
            _backend = await Task.Run(() => SubirBackendAsync(args));
            var url = (_backend.Urls.FirstOrDefault() ?? $"http://127.0.0.1:{BackendHost.PortaPadrao}")
                .Replace("localhost", "127.0.0.1");

            _splash.Reportar(55, "Servidor pronto — abrindo a janela…");
            _janela = new MainForm(url, _splash.Reportar, JanelaPronta);
            _janela.FormClosed += async (_, _) => await EncerrarAsync();
            _janela.Show();          // fica atrás da tela de abertura até o "pronto"
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                "Não foi possível iniciar o AFM HSA.\n\n" + ex.Message +
                "\n\nSe o problema for a pasta de dados na rede, confira o caminho em appsettings.json (Data:Folder).",
                "AFM HSA", MessageBoxButtons.OK, MessageBoxIcon.Error);
            await EncerrarAsync();
        }
    }

    /// <summary>
    /// Sobe o servidor em 127.0.0.1 na primeira porta livre a partir da 5090
    /// (a mesma porta mantém o login entre aberturas). Plano B com a porta 0
    /// (o Windows escolhe): alguém pode ter pegado a porta entre verificar e usar.
    /// </summary>
    private static async Task<WebApplication> SubirBackendAsync(string[] args)
    {
        var app = BackendHost.CreateApp(args, loopback: true);
        try
        {
            await app.StartAsync();
            return app;
        }
        catch (IOException)
        {
            await app.DisposeAsync();
            app = BackendHost.CreateApp(args, new[] { "http://127.0.0.1:0" });
            await app.StartAsync();
            return app;
        }
    }

    /// <summary>A primeira tela carregou: some a tela de abertura, aparece o sistema.</summary>
    private void JanelaPronta()
    {
        if (_splash.IsDisposed) return;
        _splash.BeginInvoke(() =>
        {
            MainForm = null;      // fechar a tela de abertura não pode encerrar o app
            _splash.Close();
            _janela?.Activate();
        });
    }

    private async Task EncerrarAsync()
    {
        if (_encerrando) return;
        _encerrando = true;
        try
        {
            if (_backend is not null)
            {
                await _backend.StopAsync(TimeSpan.FromSeconds(3));
                await _backend.DisposeAsync();
            }
        }
        catch { /* encerrando de qualquer forma */ }
        ExitThread();
    }
}

/// <summary>
/// O modo navegador (o padrão): o servidor sobe neste computador como antes, o
/// sistema abre no navegador padrão (Edge, Chrome…) e o programa fica só como
/// um ícone perto do relógio ("Abrir no navegador" / "Sair"). Abrir o atalho
/// de novo só abre outra aba. Sem nenhuma aba aberta por um tempo, ele se
/// encerra sozinho. Uma versão nova pede à antiga para sair e assume.
/// </summary>
internal sealed class ModoNavegador : ApplicationContext
{
    /// <summary>Sem nenhuma aba do sistema aberta por este tempo, o programa se encerra.</summary>
    private static readonly TimeSpan OciosoParaEncerrar = TimeSpan.FromMinutes(20);

    private const string NomeDaTrava = "Local\\AfmHsa-Servidor";
    private const string NomeDoPedidoDeSaida = "Local\\AfmHsa-Sair";

    private static string PastaLocal => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HowdenAFM");
    private static string ArquivoDoServidor => Path.Combine(PastaLocal, "servidor.txt");

    private readonly SplashForm _splash = new();
    private Mutex? _trava;
    private EventWaitHandle? _pedidoDeSaida;
    private WebApplication? _backend;
    private NotifyIcon? _icone;
    private System.Windows.Forms.Timer? _relogio;
    private string _url = "";
    private bool _encerrando;

    /// <summary>Abre no navegador, a não ser que o appsettings.Desktop.json diga "Abrir": "janela" ou venha --janela.</summary>
    public static bool Escolhido(string[] args)
    {
        if (args.Any(a => a.Equals("--janela", StringComparison.OrdinalIgnoreCase))) return false;
        if (args.Any(a => a.Equals("--navegador", StringComparison.OrdinalIgnoreCase))) return true;
        try
        {
            var cfg = Path.Combine(AppContext.BaseDirectory, "appsettings.Desktop.json");
            if (File.Exists(cfg))
            {
                using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(cfg),
                    new System.Text.Json.JsonDocumentOptions { CommentHandling = System.Text.Json.JsonCommentHandling.Skip, AllowTrailingCommas = true });
                if (doc.RootElement.TryGetProperty("Abrir", out var abrir) && abrir.GetString() is { } v)
                    return !v.Equals("janela", StringComparison.OrdinalIgnoreCase);
            }
        }
        catch { /* sem ajuste legível: navegador */ }
        return true;
    }

    public ModoNavegador(string[] args)
    {
        MainForm = _splash;
        _splash.Shown += async (_, _) => await IniciarAsync(args);
    }

    private async Task IniciarAsync(string[] args)
    {
        // a linha da tela (a do Application.Run): a trava é dela e o pedido de saída volta para ela.
        // A tela de abertura fecha logo depois de abrir o navegador — não serve para isso.
        var linhaDaTela = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
        try
        {
            _splash.Reportar(5, "Iniciando…");
            Directory.CreateDirectory(PastaLocal);
            _trava = new Mutex(false, NomeDaTrava);
            if (!PegarTrava(TimeSpan.Zero))
            {
                // já está aberto neste computador
                var (url, exe) = LerServidor();
                if (url is not null && string.Equals(exe, Environment.ProcessPath, StringComparison.OrdinalIgnoreCase))
                {
                    _splash.Reportar(90, "O AFM HSA já está aberto — abrindo outra aba…");
                    AbrirNoNavegador(url);
                    await Task.Delay(600);
                    Sair();
                    return;
                }
                // é outra versão: pede para ela sair e assume
                _splash.Reportar(10, "Fechando a versão anterior…");
                try { using var pedido = EventWaitHandle.OpenExisting(NomeDoPedidoDeSaida); pedido.Set(); } catch { /* ela não escuta: espera a trava */ }
                // espera na própria linha da tela (a trava é de quem a pega), sem travar a tela de abertura
                var pegou = false;
                for (var i = 0; i < 30 && !pegou; i++)
                {
                    pegou = PegarTrava(TimeSpan.Zero);
                    if (!pegou) await Task.Delay(500);
                }
                if (!pegou)
                {
                    // as versões até 10/12 não atendiam o pedido de saída: encerra o processo da
                    // anterior (o mesmo executável que ela gravou em servidor.txt) e assume
                    _splash.Reportar(15, "Encerrando a versão anterior…");
                    EncerrarProcesso(exe);
                    pegou = PegarTrava(TimeSpan.FromSeconds(5));
                }
                if (!pegou)
                {
                    if (url is not null) AbrirNoNavegador(url);
                    Sair();
                    return;
                }
            }

            _pedidoDeSaida = new EventWaitHandle(false, EventResetMode.AutoReset, NomeDoPedidoDeSaida);
            _ = Task.Run(() =>
            {
                try { _pedidoDeSaida.WaitOne(); } catch { return; }
                linhaDaTela.Post(async _ => await EncerrarAsync(), null);
            });

            _splash.Reportar(20, "Subindo o servidor interno…");
            _backend = await Task.Run(() => SubirBackendAsync(args));
            _url = (_backend.Urls.FirstOrDefault() ?? $"http://127.0.0.1:{BackendHost.PortaPadrao}").Replace("localhost", "127.0.0.1");
            try { File.WriteAllText(ArquivoDoServidor, _url + Environment.NewLine + Environment.ProcessPath); } catch { }

            _splash.Reportar(80, "Abrindo no navegador…");
            CriarIcone();
            AbrirNoNavegador(_url);
            _splash.Reportar(100, "Pronto!");
            await Task.Delay(1200);
            MainForm = null;
            _splash.Close();
            _icone!.ShowBalloonTip(5000, "AFM HSA aberto no navegador",
                "O programa fica aqui perto do relógio enquanto estiver em uso. Clique no ícone para abrir outra aba.", ToolTipIcon.Info);

            // ninguém usando por um tempo: encerra sozinho
            _relogio = new System.Windows.Forms.Timer { Interval = 60_000 };
            _relogio.Tick += async (_, _) =>
            {
                if (ConexoesDoNavegador.Abertas == 0 && DateTime.UtcNow - ConexoesDoNavegador.UltimaMudanca > OciosoParaEncerrar)
                    await EncerrarAsync();
            };
            _relogio.Start();
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                "Não foi possível iniciar o AFM HSA.\n\n" + ex.Message +
                "\n\nSe o problema for a pasta de dados na rede, confira o caminho em appsettings.json (Data:Folder).",
                "AFM HSA", MessageBoxButtons.OK, MessageBoxIcon.Error);
            await EncerrarAsync();
        }
    }

    /// <summary>Encerra o processo de outra versão do AFM HSA pelo caminho do executável dela.</summary>
    private static void EncerrarProcesso(string? exe)
    {
        if (string.IsNullOrWhiteSpace(exe) || string.Equals(exe, Environment.ProcessPath, StringComparison.OrdinalIgnoreCase)) return;
        try
        {
            foreach (var p in System.Diagnostics.Process.GetProcessesByName(Path.GetFileNameWithoutExtension(exe)))
            {
                try
                {
                    if (p.Id == Environment.ProcessId) continue;
                    if (!string.Equals(p.MainModule?.FileName, exe, StringComparison.OrdinalIgnoreCase)) continue;
                    p.Kill(entireProcessTree: true);
                    p.WaitForExit(5000);
                }
                catch { /* sem permissão ou já saiu */ }
                finally { p.Dispose(); }
            }
        }
        catch { }
    }

    private bool PegarTrava(TimeSpan espera)
    {
        try { return _trava!.WaitOne(espera); }
        catch (AbandonedMutexException) { return true; }   // a anterior caiu sem soltar: é nossa
    }

    private static (string? Url, string? Exe) LerServidor()
    {
        try
        {
            var linhas = File.ReadAllLines(ArquivoDoServidor);
            return (linhas.ElementAtOrDefault(0)?.Trim(), linhas.ElementAtOrDefault(1)?.Trim());
        }
        catch { return (null, null); }
    }

    private void CriarIcone()
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add("Abrir no navegador", null, (_, _) => AbrirNoNavegador(_url));
        menu.Items.Add("Arquivos baixados", null, (_, _) => AbrirDownloads());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Sair do AFM HSA", null, async (_, _) => await EncerrarAsync());
        _icone = new NotifyIcon
        {
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath) ?? SystemIcons.Application,
            Text = "AFM HSA · Aftermarket Intelligence",
            ContextMenuStrip = menu,
            Visible = true,
        };
        _icone.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) AbrirNoNavegador(_url); };
    }

    private static void AbrirNoNavegador(string url)
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true }); }
        catch (Exception ex)
        {
            MessageBox.Show("Não consegui abrir o navegador. Abra este endereço no Edge ou no Chrome:\n\n" + url + "\n\n" + ex.Message,
                "AFM HSA", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private static void AbrirDownloads()
    {
        try
        {
            var pasta = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(pasta) { UseShellExecute = true });
        }
        catch { }
    }

    /// <summary>A mesma porta de sempre (5090…): o login fica guardado no navegador entre as aberturas.</summary>
    private static async Task<WebApplication> SubirBackendAsync(string[] args)
    {
        var app = BackendHost.CreateApp(args, loopback: true);
        try
        {
            await app.StartAsync();
            return app;
        }
        catch (IOException)
        {
            await app.DisposeAsync();
            app = BackendHost.CreateApp(args, new[] { "http://127.0.0.1:0" });
            await app.StartAsync();
            return app;
        }
    }

    private void Sair()
    {
        MainForm = null;
        if (!_splash.IsDisposed) _splash.Close();
        ExitThread();
    }

    private async Task EncerrarAsync()
    {
        if (_encerrando) return;
        _encerrando = true;
        _relogio?.Stop();
        if (_icone is not null) { _icone.Visible = false; _icone.Dispose(); }
        try
        {
            if (_backend is not null)
            {
                await _backend.StopAsync(TimeSpan.FromSeconds(3));
                await _backend.DisposeAsync();
            }
        }
        catch { /* encerrando de qualquer forma */ }
        try { if (LerServidor().Exe == Environment.ProcessPath) File.Delete(ArquivoDoServidor); } catch { }
        try { _trava?.ReleaseMutex(); } catch { }
        Sair();
    }
}
