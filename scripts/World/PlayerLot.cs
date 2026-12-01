using CrystalExcavator.Core;
using CrystalExcavator.Player;
using Godot;

namespace CrystalExcavator.World;

/// <summary>
/// Lote de jogador na vila (até 4, um por jogador do co-op). Monta a fachada da casa enxaimel com as cores
/// escolhidas pelo dono, a placa com o nome e a porta: a do próprio jogador entra em casa; a de um amigo só mostra
/// de quem é. Lote sem dono vira um terreno vago com placa.
/// </summary>
public partial class PlayerLot : Node3D
{
    public static readonly Color[] Walls = { new(0.48f, 0.32f, 0.2f), new(0.86f, 0.8f, 0.68f), new(0.62f, 0.5f, 0.38f), new(0.75f, 0.42f, 0.3f), new(0.45f, 0.55f, 0.62f), new(0.55f, 0.62f, 0.42f), new(0.9f, 0.86f, 0.6f), new(0.4f, 0.38f, 0.45f) };
    public static readonly Color[] Roofs = { new(0.35f, 0.17f, 0.13f), new(0.2f, 0.22f, 0.28f), new(0.55f, 0.25f, 0.15f), new(0.25f, 0.35f, 0.5f), new(0.3f, 0.42f, 0.25f), new(0.45f, 0.4f, 0.35f), new(0.5f, 0.2f, 0.35f), new(0.15f, 0.12f, 0.1f) };
    public static readonly Color[] Trims = { new(0.3f, 0.2f, 0.13f), new(0.15f, 0.12f, 0.1f), new(0.85f, 0.82f, 0.75f), new(0.5f, 0.28f, 0.15f), new(0.22f, 0.3f, 0.4f), new(0.6f, 0.55f, 0.45f) };
    public static readonly Color[] Doors = { new(0.48f, 0.32f, 0.2f), new(0.62f, 0.2f, 0.16f), new(0.2f, 0.38f, 0.58f), new(0.25f, 0.45f, 0.25f), new(0.85f, 0.7f, 0.25f), new(0.2f, 0.18f, 0.2f) };
    public static readonly Color[] Banners = { new(0.85f, 0.2f, 0.2f), new(0.2f, 0.45f, 0.85f), new(0.95f, 0.75f, 0.2f), new(0.3f, 0.7f, 0.35f), new(0.6f, 0.3f, 0.75f), new(0.95f, 0.95f, 0.95f), new(0.1f, 0.1f, 0.1f), new(0.95f, 0.5f, 0.15f) };

    public int Slot;
    /// <summary>A casa deste jogador (a do lote 0 fica em cima do interior da casa: não precisa de paredes sólidas).</summary>
    public bool Mine;
    public string Owner = "";
    public HouseLook Look { get; private set; }
    public HouseDoor Door { get; private set; }
    public StationBase OtherDoor { get; private set; }
    Node3D _body;

    static Color Pick(Color[] arr, int i) => arr[Mathf.Clamp(i, 0, arr.Length - 1)];
    static StandardMaterial3D Mat(Color c, float rough = 0.85f) => new() { AlbedoColor = c, Roughness = rough };

