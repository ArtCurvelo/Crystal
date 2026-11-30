using System;
using System.Collections.Generic;
using CrystalExcavator.Core;
using CrystalExcavator.World;
using Godot;

namespace CrystalExcavator.UI;

/// <summary>
/// Visual da casa (fachada na vila): cores da parede, telhado, madeira e porta, floreira, bandeira e cerquinha,
/// com prévia 3D girando. No co-op os amigos veem a sua casa como ficou aqui.
/// </summary>
public partial class HouseLookScreen : ModalScreen
{
    HouseLook _h = new();
    Action<HouseLook> _done;
    Node3D _stage, _house;
    readonly List<(Label value, ColorRect swatch, Func<string> text, Func<Color?> color)> _rows = new();
    float _spin;

    public HouseLook Current => _h;

    public override void _Ready()
    {
        BuildFrame("SUA CASA", new Vector2(1000, 600), UiTheme.Gold);
        Layer = 35;
        var cols = new HBoxContainer();
        cols.AddThemeConstantOverride("separation", 18);
        Body.AddChild(cols);

        var vpc = new SubViewportContainer { Stretch = true, CustomMinimumSize = new Vector2(440, 460) };
        cols.AddChild(vpc);
        var vp = new SubViewport { OwnWorld3D = true, Size = new Vector2I(440, 460), Msaa3D = Viewport.Msaa.Msaa2X };
        vpc.AddChild(vp);
        _stage = new Node3D();
        vp.AddChild(_stage);
        vp.AddChild(new WorldEnvironment
        {
            Environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = new Color(0.45f, 0.62f, 0.8f),
                AmbientLightSource = Godot.Environment.AmbientSource.Color, AmbientLightColor = new Color(0.7f, 0.72f, 0.78f), AmbientLightEnergy = 0.8f,
            },
        });
        var sun = new DirectionalLight3D { LightEnergy = 1.3f, LightColor = new Color(1f, 0.95f, 0.85f) };
        vp.AddChild(sun);
        sun.LookAtFromPosition(new Vector3(-4, 6, 3), Vector3.Zero, Vector3.Up);
        var grass = new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 7.5f, BottomRadius = 7.5f, Height = 0.1f, RadialSegments = 40 }, Position = new Vector3(0, -0.05f, 0) };
        grass.MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.36f, 0.5f, 0.22f), Roughness = 0.95f };
        vp.AddChild(grass);
        var cam = new Camera3D { Fov = 40f, Current = true };
        vp.AddChild(cam);
        cam.LookAtFromPosition(new Vector3(-11.5f, 5.5f, 7f), new Vector3(0, 2.0f, 0), Vector3.Up);

        var right = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        right.AddThemeConstantOverride("separation", 6);
        cols.AddChild(right);
        var hint = UiTheme.Label("Escolha as cores e os enfeites da sua casa na vila. No multijogador os amigos veem como ficou.", 16, UiTheme.Muted);
        hint.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        right.AddChild(hint);
        string[] yn = { "Não", "Sim" };
        Row(right, "Parede", () => _h.Wall, v => _h.Wall = v, PlayerLot.Walls.Length, () => PlayerLot.Walls[_h.Wall]);
        Row(right, "Telhado", () => _h.Roof, v => _h.Roof = v, PlayerLot.Roofs.Length, () => PlayerLot.Roofs[_h.Roof]);
        Row(right, "Madeira", () => _h.Trim, v => _h.Trim = v, PlayerLot.Trims.Length, () => PlayerLot.Trims[_h.Trim]);
        Row(right, "Porta", () => _h.Door, v => _h.Door = v, PlayerLot.Doors.Length, () => PlayerLot.Doors[_h.Door]);
        Row(right, "Floreira", () => _h.Flowers ? 1 : 0, v => _h.Flowers = v == 1, 2, null, i => yn[i]);
        Row(right, "Bandeira", () => _h.Banner, v => _h.Banner = v, PlayerLot.Banners.Length + 1, () => _h.Banner > 0 ? PlayerLot.Banners[_h.Banner - 1] : null, i => i == 0 ? "Nenhuma" : null);
        Row(right, "Cerquinha", () => _h.Fence ? 1 : 0, v => _h.Fence = v == 1, 2, null, i => yn[i]);

        var foot = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.End };
        foot.AddThemeConstantOverride("separation", 10);
        Body.AddChild(foot);
        foot.AddChild(UiTheme.Button("Aleatório", Randomize, 170, 18));
        foot.AddChild(UiTheme.Button("Cancelar", Close, 160, 18));
        var ok = UiTheme.Button("Confirmar", Confirm, 220, 20);
        ok.AddThemeColorOverride("font_color", UiTheme.Success);
        foot.AddChild(ok);
    }

    void Row(VBoxContainer list, string label, Func<int> get, Action<int> set, int count, Func<Color?> color, Func<int, string> name = null)
    {
        var h = new HBoxContainer();
        h.AddThemeConstantOverride("separation", 8);
        list.AddChild(h);
        var l = UiTheme.Label(label, 17, UiTheme.Text);
        l.CustomMinimumSize = new Vector2(130, 0);
        h.AddChild(l);
        h.AddChild(UiTheme.Button("◀", () => { set((get() - 1 + count) % count); Changed(); }, 46, 16));
        var sw = new ColorRect { CustomMinimumSize = new Vector2(26, 26), Color = new Color(0, 0, 0, 0), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        h.AddChild(sw);
        var v = UiTheme.Label("", 16, UiTheme.Text, false, HorizontalAlignment.Center);
        v.CustomMinimumSize = new Vector2(150, 0);
        h.AddChild(v);
        h.AddChild(UiTheme.Button("▶", () => { set((get() + 1) % count); Changed(); }, 46, 16));
        _rows.Add((v, sw, () => name?.Invoke(get()) is { } n ? Loc.T(n) : Loc.F("{0} de {1}", get() + 1, count), color));
    }

    public void Edit(HouseLook current, Action<HouseLook> done)
    {
        _h = (current ?? new HouseLook()).Clone();
        _done = done;
        Open();
    }

    public override void Refresh() => Changed();

    void Changed()
    {
        foreach (var (value, swatch, text, color) in _rows)
        {
            value.Text = text();
            swatch.Color = color?.Invoke() ?? new Color(0, 0, 0, 0);
        }
        _house?.QueueFree();
        _house = new Node3D();
        _stage.AddChild(_house);
        PlayerLot.BuildHouse(_house, _h, false);
    }

    void Randomize()
    {
        var r = new Random((int)(Time.GetTicksUsec() & 0x7fffffff));
        _h.Wall = r.Next(PlayerLot.Walls.Length); _h.Roof = r.Next(PlayerLot.Roofs.Length); _h.Trim = r.Next(PlayerLot.Trims.Length); _h.Door = r.Next(PlayerLot.Doors.Length);
        _h.Flowers = r.NextDouble() < 0.6; _h.Banner = r.Next(PlayerLot.Banners.Length + 1); _h.Fence = r.NextDouble() < 0.5;
        Changed();
    }

    void Confirm()
    {
        var done = _done;
        _done = null;
        CloseSilently();
        done?.Invoke(_h.Clone());
        Audio.AudioManager.Instance?.Play("unlock", -6f);
    }

    public override void _Process(double delta)
    {
        if (!Visible) return;
        _spin += (float)delta * 0.5f;
        _stage.Rotation = new Vector3(0, Mathf.Sin(_spin) * 0.6f, 0);
    }
}
