using System;
using System.Collections.Generic;
using CrystalExcavator.Core;
using CrystalExcavator.World;
using Godot;

namespace CrystalExcavator.UI;

/// <summary>
/// Criação/edição do escavador: nome, pele, cabelo, barba, roupas, chapéu ou capacete, altura e porte, com prévia 3D
/// girando. Abre no jogo novo (depois da HQ) e pelo painel da casa. No co-op é o visual que os amigos veem.
/// </summary>
public partial class CharacterScreen : ModalScreen
{
    Appearance _a = new();
    Action<Appearance> _done;
    SubViewport _vp;
    Node3D _stage;
    Humanoid _doll;
    LineEdit _name;
    Label _title;
    Button _cancel, _confirm;
    readonly List<(Label value, ColorRect swatch, Func<string> text, Func<Color?> color)> _rows = new();
    float _spin;
    bool _isNew;

    public bool IsEditing => Visible;
    public Appearance Current => _a;

    public override void _Ready()
    {
        BuildFrame("SEU ESCAVADOR", new Vector2(1000, 640), UiTheme.Cyan);
        Layer = 35;
        var cols = new HBoxContainer();
        cols.AddThemeConstantOverride("separation", 18);
        Body.AddChild(cols);

        // prévia 3D
        var vpc = new SubViewportContainer { Stretch = true, CustomMinimumSize = new Vector2(380, 500) };
        cols.AddChild(vpc);
        _vp = new SubViewport { OwnWorld3D = true, Size = new Vector2I(380, 500), Msaa3D = Viewport.Msaa.Msaa2X, TransparentBg = false };
        vpc.AddChild(_vp);
        _stage = new Node3D();
        _vp.AddChild(_stage);
        var env = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = new Color(0.06f, 0.08f, 0.13f),
            AmbientLightSource = Godot.Environment.AmbientSource.Color, AmbientLightColor = new Color(0.55f, 0.6f, 0.7f), AmbientLightEnergy = 0.9f,
        };
        _vp.AddChild(new WorldEnvironment { Environment = env });
        var key = new DirectionalLight3D { LightEnergy = 1.3f, LightColor = new Color(1f, 0.95f, 0.88f) };
        _vp.AddChild(key);
        key.LookAtFromPosition(new Vector3(2, 3, 3), Vector3.Zero, Vector3.Up);
        _vp.AddChild(new OmniLight3D { Position = new Vector3(-1.5f, 1.6f, -1.2f), LightColor = new Color(0.4f, 0.85f, 1f), LightEnergy = 1.4f, OmniRange = 5f });
        var floor = new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.8f, BottomRadius = 0.85f, Height = 0.06f, RadialSegments = 32 }, Position = new Vector3(0, -0.03f, 0) };
        floor.MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.16f, 0.18f, 0.24f), Roughness = 0.8f };
        _vp.AddChild(floor);
        var cam = new Camera3D { Fov = 32f, Current = true };
        _vp.AddChild(cam);
        cam.LookAtFromPosition(new Vector3(0, 1.2f, 4.2f), new Vector3(0, 0.93f, 0), Vector3.Up);

        // opções
        var right = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        right.AddThemeConstantOverride("separation", 4);
        cols.AddChild(right);
        _title = UiTheme.Label("", 16, UiTheme.Muted);
        _title.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        right.AddChild(_title);
        var nameRow = new HBoxContainer();
        nameRow.AddThemeConstantOverride("separation", 10);
        right.AddChild(nameRow);
        var nl = UiTheme.Label("Nome", 17, UiTheme.Text);
        nl.CustomMinimumSize = new Vector2(150, 0);
        nameRow.AddChild(nl);
        _name = new LineEdit { MaxLength = 20, PlaceholderText = Loc.T("Escavador"), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _name.TextChanged += t => _a.Name = t;
        nameRow.AddChild(_name);

        var scroll = new ScrollContainer { CustomMinimumSize = new Vector2(0, 400), HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, FollowFocus = true, SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        right.AddChild(scroll);
        var list = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        list.AddThemeConstantOverride("separation", 4);
        scroll.AddChild(list);

        string[] hairs = { "Curto", "Comprido", "Coque", "Careca", "Rabo de cavalo" };
        string[] hats = { "Nenhum", "Chapéu de palha", "Gorro de lã", "Boné de ferreiro", "Capacete de minerador" };
        string[] sizes = { "Baixo", "Médio", "Alto" };
        string[] builds = { "Magro", "Médio", "Forte" };
        Row(list, "Pele", () => _a.Skin, v => _a.Skin = v, Look.Skins.Length, () => Look.Skins[_a.Skin]);
        Row(list, "Cabelo", () => _a.HairStyle, v => _a.HairStyle = v, hairs.Length, null, i => hairs[i]);
        Row(list, "Cor do cabelo", () => _a.HairColor, v => _a.HairColor = v, Look.Hairs.Length, () => Look.Hairs[_a.HairColor]);
        Toggle(list, "Barba", () => _a.Beard, v => _a.Beard = v);
        Row(list, "Camisa", () => _a.Shirt, v => _a.Shirt = v, Look.Cloth.Length, () => Look.Cloth[_a.Shirt]);
        Row(list, "Calça", () => _a.Pants, v => _a.Pants = v, Look.Pantses.Length, () => Look.Pantses[_a.Pants]);
        Row(list, "Detalhes", () => _a.Accent, v => _a.Accent = v, Look.Cloth.Length, () => Look.Cloth[_a.Accent]);
        Toggle(list, "Colete", () => _a.Vest, v => _a.Vest = v);
        Toggle(list, "Avental", () => _a.Apron, v => _a.Apron = v);
        Toggle(list, "Saia", () => _a.Skirt, v => _a.Skirt = v);
        Row(list, "Chapéu", () => _a.Hat, v => _a.Hat = v, hats.Length, null, i => hats[i]);
        Row(list, "Cor do capacete", () => _a.Helmet, v => _a.Helmet = v, Look.Helmets.Length, () => Look.Helmets[_a.Helmet]);
        Row(list, "Altura", () => _a.Height, v => _a.Height = v, 3, null, i => sizes[i]);
        Row(list, "Porte", () => _a.Build, v => _a.Build = v, 3, null, i => builds[i]);

        var foot = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.End };
        foot.AddThemeConstantOverride("separation", 10);
        Body.AddChild(foot);
        foot.AddChild(UiTheme.Button("Aleatório", Randomize, 170, 18));
        _cancel = UiTheme.Button("Cancelar", Close, 160, 18);
        foot.AddChild(_cancel);
        _confirm = UiTheme.Button("Confirmar", Confirm, 220, 20);
        _confirm.AddThemeColorOverride("font_color", UiTheme.Success);
        foot.AddChild(_confirm);
    }

    void Row(VBoxContainer list, string label, Func<int> get, Action<int> set, int count, Func<Color> color, Func<int, string> name = null)
    {
        var h = new HBoxContainer();
        h.AddThemeConstantOverride("separation", 8);
        list.AddChild(h);
        var l = UiTheme.Label(label, 17, UiTheme.Text);
        l.CustomMinimumSize = new Vector2(150, 0);
        h.AddChild(l);
        h.AddChild(UiTheme.Button("◀", () => { set((get() - 1 + count) % count); Changed(); }, 46, 16));
        // a amostra ocupa o lugar mesmo sem cor (as setas ficam alinhadas em todas as linhas)
        var sw = new ColorRect { CustomMinimumSize = new Vector2(26, 26), Color = new Color(0, 0, 0, 0), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        h.AddChild(sw);
        var v = UiTheme.Label("", 16, UiTheme.Text, false, HorizontalAlignment.Center);
        v.CustomMinimumSize = new Vector2(190, 0);
        h.AddChild(v);
        h.AddChild(UiTheme.Button("▶", () => { set((get() + 1) % count); Changed(); }, 46, 16));
        _rows.Add((v, sw, () => name != null ? Loc.T(name(get())) : Loc.F("{0} de {1}", get() + 1, count), color == null ? null : () => color()));
    }

    void Toggle(VBoxContainer list, string label, Func<bool> get, Action<bool> set)
    {
        string[] yn = { "Não", "Sim" };
        Row(list, label, () => get() ? 1 : 0, v => set(v == 1), 2, null, i => yn[i]);
    }

    /// <summary>Abre para criar (jogo novo) ou editar o visual.</summary>
    public void Edit(Appearance current, bool isNew, Action<Appearance> done)
    {
        _a = (current ?? new Appearance()).Clone();
        _isNew = isNew;
        _done = done;
        Open();
    }

    public override void Refresh()
    {
        _name.Text = _a.Name;
        _cancel.Visible = !_isNew;
        _title.Text = _isNew ? Loc.T("Crie o seu escavador. Dá para mudar depois no painel da casa.") : Loc.T("Mude o visual do seu escavador.");
        Changed();
        _confirm.CallDeferred(Control.MethodName.GrabFocus);
    }

    void Changed()
    {
        foreach (var (value, swatch, text, color) in _rows)
        {
            value.Text = text();
            if (color != null) swatch.Color = color() ?? Colors.White;
        }
        _doll?.QueueFree();
        _doll = new Humanoid(Look.From(_a), 7) { Mode = Humanoid.Pose.Idle };
        _stage.AddChild(_doll);
    }

    void Randomize()
    {
        var r = new Random((int)(Time.GetTicksUsec() & 0x7fffffff));
        _a.Skin = r.Next(Look.Skins.Length); _a.HairStyle = r.Next(5); _a.HairColor = r.Next(Look.Hairs.Length); _a.Beard = r.NextDouble() < 0.4;
        _a.Shirt = r.Next(Look.Cloth.Length); _a.Pants = r.Next(Look.Pantses.Length); _a.Accent = r.Next(Look.Cloth.Length);
        _a.Vest = r.NextDouble() < 0.3; _a.Apron = r.NextDouble() < 0.2; _a.Skirt = r.NextDouble() < 0.3;
        _a.Hat = r.NextDouble() < 0.6 ? 4 : r.Next(4); _a.Helmet = r.Next(Look.Helmets.Length); _a.Height = r.Next(3); _a.Build = r.Next(3);
        Changed();
    }

    void Confirm()
    {
        _a.Name = _name.Text;
        _a.Sanitize();
        var done = _done;
        _done = null;
        CloseSilently();
        done?.Invoke(_a.Clone());
        Audio.AudioManager.Instance?.Play("unlock", -6f);
    }

    /// <summary>Esc/B: no jogo novo não dá para pular a criação (confirma o que estiver); editando, cancela.</summary>
    public void Cancel()
    {
        if (_isNew) return;
        Close();
    }

    public override void _Process(double delta)
    {
        if (!Visible) return;
        _spin += (float)delta * 0.6f;
        _stage.Rotation = new Vector3(0, Mathf.Sin(_spin) * 0.9f, 0);
    }
}