    static MeshInstance3D M(Node3D parent, Mesh mesh, Material mat, Vector3 pos, Vector3? rot = null)
    {
        var m = new MeshInstance3D { Mesh = mesh, MaterialOverride = mat, Position = pos, Rotation = rot ?? Vector3.Zero, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        parent.AddChild(m);
        return m;
    }

    /// <summary>Remonta o lote: dono (vazio = vago), fachada e se é a casa de quem joga aqui.</summary>
    public void Build(string owner, HouseLook look, bool mine, bool solid)
    {
        _body?.QueueFree();
        _body = new Node3D { Name = "Body" };
        AddChild(_body);
        Owner = owner ?? "";
        Mine = mine;
        Look = look?.Clone();
        Door = null; OtherDoor = null;
        if (string.IsNullOrEmpty(owner) && !mine) { BuildVacant(); if (IsInsideTree()) StaticBatcher.Batch(_body); return; }
        BuildHouse(_body, look ?? new HouseLook(), solid);
        var sign = new Label3D
        {
            Text = mine ? Loc.T("Sua casa") : Loc.F("Casa de {0}", owner), Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, FontSize = 52, OutlineSize = 12,
            PixelSize = 0.006f, Position = new Vector3(-4.6f, 3.2f, 1.4f), Modulate = mine ? new Color(1f, 0.85f, 0.45f) : new Color(0.75f, 0.95f, 1f),
        };
        _body.AddChild(sign);
        var doorAt = new Vector3(-3.57f, 0, 1.4f);
        if (mine)
        {
            Door = new HouseDoor { Name = "HouseDoorOutside", ToInside = true, Position = doorAt, Rotation = new Vector3(0, -Mathf.Pi / 2, 0) };
            _body.AddChild(Door);
        }
        else
        {
            OtherDoor = new FriendDoor { Owner = owner, Position = doorAt, Rotation = new Vector3(0, -Mathf.Pi / 2, 0) };
            _body.AddChild(OtherDoor);
        }
        // peças com o mesmo material viram uma malha só (o lote é remontado quando o dono muda)
        if (IsInsideTree()) StaticBatcher.Batch(_body);
    }

    void BuildVacant()
    {
        var wood = Mat(new Color(0.42f, 0.3f, 0.2f));
        var dirt = Mat(new Color(0.42f, 0.34f, 0.25f), 1f);
        M(_body, new BoxMesh { Size = new Vector3(7.2f, 0.04f, 6f) }, dirt, new Vector3(0, 0.02f, 0));
        foreach (var (a, b) in new[] { (new Vector3(-3.6f, 0, -3f), new Vector3(3.6f, 0, -3f)), (new Vector3(3.6f, 0, -3f), new Vector3(3.6f, 0, 3f)), (new Vector3(3.6f, 0, 3f), new Vector3(-3.6f, 0, 3f)) })
        {
            float len = a.DistanceTo(b);
            var mid = (a + b) / 2;
            M(_body, new BoxMesh { Size = new Vector3(0.06f, 0.08f, len) }, wood, mid + Vector3.Up * 0.6f, new Vector3(0, Mathf.Atan2(b.X - a.X, b.Z - a.Z), 0));
            for (int k = 0; k <= (int)len; k += 2) M(_body, new CylinderMesh { TopRadius = 0.06f, BottomRadius = 0.07f, Height = 0.9f, RadialSegments = 6 }, wood, a.Lerp(b, k / len) + Vector3.Up * 0.45f);
        }
        M(_body, new CylinderMesh { TopRadius = 0.06f, BottomRadius = 0.06f, Height = 1.6f, RadialSegments = 6 }, wood, new Vector3(-3.9f, 0.8f, 0));
        M(_body, new BoxMesh { Size = new Vector3(0.06f, 0.6f, 1.3f) }, wood, new Vector3(-3.9f, 1.5f, 0));
        _body.AddChild(new Label3D
        {
            Text = Loc.T("Lote vago") + "\n" + Loc.T("(para um amigo do multijogador)"), Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, FontSize = 40, OutlineSize = 10,
            PixelSize = 0.006f, Position = new Vector3(-3.9f, 2.4f, 0), Modulate = new Color(0.9f, 0.85f, 0.7f),
        });
    }

    /// <summary>Fachada da casa enxaimel (porta no lado -X), com as cores escolhidas.</summary>
    public static void BuildHouse(Node3D root, HouseLook look, bool solid)
    {
        var plank = Mat(Pick(Walls, look.Wall));
        var plankDark = Mat(Pick(Trims, look.Trim));
        var roof = Mat(Pick(Roofs, look.Roof), 0.8f);
        var door = Mat(Pick(Doors, look.Door));
        var stone = MeshFactory.RockMaterial(new Color(0.45f, 0.43f, 0.42f));
        M(root, new BoxMesh { Size = new Vector3(6.8f, 3.6f, 0.12f) }, plank, new Vector3(0, 1.75f, -2.68f));
        M(root, new BoxMesh { Size = new Vector3(6.8f, 3.6f, 0.12f) }, plank, new Vector3(0, 1.75f, 2.68f));
        M(root, new BoxMesh { Size = new Vector3(0.12f, 3.6f, 5.5f) }, plank, new Vector3(3.34f, 1.75f, 0));
        M(root, new BoxMesh { Size = new Vector3(0.12f, 3.6f, 5.5f) }, plank, new Vector3(-3.34f, 1.75f, 0));
        foreach (var (p, s) in new[] { (new Vector3(0, 0.25f, -2.72f), new Vector3(6.9f, 0.5f, 0.1f)), (new Vector3(0, 0.25f, 2.72f), new Vector3(6.9f, 0.5f, 0.1f)), (new Vector3(-3.38f, 0.25f, 0), new Vector3(0.1f, 0.5f, 5.5f)), (new Vector3(3.38f, 0.25f, 0), new Vector3(0.1f, 0.5f, 5.5f)) })
            M(root, new BoxMesh { Size = s }, stone, p);
        for (int i = 0; i < 9; i++)
        {
            M(root, new BoxMesh { Size = new Vector3(0.05f, 3.4f, 0.03f) }, plankDark, new Vector3(-3.0f + i * 0.75f, 1.85f, -2.76f));
            M(root, new BoxMesh { Size = new Vector3(0.05f, 3.4f, 0.03f) }, plankDark, new Vector3(-3.0f + i * 0.75f, 1.85f, 2.76f));
        }
        foreach (float sgn in new[] { -1f, 1f })
            M(root, new BoxMesh { Size = new Vector3(7.4f, 0.14f, 3.6f) }, roof, new Vector3(0, 4.2f, sgn * 1.55f), new Vector3(sgn * 0.55f, 0, 0));
        M(root, new CylinderMesh { TopRadius = 0.1f, BottomRadius = 0.1f, Height = 7.5f, RadialSegments = 8 }, plankDark, new Vector3(0, 5.0f, 0), new Vector3(0, 0, Mathf.Pi / 2));
        foreach (float x in new[] { -3.4f, 3.4f })
            M(root, new PrismMesh { Size = new Vector3(5.5f, 1.5f, 0.1f) }, plank, new Vector3(x, 4.3f, 0), new Vector3(0, Mathf.Pi / 2, 0));
        M(root, new BoxMesh { Size = new Vector3(0.7f, 2.2f, 0.7f) }, stone, new Vector3(2.0f, 4.8f, -1.2f));
        // porta, alpendre, lampião e janelas acesas
        var d = new Vector3(-3.42f, 0, 1.4f);
        M(root, new BoxMesh { Size = new Vector3(0.1f, 2.3f, 1.2f) }, plankDark, d + Vector3.Up * 1.15f);
        M(root, new BoxMesh { Size = new Vector3(0.06f, 2.1f, 0.95f) }, door, d + new Vector3(-0.06f, 1.05f, 0));
        M(root, new SphereMesh { Radius = 0.05f, Height = 0.1f }, Mat(new Color(0.8f, 0.65f, 0.3f), 0.3f), d + new Vector3(-0.12f, 1.0f, -0.3f));
        M(root, new BoxMesh { Size = new Vector3(1.4f, 0.16f, 2.0f) }, stone, d + new Vector3(-0.7f, 0.08f, 0));
        M(root, new BoxMesh { Size = new Vector3(1.4f, 0.08f, 2.2f) }, roof, d + new Vector3(-0.75f, 2.55f, 0), new Vector3(0, 0, 0.25f));
        var glow = new StandardMaterial3D { AlbedoColor = new Color(1f, 0.75f, 0.4f), EmissionEnabled = true, Emission = new Color(1f, 0.75f, 0.4f), EmissionEnergyMultiplier = 2f };
        M(root, new BoxMesh { Size = new Vector3(0.18f, 0.3f, 0.18f) }, glow, d + new Vector3(-0.2f, 2.0f, -0.85f));
        var win = new StandardMaterial3D { AlbedoColor = new Color(1f, 0.8f, 0.45f), EmissionEnabled = true, Emission = new Color(1f, 0.8f, 0.45f), EmissionEnergyMultiplier = 1.6f };
        M(root, new BoxMesh { Size = new Vector3(0.08f, 0.9f, 1.1f) }, plankDark, new Vector3(-3.42f, 1.9f, -1.0f));
        M(root, new BoxMesh { Size = new Vector3(0.06f, 0.75f, 0.95f) }, win, new Vector3(-3.45f, 1.9f, -1.0f));
        M(root, new BoxMesh { Size = new Vector3(1.7f, 1.2f, 0.08f) }, plankDark, new Vector3(1.2f, 1.9f, -2.78f));
        M(root, new BoxMesh { Size = new Vector3(1.55f, 1.05f, 0.06f) }, win, new Vector3(1.2f, 1.9f, -2.8f));
        // enfeites escolhidos
        if (look.Flowers)
        {
            M(root, new BoxMesh { Size = new Vector3(0.25f, 0.2f, 1.2f) }, plankDark, new Vector3(-3.55f, 1.35f, -1.0f));
            var colors = new[] { new Color(0.95f, 0.3f, 0.35f), new Color(1f, 0.85f, 0.3f), new Color(0.65f, 0.4f, 0.9f), new Color(1f, 1f, 1f) };
            for (int i = 0; i < 6; i++)
                M(root, new SphereMesh { Radius = 0.09f, Height = 0.18f, RadialSegments = 8, Rings = 4 }, Mat(colors[i % colors.Length], 0.7f), new Vector3(-3.6f, 1.52f, -1.45f + i * 0.18f));
        }
        if (look.Banner > 0)
        {
            var flag = Mat(Pick(Banners, look.Banner - 1), 0.8f);
            M(root, new CylinderMesh { TopRadius = 0.03f, BottomRadius = 0.03f, Height = 1.6f, RadialSegments = 6 }, plankDark, new Vector3(-3.5f, 3.3f, -2.3f), new Vector3(0, 0, -0.5f));
            M(root, new BoxMesh { Size = new Vector3(0.02f, 0.6f, 0.9f) }, flag, new Vector3(-3.95f, 3.75f, -2.0f), new Vector3(0, 0, -0.5f));
        }
        if (look.Fence)
        {
            var wood = Mat(Pick(Trims, look.Trim));
            foreach (float z in new[] { -2.9f, 2.9f })
            {
                M(root, new BoxMesh { Size = new Vector3(2.2f, 0.07f, 0.06f) }, wood, new Vector3(-4.6f, 0.55f, z));
                for (int k = 0; k < 4; k++) M(root, new BoxMesh { Size = new Vector3(0.08f, 0.8f, 0.08f) }, wood, new Vector3(-3.6f - k * 0.7f, 0.4f, z));
            }
        }
        if (solid)
        {
            var body = new StaticBody3D { CollisionLayer = PlayerController.WorldLayer, CollisionMask = 0 };
            body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(6.9f, 4f, 5.6f) }, Position = new Vector3(0, 2f, 0) });
            root.AddChild(body);
        }
    }
}

/// <summary>Porta da casa de um amigo: só mostra de quem é.</summary>
public partial class FriendDoor : StationBase
{
    public string Owner = "";
    public override void _Ready() => SetupBody(new Vector3(0.4f, 2.2f, 1.1f));
    public override string GetPrompt() => Loc.F("Casa de {0}", Owner);
    public override void Interact(PlayerController player) => GameState.Instance?.Notify(Loc.F("Casa de {0}", Owner), Loc.T("Só o dono entra. Que tal deixar a sua casa mais bonita que a dele?"), NotifyKind.Info);
}
