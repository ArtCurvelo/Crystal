using System;
using System.Collections.Generic;
using System.Linq;
using CrystalExcavator.Core;
using Godot;

namespace CrystalExcavator.UI;

/// <summary>
/// Placar do dia do multijogador (sem disputa: quem se destacou em cada coisa ganha uma estrela, e o total é do grupo).
/// Aparece segurando TAB e sozinho por alguns segundos quando o dia acaba.
/// </summary>
public partial class ScoreboardOverlay : CanvasLayer
{
    public Func<List<NetManager.ScoreLine>> Rows;
    /// <summary>Código da sala (só para quem criou): aparece em cima do placar.</summary>
    public Func<string> Code;
    Label _code;
    public bool Held;
    float _showFor;
    PanelContainer _panel;
    Label _title;
    GridContainer _grid;
    string _last = "";

    public bool Showing => _panel != null && _panel.Visible;

    public override void _Ready()
    {
        Layer = 20;
        ProcessMode = ProcessModeEnum.Always;
        _panel = new PanelContainer { Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore };
        _panel.AddThemeStyleboxOverride("panel", UiTheme.Chamfer(UiTheme.BgSoft, UiTheme.Gold, 12, 2, 22, 14));
        _panel.SetAnchorsPreset(Control.LayoutPreset.CenterTop);
        _panel.GrowHorizontal = Control.GrowDirection.Both;
        _panel.Position = new Vector2(0, 110);
        AddChild(_panel);
        var v = new VBoxContainer();
        v.AddThemeConstantOverride("separation", 8);
        _panel.AddChild(v);
        _title = UiTheme.Label("", 22, UiTheme.Gold, true, HorizontalAlignment.Center);
        v.AddChild(_title);
        _code = UiTheme.Label("", 26, UiTheme.Cyan, true, HorizontalAlignment.Center);
        v.AddChild(_code);
        _grid = new GridContainer { Columns = 5 };
        _grid.AddThemeConstantOverride("h_separation", 26);
        _grid.AddThemeConstantOverride("v_separation", 6);
        v.AddChild(_grid);
        var hint = UiTheme.Label("Sem disputa: ★ marca quem mais fez cada coisa hoje. Segure TAB para ver.", 14, UiTheme.Muted, false, HorizontalAlignment.Center);
        v.AddChild(hint);
    }

    /// <summary>Fim do dia: mostra o placar por alguns segundos.</summary>
    public void ShowDayEnd(float seconds = 10f) => _showFor = seconds;

    public override void _Process(double delta)
    {
        if (_showFor > 0) _showFor -= (float)delta;
        bool show = (Held || _showFor > 0) && Rows != null;
        var rows = show ? Rows() : null;
        string code = show ? Code?.Invoke() ?? "" : "";
        // sozinho só aparece para quem criou a sala (para ver o código); placar mesmo, só com amigos
        if (rows == null || (rows.Count < 2 && string.IsNullOrEmpty(code))) show = false;
        if (_panel.Visible != show) _panel.Visible = show;
        if (!show) return;
        string key = code + "#" + string.Join(";", rows.Select(r => $"{r.Name}|{r.Day}|{r.Earned}|{r.Crystals}|{r.Fragments}|{r.Kills}"));
        if (key == _last) return;
        _last = key;
        _code.Visible = !string.IsNullOrEmpty(code);
        _code.Text = Loc.F("CÓDIGO DA SALA: {0}", code) + (rows.Count < 2 ? "\n" + Loc.T("Esperando amigos… eles acham a sala na lista ou digitam o código.") : "");
        Fill(rows);
        _panel.ResetSize();
        _panel.Position = new Vector2((GetViewport().GetVisibleRect().Size.X - _panel.Size.X) / 2, 110);
    }

    void Fill(List<NetManager.ScoreLine> rows)
    {
        foreach (var c in _grid.GetChildren()) c.QueueFree();
        _title.Text = Loc.F("PLACAR DO DIA {0}", rows[0].Day);
        void Cell(string text, Color color, HorizontalAlignment align = HorizontalAlignment.Right, bool bold = false)
        {
            var l = UiTheme.Label(text, 17, color, bold, align);
            l.CustomMinimumSize = new Vector2(align == HorizontalAlignment.Left ? 190 : 120, 0);
            _grid.AddChild(l);
        }
        Cell(Loc.T("Jogador"), UiTheme.Muted, HorizontalAlignment.Left);
        Cell(Loc.T("Lúmens"), UiTheme.Muted);
        Cell(Loc.T("Depósitos"), UiTheme.Muted);
        Cell(Loc.T("Fragmentos"), UiTheme.Muted);
        Cell(Loc.T("Criaturas"), UiTheme.Muted);
        long bestE = rows.Max(r => r.Earned), bestC = rows.Max(r => r.Crystals), bestF = rows.Max(r => r.Fragments), bestK = rows.Max(r => r.Kills);
        string Num(long v, long best, string text) => v > 0 && v == best ? "★ " + text : text;
        Color Col(long v, long best, bool me) => v > 0 && v == best ? UiTheme.Gold : me ? UiTheme.Cyan : UiTheme.Text;
        foreach (var r in rows)
        {
            Cell(r.Me ? Loc.F("{0} (você)", r.Name) : r.Name, r.Me ? UiTheme.Cyan : UiTheme.Text, HorizontalAlignment.Left, r.Me);
            Cell(Num(r.Earned, bestE, GameState.FormatMoney(r.Earned)), Col(r.Earned, bestE, r.Me));
            Cell(Num(r.Crystals, bestC, r.Crystals.ToString()), Col(r.Crystals, bestC, r.Me));
            Cell(Num(r.Fragments, bestF, r.Fragments.ToString()), Col(r.Fragments, bestF, r.Me));
            Cell(Num(r.Kills, bestK, r.Kills.ToString()), Col(r.Kills, bestK, r.Me));
        }
        Cell(Loc.T("Total do grupo"), UiTheme.Success, HorizontalAlignment.Left, true);
        Cell(GameState.FormatMoney(rows.Sum(r => r.Earned)), UiTheme.Success);
        Cell(rows.Sum(r => r.Crystals).ToString(), UiTheme.Success);
        Cell(rows.Sum(r => r.Fragments).ToString(), UiTheme.Success);
        Cell(rows.Sum(r => r.Kills).ToString(), UiTheme.Success);
    }
}
