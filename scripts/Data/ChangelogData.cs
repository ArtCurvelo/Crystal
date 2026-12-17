using System.Collections.Generic;

namespace CrystalExcavator.Data;

/// <summary>Uma versão no jornal de atualizações: o que mais importa para quem joga (poucas linhas).</summary>
public sealed record ChangelogEntry(string Version, string Date, string Title, string[] Highlights);

/// <summary>
/// Jornal de atualizações (botão "Novidades" no menu inicial). A versão mais nova fica em cima.
/// Ao publicar uma versão, acrescente a entrada dela AQUI (com o número que o publish_update.sh vai gerar).
/// </summary>
public static class ChangelogData
{
    public static readonly List<ChangelogEntry> All = new()
    {
        new("0.40.0", "17/12/2026", "Salas com código", new[]
        {
            "Multijogador mais simples: \"Criar sala\" gera um código curto (ex.: K7M2-QX4A) para passar aos amigos. Sem digitar IP nem porta.",
            "Quem vai entrar vê sozinho as salas da mesma rede (mesmo Wi-Fi ou roteador) numa lista, e é só clicar; ou digita o código.",
            "Na partida, segure TAB para ver o código da sala de novo.",
        }),
        new("0.39.0", "01/12/2026", "Atualizações que não ficam pela metade", new[]
        {
            "Corrigido: em alguns computadores a atualização trocava só os dados e o jogo ficava sem os botões e as novidades novas.",
            "Se isso acontecer de novo, o jogo percebe sozinho e oferece consertar.",
            "O jornal de Novidades agora também está em inglês e espanhol; vila um pouco mais leve.",
        }),
        new("0.38.0", "30/11/2026", "Equilíbrio para grupo", new[]
        {
            "No multijogador, as criaturas ficam mais resistentes com mais gente: +50% de vida por amigo (Guardiões e Mestre Corvo +75%).",
            "Os depósitos renascem mais rápido com o grupo maior (+50% por amigo), para ter minério para todos.",
            "Quando alguém sai, tudo se ajusta na hora, sem a barra de vida pular.",
        }),
        new("0.37.0", "30/11/2026", "Placar do dia", new[]
        {
            "No multijogador, segure TAB para ver o placar do dia: Lúmens ganhos, depósitos quebrados, fragmentos e criaturas de cada um, e o total do grupo.",
            "Sem disputa: ★ marca quem mais fez cada coisa hoje. O placar aparece sozinho quando o dia acaba.",
            "A criatura conta para quem deu o golpe final.",
        }),
        new("0.36.0", "30/11/2026", "A história é do grupo", new[]
        {
            "No multijogador, quando alguém vive uma cena da história (conversas com o Velho Bram, o Mestre Corvo, as HQs), os amigos assistem a mesma cena.",
            "A cena espera você terminar o que está fazendo; nas Profundezas, só as do Corvo passam na hora.",
            "Portão da Catedral e Semente no monumento aparecem para todos quando alguém do grupo chega lá.",
        }),
        new("0.35.0", "30/11/2026", "Goblins e construções do grupo", new[]
        {
            "No multijogador, postes, esteiras, funis, cordas, drones e robôs são do grupo: o que um constrói ou desmonta aparece para todos e fica no jogo salvo do anfitrião.",
            "Os goblins também são do grupo: quem contratar, pagar ou melhorar vale para todos, e vocês veem o goblin trabalhando.",
            "Qualquer um pode esvaziar o baú do goblin; os fragmentos vão para a mochila de quem pegou.",
        }),
        new("0.34.0", "30/11/2026", "Quatro casas na vila", new[]
        {
            "A vila cresceu: além da sua casa, há três lotes para os amigos do multijogador, cada um com a casa do dono e o nome na placa.",
            "Painel da casa → Visual da casa: escolha as cores da parede, do telhado, da madeira e da porta, floreira, bandeira e cerquinha.",
            "Os amigos veem a sua casa como você deixou; quem volta para a mesma partida ganha o mesmo lote.",
        }),
        new("0.33.0", "30/11/2026", "Lutem juntos nas Profundezas", new[]
        {
            "No multijogador, os inimigos agora são os mesmos para todos: vocês veem os mesmos monstros, eles atacam quem estiver mais perto e os golpes de qualquer um valem.",
            "Quem dá o golpe final recebe os fragmentos; projéteis e crias do chefão aparecem para todos.",
            "O Mestre Corvo acorda quando qualquer um do grupo termina a conversa de chegada.",
        }),
        new("0.32.0", "30/11/2026", "Multijogador (por IP)", new[]
        {
            "Botão Multijogador no menu: crie a partida com o seu jogo salvo ou entre na de um amigo pelo IP (até 4 jogadores).",
            "Dinheiro, regiões e história são do grupo; mochila, melhorias e habilidades são de cada um.",
            "Vocês se veem com o visual escolhido e o nome em cima; depósitos quebrados e o dia são os mesmos para todos.",
            "Primeira versão: goblins, construções e cenas da história ainda acontecem só para quem está lá.",
        }),
        new("0.31.0", "30/11/2026", "Crie o seu escavador", new[]
        {
            "Ao começar um jogo novo você cria o seu personagem: nome, pele, cabelo, barba, roupas, chapéu ou capacete, altura e porte.",
            "Dá para mudar o visual quando quiser pelo painel da casa (Visual do personagem).",
            "Primeira etapa do multiplayer: é o visual que os seus amigos vão ver.",
        }),
        new("0.30.0", "29/11/2026", "Jornal de atualizações", new[]
        {
            "Botão Novidades no canto inferior direito do menu: mostra o que mudou em cada versão.",
            "O aviso de atualização ficou mais curto; o que mudou aparece aqui depois de atualizar.",
        }),
        new("0.29.4", "29/11/2026", "Transições sem travar", new[]
        {
            "A primeira entrada na vila, na casa, na mina e nas Profundezas não para mais a tela por 2 segundos.",
            "Os gráficos de cada lugar são preparados na tela de carregamento, sem deixar a abertura mais lenta.",
        }),
        new("0.29.3", "29/11/2026", "Relatório de desempenho", new[]
        {
            "O jogo grava relatorio_desempenho.txt com o FPS e os tempos do processador e da placa de vídeo em cada lugar.",
        }),
        new("0.29.2", "29/11/2026", "Correção de memória", new[]
        {
            "A versão 0.29.1 usava mais de 1 GB de memória a mais por causa dos depósitos de minério: corrigido.",
            "Menos memória de vídeo que antes e sem os pequenos engasgos do marcador de objetivo.",
        }),
        new("0.29.1", "28/11/2026", "O jogo abre mais rápido", new[]
        {
            "O mundo é montado em menos da metade do tempo, com o mesmo mapa.",
            "Profundezas mais leves: os inimigos gastam bem menos processador.",
        }),
        new("0.29.0", "28/11/2026", "Missões com prazo", new[]
        {
            "Aceite uma missão no quadro da vila, siga a seta na mina e entregue antes de dormir.",
            "Quem falha paga multa à Guilda; sem dinheiro, vira dívida.",
            "Menos travadas, vila mais leve e qualidade Baixa ~30% mais rápida.",
            "A lista de melhorias da casa agora rola.",
        }),
        new("0.28.2", "26/11/2026", "Mapa", new[]
        {
            "Tecla M (Back no controle): mapa só com as partes das cavernas que você já explorou.",
            "Mostra você, entrada, saída, acampamento, câmaras de minério e a porcentagem explorada.",
        }),
        new("0.28.1", "23/11/2026", "Notebooks com vídeo integrado", new[]
        {
            "Rocha mais leve na qualidade Baixa (+20% de FPS).",
            "A resolução dinâmica volta a funcionar e desce até 50% na Baixa.",
            "F3 mostra o renderizador, a qualidade e os tempos de processador e placa de vídeo.",
        }),
        new("0.28.0", "23/11/2026", "Ato 3 completo", new[]
        {
            "Profundezas 2 a 6: Fornalha Abandonada, Raízes do Coração, Poço dos Acorrentados, Ninho de Lúmen Bruto e Trono de Corvo.",
            "Novos inimigos, Guardiões e o chefão Mestre Corvo; o final com a Semente do Povo Lúmen.",
            "Forja por combinação: arma com 2 a 3 minérios, armadura com 3 a 5.",
            "HQs animadas.",
        }),
        new("0.27.0", "23/11/2026", "As Profundezas Proibidas", new[]
        {
            "Atrás do portão selado: as Galerias Esquecidas, com minérios novos e inimigos.",
            "Forje espadas e martelos na vila e troque entre ferramenta e arma com X.",
        }),
        new("0.26.0", "23/11/2026", "Vila viva e o segredo do Bram", new[]
        {
            "Moradores andando, feira, poço, casas novas e animais.",
            "12 diários de escravos escondidos nas câmaras secretas da mina.",
            "Ato 2: depois do Coração, o Velho Bram tem um segredo para contar.",
        }),
        new("0.25.0", "22/11/2026", "Forja do ferreiro", new[]
        {
            "Forje capacete, luvas, botas e bolsa e conserte a sua ferramenta.",
            "História de abertura em quadrinhos ao começar um jogo novo.",
        }),
        new("0.24.0", "22/11/2026", "Vila dos Ferreiros", new[]
        {
            "O elevador da mina chega a uma vila com a sua casa, o ferreiro e o Quadro de Encomendas.",
            "Céu de dia e de noite na vila.",
        }),
        new("0.22.0", "22/11/2026", "Resistência das picaretas", new[]
        {
            "Cada minério gasta a ferramenta conforme a raridade.",
            "Grande otimização de desempenho.",
        }),
        new("0.15.0", "21/11/2026", "Visual novo", new[]
        {
            "HUD mais limpo, a moeda passou a se chamar Lúmens, fonte, ícones e logo novos.",
        }),
        new("0.13.0", "21/11/2026", "Mineração por clique", new[]
        {
            "Cada clique é um golpe; o ramo Técnica da árvore libera golpe triplo e mineração contínua.",
        }),
        new("0.12.0", "21/11/2026", "Ferramentas e árvore de habilidades", new[]
        {
            "Ferramentas com durabilidade, da picareta de madeira ao laser.",
            "Árvore de habilidades com 7 ramos; minérios raros só nas partes fundas.",
        }),
        new("0.11.0", "19/11/2026", "Funciona em mais computadores", new[]
        {
            "O jogo escolhe sozinho o melhor renderizador para cada computador.",
        }),
        new("0.8.0", "18/11/2026", "Mapa colossal", new[]
        {
            "Jardim Fúngico e Catedral de Cristal; poços com cordas; reflexos e água nova.",
        }),
        new("0.6.0", "18/11/2026", "Controle e idiomas", new[]
        {
            "Controle em todos os menus, remapeamento de teclas, inglês e espanhol, acessibilidade.",
        }),
        new("0.4.0", "18/11/2026", "Visual novo e mapa gigante", new[]
        {
            "Cavernas escuras com lanterna no capacete e minérios cheios de luz.",
        }),
    };

    public static ChangelogEntry Latest => All[0];

    /// <summary>Compara versões "0.29.4" (true se a for mais nova que b).</summary>
    public static bool Newer(string a, string b)
    {
        var pa = (a ?? "0").Split('.'); var pb = (b ?? "0").Split('.');
        for (int i = 0; i < 3; i++)
        {
            int x = i < pa.Length && int.TryParse(pa[i], out var va) ? va : 0;
            int y = i < pb.Length && int.TryParse(pb[i], out var vb) ? vb : 0;
            if (x != y) return x > y;
        }
        return false;
    }
}
