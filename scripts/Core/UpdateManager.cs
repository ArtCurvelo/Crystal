using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.Tasks;
using Godot;

namespace CrystalExcavator.Core;

/// <summary>Manifesto publicado no ramo "updates" do repositório.</summary>
public sealed class UpdateManifest
{
    public string Version { get; set; } = "0.0.0";
    public string Engine { get; set; } = "";
    public string Notes { get; set; } = "";
    public string SetupUrl { get; set; } = "";
    public List<UpdateFile> Files { get; set; } = new();
}

public sealed class UpdateFile
{
    /// <summary>Caminho relativo à pasta do executável (ex.: "CrystalExcavator.pck").</summary>
    public string Path { get; set; } = "";
    public string Url { get; set; } = "";
    public string Sha256 { get; set; } = "";
    public long Size { get; set; }
}

/// <summary>
/// Atualização automática: ao iniciar, consulta o manifesto publicado; se houver versão nova,
/// baixa só os arquivos do jogo (.pck + código C#), confere SHA-256, fecha o jogo e um script
/// aplica os arquivos e reabre o jogo. Só atua no jogo exportado para Windows.
/// </summary>
public partial class UpdateManager : Node
{
    public const string ManifestUrl = "https://raw.githubusercontent.com/ArtCurvelo/Crystal/updates/update.json";

    public static string CurrentVersion => (string)ProjectSettings.GetSetting("application/config/version", "0.0.0");
    /// <summary>A .dll é de outra versão que o .pck: a última atualização não trocou o código do jogo.</summary>
    public static bool CodeStale => BuildInfo.CodeVersion != CurrentVersion;
    /// <summary>Registro do script que aplica a atualização (erros de cópia aparecem aqui).</summary>
    public const string LogPath = "user://atualizacao_log.txt";
    /// <summary>Está consertando uma atualização que ficou pela metade (mesma versão, código antigo).</summary>
    public bool Repairing { get; private set; }

    public static string EngineVersion => $"{Engine.GetVersionInfo()["major"]}.{Engine.GetVersionInfo()["minor"]}.{Engine.GetVersionInfo()["patch"]}";

    /// <summary>Atualização automática só faz sentido no executável exportado para Windows.</summary>
    public static bool Supported => OS.HasFeature("windows") && OS.HasFeature("template") && !OS.HasFeature("editor") && !BuildFlavor.IsSteam; // na Steam quem atualiza é a Steam

    public UpdateManifest Available { get; private set; }
    public bool NeedsFullInstaller { get; private set; }
    public event Action<UpdateManifest> UpdateFound;
    public event Action<float, string> Progress;   // (0..1, texto)
    public event Action<string> Failed;
    public event Action<string> Status;   // mensagens curtas para o menu

    HttpRequest _http;

    public override void _Ready()
    {
        _http = new HttpRequest { Timeout = 20, UseThreads = true };
        AddChild(_http);
    }

    // ------------------------------------------------------------ verificação
    bool _busy;
    /// <summary>Ao reabrir depois da atualização, volta direto para a partida salva.</summary>
    public bool ResumeAfterUpdate;

    public async void CheckForUpdates()
    {
        if (!Supported || !Settings.Data.CheckUpdates || _busy) return;
        // já achou uma versão nova: só mostra de novo (sem baixar o manifesto outra vez)
        if (Available != null) { UpdateFound?.Invoke(Available); return; }
        _busy = true;
        try { await Check(); } finally { _busy = false; }
    }

    async Task Check()
    {
        Status?.Invoke(Loc.T("Procurando atualizações…"));
        var bytes = await Fetch(ManifestUrl + "?t=" + Time.GetUnixTimeFromSystem());
        if (bytes == null) { Status?.Invoke(Loc.T("Sem conexão para verificar atualizações")); return; }
        var m = ParseManifest(System.Text.Encoding.UTF8.GetString(bytes));
        // código antigo com dados novos: baixa a mesma versão de novo para trocar a .dll que ficou para trás
        Repairing = m != null && !IsNewer(m.Version, CurrentVersion) && CodeStale && m.Version == CurrentVersion;
        if (m == null || (!IsNewer(m.Version, CurrentVersion) && !Repairing)) { Status?.Invoke(Loc.T("✓ Jogo atualizado")); return; }
        Status?.Invoke(Repairing ? Loc.T("A última atualização ficou incompleta: consertando…") : Loc.F("Nova versão v{0} disponível", m.Version));
        Available = m;
        NeedsFullInstaller = !string.IsNullOrEmpty(m.Engine) && m.Engine != EngineVersion;
        // já tentou consertar e a cópia falhou de novo: o instalador completo resolve
        if (Repairing && Godot.FileAccess.FileExists(LogPath) && Godot.FileAccess.GetFileAsString(LogPath).Contains("FALHOU")) NeedsFullInstaller = true;
        UpdateFound?.Invoke(m);
    }

