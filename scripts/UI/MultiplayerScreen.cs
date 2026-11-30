using CrystalExcavator.Core;
using Godot;

namespace CrystalExcavator.UI;

/// <summary>Menu do multijogador: criar a partida (com o seu jogo salvo) ou entrar na de um amigo pelo IP.</summary>
public partial class MultiplayerScreen : ModalScreen
{
    public Main Main;
    LineEdit _ip, _hostPort, _joinPort;
    Label _status;
    Button _host, _join;

    public override void _Ready()
    {
        BuildFrame("MULTIJOGADOR", new Vector2(760, 0), UiTheme.Cyan);
        Layer = 30;
        var info = UiTheme.Label("Até 4 jogadores no mundo de quem cria a partida. Dinheiro, regiões e história são do grupo; mochila, melhorias e habilidades são de cada um. Pela internet: quem cria precisa abrir a porta no roteador ou vocês usam um programa de rede local (Radmin VPN, Hamachi).", 15, UiTheme.Muted);
        info.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        info.CustomMinimumSize = new Vector2(700, 0);
        Body.AddChild(info);

        Body.AddChild(UiTheme.Label("Criar partida", 22, UiTheme.Gold, true));
        var h = new HBoxContainer();
        h.AddThemeConstantOverride("separation", 10);
        Body.AddChild(h);
        h.AddChild(UiTheme.Label("Porta", 16, UiTheme.Text));
        _hostPort = new LineEdit { Text = NetManager.DefaultPort.ToString(), CustomMinimumSize = new Vector2(110, 0) };
        h.AddChild(_hostPort);
        _host = UiTheme.Button("Criar com o meu jogo salvo", HostGame, 340, 18);
        h.AddChild(_host);

        Body.AddChild(UiTheme.Label("Entrar na partida de um amigo", 22, UiTheme.Gold, true));
        var j = new HBoxContainer();
        j.AddThemeConstantOverride("separation", 10);
        Body.AddChild(j);
        j.AddChild(UiTheme.Label("IP", 16, UiTheme.Text));
        _ip = new LineEdit { PlaceholderText = "192.168.0.10", CustomMinimumSize = new Vector2(240, 0) };
        j.AddChild(_ip);
        j.AddChild(UiTheme.Label("Porta", 16, UiTheme.Text));
        _joinPort = new LineEdit { Text = NetManager.DefaultPort.ToString(), CustomMinimumSize = new Vector2(110, 0) };
        j.AddChild(_joinPort);
        _join = UiTheme.Button("Entrar", JoinGame, 160, 18);
        j.AddChild(_join);

        _status = UiTheme.Label("", 16, UiTheme.Text);
        _status.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _status.CustomMinimumSize = new Vector2(700, 0);
        Body.AddChild(_status);
        var foot = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.End };
        Body.AddChild(foot);
        foot.AddChild(UiTheme.Button("Voltar", Close, 160, 18));
    }

    public override void Open()
    {
        base.Open();
        if (Main?.Net != null)
        {
            Main.Net.StatusChanged -= OnStatus;
            Main.Net.StatusChanged += OnStatus;
            Main.Net.Joined -= OnJoined;
            Main.Net.Joined += OnJoined;
        }
        _ip.Text = Settings.Data.LastJoinAddress ?? "";
    }

    public override void Refresh()
    {
        bool hasSave = SaveSystem.HasSave();
        _host.Disabled = !hasSave;
        _status.Text = hasSave ? "" : Loc.T("Para criar uma partida, comece um jogo de um jogador primeiro (é esse mundo que os amigos vão visitar).");
        _join.CallDeferred(Control.MethodName.GrabFocus);
    }

    static int Port(LineEdit e) => int.TryParse(e.Text.Trim(), out int p) && p > 0 && p < 65536 ? p : NetManager.DefaultPort;

    void HostGame()
    {
        CloseSilently();
        Main.StartGame(true);
        if (Main.Net.Host(Port(_hostPort)) == Error.Ok)
            GameState.Instance.Notify(Loc.T("Partida aberta"), Main.Net.Status, NotifyKind.Success);
        else
            GameState.Instance.Notify(Loc.T("Multijogador"), Main.Net.Status, NotifyKind.Warning);
    }

    void JoinGame()
    {
        Settings.Data.LastJoinAddress = _ip.Text.Trim();
        Settings.Save();
        _join.Disabled = true;
        Main.Net.Join(_ip.Text, Port(_joinPort));
        GetTree().CreateTimer(6.0).Timeout += () => { if (IsInstanceValid(_join)) _join.Disabled = false; };
    }

    void OnStatus(string s) { if (IsInstanceValid(_status)) _status.Text = s; }

    void OnJoined() { if (Visible) CloseSilently(); }
}
