namespace CrystalExcavator.Core;

/// <summary>
/// Versão gravada no próprio código (a .dll). O publish_update.sh troca este número junto com o do project.godot.
/// Se o arquivo de dados (.pck) for de uma versão e o código de outra, a atualização ficou pela metade
/// (a .dll não foi trocada) e o atualizador baixa tudo de novo para consertar.
/// </summary>
public static class BuildInfo
{
    public const string CodeVersion = "0.39.0";
}
