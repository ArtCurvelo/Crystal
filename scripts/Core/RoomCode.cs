using System;
using System.Collections.Generic;
using System.Linq;

namespace CrystalExcavator.Core;

/// <summary>
/// Código da sala do multijogador: o endereço do anfitrião na rede (IPv4) e qual porta ele abriu, num código curto
/// como "K7M2-QX4A" (só letras e números fáceis de ler; O e 0, I/L e 1 valem igual). Funciona na mesma rede
/// (mesmo Wi-Fi/roteador) ou numa rede virtual como o Radmin VPN.
/// Formato: 32 bits do IP + 2 bits da porta (padrão + 0..3) + 6 bits de conferência = 40 bits = 8 caracteres.
/// </summary>
public static class RoomCode
{
    const string Alphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ"; // base32 de Crockford (sem I, L, O, U)
    public const int PortSlots = 4;

    public static string Encode(string ipv4, int port)
    {
        var parts = (ipv4 ?? "").Split('.');
        if (parts.Length != 4) return null;
        ulong ip = 0;
        foreach (var p in parts)
        {
            if (!byte.TryParse(p, out byte b)) return null;
            ip = (ip << 8) | b;
        }
        int slot = port - NetManager.DefaultPort;
        if (slot < 0 || slot >= PortSlots) return null;
        ulong data = (ip << 2) | (uint)slot;           // 34 bits
        ulong value = (data << 6) | Check(data);         // 40 bits
        var chars = new char[8];
        for (int i = 7; i >= 0; i--) { chars[i] = Alphabet[(int)(value & 31)]; value >>= 5; }
        var s = new string(chars);
        return s.Substring(0, 4) + "-" + s.Substring(4);
    }

    /// <summary>Lê um código (aceita minúsculas, espaços, traço e as letras confundíveis). Devolve false se não for válido.</summary>
    public static bool TryDecode(string code, out string ipv4, out int port)
    {
        ipv4 = null; port = 0;
        var clean = Normalize(code);
        if (clean.Length != 8) return false;
        ulong value = 0;
        foreach (char c in clean)
        {
            int v = Alphabet.IndexOf(c);
            if (v < 0) return false;
            value = (value << 5) | (uint)v;
        }
        ulong data = value >> 6;
        if ((value & 63) != Check(data)) return false;
        int slot = (int)(data & 3);
        ulong ip = data >> 2;
        ipv4 = $"{(ip >> 24) & 255}.{(ip >> 16) & 255}.{(ip >> 8) & 255}.{ip & 255}";
        port = NetManager.DefaultPort + slot;
        return true;
    }

    public static string Normalize(string code)
    {
        var sb = new System.Text.StringBuilder();
        foreach (char ch in (code ?? "").ToUpperInvariant())
        {
            char c = ch switch { 'O' => '0', 'I' => '1', 'L' => '1', _ => ch };
            if (char.IsLetterOrDigit(c)) sb.Append(c);
        }
        return sb.ToString();
    }

    /// <summary>Parece um endereço IP digitado (quem prefere o jeito antigo).</summary>
    public static bool LooksLikeIp(string s) => System.Net.IPAddress.TryParse((s ?? "").Trim(), out var a) && a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork && s.Count(c => c == '.') == 3;

    static ulong Check(ulong data)
    {
        // soma de conferência de 6 bits (pega um caractere errado ou dois trocados de lugar)
        ulong h = 0x2F;
        for (int i = 0; i < 34; i += 5) h = (h * 31 + ((data >> i) & 31) + (ulong)i) & 0xFFFF;
        return (h ^ (h >> 6) ^ (h >> 12)) & 63;
    }

    /// <summary>
    /// Endereços deste computador que servem para o código, na ordem de preferência: rede de casa (192.168, 10, 172.16–31),
    /// depois redes virtuais e o resto. Ignora o próprio computador (127.x) e endereços sem rede (169.254).
    /// </summary>
    public static List<string> LocalAddresses(IEnumerable<string> all)
    {
        static int Rank(string a)
        {
            if (a.StartsWith("192.168.")) return 0;
            if (a.StartsWith("10.")) return 1;
            var p = a.Split('.');
            if (p[0] == "172" && int.TryParse(p[1], out int b) && b >= 16 && b <= 31) return 2;
            return 3;
        }
        return all.Where(a => a.Count(c => c == '.') == 3 && !a.Contains(':') && !a.StartsWith("127.") && !a.StartsWith("169.254."))
                  .Distinct().OrderBy(Rank).ToList();
    }
}
