using System.Linq;
using System.Threading.Tasks;
using CrystalExcavator.Core;
using CrystalExcavator.Data;
using CrystalExcavator.Mining;
using CrystalExcavator.World;
using Godot;

namespace CrystalExcavator.Tests;

/// <summary>
/// Teste do multijogador com dois processos: --nettest=host e --nettest=client (127.0.0.1).
/// Imprime "[NetTest] OK ..." / "[NetTest] FALHA ..." e no fim "[NetTest] RESULTADO".
/// </summary>
public partial class NetTest : Node
{
    public Main Main;
    public bool IsHost;
    // porta dentro das que o código da sala aceita (padrão + 0..3), sem brigar com um jogo aberto na padrão
    const int Port = NetManager.DefaultPort + 2;
    int _ok, _fail;

    void Check(bool cond, string what)
    {
        if (cond) _ok++; else _fail++;
        GD.Print($"[NetTest] {(IsHost ? "anfitrião" : "convidado")} {(cond ? "OK" : "FALHA")}: {what}");
    }

    async Task<bool> Until(System.Func<bool> cond, float seconds)
    {
        ulong end = Time.GetTicksMsec() + (ulong)(seconds * 1000);
        while (Time.GetTicksMsec() < end)
        {
            if (cond()) return true;
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
        return cond();
    }

    Crystal TestCrystal => Main.World.Crystals.First(c => !c.Material.Special && WorldBuilder_Region(c) == 0);
    static int WorldBuilder_Region(Crystal c) => World.WorldBuilder.RegionAt(c.GlobalPosition).Index;

    public override async void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        await ToSignal(GetTree().CreateTimer(1.0), Timer.SignalName.Timeout);
        if (IsHost) await RunHost(); else await RunClient();
        GD.Print($"[NetTest] RESULTADO {(IsHost ? "anfitrião" : "convidado")}: {_ok} ok, {_fail} falhas");
        Main.Net.Leave(true);
        await ToSignal(GetTree().CreateTimer(0.5), Timer.SignalName.Timeout);
        GetTree().Quit(_fail == 0 ? 0 : 1);
    }

