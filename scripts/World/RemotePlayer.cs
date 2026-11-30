using CrystalExcavator.Core;
using Godot;

namespace CrystalExcavator.World;

/// <summary>Outro jogador da partida: o boneco com o visual dele, o nome em cima e uma picareta na mão.</summary>
public partial class RemotePlayer : Node3D, IEnemyTarget
{
    /// <summary>Vida informada pelo próprio jogador (o anfitrião usa para os inimigos escolherem alvo).</summary>
    public float Hp { get; private set; } = 100f;
    /// <summary>Um inimigo do anfitrião acertou este amigo: o dano vai para o computador dele.</summary>
    public void TakeDamage(float amount, Vector3 from) => NetManager.Instance?.DamagePeer(PeerId, amount, from);
    public void SetHp(float hp) => Hp = hp;
    public int PeerId { get; }
    public string PlayerName { get; }
    readonly Humanoid _body;
    Vector3 _target, _from;
    float _yaw, _t = 1f;
    bool _hasState;

    public RemotePlayer(int id, string name, Appearance look)
    {
        PeerId = id;
        PlayerName = string.IsNullOrWhiteSpace(name) ? Loc.T("Escavador") : name;
        _body = new Humanoid(Look.From(look), id) { Mode = Humanoid.Pose.Idle };
        AddChild(_body);
        // picareta simples na mão direita
        var pick = new Node3D { Rotation = new Vector3(0.3f, 0, 0) };
        pick.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.018f, BottomRadius = 0.02f, Height = 0.6f, RadialSegments = 6 }, MaterialOverride = Humanoid.Mat(new Color(0.45f, 0.3f, 0.18f)), Position = new Vector3(0, -0.15f, 0.05f) });
        pick.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.36f, 0.05f, 0.05f) }, MaterialOverride = Humanoid.Mat(new Color(0.6f, 0.62f, 0.68f), 0.4f), Position = new Vector3(0, 0.14f, 0.05f) });
        _body.Hold(pick);
        AddChild(new Label3D
        {
            Text = PlayerName, Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, FontSize = 44, OutlineSize = 10, PixelSize = 0.005f,
            Position = new Vector3(0, 2.25f, 0), Modulate = new Color(0.75f, 0.95f, 1f), NoDepthTest = false,
        });
        Visible = false;
    }

    /// <summary>Estado recebido da rede (~15 por segundo): desliza até lá para não teleportar.</summary>
    public void SetState(Vector3 pos, float yaw, int anim, bool hidden = false)
    {
        _from = _hasState ? GlobalPosition : pos;
        _target = pos;
        _yaw = yaw;
        _t = 0f;
        _hasState = true;
        Visible = !hidden;
        _body.Mode = anim == 2 ? Humanoid.Pose.Work : anim == 1 ? Humanoid.Pose.Walk : Humanoid.Pose.Idle;
    }

    public override void _Process(double delta)
    {
        if (!_hasState) return;
        _t = Mathf.Min(1f, _t + (float)delta * 15f);
        GlobalPosition = _from.Lerp(_target, _t);
        Rotation = new Vector3(0, Mathf.LerpAngle(Rotation.Y, _yaw + Mathf.Pi, Mathf.Min(1f, (float)delta * 12f)), 0);
    }
}
