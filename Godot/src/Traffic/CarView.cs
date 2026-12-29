using Godot;
using SpiderBrowser.Models;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Traffic;

internal sealed partial class CarView : AnimatableBody3D
{
    private const uint StreetProps = 4;
    private const float Nearer = -0.4f;
    private readonly CarModel _model;
    private readonly MeshInstance3D _body = new() { Name = "Body" };
    private readonly MeshInstance3D _lamps = new() { Name = "Lamps" };
    private readonly MeshInstance3D[] _doors = [new() { Name = "DriverDoor", Visible = false }, new() { Name = "PassengerDoor", Visible = false }];
    private readonly (string Clip, float Time)[] _swings = [("", 0f), ("", 0f)];
    private readonly MeshInstance3D[] _cracks = [new() { Name = "NoseDamage" }, new() { Name = "TailDamage" }, new() { Name = "DriverDoorDamage" }, new() { Name = "PassengerDoorDamage" }];
    private readonly int[] _shown = [0, 0];
    private readonly MeshInstance3D[] _wheels = new MeshInstance3D[4];
    private readonly CollisionShape3D _shape = new();
    private readonly Node3D _chassis = new() { Name = "Chassis" };
    private readonly LampHolder[] _shine;
    internal static readonly List<CarView> Driving = [];
    internal bool Shines => Visible && _lamps.Visible;
    internal (Vector3 Front, Vector3 Back, float Side) Lights => _model.Lights;
    public override void _EnterTree() => Driving.Add(this);
    public override void _ExitTree() => Driving.Remove(this);
    private GameEffect? _fire;
    private readonly List<GameEffect> _beacons = [];
    private CarStyle _style;
    private (float Pitch, float Roll) _tilt = (float.NaN, 0f);
    private (float Spin, float Steer) _turn = (float.NaN, 0f);
    public CarModel Model => _model;
    public CarStyle Style => _style;
    public CarSounds? Sounds { get; private set; }
    public Transform3D Seat(int seat) => GlobalTransform * _chassis.Transform * _model.Seats[seat];
    public Transform3D Door(int seat) => GlobalTransform * _model.Doors[seat];
    public Transform3D Perch(bool bonnet) => GlobalTransform * _chassis.Transform * (bonnet ? _model.Bonnet : _model.Roof);
    public Vector3? Fire => _fire?.GlobalPosition;
    public Aabb Bounds => _model.Bounds;

    public CarView(CarModel model)
    {
        _model = model;
        SyncToPhysics = false;
        CollisionLayer = StreetProps;
        CollisionMask = 0;
        Visible = false;
        var bounds = model.Bounds;
        _shape.Shape = new BoxShape3D { Size = bounds.Size * new Vector3(0.94f, 0.9f, 0.97f) };
        _shape.Position = bounds.GetCenter();
        _shape.Disabled = true;
        AddChild(_shape);
        AddChild(_chassis);
        _chassis.AddChild(_body);
        foreach (var door in _doors) _chassis.AddChild(door);
        foreach (var layer in _cracks)
        {
            layer.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            layer.Visible = false;
            _chassis.AddChild(layer);
        }
        _lamps.Mesh = model.Lamps;
        _lamps.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        _chassis.AddChild(_lamps);
        LampHolder.Hang(_chassis, model.Thing);
        _shine = [.. _chassis.GetChildren().OfType<LampHolder>()];
        for (int i = 0; i < 4; ++i)
        {
            _wheels[i] = new MeshInstance3D { Mesh = model.Wheels[i].Mesh, Transform = model.Wheels[i].Pose };
            AddChild(_wheels[i]);
        }
        foreach (var part in (MeshInstance3D[])[_body, .. _doors, .. _wheels]) part.Layers |= PaintedLight.Casts;
    }

    private readonly Dictionary<string, Node3D> _spots = new(StringComparer.OrdinalIgnoreCase);

