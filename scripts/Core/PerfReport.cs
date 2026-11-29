using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Godot;

namespace CrystalExcavator.Core;

/// <summary>
/// Relatório de desempenho gravado sozinho durante a partida (user://relatorio_desempenho.txt, no Windows em
/// %APPDATA%\CrystalExcavator\). Junta, por lugar (região, vila, casa): FPS médio, 1% piores quadros e quanto o
/// processador e a placa de vídeo levam por quadro — o jogador só manda o arquivo, sem precisar tirar prints.
/// </summary>
public partial class PerfReport : Node
{
    public const string FilePath = "user://relatorio_desempenho.txt";
    public Func<string> Place;
    public Func<bool> Active;
    public static ulong BootMs, WorldMs;

    sealed class Stats
    {
        public int Frames;
        public double FrameMs, ScriptMs, RenderCpuMs, GpuMs;
        public readonly List<float> Samples = new();
    }

    readonly Dictionary<string, Stats> _stats = new();
    double _writeT = 30;
    bool _measuring;

    /// <summary>Roda antes de todos os scripts do quadro e marca a hora (o relatório roda por último).</summary>
    sealed partial class FrameStart : Node
    {
        public static ulong At;
        public override void _Process(double delta) => At = Time.GetTicksUsec();
    }

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        ProcessPriority = int.MaxValue;
        GetTree().Root.CallDeferred(Node.MethodName.AddChild, new FrameStart { ProcessMode = ProcessModeEnum.Always, ProcessPriority = int.MinValue });
    }

    public override void _Process(double delta)
    {
        if (Active == null || !Active() || GetTree().Paused)
        {
            if (_measuring) { RenderingServer.ViewportSetMeasureRenderTime(GetViewport().GetViewportRid(), false); _measuring = false; }
            return;
        }
        var rid = GetViewport().GetViewportRid();
        if (!_measuring) { RenderingServer.ViewportSetMeasureRenderTime(rid, true); _measuring = true; return; }
        string place = Place?.Invoke() ?? "?";
        if (!_stats.TryGetValue(place, out var s)) _stats[place] = s = new Stats();
        double ms = delta * 1000.0;
        s.Frames++;
        s.FrameMs += ms;
        if (FrameStart.At > 0) s.ScriptMs += (Time.GetTicksUsec() - FrameStart.At) / 1000.0;
        s.RenderCpuMs += RenderingServer.ViewportGetMeasuredRenderTimeCpu(rid) + RenderingServer.GetFrameSetupTimeCpu();
        s.GpuMs += RenderingServer.ViewportGetMeasuredRenderTimeGpu(rid);
        if (s.Samples.Count < 20000) s.Samples.Add((float)ms);
        _writeT -= delta;
        if (_writeT <= 0) { _writeT = 60; Write(); }
    }

    public override void _ExitTree() => Write();

    public string Build()
    {
        var sb = new StringBuilder();
        sb.AppendLine("Crystal Excavator — relatório de desempenho");
        sb.AppendLine($"versão {ProjectSettings.GetSetting("application/config/version")} · {Time.GetDatetimeStringFromSystem()}");
        string gpu = "";
        try { gpu = RenderingServer.GetVideoAdapterName() + " (" + RenderingServer.GetVideoAdapterVendor() + ", driver " + RenderingServer.GetVideoAdapterApiVersion() + ")"; } catch { }
        sb.AppendLine($"placa: {gpu}");
        sb.AppendLine($"processador: {OS.GetProcessorName()} ({OS.GetProcessorCount()} núcleos) · memória {OS.GetMemoryInfo()["physical"].AsInt64() / 1048576} MB");
        sb.AppendLine($"sistema: {OS.GetName()} {OS.GetVersion()}");
        var d = Settings.Data;
        sb.AppendLine($"renderizador {Rendering.RenderMethods.Current} · qualidade {Settings.Quality} · escala 3D {d.RenderScale:0.00} (dinâmica {(d.DynamicResolution ? "sim" : "não")}, agora {(IsInsideTree() ? GetViewport().Scaling3DScale : d.RenderScale):0.00}) · limite {d.MaxFps} FPS · VSync {(d.VSync ? "sim" : "não")} · janela {DisplayServer.WindowGetSize()}");
        sb.AppendLine($"abertura: mundo montado em {WorldMs} ms · menu pronto em {BootMs} ms");
        sb.AppendLine($"memória agora: {Performance.GetMonitor(Performance.Monitor.MemoryStatic) / 1048576:0} MB · vídeo {Performance.GetMonitor(Performance.Monitor.RenderVideoMemUsed) / 1048576:0} MB");
        sb.AppendLine();
        sb.AppendLine("lugar | segundos | FPS médio | 1% piores (FPS) | quadro ms | jogo (CPU) ms | preparar desenho (CPU) ms | placa de vídeo ms");
        foreach (var (place, s) in _stats.OrderByDescending(kv => kv.Value.Frames))
        {
            if (s.Frames < 30) continue;
            var sorted = s.Samples.OrderByDescending(x => x).ToList();
            int n = Math.Max(1, sorted.Count / 100);
            double worst = sorted.Take(n).Average();
            double avg = s.FrameMs / s.Frames;
            sb.AppendLine($"{place} | {s.FrameMs / 1000:0} | {1000 / avg:0.0} | {1000 / worst:0.0} | {avg:0.0} | {s.ScriptMs / s.Frames:0.0} | {s.RenderCpuMs / s.Frames:0.0} | {s.GpuMs / s.Frames:0.0}");
        }
        sb.AppendLine();
        sb.AppendLine("Placa de vídeo ms perto do quadro ms = a placa segura o jogo; preparar desenho alto = muitos objetos/chamadas de desenho; jogo alto = scripts e física.");
        return sb.ToString();
    }

    public void Write()
    {
        if (_stats.Count == 0) return;
        try
        {
            using var f = FileAccess.Open(FilePath, FileAccess.ModeFlags.Write);
            f?.StoreString(Build());
        }
        catch (Exception e) { GD.PushWarning("[Desempenho] não gravou o relatório: " + e.Message); }
    }
}
