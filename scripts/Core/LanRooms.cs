using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace CrystalExcavator.Core;

/// <summary>
/// Escuta os anúncios de sala na rede (UDP, porta <see cref="NetManager.BeaconPort"/>). Fica ligado só enquanto a tela
/// de multijogador está aberta. Cada sala some da lista se parar de se anunciar por alguns segundos.
/// </summary>
public partial class LanRooms : Node
{
    public sealed record Room(string Ip, int Port, string Host, int Players, int Max, string Version, string Code, double SeenAt);

    readonly Dictionary<string, Room> _rooms = new();
    PacketPeerUdp _udp;
    public bool Listening => _udp != null;
    public event Action Changed;

    public IReadOnlyList<Room> Rooms => _rooms.Values.OrderBy(r => r.Host).ToList();

    public void Start()
    {
        if (_udp != null) return;
        _udp = new PacketPeerUdp();
        // dois jogos no mesmo computador: só um consegue escutar; o outro entra pelo código
        if (_udp.Bind(NetManager.BeaconPort, "*") != Error.Ok) { _udp = null; GD.Print("[Rede] não deu para escutar salas na rede"); }
    }

    public void Stop()
    {
        _udp?.Close();
        _udp = null;
        _rooms.Clear();
    }

    public override void _ExitTree() => Stop();

    public override void _Process(double delta)
    {
        if (_udp == null) return;
        double now = Time.GetTicksMsec() / 1000.0;
        bool changed = false;
        while (_udp.GetAvailablePacketCount() > 0)
        {
            var bytes = _udp.GetPacket();
            string from = _udp.GetPacketIP();
            var room = Parse(System.Text.Encoding.UTF8.GetString(bytes), from, now);
            if (room == null) continue;
            string key = room.Code + "@" + room.Port;
            // a mesma sala pode chegar por 127.0.0.1 e pela rede: fica com o endereço de rede
            if (_rooms.TryGetValue(key, out var old) && old.Ip != "127.0.0.1" && room.Ip == "127.0.0.1") room = room with { Ip = old.Ip };
            if (!_rooms.TryGetValue(key, out old) || old with { SeenAt = room.SeenAt } != room) changed = true;
            _rooms[key] = room;
        }
        foreach (var k in _rooms.Where(kv => now - kv.Value.SeenAt > 4.0).Select(kv => kv.Key).ToList()) { _rooms.Remove(k); changed = true; }
        if (changed) Changed?.Invoke();
    }

    /// <summary>Para as fotos do tour: põe uma sala na lista como se tivesse chegado o anúncio.</summary>
    public void InjectForTour(Room r) { _rooms[r.Code + "@" + r.Port] = r with { SeenAt = Time.GetTicksMsec() / 1000.0 + 3600 }; Changed?.Invoke(); }

    public static Room Parse(string msg, string from, double now)
    {
        var p = (msg ?? "").Split('|');
        if (p.Length < 7 || p[0] != NetManager.BeaconTag || string.IsNullOrEmpty(from)) return null;
        if (!int.TryParse(p[2], out int port) || !int.TryParse(p[4], out int players) || !int.TryParse(p[5], out int max)) return null;
        string host = p[3].Length > 20 ? p[3].Substring(0, 20) : p[3];
        return new Room(from, port, host, players, max, p[1], p[6], now);
    }
}
