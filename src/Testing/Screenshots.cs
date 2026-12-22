using System.Linq;
using System.Threading.Tasks;
using Godot;
using SoldAsSeen.Driving;
using SoldAsSeen.Vehicles;
using SoldAsSeen.World;
using Environment = Godot.Environment;

namespace SoldAsSeen.Testing;

/// <summary>
/// Stages a few moments and saves pictures of them.
///   godot --fixed-fps 60 -- --screenshots=/some/folder [--shots=start,valley,sawmill,ash,cruiser]
/// </summary>
public partial class Screenshots : Node
{
    private readonly Game _game = null!;
    private readonly string _folder = ".";
    private readonly string[]? _wanted;

    public Screenshots() { }
    public Screenshots(Game game, string[] args)
    {
        _game = game;
        _folder = args.First(a => a.StartsWith("--screenshots")).Split('=', 2).ElementAtOrDefault(1) ?? ".";
        _wanted = args.FirstOrDefault(a => a.StartsWith("--shots="))?.Split('=', 2)[1].Split(',');
    }

    public override async void _Ready()
    {
        Camera3D chase = GetViewport().GetCamera3D();
        _game.EnemyDriver.ProcessMode = ProcessModeEnum.Disabled;
        await Frames(50);
        await Save("start");

        // Its own environment, so no fog: this one is a map.
        var clear = new Environment { BackgroundMode = Environment.BGMode.Color, BackgroundColor = new Color(0.6f, 0.65f, 0.7f), AmbientLightSource = Environment.AmbientSource.Color, AmbientLightColor = Colors.White, AmbientLightEnergy = 0.6f };
        var overhead = new Camera3D { Far = 900, Position = new Vector3(0, 300, 210), Environment = clear };
        AddChild(overhead);
        overhead.LookAt(new Vector3(0, 0, 15));
        overhead.Current = true;
        await Save("valley");

        Vector2 mill = Valley.MillCentre;
        Place(_game.Player, mill + new Vector2(-6, 14), new Vector2(0.15f, -1));
        Place(_game.Enemy, mill + new Vector2(0, -12), new Vector2(1, -0.2f));
        chase.Set("current", true);
        _game.Player.Controls = new Controls(0, 0, true, true);
        await Frames(40);
        await Save("sawmill");

        _game.Ash.Begin(immediately: true);
        _game.Player.SirenOn = true;
        await Frames(50);
        await Save("ash");

        var side = new Camera3D { Position = _game.Player.GlobalPosition + new Vector3(5, 1.6f, -5) };
        AddChild(side);
        side.LookAt(_game.Player.GlobalPosition + Vector3.Up * 0.4f);
        side.Current = true;
        await Frames(10);
        await Save("cruiser");
        GetTree().Quit();
    }

    private void Place(Vehicle car, Vector2 at, Vector2 facing)
    {
        car.GlobalTransform = new Transform3D(Basis.LookingAt(new Vector3(facing.X, 0, facing.Y).Normalized()), _game.Valley.OnGround(at, 0.9f));
        car.LinearVelocity = car.AngularVelocity = Vector3.Zero;
        car.ResetPhysicsInterpolation();
    }

    /// <summary>Let time pass without drawing it, which matters on a machine with no GPU.</summary>
    private async Task Frames(int count)
    {
        RenderingServer.RenderLoopEnabled = false;
        for (int i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        RenderingServer.RenderLoopEnabled = true;
    }

    private async Task Save(string name)
    {
        if (_wanted is not null && !_wanted.Contains(name)) return;
        for (int i = 0; i < 3; i++) await ToSignal(RenderingServer.Singleton, RenderingServerInstance.SignalName.FramePostDraw);
        Error error = GetViewport().GetTexture().GetImage().SavePng($"{_folder}/{name}.png");
        GD.Print($"{name}: {error}");
    }
}
