using System;
using System.Collections.Generic;
using Godot;
using SoldAsSeen.Combat;
using SoldAsSeen.Vehicles;
using SoldAsSeen.World;

namespace SoldAsSeen.Driving;

public enum Mood { Cruising, Hunting, Fighting, Fleeing }

/// <summary>
/// Drives a car: follows roads when far away, makes passes when close, runs when its nerve breaks.
/// Sees only what it has line of sight to, and less in ash.
/// </summary>
public partial class AiDriver : Node
{
    private const float ForgetAfter = 9f;
    private const float EngageDistance = 48f;

    private readonly Vehicle _car = null!, _target = null!;
    private readonly Valley _valley = null!;
    private readonly bool _chaser;

    private List<int> _route = [];
    private int _routeStep;
    private float _rethink, _stuckFor, _reverseFor, _unseenFor = 999, _side = 1, _burst, _breakFor, _trappedFor;
    private Vector2 _lastSeen, _lastProgress, _stuckAt;

    public Mood Mood { get; private set; } = Mood.Cruising;
    public bool SeesTarget { get; private set; }
    public Bluff Bluff { get; } = new();

    /// <summary>How far drivers can see. The ash storm turns this down.</summary>
    public float SightRange { get; set; } = 130;

    /// <summary>Always knows where the target is. For the player's stand-in during tests.</summary>
    public bool Omniscient { get; set; }
    public bool HoldFire { get; set; }

    public AiDriver() { }

    /// <param name="chaser">Drive straight at the target rather than past it: for cars with a fixed forward gun.</param>
    public AiDriver(Vehicle car, Vehicle target, Valley valley, bool chaser = false)
    {
        (_car, _target, _valley, _chaser) = (car, target, valley, chaser);
        car.Gun.Target = target;
        car.Shot += (_, shooter) =>
        {
            if (shooter != target) return;
            Bluff.ShotByPlayer();
            Notice(); // being shot is a strong hint
        };
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        if (_car.Damage.Wrecked || _target.Damage.Wrecked) { _car.Controls = new Controls(0, 0, true, false); return; }

        float distance = _car.GlobalPosition.DistanceTo(_target.GlobalPosition);
        Look(distance, dt);
        Bluff.Update(dt, _target.SirenOn, distance, _car.Damage.HullFraction);
        Mood mood = Bluff.Broken ? Mood.Fleeing
            : _unseenFor > ForgetAfter ? Mood.Cruising
            : distance < EngageDistance && _unseenFor < 1.5f ? Mood.Fighting
            : Mood.Hunting;
        if (mood != Mood) { Mood = mood; _rethink = 0; }

        _rethink -= dt;
        if (_rethink <= 0) { _rethink = Mood == Mood.Cruising ? 4 : 1; PlanRoute(); }

        Vector2 goal = Mood == Mood.Fighting ? CombatPoint(distance, dt) : RoutePoint();
        float pace = Mood switch { Mood.Cruising => 13, Mood.Fighting => _chaser ? 22 : 17, Mood.Fleeing => 40, _ => 27 };
        bool onRoute = Mood != Mood.Fighting || (_breakFor > 0 && !_chaser);
        pace = MathF.Min(pace, TurnSpeed(goal));
        if (onRoute) pace = MathF.Min(pace, BendSpeed());
        // A fixed gun wants to sit behind its target, not inside it.
        if (_chaser && Mood == Mood.Fighting) pace = MathF.Min(pace, MathF.Max(0, _target.LinearVelocity.Length() + (distance - 16) * 0.8f));
        Steer(goal, pace, dt);
        GiveUpIfTrapped(dt);
    }

    private void Look(float distance, float dt)
    {
        SeesTarget = false;
        if (distance < SightRange)
        {
            SeesTarget = Ray.Cast(_car, _car.GlobalPosition + Vector3.Up * 1.6f, _target.GlobalPosition + Vector3.Up * 0.8f,
                _car.GetRid(), _target.GetRid()) is null;
        }
        _unseenFor += dt;
        if (SeesTarget || Omniscient) Notice();
    }

    private void Notice() { _unseenFor = 0; _lastSeen = _target.MapPosition; }

    private void PlanRoute()
    {
        RoadNetwork roads = _valley.Roads;
        int here = roads.NearestNode(_car.MapPosition);
        int goal = Mood switch
        {
            Mood.Fleeing => FarthestNode(),
            Mood.Cruising => LoopNodeAhead(),
            _ => roads.NearestNode(_lastSeen),
        };
        _route = roads.Route(here, goal);
        _routeStep = 0;
    }

