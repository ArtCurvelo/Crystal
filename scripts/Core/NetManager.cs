using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using CrystalExcavator.Data;
using CrystalExcavator.Mining;
using CrystalExcavator.World;
using Godot;

namespace CrystalExcavator.Core;

/// <summary>
/// Multijogador cooperativo (até 4) por IP. O anfitrião é a autoridade do que é compartilhado: dinheiro (e a dívida),
/// regiões abertas, etapa da história, relógio do dia e quando cada depósito renasce. Cada convidado tem a própria
/// mochila, melhorias, habilidades e ferramenta, guardadas num save de co-op só dele (user://coop/...).
/// O mapa é gerado igual em todos os computadores: os depósitos são identificados pelo índice.
/// </summary>
public partial class NetManager : Node
{
    public const int DefaultPort = 24565;
    public const int MaxPlayers = 4;
    /// <summary>Porta do anúncio da sala na rede (as salas aparecem sozinhas na tela de quem vai entrar).</summary>
    public const int BeaconPort = 24600;
    public const string BeaconTag = "CRYSTALEX1";
    /// <summary>Código da sala (o da rede de casa primeiro) e, se o computador tiver outras redes (Radmin VPN), os outros.</summary>
    public string RoomCodeText { get; private set; } = "";
    public List<(string code, string ip)> RoomCodes { get; } = new();
    public int HostPort { get; private set; }
    PacketPeerUdp _beacon;
    float _beaconT;
    public static NetManager Instance { get; private set; }

    public Main Main;
    public bool Active => Multiplayer.MultiplayerPeer != null && Multiplayer.MultiplayerPeer.GetConnectionStatus() == MultiplayerPeer.ConnectionStatus.Connected && _peer != null;
    public bool IsHost => _peer != null && Multiplayer.IsServer();
    public bool IsClient => _peer != null && !Multiplayer.IsServer();
    /// <summary>Numa partida (anfitrião com a porta aberta ou convidado já dentro).</summary>
    public bool Connected => _peer != null && (IsHost || _welcomed);
    public int PlayerCount => _remotes.Count + (_peer != null ? 1 : 0);
    public IReadOnlyDictionary<int, RemotePlayer> Remotes => _remotes;
    public string Status { get; private set; } = "";
    public event Action<string> StatusChanged;
    /// <summary>O convidado terminou de entrar (o anfitrião mandou o estado).</summary>
    public event Action Joined;
    public event Action<string> Disconnected;

    ENetMultiplayerPeer _peer;
    readonly Dictionary<int, RemotePlayer> _remotes = new();
    readonly Dictionary<int, (string name, string look)> _info = new();
    /// <summary>Lote da vila de cada jogador remoto (o anfitrião fica no 0) e a fachada dele.</summary>
    readonly Dictionary<int, int> _slotOf = new();
    readonly Dictionary<int, string> _facadeOf = new();
    long _lastMoney, _lastDebt;
    string _lastRegions = "";
    int _lastStory;
    float _sendT, _daySyncT, _enemyT;
    bool _welcomed;
    string _savedPath;

