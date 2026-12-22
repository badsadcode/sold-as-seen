using System;
using Godot;
using SoldAsSeen.Combat;
using SoldAsSeen.Driving;
using SoldAsSeen.Vehicles;

namespace SoldAsSeen.Presentation;

/// <summary>Speed, ammo, damage diagrams, siren state, messages. Drawn directly; no art needed.</summary>
public partial class Hud : Control
{
    private static readonly Color Cream = new(0.95f, 0.88f, 0.72f), Dim = new(0.95f, 0.88f, 0.72f, 0.55f), Panel = new(0.05f, 0.04f, 0.04f, 0.55f);

    private readonly Vehicle _player = null!, _enemy = null!;
    private readonly AiDriver _enemyDriver = null!;
    private Font _font = null!;
    private string _message = "", _title = "", _subtitle = "";
    private float _messageFor;
    private bool _telemetry;

    public Hud() { }
    public Hud(Vehicle player, Vehicle enemy, AiDriver enemyDriver) => (_player, _enemy, _enemyDriver) = (player, enemy, enemyDriver);

    public void Say(string message, float seconds = 4) { _message = message; _messageFor = seconds; }
    public void ShowTitle(string title, string subtitle) => (_title, _subtitle) = (title, subtitle);

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        ProcessMode = ProcessModeEnum.Always;
        _font = ThemeDB.FallbackFont;
    }

    public override void _Process(double delta)
    {
        if (!GetTree().Paused) _messageFor -= (float)delta;
        QueueRedraw();
    }

    public override void _Draw()
    {
        Vector2 size = Size;
        DrawPlayer(new Vector2(28, size.Y - 196));
        DrawEnemy(new Vector2(size.X - 288, size.Y - 196));
        DrawReticle();

        if (_messageFor > 0) Centred(_message, size.Y * 0.17f, 24, Cream with { A = Math.Clamp(_messageFor, 0, 1) });
        if (_title == "") return;
        DrawRect(new Rect2(0, size.Y * 0.30f, size.X, 190), new Color(0, 0, 0, 0.62f));
        Centred(_title, size.Y * 0.30f + 72, 54, Cream);
        string[] lines = _subtitle.Split('\n');
        for (int i = 0; i < lines.Length; i++) Centred(lines[i], size.Y * 0.30f + 116 + i * 28, 20, Dim);
    }

    private void DrawPlayer(Vector2 at)
    {
        DrawRect(new Rect2(at, 330, 168), Panel);
        DamageDiagram(at + new Vector2(70, 84), _player.Damage);
        Text(at + new Vector2(145, 56), $"{Math.Abs(_player.ForwardSpeed) * 2.237f:0}", 46, Cream);
        Text(at + new Vector2(222, 56), "mph", 18, Dim);
        Text(at + new Vector2(145, 88), $"Ammo {_player.Gun.Ammo}", 20, _player.Gun.Ammo > 60 ? Cream : new Color(1, 0.4f, 0.2f));
        Text(at + new Vector2(145, 116), _player.CurrentSurface.Name, 18, Dim);
        int gear = _player.Drivetrain.Gear;
        Text(at + new Vector2(290, 56), gear < 0 ? "R" : $"{gear}", 26, _player.Drivetrain.RpmFraction > 0.88f ? new Color(1, 0.4f, 0.2f) : Dim);
        if (_telemetry) DrawTelemetry(at + new Vector2(0, -190));
        bool lit = _player.SirenOn && Time.GetTicksMsec() / 170 % 2 == 0;
        Color siren = !_player.SirenOn ? Dim : lit ? new Color(1, 0.3f, 0.25f) : new Color(0.45f, 0.6f, 1);
        Text(at + new Vector2(145, 146), _player.SirenOn ? "SIREN ON" : "Siren off  [F]", 18, siren);
    }

    /// <summary>One box per wheel: size is load, colour runs from grip (green) to sliding (red).</summary>
    private void DrawTelemetry(Vector2 at)
    {
        DrawRect(new Rect2(at, 330, 176), Panel);
        Text(at + new Vector2(12, 22), $"{_player.Drivetrain.Rpm:0} rpm", 16, Dim);
        for (int i = 0; i < 4; i++)
        {
            (float load, float slip) = _player.WheelState(i);
            Vector2 centre = at + new Vector2(i % 2 == 0 ? 120 : 210, i < 2 ? 55 : 130);
            float half = 26 * Mathf.Sqrt(Mathf.Clamp(load, 0, 2.5f));
            DrawRect(new Rect2(centre - Vector2.One * half, Vector2.One * half * 2), Health(Mathf.Clamp(1.6f - slip * 0.8f, 0.01f, 1)));
            Text(centre + new Vector2(i % 2 == 0 ? -100 : 50, 6), $"slip {slip:0.0}", 14, Dim);
        }
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (e.IsActionPressed("telemetry")) _telemetry = !_telemetry;
    }

    private void DrawEnemy(Vector2 at)
    {
        bool visible = _enemyDriver.SeesTarget; // line of sight works both ways
        DrawRect(new Rect2(at, 260, 168), Panel);
        Text(at + new Vector2(14, 28), _enemy.Spec.Name, 18, visible ? Cream : Dim);
        if (!visible && !_enemy.Damage.Wrecked) { Text(at + new Vector2(14, 92), "No visual", 20, Dim); return; }
        DamageDiagram(at + new Vector2(60, 100), _enemy.Damage, 0.8f);
        Bar(at + new Vector2(120, 66), "Nerve", _enemyDriver.Bluff.Nerve, new Color(0.95f, 0.7f, 0.25f));
        Bar(at + new Vector2(120, 112), "Thinks you're a cop", _enemyDriver.Bluff.Belief, new Color(0.45f, 0.6f, 1));
    }

    private void Bar(Vector2 at, string label, float fraction, Color colour)
    {
        Text(at, label, 13, Dim);
        DrawRect(new Rect2(at + new Vector2(0, 7), 124, 9), new Color(1, 1, 1, 0.12f));
        DrawRect(new Rect2(at + new Vector2(0, 7), 124 * fraction, 9), colour);
    }

    /// <summary>Top-down car: outer bars are armour, inner blocks are parts, the middle is the hull.</summary>
    private void DamageDiagram(Vector2 centre, DamageModel damage, float scale = 1)
    {
        void Block(float x, float y, float w, float h, float fraction) =>
            DrawRect(new Rect2(centre + new Vector2(x, y) * scale, new Vector2(w, h) * scale), Health(fraction));

        Block(-26, -66, 52, 8, damage.ArmourFraction(CarSide.Front));
        Block(-26, 58, 52, 8, damage.ArmourFraction(CarSide.Rear));
        Block(-42, -52, 8, 104, damage.ArmourFraction(CarSide.Left));
        Block(34, -52, 8, 104, damage.ArmourFraction(CarSide.Right));
        Block(-16, -52, 32, 24, damage.PartFraction(CarSide.Front));
        Block(-16, 28, 32, 24, damage.PartFraction(CarSide.Rear));
        Block(-29, -44, 8, 22, damage.PartFraction(CarSide.Left));
        Block(-29, 22, 8, 22, damage.PartFraction(CarSide.Left));
        Block(21, -44, 8, 22, damage.PartFraction(CarSide.Right));
        Block(21, 22, 8, 22, damage.PartFraction(CarSide.Right));
        Block(-16, -22, 32, 44, damage.HullFraction);
    }

    private static Color Health(float f) => f <= 0 ? new Color(0.25f, 0.08f, 0.07f)
        : new Color(0.85f, 0.2f, 0.12f).Lerp(new Color(0.55f, 0.72f, 0.42f), f);

    private void DrawReticle()
    {
        if (GetViewport().GetCamera3D() is not { } camera || _player.Damage.Wrecked) return;
        Gun gun = _player.Gun;
        bool locked = gun.OnTarget && _enemyDriver.SeesTarget;
        Vector3 aim = locked ? _enemy.GetGlobalTransformInterpolated().Origin : gun.GlobalPosition + _player.Forward * 60;
        if (camera.IsPositionBehind(aim)) return;
        Vector2 at = camera.UnprojectPosition(aim);
        Color colour = locked ? new Color(1, 0.35f, 0.2f) : Dim;
        DrawArc(at, locked ? 20 : 12, 0, Mathf.Tau, 32, colour, 2, true);
        DrawCircle(at, 2, colour);
    }

    private void Text(Vector2 at, string text, int size, Color colour) =>
        DrawString(_font, at, text, HorizontalAlignment.Left, -1, size, colour);

    private void Centred(string text, float y, int size, Color colour)
    {
        DrawString(_font, new Vector2(2, y + 2), text, HorizontalAlignment.Center, Size.X, size, new Color(0, 0, 0, colour.A * 0.8f));
        DrawString(_font, new Vector2(0, y), text, HorizontalAlignment.Center, Size.X, size, colour);
    }
}