    public Node3D? Spot(string part)
    {
        if (_spots.TryGetValue(part, out var known)) return known;
        if (_model.Place(part) is not { } pose) return null;
        var spot = new Node3D { Name = $"At_{part}", Transform = pose };
        _chassis.AddChild(spot);
        return _spots[part] = spot;
    }

    public void Fit(CarSounds sounds)
    {
        Sounds = sounds;
        AddChild(sounds);
    }

    public void Restyle(Random random)
    {
        _coats.Clear();
        _hidden.Clear();
        (_picture, _altered) = (null, false);
        foreach (var layer in _dents.Values) layer.QueueFree();
        _dents.Clear();
        Wear(_model.RandomStyle(random));
        Sounds?.NewDriver();
    }

    private readonly Dictionary<string, Color> _coats = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _hidden = new(StringComparer.OrdinalIgnoreCase);
    private int? _picture;
    private bool _altered;

    public void Coat(string part, Color colour)
    {
        _coats[part] = colour;
        _altered = true;
    }

    public bool Hidden(string part) => _hidden.Contains(part);

    public void Hide(string part, bool hidden) => _altered |= hidden ? _hidden.Add(part) : _hidden.Remove(part);

    public void Picture(int? picture)
    {
        _altered |= _picture != picture;
        _picture = picture;
    }

    private readonly Dictionary<string, MeshInstance3D> _dents = new(StringComparer.OrdinalIgnoreCase);