    public override void _EnterTree() => Instance = this;
    public override void _ExitTree() { if (Instance == this) Instance = null; }

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        Multiplayer.PeerConnected += OnPeerConnected;
        Multiplayer.PeerDisconnected += OnPeerDisconnected;
        Multiplayer.ConnectedToServer += OnConnected;
        Multiplayer.ConnectionFailed += () => Fail("Não foi possível entrar na sala. Confira o código e se vocês estão na mesma rede (mesmo Wi-Fi ou roteador).");
        Multiplayer.ServerDisconnected += () => Fail("O anfitrião encerrou a partida.");
        Crystal.BrokenEvent += OnCrystalBroken;
        Crystal.RegrownEvent += OnCrystalRegrown;
    }

    void SetStatus(string s) { Status = s; StatusChanged?.Invoke(s); GD.Print("[Rede] " + s); }

    static string Version => (string)ProjectSettings.GetSetting("application/config/version");

    // =================================================================== conexão
    /// <summary>Abre a partida neste computador (o jogo já deve estar rodando).</summary>
    public Error Host(int port = DefaultPort)
    {
        Leave(silent: true);
        // se a porta estiver ocupada (outro programa), tenta as próximas (o código da sala guarda qual foi)
        Error err = Error.Failed;
        for (int i = 0; i < RoomCode.PortSlots; i++)
        {
            _peer = new ENetMultiplayerPeer();
            err = _peer.CreateServer(port + i, MaxPlayers - 1);
            if (err == Error.Ok) { port += i; break; }
            _peer = null;
        }
        if (err != Error.Ok) { SetStatus(Loc.F("Não deu para abrir a sala ({0}). Feche outros jogos e tente de novo.", err)); return err; }
        Multiplayer.MultiplayerPeer = _peer;
        HostPort = port;
        _welcomed = true;
        SnapshotShared();
        WireEnemies();
        RoomCodes.Clear();
        foreach (var ip in RoomCode.LocalAddresses(IP.GetLocalAddresses()))
            if (RoomCode.Encode(ip, port) is { } c) RoomCodes.Add((c, ip));
        if (RoomCodes.Count == 0 && RoomCode.Encode("127.0.0.1", port) is { } local) RoomCodes.Add((local, "127.0.0.1"));
        RoomCodeText = RoomCodes.Count > 0 ? RoomCodes[0].code : "";
        _beacon = new PacketPeerUdp();
        _beacon.SetBroadcastEnabled(true);
        _beaconT = 0f;
        SetStatus(Loc.F("Sala criada! Código: {0}. Quem estiver na mesma rede vê a sua sala na lista ou digita o código.", RoomCodeText));
        return Error.Ok;
    }

    /// <summary>Entra na sala pelo código (ou por um IP digitado, para quem prefere).</summary>
    public Error JoinCode(string text)
    {
        if (RoomCode.LooksLikeIp(text)) return Join(text.Trim(), DefaultPort);
        if (!RoomCode.TryDecode(text, out var ip, out int port))
        {
            SetStatus(Loc.T("Código inválido. Confira as letras com quem criou a sala (ex.: K7M2-QX4A)."));
            return Error.InvalidParameter;
        }
        return Join(ip, port);
    }

    /// <summary>Anuncia a sala na rede (~1 vez por segundo): quem abre a tela de multijogador vê a sala na lista.</summary>
    void SendBeacon()
    {
        if (_beacon == null) return;
        string name = MyAppearance().Name;
        if (string.IsNullOrWhiteSpace(name)) name = Loc.T("Escavador");
        var msg = System.Text.Encoding.UTF8.GetBytes($"{BeaconTag}|{Version}|{HostPort}|{name.Replace("|", " ")}|{PlayerCount}|{MaxPlayers}|{RoomCodeText}");
        foreach (var to in new[] { "255.255.255.255", "127.0.0.1" })
        {
            _beacon.SetDestAddress(to, BeaconPort);
            _beacon.PutPacket(msg);
        }
    }

    /// <summary>Conecta numa partida aberta.</summary>
    public Error Join(string address, int port = DefaultPort)
    {
        Leave(silent: true);
        _peer = new ENetMultiplayerPeer();
        var err = _peer.CreateClient(string.IsNullOrWhiteSpace(address) ? "127.0.0.1" : address.Trim(), port);
        if (err != Error.Ok) { _peer = null; SetStatus(Loc.F("Endereço inválido ({0}).", err)); return err; }
        Multiplayer.MultiplayerPeer = _peer;
        _welcomed = false;
        SetStatus(Loc.F("Conectando a {0}:{1}...", address, port));
        return Error.Ok;
    }

    /// <summary>Sai da partida (o convidado volta ao próprio save).</summary>
    public void Leave(bool silent = false)
    {
        bool wasClient = IsClient;
        if (_peer != null)
        {
            if (wasClient && _welcomed) GameState.Instance?.SaveGame(true);
            _peer.Close();
            Multiplayer.MultiplayerPeer = null;
        }
        _peer = null;
        _beacon?.Close();
        _beacon = null;
        RoomCodeText = "";
        RoomCodes.Clear();
        foreach (var r in _remotes.Values) if (IsInstanceValid(r)) r.QueueFree();
        _remotes.Clear();
        ApplyGroupBalance(silent: true);
        _info.Clear();
        _slotOf.Clear();
        _scores.Clear();
        _lastScoreSent = "";
        _facadeOf.Clear();
        _welcomed = false;
        if (GameState.Instance != null) GameState.Instance.NetFollower = false;
        Crystal.NetFollower = false;
        UnwireEnemies();
        if (_savedPath != null) { SaveSystem.SavePath = _savedPath; _savedPath = null; }
        if (!silent) SetStatus("");
    }

    void Fail(string msg)
    {
        bool wasPlaying = _welcomed;
        Leave(silent: true);
        SetStatus(Loc.T(msg));
        if (wasPlaying) Disconnected?.Invoke(Loc.T(msg));
    }

    // =================================================================== apresentação
    void OnConnected()
    {
        SetStatus(Loc.T("Conectado. Recebendo o mundo..."));
        var me = MyAppearance();
        RpcId(1, MethodName.Hello, Version, string.IsNullOrWhiteSpace(me.Name) ? Loc.T("Escavador") : me.Name, JsonSerializer.Serialize(me), JsonSerializer.Serialize(MyFacade()), Main?.World?.Crystals.Count ?? 0);
    }

    /// <summary>O visual do jogador vem do save principal (o de um jogador).</summary>
    static Appearance MyAppearance()
    {
        var path = SaveSystem.SavePath;
        try
        {
            var d = GameState.Instance?.Data;
            if (d?.Look != null && !string.IsNullOrEmpty(d.Look.Name)) return d.Look;
            var main = SaveSystem.Load(out _);
            return main?.Look ?? new Appearance();
        }
        catch { return new Appearance(); }
        finally { SaveSystem.SavePath = path; }
    }

    /// <summary>A fachada da casa: a do jogo em andamento (anfitrião, ou convidado já dentro); antes de entrar, a do save principal.</summary>
    HouseLook MyFacade()
    {
        var gs = GameState.Instance;
        if ((IsHost || _welcomed || !string.IsNullOrEmpty(gs?.Data?.Look?.Name)) && gs?.Data?.Facade != null) return gs.Data.Facade;
        var path = SaveSystem.SavePath;
        try { return SaveSystem.Load(out _)?.Facade ?? gs?.Data?.Facade ?? new HouseLook(); }
        catch { return new HouseLook(); }
        finally { SaveSystem.SavePath = path; }
    }

    static HouseLook ParseFacade(string json)
    {
        try { return (JsonSerializer.Deserialize<HouseLook>(json ?? "") ?? new HouseLook()).Sanitize(); } catch { return new HouseLook(); }
    }

    /// <summary>Anfitrião: lote para quem entra (o mesmo da última vez, pelo nome, se estiver livre; senão o primeiro livre).</summary>
    int AssignSlot(string name)
    {
        var used = new HashSet<int>(_slotOf.Values) { 0 };
        var map = GameState.Instance.Data.CoopSlots;
        int slot = map.TryGetValue(name, out int s) && s >= 1 && s <= 3 && !used.Contains(s) ? s : -1;
        for (int i = 1; slot < 0 && i <= 3; i++) if (!used.Contains(i)) slot = i;
        if (slot < 0) slot = 1;
        map[name] = slot;
        return slot;
    }

    void PutLot(int id, string name, int slot, string facadeJson)
    {
        _slotOf[id] = slot;
        _facadeOf[id] = facadeJson;
        Main?.World?.Town?.SetLot(slot, name, ParseFacade(facadeJson), false);
    }

    public int MyId => _peer != null ? Multiplayer.GetUniqueId() : 0;

    /// <summary>Lote ocupado por um jogador (o deste computador ou o de um remoto), para os testes.</summary>
    public int SlotOfPeer(int id) => id == Multiplayer.GetUniqueId() ? Main?.World?.Town?.LocalSlot ?? -1 : _slotOf.TryGetValue(id, out int s) ? s : -1;

    /// <summary>O jogador reformou a casa: os outros veem a fachada nova.</summary>
    public void FacadeChanged(HouseLook look)
    {
        if (_peer == null || !(_welcomed || IsHost)) return;
        string json = JsonSerializer.Serialize(look);
        int slot = Main?.World?.Town?.LocalSlot ?? 0;
        if (IsHost) Rpc(MethodName.HouseUpdate, Multiplayer.GetUniqueId(), slot, json);
        else RpcId(1, MethodName.HouseUpdate, Multiplayer.GetUniqueId(), slot, json);
    }

    public int HouseUpdatesReceived { get; private set; }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void HouseUpdate(int owner, int slot, string json)
    {
        int sender = Multiplayer.GetRemoteSenderId();
        if (IsHost)
        {
            // só aceita a casa de quem mandou, e repassa para os outros
            if (owner != sender || !_slotOf.TryGetValue(sender, out int real) || real != slot) return;
            foreach (var other in _info.Keys) if (other != sender) RpcId(other, MethodName.HouseUpdate, owner, slot, json);
        }
        else if (sender != 1) return;
        if (owner == Multiplayer.GetUniqueId()) return;
        HouseUpdatesReceived++;
        string name = _remotes.TryGetValue(owner, out var r) ? r.PlayerName : "";
        PutLot(owner, name, slot, json);
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void Hello(string version, string name, string lookJson, string facadeJson, int crystals)
    {
        if (!IsHost) return;
        int id = Multiplayer.GetRemoteSenderId();
        if (version != Version) { RpcId(id, MethodName.Refused, Loc.F("Versões diferentes: anfitrião v{0}, você v{1}. Atualizem o jogo.", Version, version)); return; }
        if (crystals != (Main?.World?.Crystals.Count ?? 0)) { RpcId(id, MethodName.Refused, Loc.T("Os mundos não batem (versões diferentes?).")); return; }
        if (_remotes.Count >= MaxPlayers - 1) { RpcId(id, MethodName.Refused, Loc.T("A partida está cheia (4 jogadores).")); return; }
        _info[id] = (name, lookJson);
        int slot = AssignSlot(name);
        // estado compartilhado + quem já está na partida
        var w = new Welcome
        {
            Money = GameState.Instance.Data.Money, Debt = GameState.Instance.Data.Debt,
            Regions = GameState.Instance.Data.UnlockedRegions.ToList(), Story = GameState.Instance.Data.StoryStage,
            Day = GameState.Instance.Data.Day, DayTime = GameState.Instance.Data.DayTimeSeconds, DayOver = GameState.Instance.Data.DayOver,
            Broken = Main.World.Crystals.Where(c => c.State != Crystal.CrystalState.Active).Select(c => c.Index).ToList(),
            Changed = Main.World.Crystals.Where(c => c.State == Crystal.CrystalState.Active).Select(c => c.Index + ":" + c.Material.Id).ToList(),
            HostName = MyAppearance().Name, HostLook = JsonSerializer.Serialize(MyAppearance()),
            Others = _info.Where(kv => kv.Key != id).Select(kv => $"{kv.Key}|{kv.Value.name}|{kv.Value.look}").ToList(),
            YourSlot = slot, HostFacade = JsonSerializer.Serialize(MyFacade()),
            Goblins = JsonSerializer.Serialize(GameState.Instance.Data.Goblins),
            Buildings = JsonSerializer.Serialize(GameState.Instance.Data.Buildings),
            Lots = _info.Where(kv => kv.Key != id && _slotOf.ContainsKey(kv.Key)).Select(kv => $"{kv.Key}|{_slotOf[kv.Key]}|{_facadeOf[kv.Key]}").ToList(),
            DeadEnemies = Main.World.Enemies?.Enemies.Where(e => !e.Alive && !e.Temporary).Select(e => e.NetId).ToList() ?? new(),
            BossAwake = Main.World.Enemies?.Boss is { } b && !b.Dormant,
        };
        RpcId(id, MethodName.Welcomed, JsonSerializer.Serialize(w));
        // os outros ficam sabendo do novo
        foreach (var other in _info.Keys) if (other != id) RpcId(other, MethodName.PlayerJoined, id, name, lookJson, slot, facadeJson);
        SpawnRemote(id, name, lookJson);
        PutLot(id, name, slot, facadeJson);
        GameState.Instance.Notify(Loc.F("{0} entrou na partida", name), Loc.F("Jogadores: {0}/{1}", PlayerCount, MaxPlayers), NotifyKind.Success);
    }

    public sealed class Welcome
    {
        public long Money { get; set; }
        public long Debt { get; set; }
        public List<string> Regions { get; set; } = new();
        public int Story { get; set; }
        public int Day { get; set; }
        public double DayTime { get; set; }
        public bool DayOver { get; set; }
        public List<int> Broken { get; set; } = new();
        public List<string> Changed { get; set; } = new();
        public string HostName { get; set; } = "";
        public string HostLook { get; set; } = "";
        public List<string> Others { get; set; } = new();
        public List<int> DeadEnemies { get; set; } = new();
        public bool BossAwake { get; set; }
        public int YourSlot { get; set; } = 1;
        public string Goblins { get; set; } = "";
        public string Buildings { get; set; } = "";
        public int NextBuildingId { get; set; }
        public string HostFacade { get; set; } = "";
        /// <summary>"id|lote|fachada" de quem já estava na partida (fora o anfitrião).</summary>
        public List<string> Lots { get; set; } = new();
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void Refused(string why) => Fail(why);

    [Rpc(MultiplayerApi.RpcMode.Authority, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void Welcomed(string json)
    {
        var w = JsonSerializer.Deserialize<Welcome>(json);
        // o progresso pessoal do convidado nesta partida fica num save só de co-op
        _savedPath ??= SaveSystem.SavePath;
        var look = MyAppearance();
        var facade = MyFacade();
        SaveSystem.SavePath = $"user://coop_{Sanitize(w.HostName)}.json";
        bool resume = SaveSystem.HasSave();
        Main.StartGame(resume);
        var gs = GameState.Instance;
        gs.Data.Look = look;
        gs.Data.Facade = facade;
        gs.NetFollower = true;
        Crystal.NetFollower = true;
        ApplyShared(w.Money, w.Debt, w.Regions, w.Story);
        gs.Data.Day = w.Day; gs.Data.DayTimeSeconds = w.DayTime; gs.Data.DayOver = w.DayOver;
        var crystals = Main.World.Crystals;
        foreach (var e in w.Changed)
        {
            var parts = e.Split(':');
            if (parts.Length == 2 && int.TryParse(parts[0], out int i) && i < crystals.Count && crystals[i].Material.Id != parts[1] && GameData.Mat(parts[1]) is { } m) crystals[i].NetRegrow(m);
        }
        foreach (int i in w.Broken) if (i >= 0 && i < crystals.Count) crystals[i].NetBreak();
        ApplyWorldSnapshot(w.Goblins, w.Buildings, Math.Clamp(w.YourSlot, 1, 3));
        WireEnemies();
        foreach (int id in w.DeadEnemies) Main.World.Enemies?.ByNetId(id)?.NetDie(silent: true);
        if (w.BossAwake && Main.World.Enemies?.Boss is { } boss) boss.Dormant = false;
        SpawnRemote(1, string.IsNullOrEmpty(w.HostName) ? Loc.T("Anfitrião") : w.HostName, w.HostLook);
        foreach (var o in w.Others)
        {
            var p = o.Split('|', 3);
            if (p.Length == 3 && int.TryParse(p[0], out int oid)) SpawnRemote(oid, p[1], p[2]);
        }
        // casas da vila: a do anfitrião no lote 0, a minha no lote que ele deu, as dos outros onde estiverem
        var town = Main.World.Town;
        if (town != null)
        {
            for (int i = 0; i < town.Lots.Length; i++) town.SetLot(i, "", null, false);
            town.SetLot(Math.Clamp(w.YourSlot, 1, 3), look.Name, facade, true);
            PutLot(1, string.IsNullOrEmpty(w.HostName) ? Loc.T("Anfitrião") : w.HostName, 0, w.HostFacade);
            foreach (var l in w.Lots)
            {
                var p = l.Split('|', 3);
                if (p.Length == 3 && int.TryParse(p[0], out int lid) && int.TryParse(p[1], out int ls))
                    PutLot(lid, _remotes.TryGetValue(lid, out var rr) ? rr.PlayerName : "", ls, p[2]);
            }
        }
        _welcomed = true;
        if (Enemy.GroupSize > 1) NotifyGroup();
        SnapshotShared();
        SetStatus(Loc.F("Você entrou na partida de {0}.", string.IsNullOrEmpty(w.HostName) ? Loc.T("Anfitrião") : w.HostName));
        gs.Notify(Loc.T("Multijogador"), Status, NotifyKind.Success);
        Joined?.Invoke();
    }

    static string Sanitize(string s)
    {
        var chars = (s ?? "").Where(char.IsLetterOrDigit).Take(20).ToArray();
        return chars.Length == 0 ? "anfitriao" : new string(chars).ToLowerInvariant();
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void PlayerJoined(int id, string name, string lookJson, int slot, string facadeJson)
    {
        SpawnRemote(id, name, lookJson);
        PutLot(id, name, slot, facadeJson);
        GameState.Instance?.Notify(Loc.F("{0} entrou na partida", name), "", NotifyKind.Success);
    }

    void OnPeerConnected(long id) { }

    void OnPeerDisconnected(long id)
    {
        int i = (int)id;
        string name = _info.TryGetValue(i, out var inf) ? inf.name : _remotes.TryGetValue(i, out var r) ? r.PlayerName : "?";
        _info.Remove(i);
        _scores.Remove(i);
        _facadeOf.Remove(i);
        if (_slotOf.Remove(i, out int lot)) Main?.World?.Town?.SetLot(lot, "", null, false);
        if (_remotes.TryGetValue(i, out var rp)) { if (IsInstanceValid(rp)) rp.QueueFree(); _remotes.Remove(i); }
        ApplyGroupBalance();
        if (_welcomed) GameState.Instance?.Notify(Loc.F("{0} saiu da partida", name), "", NotifyKind.Info);
    }

    void SpawnRemote(int id, string name, string lookJson)
    {
        _lastScoreSent = ""; // alguém novo: manda o placar de novo
        if (_remotes.ContainsKey(id) || id == Multiplayer.GetUniqueId()) return;
        Appearance a;
        try { a = JsonSerializer.Deserialize<Appearance>(lookJson) ?? new Appearance(); } catch { a = new Appearance(); }
        a.Sanitize();
        var rp = new RemotePlayer(id, name, a) { Name = "Remote_" + id };
        (Main?.World?.GetParent() ?? this).AddChild(rp);
        _remotes[id] = rp;
        ApplyGroupBalance(silent: !_welcomed && !IsHost);
    }

    // =================================================================== compartilhado (dinheiro, regiões, história, dia)
    void SnapshotShared()
    {
        var d = GameState.Instance.Data;
        _lastMoney = d.Money; _lastDebt = d.Debt;
        _lastRegions = string.Join(",", d.UnlockedRegions.OrderBy(x => x));
        _lastStory = d.StoryStage;
    }

    void ApplyShared(long money, long debt, IEnumerable<string> regions, int story)
    {
        var gs = GameState.Instance;
        var d = gs.Data;
        d.Money = money; d.Debt = debt;
        bool regionsChanged = false;
        foreach (var r in regions) if (!d.UnlockedRegions.Contains(r)) { d.UnlockedRegions.Add(r); regionsChanged = true; }
        if (story > d.StoryStage) gs.SetStory(story);
        SnapshotShared();
        gs.RaiseMoneyChanged();
        if (regionsChanged) gs.RaiseAll();
    }

    public override void _Process(double delta)
    {
        if (_peer == null) return;
        if (IsHost && _beacon != null && (_beaconT -= (float)delta) <= 0) { _beaconT = 1f; SendBeacon(); }
        if (!_welcomed || GameState.Instance == null || Main?.CurrentMode != Main.Mode.Playing) return;
        var d = GameState.Instance.Data;
        // dinheiro: a diferença vai para o anfitrião; ele manda o valor oficial para todos
        if (d.Money != _lastMoney || d.Debt != _lastDebt)
        {
            long dm = d.Money - _lastMoney, dd = d.Debt - _lastDebt;
            _lastMoney = d.Money; _lastDebt = d.Debt;
            if (IsHost) Rpc(MethodName.MoneySet, d.Money, d.Debt);
            else RpcId(1, MethodName.MoneyDelta, dm, dd);
        }
        string regions = string.Join(",", d.UnlockedRegions.OrderBy(x => x));
        if (regions != _lastRegions || d.StoryStage != _lastStory)
        {
            _lastRegions = regions; _lastStory = d.StoryStage;
            if (IsHost) Rpc(MethodName.SharedSet, regions, d.StoryStage);
            else RpcId(1, MethodName.SharedUpdate, regions, d.StoryStage);
        }
        // inimigos perto de algum jogador (o anfitrião manda ~10 vezes por segundo)
        if (IsHost && _remotes.Count > 0 && (_enemyT -= (float)delta) <= 0)
        {
            _enemyT = 0.1f;
            SendEnemyStates();
            // as áreas das Profundezas onde há amigos continuam com os inimigos agindo
            Main.World.Enemies?.SetNetActive(_remotes.Values.Where(r => IsInstanceValid(r) && r.Visible)
                .Select(r => World.WorldBuilder.RegionAt(r.GlobalPosition)).Where(rd => rd.Deep).Select(rd => rd.Id));
        }
        // goblins: dados (contratação, melhorias, baú...) quando mudam; posição do goblin, do anfitrião, ~5 por segundo
        if (_goblinDirty && (_goblinSendT -= (float)delta) <= 0)
        {
            _goblinSendT = 0.4f;
            _goblinDirty = false;
            string gj = JsonSerializer.Serialize(GameState.Instance.Data.Goblins);
            if (IsHost) Rpc(MethodName.GoblinData, gj); else RpcId(1, MethodName.GoblinData, gj);
        }
        if (IsHost && _remotes.Count > 0 && (_goblinT -= (float)delta) <= 0)
        {
            _goblinT = 0.2f;
            SendGoblinStates();
        }
        if ((_scoreT -= (float)delta) <= 0) { _scoreT = 1f; SendScore(); }
        // relógio do dia (o anfitrião manda)
        if (IsHost && (_daySyncT -= (float)delta) <= 0)
        {
            _daySyncT = 1f;
            Rpc(MethodName.DaySync, d.Day, d.DayTimeSeconds, d.DayOver);
        }
        // posição deste jogador (sem garantia de entrega: o próximo envio corrige)
        if ((_sendT -= (float)delta) <= 0 && Main.Player != null)
        {
            _sendT = 1f / 15f;
            var p = Main.Player;
            int anim = p.MiningNow ? 2 : new Vector2(p.Velocity.X, p.Velocity.Z).Length() > 0.6f ? 1 : 0;
            Rpc(MethodName.PlayerState, p.GlobalPosition, p.Yaw, anim, PlayerHouse.Contains(p.GlobalPosition) ? 2 : Main.PlayerInTown ? 1 : 0, p.Hp);
        }
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void MoneyDelta(long dm, long dd)
    {
        if (!IsHost) return;
        var d = GameState.Instance.Data;
        d.Money = Math.Max(0, d.Money + dm);
        d.Debt = Math.Max(0, d.Debt + dd);
        GameState.Instance.RaiseMoneyChanged();
        // o _Process do anfitrião percebe a mudança e manda o valor oficial
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void MoneySet(long money, long debt)
    {
        if (!_welcomed) return;
        var d = GameState.Instance.Data;
        d.Money = money; d.Debt = debt;
        _lastMoney = money; _lastDebt = debt;
        GameState.Instance.RaiseMoneyChanged();
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void SharedUpdate(string regions, int story)
    {
        if (!IsHost) return;
        var gs = GameState.Instance;
        bool changed = false;
        foreach (var r in regions.Split(',', StringSplitOptions.RemoveEmptyEntries))
            if (GameData.Regions.Any(x => x.Id == r) && !gs.Data.UnlockedRegions.Contains(r)) { gs.Data.UnlockedRegions.Add(r); changed = true; }
        if (story > gs.Data.StoryStage) gs.SetStory(story);
        if (changed) gs.RaiseAll();
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void SharedSet(string regions, int story)
    {
        if (!_welcomed) return;
        ApplyShared(GameState.Instance.Data.Money, GameState.Instance.Data.Debt, regions.Split(',', StringSplitOptions.RemoveEmptyEntries), story);
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void DaySync(int day, double time, bool over)
    {
        if (!_welcomed) return;
        var gs = GameState.Instance;
        if (day > gs.Data.Day)
        {
            // o anfitrião dormiu: começa o dia novo aqui também
            gs.Data.Day = day - 1;
            gs.Data.DayOver = true;
            gs.StartNewDay();
            gs.Notify(Loc.F("Dia {0}", day), Loc.T("O anfitrião começou um dia novo."), NotifyKind.Info);
        }
        gs.Data.DayTimeSeconds = time;
        if (over && !gs.Data.DayOver) gs.EndDay();
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.UnreliableOrdered)]
    void PlayerState(Vector3 pos, float yaw, int anim, int place, float hp)
    {
        int id = Multiplayer.GetRemoteSenderId();
        // dentro de casa: o interior é o mesmo para todos, então quem está lá só aparece para quem também está em casa
        bool hide = place == 2 && !(Main?.Player != null && PlayerHouse.Contains(Main.Player.GlobalPosition));
        if (_remotes.TryGetValue(id, out var r) && IsInstanceValid(r)) { r.SetState(pos, yaw, anim, hide); r.SetHp(hp); }
    }

    // =================================================================== depósitos
    bool _applying;

    void OnCrystalBroken(Crystal c)
    {
        if (_peer == null || !_welcomed || _applying || c.Index < 0) return;
        if (IsHost) Rpc(MethodName.CrystalBreak, c.Index);
        else RpcId(1, MethodName.CrystalBrokenByClient, c.Index);
    }

    void OnCrystalRegrown(Crystal c)
    {
        if (_peer == null || !IsHost || c.Index < 0) return;
        Rpc(MethodName.CrystalRegrow, c.Index, c.Material.Id);
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void CrystalBrokenByClient(int index)
    {
        if (!IsHost) return;
        var list = Main.World.Crystals;
        if (index < 0 || index >= list.Count) return;
        _applying = true;
        list[index].NetBreak();
        _applying = false;
        int sender = Multiplayer.GetRemoteSenderId();
        foreach (var id in Multiplayer.GetPeers()) if (id != sender) RpcId(id, MethodName.CrystalBreak, index);
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void CrystalBreak(int index)
    {
        var list = Main?.World?.Crystals;
        if (list == null || index < 0 || index >= list.Count) return;
        _applying = true;
        list[index].NetBreak();
        _applying = false;
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void CrystalRegrow(int index, string mat)
    {
        var list = Main?.World?.Crystals;
        if (list == null || index < 0 || index >= list.Count || GameData.Mat(mat) is not { } m) return;
        list[index].NetRegrow(m);
    }

    // =================================================================== inimigos
    void WireEnemies()
    {
        WireWorld();
        var em = Main?.World?.Enemies;
        if (em == null) return;
        if (IsHost)
        {
            em.NetFollower = false;
            em.ExtraTargets = () => _remotes.Values.Where(r => IsInstanceValid(r) && r.Visible);
            em.SendDrops = (peer, mat, pos, n) => RpcId(peer, MethodName.Drops, mat.Id, pos, n);
            em.Died = e => Rpc(MethodName.EnemyDie, e.NetId, e.LastHitBy);
            em.TemporarySpawned = e => Rpc(MethodName.EnemySpawn, e.Def.Id, e.GlobalPosition, e.NetId);
            em.Fired = (from, to, speed, dmg, color) => Rpc(MethodName.EnemyFire, from, to, speed, dmg, color);
        }
        else
        {
            em.NetFollower = true;
            em.RequestHit = (e, dmg, from, knock) => RpcId(1, MethodName.EnemyHit, e.NetId, dmg, from, knock);
        }
    }

    void UnwireEnemies()
    {
        UnwireWorld();
        var em = Main?.World?.Enemies;
        if (em == null) return;
        em.NetFollower = false;
        em.ExtraTargets = null; em.SendDrops = null; em.Died = null; em.TemporarySpawned = null; em.Fired = null; em.RequestHit = null;
    }

    // =================================================================== goblins e construções
    bool _goblinDirty, _goblinApplying;
    float _goblinSendT, _goblinT;
    public int GoblinStatesReceived { get; private set; }
    public int BuildsReceived { get; private set; }

    void WireWorld()
    {
        var gs = GameState.Instance;
        if (gs == null) return;
        gs.GoblinChanged -= OnGoblinChanged;
        gs.GoblinChanged += OnGoblinChanged;
        bool follower = !IsHost;
        GoblinCamp.NetFollower = follower;
        MinerBot.NetFollower = follower;
        GoblinChest.NetCollect = follower ? (region, free) => RpcId(1, MethodName.StashRequest, region, free) : null;
        var b = Main?.Buildings;
        if (b != null)
        {
            b.Built -= OnBuilt; b.Built += OnBuilt;
            b.Demolished -= OnDemolished; b.Demolished += OnDemolished;
        }
    }

    void UnwireWorld()
    {
        if (GameState.Instance != null) GameState.Instance.GoblinChanged -= OnGoblinChanged;
        GoblinCamp.NetFollower = false;
        MinerBot.NetFollower = false;
        GoblinChest.NetCollect = null;
        if (Main?.Buildings is { } b) { b.Built -= OnBuilt; b.Demolished -= OnDemolished; }
        _goblinDirty = false;
    }

    void OnGoblinChanged()
    {
        if (_goblinApplying || _peer == null || !(IsHost || _welcomed)) return;
        _goblinDirty = true;
    }

    /// <summary>Convidado: goblins e construções passam a ser os do anfitrião.</summary>
    void ApplyWorldSnapshot(string goblinsJson, string buildingsJson, int slot)
    {
        var gs = GameState.Instance;
        try
        {
            var gob = JsonSerializer.Deserialize<Dictionary<string, GoblinSave>>(goblinsJson ?? "");
            if (gob != null) { gs.Data.Goblins = gob; foreach (var g in gob.Values) g?.Sanitize(); }
        }
        catch (Exception e) { GD.PushWarning("[Rede] goblins: " + e.Message); }
        try
        {
            var list = JsonSerializer.Deserialize<List<BuildingSave>>(buildingsJson ?? "");
            if (list != null)
            {
                // a fila dos funis e o que anda nas esteiras do anfitrião são vendidos lá: aqui começa vazio
                foreach (var b in list) { b.Queue = new(); b.InFlight = new(); }
                gs.Data.Buildings = list;
                // ids das construções deste convidado não batem com as do anfitrião
                int baseId = slot * 100000;
                gs.Data.NextBuildingId = Math.Max(baseId, list.Where(b => b.Id >= baseId && b.Id < baseId + 100000).Select(b => b.Id + 1).DefaultIfEmpty(baseId + 1).Max());
                Main.Buildings?.Rebuild();
            }
        }
        catch (Exception e) { GD.PushWarning("[Rede] construções: " + e.Message); }
        _goblinApplying = true;
        GoblinCamp.NetFollower = true;
        foreach (var c in Main.World.GoblinCamps) c.SyncState();
        _goblinApplying = false;
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void GoblinData(string json)
    {
        int sender = Multiplayer.GetRemoteSenderId();
        if (!IsHost && sender != 1) return;
        Dictionary<string, GoblinSave> incoming;
        try { incoming = JsonSerializer.Deserialize<Dictionary<string, GoblinSave>>(json); } catch { return; }
        if (incoming == null) return;
        var gs = GameState.Instance;
        var mine = gs.Data.Goblins;
        if (IsHost)
        {
            // o baú e o quanto ele minerou hoje são do anfitrião (onde o goblin trabalha); o resto vem do convidado
            foreach (var (id, g) in incoming)
            {
                if (g == null) continue;
                if (mine.TryGetValue(id, out var cur))
                {
                    g.Stash = cur.Stash;
                    g.DayValue = g.ChargedDay > cur.ChargedDay ? 0 : cur.DayValue;
                }
                g.Sanitize();
                mine[id] = g;
            }
            _goblinDirty = true; // repassa a versão oficial para todos
        }
        else
        {
            foreach (var g in incoming.Values) g?.Sanitize();
            gs.Data.Goblins = incoming;
        }
        _goblinApplying = true;
        gs.RaiseGoblinChanged();
        _goblinApplying = false;
    }

    /// <summary>Convidado quer o que está no baú do goblin: o anfitrião tira e manda.</summary>
    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void StashRequest(string region, int free)
    {
        if (!IsHost) return;
        var g = GameState.Instance.GoblinData(region);
        var give = new Dictionary<string, int>();
        foreach (var key in g.Stash.Keys.ToList())
        {
            int take = Math.Min(g.Stash[key], free);
            if (take <= 0) break;
            give[key] = take;
            free -= take;
            g.Stash[key] -= take;
            if (g.Stash[key] <= 0) g.Stash.Remove(key);
        }
        if (give.Count == 0) return;
        GameState.Instance.RaiseGoblinChanged();
        RpcId(Multiplayer.GetRemoteSenderId(), MethodName.StashGive, JsonSerializer.Serialize(give));
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void StashGive(string json)
    {
        Dictionary<string, int> give;
        try { give = JsonSerializer.Deserialize<Dictionary<string, int>>(json); } catch { return; }
        int n = 0;
        foreach (var (mat, count) in give) n += GameState.Instance.AddItem(mat, count);
        if (n > 0) Audio.AudioManager.Instance?.Play("pickup", -4f, 0.9f);
    }


    void SendGoblinStates()
    {
        var camps = Main.World.GoblinCamps;
        var pos = new Vector3[camps.Count];
        var yaw = new float[camps.Count];
        var mode = new int[camps.Count];
        for (int i = 0; i < camps.Count; i++)
        {
            var g = camps[i].Grub;
            if (g == null) { mode[i] = -1; continue; }
            pos[i] = g.GlobalPosition;
            yaw[i] = g.Rotation.Y;
            mode[i] = g.Visible ? (int)g.State : -1;
        }
        Rpc(MethodName.GoblinStates, pos, yaw, mode);
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, TransferMode = MultiplayerPeer.TransferModeEnum.UnreliableOrdered)]
    void GoblinStates(Vector3[] pos, float[] yaw, int[] mode)
    {
        if (!_welcomed) return;
        GoblinStatesReceived++;
        var camps = Main.World.GoblinCamps;
        for (int i = 0; i < camps.Count && i < pos.Length; i++)
        {
            var g = camps[i].Grub;
            if (g == null || g.Hostile) continue;
            g.NetState(pos[i], yaw[i], mode[i] < 0 ? g.State : (GoblinNpc.Mode)mode[i], mode[i] >= 0);
        }
    }

    void OnBuilt(BuildingSave b)
    {
        if (_peer == null || !(IsHost || _welcomed)) return;
        string json = JsonSerializer.Serialize(b);
        if (IsHost) Rpc(MethodName.BuildAdd, json); else RpcId(1, MethodName.BuildAdd, json);
    }

    void OnDemolished(int id)
    {
        if (_peer == null || !(IsHost || _welcomed)) return;
        if (IsHost) Rpc(MethodName.BuildRemove, id); else RpcId(1, MethodName.BuildRemove, id);
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void BuildAdd(string json)
    {
        int sender = Multiplayer.GetRemoteSenderId();
        if (!IsHost && sender != 1) return;
        BuildingSave b;
        try { b = JsonSerializer.Deserialize<BuildingSave>(json); } catch { return; }
        if (b == null || BuildData.Of(b.Type) == null) return;
        if (IsHost) foreach (var other in _info.Keys) if (other != sender) RpcId(other, MethodName.BuildAdd, json);
        BuildsReceived++;
        Main.Buildings?.NetAdd(b);
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void BuildRemove(int id)
    {
        int sender = Multiplayer.GetRemoteSenderId();
        if (!IsHost && sender != 1) return;
        if (IsHost) foreach (var other in _info.Keys) if (other != sender) RpcId(other, MethodName.BuildRemove, id);
        BuildsReceived++;
        Main.Buildings?.NetRemove(id);
    }

    void SendEnemyStates()
    {
        var em = Main.World.Enemies;
        if (em == null) return;
        var players = new List<Vector3>();
        if (Main.Player != null) players.Add(Main.Player.GlobalPosition);
        foreach (var r in _remotes.Values) if (IsInstanceValid(r) && r.Visible) players.Add(r.GlobalPosition);
        var buf = new StreamPeerBuffer();
        int count = 0;
        buf.PutU16(0);
        foreach (var e in em.Enemies)
        {
            if (!IsInstanceValid(e) || !e.Alive) continue;
            var p = e.GlobalPosition;
            bool near = false;
            foreach (var q in players) if (q.DistanceSquaredTo(p) < 80f * 80f) { near = true; break; }
            if (!near) continue;
            buf.Put32(e.NetId);
            buf.PutFloat(p.X); buf.PutFloat(p.Y); buf.PutFloat(p.Z);
            buf.PutFloat(e.NetYaw); buf.PutFloat(e.Hp); buf.PutU8((byte)e.Mode);
            if (++count >= 120) break;
        }
        if (count == 0) return;
        buf.Seek(0); buf.PutU16((ushort)count);
        Rpc(MethodName.EnemyStates, buf.DataArray);
    }

    /// <summary>Contadores para o teste de rede.</summary>
    public int EnemyStatesReceived, DropsReceived;

    [Rpc(MultiplayerApi.RpcMode.Authority, TransferMode = MultiplayerPeer.TransferModeEnum.UnreliableOrdered)]
    void EnemyStates(byte[] data)
    {
        var em = Main?.World?.Enemies;
        if (!_welcomed || em == null) return;
        EnemyStatesReceived++;
        var buf = new StreamPeerBuffer { DataArray = data };
        int count = buf.GetU16();
        for (int i = 0; i < count; i++)
        {
            int id = buf.Get32();
            var pos = new Vector3(buf.GetFloat(), buf.GetFloat(), buf.GetFloat());
            float yaw = buf.GetFloat(), hp = buf.GetFloat();
            int mode = buf.GetU8();
            em.ByNetId(id)?.NetState(pos, yaw, hp, mode);
        }
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void EnemyHit(int netId, float dmg, Vector3 from, float knock)
    {
        if (!IsHost) return;
        Main.World.Enemies?.ByNetId(netId)?.TakeHit(dmg, from, knock, Multiplayer.GetRemoteSenderId());
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void EnemyDie(int netId, int killer)
    {
        if (!_welcomed) return;
        // quem deu o golpe final (o anfitrião vira -1: aqui 0 quer dizer "este jogador")
        if (Main.World.Enemies?.ByNetId(netId) is { } dead) { dead.LastHitBy = killer == 0 ? -1 : killer; dead.NetDie(); }
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void EnemySpawn(string defId, Vector3 pos, int netId)
    {
        if (!_welcomed || EnemyData.Of(defId) is not { } def) return;
        Main.World.Enemies?.SpawnTemporary(def, pos, netId);
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void EnemyFire(Vector3 from, Vector3 to, float speed, float dmg, Color color)
    {
        if (!_welcomed) return;
        Main.World.Enemies?.FireLocal(from, to, speed, dmg, color);
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void Drops(string mat, Vector3 pos, int n)
    {
        DropsReceived++;
        if (GameData.Mat(mat) is { } m) Main.World.Enemies?.SpawnShards?.Invoke(m, pos, n);
    }

    /// <summary>Anfitrião: um inimigo acertou um amigo.</summary>
    public void DamagePeer(int peer, float amount, Vector3 from)
    {
        if (IsHost) RpcId(peer, MethodName.Damaged, amount, from);
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void Damaged(float amount, Vector3 from) => Main?.Player?.TakeDamage(amount, from);

    // =================================================================== equilíbrio para grupo
    /// <summary>Depósitos renascem +50% mais rápido por amigo (com 4: 2,5×).</summary>
    public static float GroupRespawn(int players) => 1f + Math.Max(0, players - 1) * 0.5f;

    /// <summary>Ajusta a dificuldade ao tamanho do grupo (vida das criaturas, renascimento dos depósitos).</summary>
    public void ApplyGroupBalance(bool silent = false)
    {
        int n = _peer != null ? Math.Clamp(_remotes.Count + 1, 1, MaxPlayers) : 1;
        if (n == Enemy.GroupSize) return;
        int old = Enemy.GroupSize;
        Enemy.GroupSize = n;
        Crystal.GroupRespawnRate = GroupRespawn(n);
        if (Main?.World?.Enemies is { } em) foreach (var e in em.Enemies) e.RescaleHp(old);
        if (!silent) NotifyGroup();
    }

    void NotifyGroup()
    {
        int n = Enemy.GroupSize;
        if (GameState.Instance == null) return;
        if (n > 1)
            GameState.Instance.Notify(Loc.F("Grupo de {0}", n), Loc.F("Criaturas com +{0}% de vida (Guardiões e chefão +{1}%) e depósitos renascendo {2:0.#}× mais rápido.", (n - 1) * 50, (n - 1) * 75, GroupRespawn(n)), NotifyKind.Info);
        else
            GameState.Instance.Notify(Loc.T("Sozinho de novo"), Loc.T("Criaturas e depósitos voltaram ao normal."), NotifyKind.Info);
    }

    // =================================================================== placar do dia
    /// <summary>Números do dia de um jogador (cada um conta os seus; todos veem todos).</summary>
    public readonly record struct ScoreLine(string Name, int Day, long Earned, long Crystals, long Fragments, long Kills, bool Me);

    readonly Dictionary<int, ScoreLine> _scores = new();
    float _scoreT;
    string _lastScoreSent = "";

    ScoreLine MyScore()
    {
        var d = GameState.Instance.Data;
        string me = MyAppearance().Name;
        return new ScoreLine(string.IsNullOrWhiteSpace(me) ? Loc.T("Você") : me, d.Day, d.DayEarned, d.DayCrystals, d.DayFragments, d.DayKills, true);
    }

    /// <summary>Placar: este jogador e os amigos (só os números do mesmo dia), na ordem de entrada.</summary>
    public List<ScoreLine> ScoreRows()
    {
        var rows = new List<ScoreLine>();
        if (GameState.Instance == null) return rows;
        var me = MyScore();
        rows.Add(me);
        foreach (var (id, s) in _scores.OrderBy(kv => kv.Key))
            if (_remotes.TryGetValue(id, out var rp))
            {
                var line = s with { Name = rp.PlayerName };
                rows.Add(line.Day == me.Day ? line : line with { Earned = 0, Crystals = 0, Fragments = 0, Kills = 0, Day = me.Day });
            }
        return rows;
    }

    /// <summary>Manda os números do dia quando mudam (no máximo a cada 1 s; na hora, quando o dia acaba).</summary>
    public void SendScore(bool now = false)
    {
        if (_peer == null || !(IsHost || _welcomed) || GameState.Instance == null) return;
        var s = MyScore();
        string key = $"{s.Day}|{s.Earned}|{s.Crystals}|{s.Fragments}|{s.Kills}";
        if (key == _lastScoreSent && !now) return;
        _lastScoreSent = key;
        Rpc(MethodName.Score, s.Day, s.Earned, s.Crystals, s.Fragments, s.Kills);
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void Score(int day, long earned, long crystals, long fragments, long kills)
    {
        int id = Multiplayer.GetRemoteSenderId();
        _scores[id] = new ScoreLine("", day, earned, crystals, fragments, kills, false);
    }

    // =================================================================== cenas da história
    public int StoryBeatsReceived { get; private set; }

    /// <summary>Este jogador viveu uma cena da história: os amigos assistem a mesma cena (quando estiverem livres).</summary>
    public void StoryBeat(string beat)
    {
        if (_peer == null || !(IsHost || _welcomed)) return;
        string me = MyAppearance().Name;
        if (string.IsNullOrWhiteSpace(me)) me = Loc.T("Escavador");
        if (IsHost) Rpc(MethodName.StoryBeatRpc, beat, me); else RpcId(1, MethodName.StoryBeatRpc, beat, me);
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void StoryBeatRpc(string beat, string who)
    {
        int sender = Multiplayer.GetRemoteSenderId();
        if (!IsHost && sender != 1) return;
        if (IsHost)
        {
            // o nome vem de quem o anfitrião conhece (não do que o convidado diz)
            if (_remotes.TryGetValue(sender, out var r)) who = r.PlayerName;
            foreach (var other in _info.Keys) if (other != sender) RpcId(other, MethodName.StoryBeatRpc, beat, who);
        }
        if (!_welcomed && !IsHost) return;
        StoryBeatsReceived++;
        Main?.QueueBeat(beat, who);
    }

    /// <summary>Convidado terminou a conversa de chegada do chefão: acorda o Corvo no anfitrião.</summary>
    public void BossAwake()
    {
        if (IsClient) RpcId(1, MethodName.BossWake);
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void BossWake()
    {
        if (IsHost && Main.World.Enemies?.Boss is { } b) b.Dormant = false;
    }
}
