using Godot;
using SoldAsSeen.Vehicles;

namespace SoldAsSeen.Driving;

/// <summary>Turns keyboard and gamepad input into <see cref="Controls"/>.</summary>
public partial class PlayerDriver : Node
{
    private readonly Vehicle _car = null!;

    public PlayerDriver() { }
    public PlayerDriver(Vehicle car) => _car = car;

    public override void _PhysicsProcess(double delta)
    {
        _car.Controls = new Controls(
            Input.GetAxis("brake", "accelerate"),
            Input.GetAxis("steer_left", "steer_right"),
            Input.IsActionPressed("handbrake"),
            Input.IsActionPressed("fire"));
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (_car.Damage.Wrecked) return;
        if (e.IsActionPressed("siren")) _car.SirenOn = !_car.SirenOn;
        if (e.IsActionPressed("recover") && _car.LinearVelocity.Length() < 4) _car.Recover(); // back on the road
    }

    /// <summary>Default bindings. Kept in code so they sit in one readable table.</summary>
    public static void RegisterBindings()
    {
        Bind("accelerate", JoyAxis.TriggerRight, 1, null, Key.W, Key.Up);
        Bind("brake", JoyAxis.TriggerLeft, 1, null, Key.S, Key.Down);
        Bind("steer_left", JoyAxis.LeftX, -1, null, Key.A, Key.Left);
        Bind("steer_right", JoyAxis.LeftX, 1, null, Key.D, Key.Right);
        Bind("handbrake", null, 0, JoyButton.B, Key.Space);
        Bind("fire", null, 0, JoyButton.A, Key.Ctrl, Key.J);
        Bind("siren", null, 0, JoyButton.X, Key.F);
        Bind("camera", null, 0, JoyButton.Y, Key.C);
        Bind("look_back", null, 0, JoyButton.LeftShoulder, Key.V);
        Bind("telemetry", null, 0, null, Key.F3);
        Bind("recover", null, 0, JoyButton.DpadUp, Key.T);
        Bind("restart", null, 0, JoyButton.Back, Key.R);
        Bind("pause", null, 0, JoyButton.Start, Key.Escape);
        InputMap.ActionAddEvent("fire", new InputEventMouseButton { ButtonIndex = MouseButton.Left });
    }

    private static void Bind(string action, JoyAxis? axis, float axisValue, JoyButton? button, params Key[] keys)
    {
        if (InputMap.HasAction(action)) InputMap.EraseAction(action);
        InputMap.AddAction(action, 0.2f);
        foreach (Key key in keys) InputMap.ActionAddEvent(action, new InputEventKey { PhysicalKeycode = key });
        if (axis is { } a) InputMap.ActionAddEvent(action, new InputEventJoypadMotion { Axis = a, AxisValue = axisValue });
        if (button is { } b) InputMap.ActionAddEvent(action, new InputEventJoypadButton { ButtonIndex = b });
    }
}