    async Task RunHost()
    {
        SaveSystem.SavePath = "user://nettest_host.json";
        Main.StartGame(false);
        var gs = GameState.Instance;
        gs.Data.Look.Name = "Anfitriao";
        gs.Data.Money += 150;
        Check(Main.Buildings.Place(BuildIds.Light, Main.World.SpawnPoint + new Vector3(-4, 0, -4), 0) != null && gs.Data.Money == 0, "poste colocado antes de abrir a partida");
        Check(Main.Net.Host(Port) == Error.Ok, "abriu a partida");
        bool decoded = RoomCode.TryDecode(Main.Net.RoomCodeText, out var codeIp, out int codePort);
        Check(Main.Net.HostPort == Port && decoded && codePort == Port && Main.Net.RoomCodes[0].ip == codeIp, $"sala com código ({Main.Net.RoomCodeText} = {codeIp}:{codePort})");
        Check(await Until(() => Main.Net.Remotes.Count == 1, 60), "convidado entrou");
        Check(Enemy.GroupSize == 2 && Mathf.IsEqualApprox(Crystal.GroupRespawnRate, 1.5f), $"grupo de 2: criaturas mais fortes, depósitos mais rápidos ({Enemy.GroupSize}, {Crystal.GroupRespawnRate})");
        var someone = Main.World.Enemies.Enemies.First(e => !e.Def.Guardian && !e.Def.Boss && !e.Temporary);
        Check(Mathf.IsEqualApprox(someone.MaxHp, someone.Def.Hp * 1.5f) && Mathf.IsEqualApprox(someone.Hp, someone.MaxHp), $"vida das criaturas +50% ({someone.Hp}/{someone.MaxHp})");
        var town = Main.World.Town;
        Check(town.LocalSlot == 0 && town.Lots[0].Mine && town.DoorOutside != null, "anfitrião fica com a casa de sempre (lote 0)");
        Check(town.Lots[1].Owner == "Amigo" && !town.Lots[1].Mine && town.Lots[1].OtherDoor != null, $"casa do convidado no lote 1 ({town.Lots[1].Owner})");
        Check(town.Lots[1].Look?.Wall == 4 && town.Lots[1].Look.Flowers, "fachada escolhida pelo convidado chegou");
        Check(gs.Data.CoopSlots.TryGetValue("Amigo", out int slotSaved) && slotSaved == 1, "lote do convidado fica guardado no save do anfitrião");
        Check(string.IsNullOrEmpty(town.Lots[2].Owner) && string.IsNullOrEmpty(town.Lots[3].Owner), "outros lotes continuam vagos");
        Check(await Until(() => town.Lots[1].Look?.Wall == 5, 20), "convidado reformou a casa: a fachada nova aparece aqui");
        gs.AddMoney(1000);
        gs.Data.UnlockedRegions.Add("depths");
        gs.RaiseAll();
        var k = TestCrystal;
        Check(await Until(() => k.State != Crystal.CrystalState.Active, 30), $"cristal {k.Index} quebrado pelo convidado sumiu aqui");
        Check(await Until(() => gs.Data.Money == 1250, 20), $"venda do convidado somou no dinheiro do grupo ({gs.Data.Money})");
        var remote = Main.Net.Remotes.Values.First();
        Check(await Until(() => remote.Visible && remote.GlobalPosition.DistanceTo(Main.World.SpawnPoint) > 3f, 20), $"vê o convidado andando ({remote.GlobalPosition})");
        var shots = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--nettest-shots="));
        if (shots != null)
        {
            // olha para o convidado e tira uma foto (o boneco com o visual dele e o nome em cima)
            var target = remote.GlobalPosition;
            var me = Main.Player;
            me.GlobalPosition = target + new Vector3(0, 0, 3.2f);
            me.SetLook(0f, -0.15f);
            await ToSignal(GetTree().CreateTimer(1.5), Timer.SignalName.Timeout);
            GetViewport().GetTexture().GetImage().SavePng(shots.Substring(16) + "/57_coop_remote.png");
            // as casas da vila: a minha, a do amigo e os lotes vagos
            var back = me.GlobalPosition;
            me.GlobalPosition = Town.PlazaCenter + new Vector3(3f, 0.2f, 0);
            me.SetLook(-Mathf.Pi / 2 - 0.15f, -0.05f);
            await ToSignal(GetTree().CreateTimer(1.5), Timer.SignalName.Timeout);
            GetViewport().GetTexture().GetImage().SavePng(shots.Substring(16) + "/59_coop_lots.png");
            me.GlobalPosition = back;
            GD.Print("[NetTest] foto salva");
        }
        // o anfitrião faz o cristal renascer: o convidado precisa ver
        await ToSignal(GetTree().CreateTimer(1.0), Timer.SignalName.Timeout);
        k.DebugRespawnNow();
        Check(await Until(() => k.State == Crystal.CrystalState.Active, 10), "cristal renasceu aqui");
        // inimigos: o convidado desce às Profundezas sozinho (o anfitrião continua na mina)
        var em = Main.World.Enemies;
        var crawler = em.Enemies.First(e => e.Def.Kind == EnemyKind.Crawler && !e.Temporary);
        Check(await Until(() => remote.GlobalPosition.DistanceTo(crawler.Home) < 20f, 40), "convidado chegou perto do rastejante");
        Check(await Until(() => !crawler.Alive, 60), $"rastejante {crawler.NetId} morto pelo convidado morreu aqui");
        // placar do dia
        Check(gs.Data.DayKills == 0, "a criatura morta pelo convidado não conta no placar do anfitrião");
        Check(await Until(() => Main.Net.ScoreRows().Any(r => !r.Me && r.Name == "Amigo" && r.Kills >= 1), 20), "placar do convidado chegou (criatura dele)");
        Check(Main.Net.ScoreRows().Count == 2 && Main.Net.ScoreRows()[0].Me, "placar com os dois jogadores");
        Main.Scoreboard.ShowDayEnd(5f);
        await ToSignal(GetTree().CreateTimer(0.5), Timer.SignalName.Timeout);
        Check(Main.Scoreboard.Showing, "placar aparece no fim do dia");
        if (shots != null)
        {
            Main.Player.GlobalPosition = Town.PlazaCenter + new Vector3(3f, 0.2f, 0);
            Main.Player.SetLook(-Mathf.Pi / 2, -0.05f);
            await ToSignal(GetTree().CreateTimer(1.0), Timer.SignalName.Timeout);
            GetViewport().GetTexture().GetImage().SavePng(shots.Substring(16) + "/61_scoreboard.png");
            Main.Player.GlobalPosition = Main.World.SpawnPoint + new Vector3(0, 0.5f, 0);
        }
        // goblins e construções
        var camp = Main.World.GoblinCamps[0];
        string gid = camp.RegionId;
        gs.AddMoney(20000);
        gs.MarkGoblinFound(gid);
        Check(gs.TryHireGoblin(gid), "anfitrião contratou o goblin");
        var post = Main.Buildings.Place(BuildIds.Light, Main.World.SpawnPoint + new Vector3(3, 0, 3), 0);
        Check(post != null && post.Id < 100000, "anfitrião colocou um poste");
        Check(await Until(() => gs.Data.Buildings.Any(b => b.Id >= 100000 && b.Type == BuildIds.Light) && Main.Buildings.NodeOf(gs.Data.Buildings.First(b => b.Id >= 100000).Id) != null, 30), "poste do convidado apareceu aqui (e fica no save do anfitrião)");
        await ToSignal(GetTree().CreateTimer(1.0), Timer.SignalName.Timeout);
        gs.GoblinMined(gid, k.Material, 5);
        Check(await Until(() => gs.GoblinStashCount(gid) == 0, 30), "convidado pegou o que estava no baú do goblin");
        Check(await Until(() => !gs.Data.Buildings.Any(b => b.Id >= 100000), 30), "convidado desmontou o poste: sumiu aqui também");
        // história: o anfitrião abre o portão (cena vai para o convidado); o convidado leva o molde ao Bram (cena volta para cá)
        Main.Net.StoryBeat("gate_open");
        gs.SetStory(StoryData.GateOpen);
        Check(Main.World.SealedGate.Opening, "portão aberto aqui");
        Check(await Until(() => Main.BeatsPlayed >= 1, 40), "cena vivida pelo convidado passou aqui também");
        Check(Main.StoryPlaying, "a conversa do convidado com o Bram está na tela daqui");
        // espera o convidado terminar
        await Until(() => Main.Net.Remotes.Count == 0, 40);
        Check(await Until(() => string.IsNullOrEmpty(town.Lots[1].Owner), 5), "convidado saiu: o lote dele fica vago");
        Check(Enemy.GroupSize == 1 && Mathf.IsEqualApprox(Crystal.GroupRespawnRate, 1f), "convidado saiu: dificuldade volta ao normal");
    }

