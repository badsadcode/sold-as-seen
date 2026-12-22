using System;
using System.Threading.Tasks;
using Godot;
using SoldAsSeen.Vehicles;
using SoldAsSeen.World;

namespace SoldAsSeen.Testing;

/// <summary>
/// A big flat pad in the sky for measuring cars, the way a magazine road test would.
///   godot --headless --fixed-fps 60 -- --lab
/// Prints numbers; use it before and after changing <see cref="VehicleSpec"/>.
/// </summary>
public partial class HandlingLab : Node
{
    private const float SixtyMph = 26.8f;
    private static readonly Vector3 Pad = new(0, 300, 0);

    private readonly Game _game = null!;
    private Vehicle _car = null!;

    public HandlingLab() { }
    public HandlingLab(Game game) => _game = game;

    /// <summary>Angle between where the car points and where it is going, in degrees.</summary>
    private float Slide => _car.LinearVelocity.Length() < 3 ? 0
        : Mathf.RadToDeg(_car.Forward.AngleTo(_car.LinearVelocity));

    public override async void _Ready()
    {
        try
        {
            _game.EnemyDriver.ProcessMode = ProcessModeEnum.Disabled;
            var pad = new StaticBody3D { Position = Pad + Vector3.Down * 5 };
            pad.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(4000, 10, 4000) } });
            _game.AddChild(pad);
            foreach (Vehicle car in new[] { _game.Player, _game.Enemy })
            {
                _car = car;
                GD.Print($"== {car.Spec.Name}");
                foreach (Surface surface in new[] { Surface.Road, Surface.Mud }) { car.SurfaceOverride = surface; await RoadTest(surface); }
            }
        }
        catch (Exception e) { GD.PrintErr(e); }
        GetTree().Quit();
    }

    private async Task RoadTest(Surface surface)
    {
        await Reset(0);
        float time = 0;
        Vector3 from = _car.GlobalPosition;
        while (_car.ForwardSpeed < SixtyMph && time < 25) { Drive(1, 0); await Tick(); time += Step; }
        string sprint = time >= 25 ? $"only {_car.ForwardSpeed * 2.237f:0} mph after 25s" : $"0-60 in {time:0.0}s";

        await Reset(SixtyMph);
        from = _car.GlobalPosition;
        time = 0;
        while (_car.ForwardSpeed > 0.5f && time < 15) { Drive(-1, 0); await Tick(); time += Step; }
        float stop = from.DistanceTo(_car.GlobalPosition);

        // Steady corner: hold about 35 mph on full lock and read the cornering force.
        await Reset(16);
        float lateral = 0, roll = 0, samples = 0, slide = 0;
        for (time = 0; time < 5; time += Step)
        {
            Vector3 before = _car.LinearVelocity;
            Drive(_car.LinearVelocity.Length() < 16 ? 0.7f : 0, 1);
            await Tick();
            if (time < 2) continue;
            lateral += ((_car.LinearVelocity - before) / Step).Slide(Vector3.Up).Length() / 9.81f;
            roll += Mathf.RadToDeg(Mathf.Asin(Mathf.Abs(_car.GlobalBasis.X.Y)));
            slide = Math.Max(slide, Slide);
            samples++;
        }

        // Full throttle out of a corner: does the back step out, and does it stay catchable?
        await Reset(13);
        float power = await PeakSlide(2.5f, () => Drive(1, 1));
        // Handbrake turn: flick, then let go of everything and see how it recovers.
        await Reset(18);
        float flick = await PeakSlide(0.8f, () => Drive(0, 1, handbrake: true));
        float recovery = 0;
        while (Slide > 6 && recovery < 6) { Drive(0.3f, 0); await Tick(); recovery += Step; }

        GD.Print($"  {surface.Name,-5} {sprint}; 60-0 in {stop:0} m; corners at {lateral / samples:0.00} g, {roll / samples:0.0} deg roll, {slide:0} deg slide; " +
                 $"power slide {power:0} deg; handbrake {flick:0} deg, settles in {recovery:0.0}s; upright {_car.GlobalBasis.Y.Y > 0.9f}");
    }

    private async Task<float> PeakSlide(float seconds, Action drive)
    {
        float peak = 0;
        for (float t = 0; t < seconds; t += Step) { drive(); await Tick(); peak = Math.Max(peak, Slide); }
        return peak;
    }

    private void Drive(float throttle, float steer, bool handbrake = false) => _car.Controls = new Controls(throttle, steer, handbrake, false);

    private async Task Reset(float speed)
    {
        _car.Controls = default;
        _car.PlaceAt(new Transform3D(Basis.Identity, Pad + Vector3.Up * 0.9f));
        for (float t = 0; t < 1.5f; t += Step) await Tick();
        if (speed > 0) _car.PlaceAt(_car.GlobalTransform, _car.Forward * speed);
        for (float t = 0; t < 0.2f; t += Step) await Tick();
    }

    private static float Step => 1f / Engine.PhysicsTicksPerSecond;
    private async Task Tick() => await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
}
