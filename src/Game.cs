using System.Linq;
using Godot;
using SoldAsSeen.Combat;
using SoldAsSeen.Driving;
using SoldAsSeen.Presentation;
using SoldAsSeen.Testing;
using SoldAsSeen.Vehicles;
using SoldAsSeen.World;

namespace SoldAsSeen;

/// <summary>Builds the encounter, watches for the ash and the ending. The place to start reading.</summary>
public partial class Game : Node3D
{
    private const float AshAfterSeconds = 60;
    private const float EscapeDistance = 125;

    public Valley Valley { get; private set; } = null!;
    public Vehicle Player { get; private set; } = null!;
    public Vehicle Enemy { get; private set; } = null!;
    public AiDriver EnemyDriver { get; private set; } = null!;
    public AshStorm Ash { get; private set; } = null!;
    public Hud Hud { get; private set; } = null!;
    public string? Outcome { get; private set; }

    private float _fightTime;
    private bool _fightStarted;
    private Mood _lastMood;

    public override void _Ready()
    {
        PlayerDriver.RegisterBindings();
        string[] args = OS.GetCmdlineUserArgs();

        Valley = new Valley();
        AddChild(Valley);
        AddChild(new Scenery(Valley));
        Ash = new AshStorm();
        AddChild(Ash);

        Player = Spawn(VehicleSpec.AuctionCruiser, loopNode: 4);
        Enemy = Spawn(VehicleSpec.SmugglersPickup, loopNode: 46, reversed: true); // coming the other way
        Player.Gun.Target = Enemy;
        EnemyDriver = new AiDriver(Enemy, Player, Valley);
        AddChild(EnemyDriver);
        AddChild(new ChaseCamera(Player) { Current = true, Far = 900 });

        var layer = new CanvasLayer();
        AddChild(layer);
        Hud = new Hud(Player, Enemy, EnemyDriver);
        layer.AddChild(Hud);
        Announce();

        if (args.Any(a => a.StartsWith("--smoke-test"))) AddChild(new SmokeTest(this));
        else if (args.Contains("--lab")) AddChild(new HandlingLab(this));
        else if (args.Any(a => a.StartsWith("--screenshots"))) AddChild(new Screenshots(this, args));
        else AddChild(new PlayerDriver(Player));
        Hud.Say("There's a smuggler's pickup somewhere in the valley. F for the siren. You're not a cop, but they don't know that.", 8);
    }

    private Vehicle Spawn(VehicleSpec spec, int loopNode, bool reversed = false)
    {
        Vector2[] loop = Valley.Roads.Loop;
        Vector3 at = Valley.OnGround(loop[loopNode], 0.9f), next = Valley.OnGround(loop[(loopNode + (reversed ? -1 : 1)) % loop.Length], 0.9f);
        var car = new Vehicle(spec, Valley) { Transform = new Transform3D(Basis.LookingAt(at.DirectionTo(next)), at) };
        AddChild(car);
        return car;
    }

    private void Announce()
    {
        string PartName(CarSide side) => side switch { CarSide.Front => "engine", CarSide.Rear => "fuel tank", _ => "tyres" };
        Player.Damage.ArmourLost += side => Hud.Say($"Your {side.ToString().ToLowerInvariant()} armour is gone.");
        Player.Damage.PartLost += side => Hud.Say($"You've lost your {PartName(side)}.");
        Enemy.Damage.ArmourLost += side => Hud.Say($"Their {side.ToString().ToLowerInvariant()} armour is gone.");
        Enemy.Damage.PartLost += side => Hud.Say($"Their {PartName(side)} just gave up.");
        Player.Damage.Destroyed += () => End("SOLD FOR SCRAP", "The car was the only one on the lot that started. Not any more.");
        Enemy.Damage.Destroyed += () => End("PICKUP WRECKED", "The valley will be talking about this one.");
    }

    public override void _PhysicsProcess(double delta)
    {
        EnemyDriver.SightRange = Ash.SightRange;
        if (Outcome is not null) return;

        Mood mood = EnemyDriver.Mood;
        if (mood != _lastMood)
        {
            if (mood == Mood.Fleeing) Hud.Say("They bought it! Let them run, or finish it.");
            else if (_lastMood == Mood.Fleeing) Hud.Say("They've found their nerve again.");
            _lastMood = mood;
        }

        _fightStarted |= mood != Mood.Cruising;
        if (_fightStarted) _fightTime += (float)delta;
        bool halfway = Enemy.Damage.HullFraction < 0.6f || Player.Damage.HullFraction < 0.6f;
        if (!Ash.Started && (_fightTime > AshAfterSeconds || (halfway && _fightTime > 15)))
        {
            Ash.Begin();
            Hud.Say("The mountain is at it again. Ash coming in.", 6);
        }

        if (mood == Mood.Fleeing && Enemy.GlobalPosition.DistanceTo(Player.GlobalPosition) > EscapeDistance)
            End("SCARED OFF", "Not one of them asked to see a badge.");
    }

    private void End(string title, string subtitle)
    {
        if (Outcome is not null) return;
        Outcome = title;
        Player.SirenOn = false;
        Hud.ShowTitle(title, subtitle + "\nPress R to go again.");
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (e.IsActionPressed("restart")) GetTree().ReloadCurrentScene();
        if (e.IsActionPressed("pause")) SetPaused(true);
    }

    public override void _ExitTree()
    {
        // Finish collecting short-lived engine objects while the engine is still there to receive them.
        System.GC.Collect();
        System.GC.WaitForPendingFinalizers();
    }

    private void SetPaused(bool paused)
    {
        GetTree().Paused = paused;
        if (!paused) { Hud.ShowTitle("", ""); return; }
        Hud.ShowTitle("PAUSED", "WASD / arrows drive   Space handbrake   Click / Ctrl fire   F siren\nC camera   V look back   T back on the road   R restart   Esc resume");
        AddChild(new PauseListener(() => SetPaused(false)));
    }
}