    public static UpdateManifest ParseManifest(string json)
    {
        try
        {
            var m = JsonSerializer.Deserialize<UpdateManifest>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            if (m == null || string.IsNullOrWhiteSpace(m.Version) || m.Files == null || m.Files.Count == 0) return null;
            foreach (var f in m.Files)
            {
                // segurança: apenas os arquivos do jogo conhecidos (lista fechada), em qualquer sistema
                if (!AllowedPath(f.Path)) return null;
                if (string.IsNullOrWhiteSpace(f.Url) || !f.Url.StartsWith("https://")) return null;
                if (f.Sha256 == null || f.Sha256.Length != 64) return null;
            }
            return m;
        }
        catch { return null; }
    }

    static readonly System.Text.RegularExpressions.Regex Allowed = new(
        @"^(CrystalExcavator\.pck|data_CrystalExcavator_windows_x86_64/CrystalExcavator\.(dll|deps\.json|runtimeconfig\.json))$");

    public static bool AllowedPath(string p) => !string.IsNullOrEmpty(p) && Allowed.IsMatch(p);

    /// <summary>Compara versões "a.b.c" numericamente.</summary>
    public static bool IsNewer(string candidate, string current)
    {
        int[] P(string v)
        {
            var parts = (v ?? "0").Split('.');
            var r = new int[3];
            for (int i = 0; i < 3 && i < parts.Length; i++) int.TryParse(parts[i], out r[i]);
            return r;
        }
        var a = P(candidate); var b = P(current);
        for (int i = 0; i < 3; i++) if (a[i] != b[i]) return a[i] > b[i];
        return false;
    }