    private int LoopNodeAhead()
    {
        int nearest = (int)RoadNetwork.Closest(_valley.Roads.Loop, true, _car.MapPosition).Index;
        Vector2[] loop = _valley.Roads.Loop;
        Vector2 along = loop[(nearest + 1) % loop.Length] - loop[nearest];
        int way = along.Dot(new Vector2(_car.Forward.X, _car.Forward.Z)) >= 0 ? 25 : -25;
        return (nearest + way + loop.Length) % loop.Length;
    }

    /// <summary>The node that gains most distance from the pursuer without driving through them.</summary>
    private int FarthestNode()
    {
        Vector2[] nodes = _valley.Roads.Nodes;
        Vector2 away = (_car.MapPosition - _target.MapPosition).Normalized();
        int best = 0;
        float bestScore = float.MinValue;
        for (int i = 0; i < nodes.Length; i += 3)
        {
            Vector2 heading = (nodes[i] - _car.MapPosition).Normalized();
            float score = nodes[i].DistanceTo(_target.MapPosition) + 60 * heading.Dot(away);
            if (score > bestScore) { bestScore = score; best = i; }
        }
        return best;
    }

    private Vector2 RoutePoint()
    {
        if (_route.Count == 0) return _car.MapPosition + new Vector2(_car.Forward.X, _car.Forward.Z) * 10;
        Vector2[] nodes = _valley.Roads.Nodes;
        float lookAhead = 9 + MathF.Abs(_car.ForwardSpeed) * 0.55f;
        while (_routeStep < _route.Count - 1 && nodes[_route[_routeStep]].DistanceTo(_car.MapPosition) < lookAhead) _routeStep++;
        return nodes[_route[_routeStep]];
    }

    /// <summary>Sideways acceleration we trust the tyres with, leaving something in reserve.</summary>
    private float CorneringGrip => _car.Spec.FrontGrip * _car.CurrentSurface.Grip * 12 * 0.75f;

    /// <summary>Fastest speed from which every bend in the next stretch of route can still be made.</summary>
    private float BendSpeed()
    {
        const int span = 3;
        Vector2[] nodes = _valley.Roads.Nodes;
        float allowed = 100, travelled = _routeStep < _route.Count ? _car.MapPosition.DistanceTo(nodes[_route[_routeStep]]) : 0;
        for (int i = _routeStep; i + 2 * span < _route.Count && travelled < 90; i++)
        {
            Vector2 a = nodes[_route[i]], b = nodes[_route[i + span]], c = nodes[_route[i + 2 * span]];
            float bend = MathF.Abs((b - a).AngleTo(c - b));
            float radius = a.DistanceTo(b) / MathF.Max(bend, 0.01f);
            allowed = MathF.Min(allowed, MathF.Sqrt(CorneringGrip * radius + 2 * 4.5f * travelled)); // 4.5: gentle braking
            travelled += a.DistanceTo(nodes[_route[i + 1]]);
        }
        return MathF.Max(allowed, 6);
    }

    /// <summary>Fastest speed at which the car can still curve round to the goal.</summary>
    private float TurnSpeed(Vector2 goal)
    {
        Vector2 to = goal - _car.MapPosition;
        float angle = MathF.Abs(new Vector2(_car.Forward.X, _car.Forward.Z).AngleTo(to));
        if (angle > 1.7f) return 5; // it is behind us: crawl round rather than plough on
        float radius = to.Length() / (2 * MathF.Max(MathF.Sin(MathF.Min(angle, 1.57f)), 0.05f));
        return MathF.Max(MathF.Sqrt(CorneringGrip * radius), 6);
    }

    /// <summary>Upside down or wedged between trees for a while: start again from the road.</summary>
    private void GiveUpIfTrapped(float dt)
    {
        _trappedFor += dt;
        if (_car.MapPosition.DistanceTo(_lastProgress) > 7) { _lastProgress = _car.MapPosition; _trappedFor = 0; }
        if (_trappedFor < (_car.Overturned ? 3 : 6)) return;
        _trappedFor = _reverseFor = _stuckFor = 0;
        _car.Recover();
    }