    public void Dent(string part, int stage)
    {
        var material = _model.Stage(stage & 3);
        if (!_dents.TryGetValue(part, out var layer))
        {
            if (material == null || _model.Cracks(part) is not { } mesh) return;
            layer = _dents[part] = new MeshInstance3D { Name = $"{part}Dent", Mesh = mesh, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            _chassis.AddChild(layer);
        }
        (layer.MaterialOverride, layer.Visible) = (material, material != null);
    }

    private void Settle()
    {
        _altered = false;
        Wear(_hidden.Count > 0 && _model.Shown(_hidden, _picture == 1) is { } style ? style : _style);
    }

    private static readonly StringName VehiclePaint = "vehicle_paint";

    private void Dress(Mesh? mesh)
    {
        _body.Mesh = mesh;
        if (_model.IsModular)
        {
            var color = CarModel.Paint(_style);
            _body.SetInstanceShaderParameter(VehiclePaint, new Vector3(color.R, color.G, color.B));
        }
        for (int i = 0; i < _body.GetSurfaceOverrideMaterialCount(); ++i) _body.SetSurfaceOverrideMaterial(i, null);
        foreach (var film in _body.GetChildren()) film.Free();
        if (_picture is not { } picture) return;
        FilmReel.Attach(_body, false);
        FilmReel.Set(_body, picture);
    }

    public void Wear(CarStyle style)
    {
        _style = style;
        ShutDoors();
        PutOut();
        Dress(_model.Body(style, _coats));
        for (int i = 0; i < 2; ++i)
        {
            _cracks[i].Mesh = _model.Cracks(style, i == 1);
            (_cracks[2 + i].Mesh, _cracks[2 + i].Position) = _model.DoorCracks(style, i);
        }
    }

    private static readonly string[] Entering = ["CarA_GetIn_DF", "CarA_GetIn_PF"], Leaving = ["CarA_GetOut_DF", "CarA_GetOut_PF"];

    public Action<int, bool>? Opening { get; set; }
    public bool Flashes => _beacons.Count > 0;

    public void OpenDoor(int seat, bool entering)
    {
        Opening?.Invoke(seat, entering);
        if (seat > 1 || _model.Swings == null || _model.Split(_style) is not { Shell: { } shell, Leaves: { Length: 2 } leaves }) return;
        Dress(shell);
        for (int i = 0; i < 2; ++i) (_doors[i].Mesh, _doors[i].Position, _doors[i].Visible) = (leaves[i].Mesh, leaves[i].Hinge, true);
        _swings[seat] = (entering ? Entering[seat] : Leaving[seat], 0f);
    }

    private void ShutDoors()
    {
        _swings[0] = _swings[1] = ("", 0f);
        foreach (var door in _doors) door.Visible = false;
        _cracks[2].Quaternion = _cracks[3].Quaternion = Quaternion.Identity;
    }

    private void SwingDoors(float dt)
    {
        if (!_doors[0].Visible) return;
        bool moving = false;
        for (int i = 0; i < 2; ++i)
        {
            var (clip, time) = _swings[i];
            _swings[i].Time = time += dt;
            bool open = clip != "" && time < _model.Swings!.Length(clip);
            moving |= open;
            var swing = open ? _model.Swings!.At(clip, time) : default;
            _doors[i].Quaternion = _cracks[2 + i].Quaternion = !open ? Quaternion.Identity : i == 0 ? swing.Driver : swing.Passenger;
        }
        if (moving) return;
        ShutDoors();
        Dress(_model.Body(_style, _coats));
    }

    public void Ignite(GameEffect? fire, Random random)
    {
        if (fire == null || _fire != null || _model.Embers is not { } strewn) return;
        _fire = fire;
        fire.Position = _model.FirePlace + new Vector3(random.NextSingle() - 0.5f, 0f, random.NextSingle() - 0.5f) * strewn;
        AddChild(fire);
    }

    public void Beacons(IEnumerable<(GameEffect Light, Vector3 At)> lights)
    {
        foreach (var light in _beacons) light.QueueFree();
        _beacons.Clear();
        foreach (var (light, at) in lights)
        {
            (light.Position, light.Away) = (_model.PoliceGear + at, Nearer);
            _chassis.AddChild(light);
            _beacons.Add(light);
        }
    }

    private void PutOut()
    {
        _fire?.QueueFree();
        _fire = null;
        if (_beacons.Count > 0) Beacons([]);
    }

    private void ShowDamage(TrafficCar car)
    {
        for (int i = 0; i < 2; ++i)
        {
            int stage = i == 0 ? car.NoseDamage : car.TailDamage;
            if (_shown[i] == stage) continue;
            _shown[i] = stage;
            var material = _model.Stage(stage);
            foreach (var layer in i == 0 ? new[] { _cracks[0], _cracks[2], _cracks[3] } : [_cracks[1]])
            {
                layer.Visible = material != null && layer.Mesh != null;
                layer.MaterialOverride = material;
            }
        }
    }

    public void Show(TrafficCar car, float dt, bool night, bool turnWheels = true)
    {
        foreach (var lamp in _shine) lamp.Off = !car.Active || car.Parked || car.Disabled;
        if (_altered) Settle();
        if (Visible != car.Active)
        {
            Visible = car.Active;
            _shape.Disabled = !car.Active;
            if (!car.Active)
            {
                Sounds?.Silence();
                ShutDoors();
                PutOut();
            }
        }
        if (!car.Active) return;
        var forward = car.Forward;
        var place = GameSpace.ToGodot(new Transform3D(
            new Vector3(forward.Z, 0f, -forward.X), Vector3.Up, forward, car.Position));
        if (Transform != place) Transform = place;
        _lamps.Visible = night && !car.Parked && !car.Disabled;
        ShowDamage(car);
        SwingDoors(dt);
        if (_tilt != (car.Pitch, car.Roll))
        {
            _tilt = (car.Pitch, car.Roll);
            _chassis.Basis = Basis.FromEuler(new Vector3(-car.Pitch, 0f, car.Roll));
        }
        if (!turnWheels) return;
        float spin = -(car.Travelled / _model.WheelRadius) % Mathf.Tau;
        if (_turn == (spin, car.SteerAngle)) return;
        _turn = (spin, car.SteerAngle);
        var rolling = new Basis(Vector3.Right, spin);
        var steering = new Basis(Vector3.Up, -car.SteerAngle) * rolling;
        for (int i = 0; i < 4; ++i)
        {
            var (_, pose, front) = _model.Wheels[i];
            var basis = front ? steering : rolling;
            _wheels[i].Transform = new Transform3D(basis * pose.Basis, pose.Origin);
        }
    }
}