    async Task RunClient()
    {
        await ToSignal(GetTree().CreateTimer(3.0), Timer.SignalName.Timeout);
        // visual do convidado (o anfitrião vai ver este boneco)
        GameState.Instance.Data.Look = new Appearance { Name = "Amigo", Skin = 3, HairStyle = 4, HairColor = 4, Shirt = 4, Pants = 3, Accent = 8, Hat = 4, Helmet = 3, Vest = true, Build = 2 };
        GameState.Instance.Data.Facade = new HouseLook { Wall = 4, Roof = 3, Trim = 2, Door = 2, Flowers = true, Banner = 2, Fence = true };
        bool joined = false;
        Main.Net.Joined += () => joined = true;
        // acha a sala do anfitrião pelo anúncio na rede e entra pelo código dela (como o jogador faria)
        var lan = new LanRooms { Name = "TestLan" };
        AddChild(lan);
        lan.Start();
        Check(lan.Listening, "escutando salas na rede");
        Check(await Until(() => lan.Rooms.Count > 0, 30), "a sala do anfitrião apareceu na lista");
        var room = lan.Rooms.FirstOrDefault();
        Check(room != null && room.Host == "Anfitriao" && room.Players == 1 && room.Max == 4 && room.Port == Port && room.Version == UpdateManager.CurrentVersion, $"lista mostra a sala de quem criou ({room?.Host} {room?.Players}/{room?.Max})");
        lan.Stop();
        Check(Main.Net.JoinCode(room?.Code ?? "") == Error.Ok, $"entrando pelo código {room?.Code}");
        Check(await Until(() => joined, 60), "entrou na partida");
        var gs = GameState.Instance;
        Check(gs.NetFollower && SaveSystem.SavePath.Contains("coop_"), "usa um save só de co-op (o de um jogador fica intacto)");
        Check(Main.Net.Remotes.Count == 1, "vê o anfitrião");
        Check(Enemy.GroupSize == 2, "aqui também é um grupo de 2");
        Check(gs.Data.Buildings.Any(b => b.Type == BuildIds.Light && b.Id < 100000) && gs.Data.Buildings.All(b => b.Queue.Count == 0), "construções do anfitrião vieram na entrada");
        Check(gs.Data.NextBuildingId >= 100000, $"ids das construções do convidado não batem com as do anfitrião ({gs.Data.NextBuildingId})");
        var town = Main.World.Town;
        Check(town.LocalSlot == 1 && town.Lots[1].Mine && town.DoorOutside == town.Lots[1].Door && town.DoorOutside != null, $"minha casa é o lote 1 ({town.LocalSlot})");
        Check(town.Lots[0].Owner == "Anfitriao" && town.Lots[0].OtherDoor != null && town.Lots[0].Door == null, $"casa do anfitrião no lote 0 ({town.Lots[0].Owner})");
        Check(Town.Contains(town.LocalOutsidePoint) && town.LocalOutsidePoint.DistanceTo(Town.LotOrigin(1)) < 7f, "saindo de casa, apareço na frente do meu lote");
        Check(gs.Data.Facade.Wall == 4, "minha fachada veio do save principal");
        var reform = gs.Data.Facade.Clone();
        reform.Wall = 5;
        gs.Data.Facade = reform;
        town.SetLot(town.LocalSlot, "Amigo", reform, true);
        Main.Net.FacadeChanged(reform);
        Check(await Until(() => gs.Data.Money == 1000, 20), $"dinheiro do anfitrião chegou ({gs.Data.Money})");
        Check(await Until(() => gs.IsUnlocked("depths"), 20), "região aberta pelo anfitrião vale aqui");
        var k = TestCrystal;
        k.Hit(1e9f, k.Center, Vector3.Up, true);
        Check(k.State != Crystal.CrystalState.Active, $"quebrou o cristal {k.Index}");
        gs.AddMoney(250); // como se tivesse vendido
        Main.Player.GlobalPosition = Main.World.SpawnPoint + new Vector3(6, 0.5f, -6);
        Check(await Until(() => gs.Data.Money == 1250, 20), $"dinheiro do grupo confirmado ({gs.Data.Money})");
        Check(await Until(() => k.State == Crystal.CrystalState.Active, 30), "cristal renasceu quando o anfitrião mandou");
        var host = Main.Net.Remotes.Values.First();
        Check(host.Visible, "o anfitrião aparece aqui");
        // inimigos
        var em = Main.World.Enemies;
        Check(em.NetFollower, "inimigos seguem o anfitrião");
        var crawler = em.Enemies.First(e => e.Def.Kind == EnemyKind.Crawler && !e.Temporary);
        Main.Player.GlobalPosition = crawler.Home + new Vector3(2.5f, 1f, 0);
        Check(await Until(() => Main.Net.EnemyStatesReceived > 5, 20), $"recebe o movimento dos inimigos ({Main.Net.EnemyStatesReceived})");
        Check(await Until(() => Main.Player.Hp < 100f, 30), $"o rastejante do anfitrião atacou este jogador (vida {Main.Player.Hp:0})");
        long killsBefore = gs.Data.DayKills; // o save de co-op do teste pode vir de uma rodada anterior
        crawler.TakeHit(1e9f, Main.Player.GlobalPosition, 0f);
        Check(await Until(() => !crawler.Alive, 15), "golpe deste jogador matou o rastejante (pelo anfitrião)");
        Check(await Until(() => Main.Net.DropsReceived > 0, 10), "fragmentos do rastejante vieram para quem matou");
        Check(gs.Data.DayKills == killsBefore + 1, $"criatura conta no placar de quem deu o golpe final ({killsBefore} → {gs.Data.DayKills})");
        Check(await Until(() => Main.Net.ScoreRows().Count == 2 && Main.Net.ScoreRows().Any(r => !r.Me && r.Name == "Anfitriao"), 20), "vê o anfitrião no placar");
        // goblins e construções
        var camp = Main.World.GoblinCamps[0];
        string gid = camp.RegionId;
        Check(GoblinCamp.NetFollower && MinerBot.NetFollower, "goblins e robôs seguem o anfitrião");
        Check(await Until(() => gs.Goblin(gid) == GameState.GoblinMood.Working, 40), "goblin contratado pelo anfitrião está contratado aqui");
        Check(await Until(() => gs.Data.Buildings.Any(b => b.Type == BuildIds.Light && b.Id < 100000), 20), "poste do anfitrião apareceu aqui");
        var hostPost = gs.Data.Buildings.First(b => b.Type == BuildIds.Light && b.Id < 100000);
        Check(Main.Buildings.NodeOf(hostPost.Id) != null, "o poste do anfitrião existe no mundo daqui");
        var myPost = Main.Buildings.Place(BuildIds.Light, Main.World.SpawnPoint + new Vector3(-3, 0, 3), 0);
        Check(myPost != null && myPost.Id >= 100000, $"convidado colocou um poste (id {myPost?.Id})");
        Check(await Until(() => Main.Net.GoblinStatesReceived > 3, 20), $"recebe a posição do goblin ({Main.Net.GoblinStatesReceived})");
        Check(await Until(() => gs.GoblinStashCount(gid) == 5, 30), "baú do goblin (cheio no anfitrião) aparece aqui");
        int free = gs.FreeSpace;
        camp.Chest.Interact(null);
        Check(await Until(() => gs.FreeSpace == free - 5, 20), $"pegou os 5 fragmentos do baú pelo anfitrião ({free} → {gs.FreeSpace})");
        Check(await Until(() => gs.GoblinStashCount(gid) == 0, 20), "baú vazio aqui também");
        Main.Buildings.Demolish(myPost.Id);
        Check(gs.Building(myPost.Id) == null, "desmontou o próprio poste");
        // história
        Main.Player.GlobalPosition = Main.World.SpawnPoint + new Vector3(0, 0.5f, 0);
        Check(await Until(() => Main.Net.StoryBeatsReceived >= 1, 40), "recebeu a cena do anfitrião");
        Check(await Until(() => Main.BeatsPlayed >= 1, 20), "a cena do portão passou aqui");
        Check(await Until(() => gs.Data.StoryStage >= StoryData.GateOpen && Main.World.SealedGate.Opening, 20), "portão aberto pelo anfitrião está aberto aqui");
        Main.Net.StoryBeat("mold");
        await ToSignal(GetTree().CreateTimer(4.0), Timer.SignalName.Timeout);
    }
}
