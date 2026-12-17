using System.Linq;
using CrystalExcavator.Core;
using Godot;

namespace CrystalExcavator.UI;

/// <summary>
/// Menu do multijogador, em dois lados:
/// - Criar sala: abre o seu mundo salvo; a sala ganha um código curto (e aparece sozinha na lista de quem está na mesma rede).
/// - Entrar numa sala: lista das salas encontradas na rede (um clique) ou o código que o amigo passou.
/// </summary>
public partial class MultiplayerScreen : ModalScreen
{
    public Main Main;
    LineEdit _code;
    Label _status, _hostHint, _empty;
    Button _host, _join;
    VBoxContainer _list;
    LanRooms _lan;

    public LanRooms Lan => _lan;

    public override void _Ready()
    {
        BuildFrame("MULTIJOGADOR", new Vector2(980, 0), UiTheme.Cyan);
        Layer = 30;
        _lan = new LanRooms { Name = "LanRooms" };
        AddChild(_lan);
        _lan.Changed += RefreshRooms;

        var sub = UiTheme.Label("Jogue com até 4 amigos que estejam na mesma rede que você (mesmo Wi-Fi ou roteador).", 16, UiTheme.Muted, false, HorizontalAlignment.Center);
        sub.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        sub.CustomMinimumSize = new Vector2(920, 0);
        Body.AddChild(sub);

        var cols = new HBoxContainer();
        cols.AddThemeConstantOverride("separation", 18);
        Body.AddChild(cols);

        // ---------- criar
        var create = Card(cols, "CRIAR SALA", UiTheme.Gold);
        var ci = UiTheme.Label("Abre o seu mundo salvo para os amigos. Você recebe um código para passar para eles.", 15, UiTheme.Text);
        ci.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        create.AddChild(ci);
        _host = UiTheme.Button("Criar sala", HostGame, 300, 22);
        _host.AddThemeColorOverride("font_color", UiTheme.Gold);
        create.AddChild(_host);
        _hostHint = UiTheme.Label("", 14, UiTheme.Muted);
        _hostHint.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        create.AddChild(_hostHint);
        var tips = UiTheme.Label("Dinheiro, regiões e história são do grupo; mochila, melhorias e habilidades são de cada um. Na partida, segure TAB para ver o código de novo.", 14, UiTheme.Muted);
        tips.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        create.AddChild(tips);

        // ---------- entrar
        var join = Card(cols, "ENTRAR NUMA SALA", UiTheme.Cyan);
        join.AddChild(UiTheme.Label("Salas na sua rede", 16, UiTheme.Text, true));
        _list = new VBoxContainer();
        _list.AddThemeConstantOverride("separation", 6);
        join.AddChild(_list);
        _empty = UiTheme.Label("Procurando salas… (peça para o seu amigo criar a sala)", 14, UiTheme.Muted);
        _empty.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _list.AddChild(_empty);
        join.AddChild(UiTheme.Label("Ou digite o código da sala", 16, UiTheme.Text, true));
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 10);
        join.AddChild(row);
        _code = new LineEdit { PlaceholderText = "K7M2-QX4A", MaxLength = 24, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 44) };
        _code.AddThemeFontSizeOverride("font_size", 22);
        _code.TextSubmitted += _ => JoinGame();
        row.AddChild(_code);
        _join = UiTheme.Button("Entrar", JoinGame, 140, 20);
        row.AddChild(_join);

        _status = UiTheme.Label("", 16, UiTheme.Text, false, HorizontalAlignment.Center);
        _status.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _status.CustomMinimumSize = new Vector2(920, 0);
        Body.AddChild(_status);

        var foot = new HBoxContainer();
        foot.AddThemeConstantOverride("separation", 12);
        Body.AddChild(foot);
        var far = UiTheme.Label("Amigo em outra casa? Instalem o Radmin VPN (grátis), entrem na mesma rede dele e o código funciona igual.", 13, UiTheme.Muted);
        far.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        far.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        foot.AddChild(far);
        foot.AddChild(UiTheme.Button("Voltar", Close, 160, 18));
    }

    static VBoxContainer Card(HBoxContainer parent, string title, Color accent)
    {
        var panel = new PanelContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(450, 330) };
        panel.AddThemeStyleboxOverride("panel", UiTheme.Chamfer(UiTheme.Card, accent, 12, 2, 18, 14));
        parent.AddChild(panel);
        var v = new VBoxContainer();
        v.AddThemeConstantOverride("separation", 10);
        panel.AddChild(v);
        v.AddChild(UiTheme.Label(title, 22, accent, true));
        return v;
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
        _code.Text = Settings.Data.LastJoinAddress ?? "";
        _lan.Start();
        RefreshRooms();
    }

    public override void Close()
    {
        _lan.Stop();
        base.Close();
    }

    public override void _Process(double delta)
    {
        // fechou por qualquer caminho (entrou na sala, Esc...): para de escutar a rede
        if (!Visible && _lan.Listening) _lan.Stop();
    }

    public override void Refresh()
    {
        bool hasSave = SaveSystem.HasSave();
        _host.Disabled = !hasSave;
        _hostHint.Text = hasSave ? "" : Loc.T("Para criar uma sala, comece um jogo de um jogador primeiro (é esse mundo que os amigos vão visitar).");
        _status.Text = "";
        _join.Disabled = false;
        (hasSave ? _host : _join).CallDeferred(Control.MethodName.GrabFocus);
    }

    void RefreshRooms()
    {
        if (!IsInstanceValid(_list)) return;
        foreach (var c in _list.GetChildren()) if (c != _empty) c.QueueFree();
        var rooms = _lan.Rooms;
        _empty.Visible = rooms.Count == 0;
        _empty.Text = _lan.Listening ? Loc.T("Procurando salas… (peça para o seu amigo criar a sala)") : Loc.T("Não deu para procurar salas neste computador: use o código.");
        foreach (var r in rooms)
        {
            bool full = r.Players >= r.Max;
            bool sameVersion = r.Version == UpdateManager.CurrentVersion;
            string label = Loc.F("Sala de {0}  ·  {1}/{2}", r.Host, r.Players, r.Max) + (full ? "  ·  " + Loc.T("cheia") : "") + (sameVersion ? "" : "  ·  " + Loc.F("versão {0}", r.Version));
            var b = UiTheme.Button(label, () => JoinRoom(r), 0, 18);
            b.Disabled = full || !sameVersion;
            b.TooltipText = full ? Loc.T("Sala cheia") : !sameVersion ? Loc.T("Versões diferentes: atualizem o jogo") : r.Code;
            _list.AddChild(b);
        }
    }

    void HostGame()
    {
        CloseSilently();
        Main.StartGame(true);
        if (Main.Net.Host() == Error.Ok)
        {
            GameState.Instance.Notify(Loc.F("Sala criada · código {0}", Main.Net.RoomCodeText), Loc.T("Passe o código para os amigos da mesma rede (ou eles acham a sala na lista). Segure TAB para ver de novo."), NotifyKind.Success);
            Main.Scoreboard?.ShowDayEnd(12f);
        }
        else
            GameState.Instance.Notify(Loc.T("Multijogador"), Main.Net.Status, NotifyKind.Warning);
    }

    void JoinGame()
    {
        string text = _code.Text.Trim();
        if (string.IsNullOrEmpty(text)) { _status.Text = Loc.T("Digite o código que o seu amigo recebeu ao criar a sala."); return; }
        Settings.Data.LastJoinAddress = text;
        Settings.Save();
        Begin(() => Main.Net.JoinCode(text));
    }

    void JoinRoom(LanRooms.Room r) => Begin(() => Main.Net.Join(r.Ip, r.Port));

    void Begin(System.Func<Error> connect)
    {
        _join.Disabled = true;
        if (connect() != Error.Ok) { _join.Disabled = false; return; }
        GetTree().CreateTimer(8.0).Timeout += () => { if (IsInstanceValid(_join)) _join.Disabled = false; };
    }

    void OnStatus(string s) { if (IsInstanceValid(_status)) _status.Text = s; }

    void OnJoined() { if (Visible) CloseSilently(); }
}