    public static string Sha256Of(string path)
    {
        using var s = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(s)).ToLowerInvariant();
    }

    // ------------------------------------------------------------ download + aplicação
    public async void DownloadAndApply()
    {
        var m = Available;
        if (m == null || _busy) return;
        _busy = true;
        string staging = ProjectSettings.GlobalizePath("user://update_staging");
        try
        {
            if (Directory.Exists(staging)) Directory.Delete(staging, true);
            Directory.CreateDirectory(staging);
            for (int i = 0; i < m.Files.Count; i++)
            {
                var f = m.Files[i];
                Progress?.Invoke((float)i / m.Files.Count, Loc.F("Baixando {0}…", System.IO.Path.GetFileName(f.Path)));
                var data = await Fetch(f.Url);
                if (data == null) { Failed?.Invoke(Loc.T("Falha no download. Verifique a conexão e tente de novo.")); return; }
                string dst = System.IO.Path.Combine(staging, f.Path.Replace('/', System.IO.Path.DirectorySeparatorChar));
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(dst));
                File.WriteAllBytes(dst, data);
                if (!string.Equals(Sha256Of(dst), f.Sha256, StringComparison.OrdinalIgnoreCase))
                {
                    Failed?.Invoke(Loc.F("Arquivo corrompido no download ({0}). Tente de novo.", f.Path));
                    return;
                }
            }
            Progress?.Invoke(1f, Loc.T("Aplicando atualização…"));
            string gameDir = System.IO.Path.GetDirectoryName(OS.GetExecutablePath());
            string script = WriteApplyScript(staging, gameDir, OS.GetExecutablePath(), m.Files, OS.GetProcessId(), ResumeAfterUpdate && SaveSystem.HasSave(), ProjectSettings.GlobalizePath(LogPath));
            // só salva se houver partida em andamento; e guarda um backup antes de atualizar
            if (GameState.Instance != null && GameState.Instance.IsPlaying) GameState.Instance.SaveGame(true);
            SaveSystem.Snapshot("antes-da-v" + m.Version);
            OS.CreateProcess("cmd.exe", new[] { "/c", script });
            GameState.Instance?.QuitClean();
        }
        catch (Exception e)
        {
            Failed?.Invoke(Loc.T("Erro ao atualizar: ") + e.Message);
        }
        finally { _busy = false; }
    }

    /// <summary>
    /// Script .bat: espera o jogo fechar e troca os arquivos. Cada arquivo antigo é renomeado antes (o Windows deixa
    /// renomear mesmo um arquivo ainda preso, como a .dll recém-fechada), e a cópia é tentada várias vezes.
    /// O resultado vai para o registro (log); se algo falhar, o antigo é devolvido e o jogo avisa ao abrir.
    /// </summary>
    public static string WriteApplyScript(string staging, string gameDir, string exePath, List<UpdateFile> files, int pid, bool resume = false, string log = null)
    {
        log ??= System.IO.Path.Combine(staging, "atualizacao_log.txt");
        var sb = new System.Text.StringBuilder();
        sb.AppendLine("@echo off");
        sb.AppendLine("setlocal EnableDelayedExpansion");
        sb.AppendLine("chcp 65001 >nul");
        sb.AppendLine("title Atualizando Crystal Excavator");
        sb.AppendLine(string.Format("echo Atualizacao %date% %time% > \"{0}\"", log));
        sb.AppendLine(":wait");
        sb.AppendLine(string.Format("tasklist /FI \"PID eq {0}\" 2>nul | find \"{1}\" >nul && (timeout /t 1 /nobreak >nul & goto wait)", pid, pid));
        // o Windows pode segurar a .dll por alguns instantes depois do jogo fechar
        sb.AppendLine("timeout /t 2 /nobreak >nul");
        int k = 0;
        foreach (var f in files)
        {
            string rel = f.Path.Replace('/', '\\');
            string src = $"{staging}\\{rel}", dst = $"{gameDir}\\{rel}";
            k++;
            sb.AppendLine($"set n=0");
            sb.AppendLine($":try{k}");
            sb.AppendLine($"if exist \"{dst}.antigo\" del /F /Q \"{dst}.antigo\" >nul 2>&1");
            sb.AppendLine($"if exist \"{dst}\" move /Y \"{dst}\" \"{dst}.antigo\" >nul 2>&1");
            sb.AppendLine($"copy /Y \"{src}\" \"{dst}\" >nul 2>&1");
            sb.AppendLine($"fc /B \"{src}\" \"{dst}\" >nul 2>&1");
            sb.AppendLine($"if errorlevel 1 (");
            sb.AppendLine($"  set /a n+=1");
            sb.AppendLine($"  if exist \"{dst}.antigo\" if not exist \"{dst}\" move /Y \"{dst}.antigo\" \"{dst}\" >nul 2>&1");
            sb.AppendLine($"  if !n! lss 15 (timeout /t 1 /nobreak >nul & goto try{k})");
            sb.AppendLine($"  echo FALHOU {rel} >> \"{log}\"");
            sb.AppendLine($") else (");
            sb.AppendLine($"  echo OK {rel} >> \"{log}\"");
            sb.AppendLine($")");
        }
        sb.AppendLine(string.Format("start \"\" \"{0}\"", exePath) + (resume ? " -- --continue" : ""));
        string path = System.IO.Path.Combine(staging, "aplicar_atualizacao.bat");
        File.WriteAllText(path, sb.ToString().Replace("\n", "\r\n").Replace("\r\r\n", "\r\n"));
        return path;
    }

    async Task<byte[]> Fetch(string url)
    {
        if (_http.GetHttpClientStatus() != HttpClient.Status.Disconnected) _http.CancelRequest();
        if (_http.Request(url) != Error.Ok) return null;
        var r = await ToSignal(_http, HttpRequest.SignalName.RequestCompleted);
        long result = (long)r[0];
        long code = (long)r[1];
        if (result != (long)HttpRequest.Result.Success || code != 200) return null;
        return r[3].AsByteArray();
    }
}