    private Vector2 CombatPoint(float distance, float dt)
    {
        Vector2 velocity = new(_target.LinearVelocity.X, _target.LinearVelocity.Z);
        if (_chaser) return _target.MapPosition + velocity * 0.4f;
        // Jousting: pass close beside the target, then break away along the road before turning
        // back in. The breakaway is the opening a fixed forward gun needs.
        _breakFor -= dt;
        if (_breakFor > 0) return RoutePoint();
        if (distance < 17)
        {
            _breakFor = (float)GD.RandRange(3.5, 5.5);
            _side = -_side;
            _route = _valley.Roads.Route(_valley.Roads.NearestNode(_car.MapPosition), LoopNodeAhead()); // carry on the way we were going
            _routeStep = 0;
            _rethink = _breakFor;
            return RoutePoint();
        }
        Vector2 toTarget = (_target.MapPosition - _car.MapPosition).Normalized();
        return _target.MapPosition + velocity * 0.5f + toTarget.Orthogonal() * _side * 9;
    }

    private void Steer(Vector2 goal, float pace, float dt)
    {
        Vector2 to = goal - _car.MapPosition;
        Vector2 forward = new Vector2(_car.Forward.X, _car.Forward.Z).Normalized();
        float angle = forward.AngleTo(to); // positive is clockwise from above, i.e. to the right
        float steer = Math.Clamp(angle * 2.2f, -1, 1);
        (float dodge, float clearance) = Whiskers();
        steer = Math.Clamp(steer + dodge, -1, 1);

        float speed = _car.ForwardSpeed;
        pace *= Mathf.Lerp(0.35f, 1, clearance);
        float throttle = Math.Clamp((pace - speed) * 0.35f, -1, 1);
        if (speed > 0 && speed < pace + 1.5f) throttle = MathF.Max(throttle, 0); // coast rather than dab the brakes

        if (_reverseFor > 0)
        {
            _reverseFor -= dt;
            if (_car.MapPosition.DistanceTo(_stuckAt) > 7) _reverseFor = 0; // room enough to try again
            _car.Controls = new Controls(-1, -steer, false, WantsFire(dt));
            return;
        }
        if (!_car.Overturned) _stuckFor = MathF.Abs(speed) < 1.5f && throttle > 0 ? _stuckFor + dt : 0;
        if (_stuckFor > 1.3f && !_car.Overturned) { _stuckFor = 0; _reverseFor = 3; _stuckAt = _car.MapPosition; _side = -_side; }
        _car.Controls = new Controls(throttle, steer, false, WantsFire(dt));
    }

    /// <summary>Three feelers: one ahead, and one from each front corner so nothing slips past a headlight. Returns a steering nudge and how clear the way is (0..1).</summary>
    private (float Dodge, float Clearance) Whiskers()
    {
        float reach = 7 + MathF.Abs(_car.ForwardSpeed) * 1.1f;
        float corner = _car.Spec.BodySize.X / 2 + 0.2f;
        float left = Feeler(-corner, 0.1f, reach), centre = Feeler(0, 0, reach), right = Feeler(corner, -0.1f, reach);
        float dodge = (1 - left) * 1.1f - (1 - right) * 1.1f;
        if (centre < 1) dodge += (left >= right ? -1 : 1) * (1 - centre) * 1.4f;
        return (dodge, MathF.Min(centre, 0.4f + 0.6f * MathF.Min(left, right)));
    }

    private float Feeler(float across, float angle, float reach)
    {
        Vector3 from = _car.GlobalPosition + Vector3.Up * 0.7f + _car.GlobalBasis.X * across;
        Vector3 direction = _car.Forward.Rotated(_car.GlobalBasis.Y, angle);
        Ray.Hit? hit = Ray.Cast(_car, from, from + direction * reach, _car.GetRid(), _target.GetRid());
        if (hit is not { } obstacle || obstacle.Normal.Y > 0.6f) return 1; // clear, or a drivable slope
        return from.DistanceTo(obstacle.Position) / reach;
    }

    /// <summary>Fire in bursts, so there are gaps to exploit.</summary>
    private bool WantsFire(float dt)
    {
        _burst -= dt;
        if (_burst < -1.1f) _burst = (float)GD.RandRange(0.7, 1.5);
        return _burst > 0 && SeesTarget && !HoldFire && _car.Gun.OnTarget && Mood is (Mood.Fighting or Mood.Hunting);
    }
}
