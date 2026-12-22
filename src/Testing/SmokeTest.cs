using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using SoldAsSeen.Combat;
using SoldAsSeen.Driving;
using SoldAsSeen.Vehicles;

namespace SoldAsSeen.Testing;

/// <summary>
/// Runs the real game with scripted input and checks that it behaves.
///   godot --headless --fixed-fps 60 -- --smoke-test
/// Add =rules, =handling, =gunnery, =battle, =siren or =controls to run one part; parts are independent.
/// Add --seed=N for a different fight. Exit code 0 is a pass. --fixed-fps lets it run faster than real time.
/// </summary>
public partial class SmokeTest : Node
{
    private readonly Game _game = null!;
    private static int _failures; // static so it survives the restart check
    private static bool s_restarted;

    public SmokeTest() { }
    public SmokeTest(Game game) => _game = game;

    public override async void _Ready()
    {
        try
        {
            string? seed = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--seed="));
            GD.Seed(seed is null ? 1981 : ulong.Parse(seed[7..]));
            string part = OS.GetCmdlineUserArgs().First(a => a.StartsWith("--smoke-test")).Split('=', 2).ElementAtOrDefault(1) ?? "all";
            if (part is "all" or "rules") { DamageRules(); BluffRules(); }
            if (part is "all" or "handling") await Handling();
            if (part is "all" or "gunnery") await Gunnery();
            if (part is "all" or "battle") await AiBattle(useSiren: false);
            if (part is "controls") { bool second = s_restarted; await PressEveryKey(); if (!second) return; }
            if (part is "siren") await AiBattle(useSiren: true); // needs a fresh game, so not in "all"
        }
        catch (Exception e) { Check("no exceptions", false, e.ToString()); }
        GD.Print(_failures == 0 ? "SMOKE TEST PASSED" : $"SMOKE TEST FAILED ({_failures})");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private void DamageRules()
    {
        var model = new DamageModel(50, 40, 100);
        model.Hit(CarSide.Front, 50);
        Check("armour absorbs first", model.ArmourFraction(CarSide.Front) == 0 && model.EnginePower == 1);
        model.Hit(CarSide.Front, 40);
        Check("then the engine", model.EnginePower < 0.4f && model.Hull == 100);
        model.Hit(CarSide.Front, 30);
        Check("then the hull", model.Hull == 70);
        bool destroyed = false;
        model.Destroyed += () => destroyed = true;
        model.Hit(CarSide.Rear, 1000);
        Check("and then it is over", destroyed && model.Wrecked);
    }

    private void BluffRules()
    {
        float SecondsToBreak(float hull, int hits)
        {
            var bluff = new Bluff();
            for (int i = 0; i < hits; i++) bluff.ShotByPlayer();
            for (int tick = 0; tick < 60 * 60; tick++)
            {
                bluff.Update(1 / 60f, true, 30, hull);
                if (bluff.Broken) return tick / 60f;
            }
            return float.PositiveInfinity;
        }
        float fresh = SecondsToBreak(1, 0), hurt = SecondsToBreak(0.4f, 0), shot = SecondsToBreak(1, 45);
        Check("siren alone breaks nerve", fresh is > 3 and < 15, $"{fresh:0.0}s");
        Check("hurt drivers break sooner", hurt < fresh, $"{hurt:0.0}s");
        Check("shooting ruins the bluff", shot > fresh * 1.5f, $"{shot:0.0}s");
    }

    private async Task Handling()
    {
        Vehicle car = _game.Player;
        _game.EnemyDriver.ProcessMode = ProcessModeEnum.Disabled;
        await Seconds(2);
        Check("car settles on four wheels", car.GroundedWheels == 4 && car.LinearVelocity.Length() < 0.6f, $"{car.GroundedWheels} wheels, {car.LinearVelocity.Length():0.00} m/s");

        Vector3 start = car.GlobalPosition;
        car.Controls = new Controls(1, 0, false, false);
        await Seconds(3);
        float speed = car.ForwardSpeed;
        Check("accelerates", speed > 11, $"{speed:0.0} m/s after 3s");
        car.Controls = new Controls(-1, 0, false, false);
        await Seconds(speed / 9);
        Check("brakes", car.ForwardSpeed < speed * 0.4f, $"{car.ForwardSpeed:0.0} m/s");

        float SignedTurn(Vector3 from, Vector3 to) => new Vector2(from.X, from.Z).AngleTo(new Vector2(to.X, to.Z));
        car.Controls = new Controls(1, 0, false, false);
        await Seconds(1.5f);
        car.Controls = new Controls(0.6f, 1, false, false);
        Vector3 before = car.Forward;
        await Seconds(0.8f);
        Check("steers right when told right", SignedTurn(before, car.Forward) > 0.1f, $"{Mathf.RadToDeg(SignedTurn(before, car.Forward)):0} deg");
        Check("stays upright", car.GlobalBasis.Y.Y > 0.7f);
        Check("moved", car.GlobalPosition.DistanceTo(start) > 15);
        car.Controls = default;
    }

    /// <summary>Real key events through the real input map, ending with a restart.</summary>
    private async Task PressEveryKey()
    {
        if (s_restarted) { await Seconds(1); Check("restart gives a fresh car", _game.Player.Gun.Ammo == _game.Player.Spec.Gun.Ammo); return; }
        _game.EnemyDriver.ProcessMode = ProcessModeEnum.Disabled;
        _game.AddChild(new PlayerDriver(_game.Player));
        await Seconds(1);
        void Press(Key key, bool down) => Input.ParseInputEvent(new InputEventKey { PhysicalKeycode = key, Keycode = key, Pressed = down });

        Press(Key.W, true); await Seconds(1.5f); Press(Key.W, false);
        Check("W drives", _game.Player.ForwardSpeed > 5, $"{_game.Player.ForwardSpeed:0.0} m/s");
        Press(Key.Ctrl, true); await Seconds(0.5f); Press(Key.Ctrl, false);
        Check("Ctrl fires", _game.Player.Gun.Ammo < _game.Player.Spec.Gun.Ammo);
        Press(Key.F, true); Press(Key.F, false); await Seconds(0.1f);
        Check("F starts the siren", _game.Player.SirenOn);
        ProcessMode = ProcessModeEnum.Always;
        Press(Key.Escape, true); Press(Key.Escape, false); await Seconds(0.1f);
        Check("Esc pauses", GetTree().Paused);
        Press(Key.Escape, true); Press(Key.Escape, false); await Seconds(0.1f);
        Check("Esc resumes", !GetTree().Paused);
        s_restarted = true;
        Press(Key.R, true); Press(Key.R, false); // the reloaded scene's SmokeTest carries on from here
    }

    /// <summary>Park the cars nose to flank on the road and hold the trigger.</summary>
    private async Task Gunnery()
    {
        _game.EnemyDriver.ProcessMode = ProcessModeEnum.Disabled;
        Vector2[] loop = _game.Valley.Roads.Loop;
        Vector3 here = _game.Valley.OnGround(loop[4], 0.9f), there = _game.Valley.OnGround(loop[12], 0.9f);
        _game.Player.GlobalTransform = new Transform3D(Basis.LookingAt(here.DirectionTo(there)), here);
        _game.Enemy.GlobalTransform = new Transform3D(Basis.LookingAt(here.DirectionTo(there).Cross(Vector3.Up)), there);
        await Seconds(1);
        int ammo = _game.Player.Gun.Ammo;
        _game.Player.Controls = new Controls(0, 0, true, true);
        float time = 0;
        while (!_game.Enemy.Damage.Wrecked && time < 40) { await Seconds(0.25f); time += 0.25f; }
        Check("a steady gun kills a sitting target", time is > 3 and < 15, $"{time:0.0}s, {ammo - _game.Player.Gun.Ammo} rounds");
    }

    /// <summary>Let the AI drive both cars and see whether a fight actually happens.</summary>
    private async Task AiBattle(bool useSiren)
    {
        _game.EnemyDriver.ProcessMode = ProcessModeEnum.Inherit;
        var stand_in = new AiDriver(_game.Player, _game.Enemy, _game.Valley, chaser: true) { Omniscient = true, SightRange = 400, HoldFire = useSiren };
        _game.AddChild(stand_in);
        float aimed = 0, fighting = 0, moving = 0, elapsed = 0, worstDepth = 0;
        while (elapsed < 240 && _game.Outcome is null)
        {
            await Seconds(0.25f);
            elapsed += 0.25f;
            if (_game.EnemyDriver.Mood == Mood.Fighting) fighting += 0.25f;
            if (_game.Player.Gun.OnTarget && stand_in.SeesTarget) aimed += 0.25f;
            if (useSiren && _game.Outcome is null)
            {
                bool running = _game.EnemyDriver.Mood == Mood.Fleeing;
                _game.Player.SirenOn = !running;
                stand_in.ProcessMode = running ? ProcessModeEnum.Disabled : ProcessModeEnum.Inherit; // let them go
                if (running) _game.Player.Controls = default;
            }
            if (_game.Enemy.LinearVelocity.Length() > 3) moving += 0.25f;
            foreach (Vehicle car in new[] { _game.Player, _game.Enemy })
                worstDepth = Math.Max(worstDepth, _game.Valley.HeightAt(car.MapPosition) - car.GlobalPosition.Y);
            if (elapsed % 20 == 0)
                GD.Print($"  t={elapsed:0} mood={_game.EnemyDriver.Mood} gap={_game.Player.GlobalPosition.DistanceTo(_game.Enemy.GlobalPosition):0} hull={_game.Player.Damage.Hull:0}/{_game.Enemy.Damage.Hull:0} ammo={_game.Player.Gun.Ammo}/{_game.Enemy.Gun.Ammo} ash={_game.Ash.Intensity:0.0}");
        }
        Check("nobody fell through the world", worstDepth < 1, $"{worstDepth:0.00} m");
        Check("the enemy keeps moving", moving > elapsed * 0.7f, $"{moving:0}s of {elapsed:0}s");
        if (useSiren) { Check("the siren scares them off", _game.Outcome == "SCARED OFF", $"{_game.Outcome} at {elapsed:0}s"); return; }
        Check("a fight happened", fighting > 5, $"{fighting:0}s in close combat");
        Check("the fixed gun gets chances", aimed > fighting * 0.12f, $"aimed {aimed:0.0}s, fired {_game.Player.Spec.Gun.Ammo - _game.Player.Gun.Ammo}");
        Check("both sides did real damage", Hurt(_game.Player) && Hurt(_game.Enemy));
        Check("somebody won", _game.Outcome is not null, $"{_game.Outcome} at {elapsed:0}s");
    }

    private static bool Hurt(Vehicle car) => Enum.GetValues<CarSide>().Any(s => car.Damage.ArmourFraction(s) < 0.5f);

    private async Task Seconds(float seconds)
    {
        int ticks = Mathf.CeilToInt(seconds * Engine.PhysicsTicksPerSecond);
        for (int i = 0; i < ticks; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
    }

    private void Check(string what, bool ok, string detail = "")
    {
        if (!ok) _failures++;
        GD.Print($"{(ok ? "pass" : "FAIL")}  {what}{(detail == "" ? "" : $"  ({detail})")}");
    }
}
