using System;

namespace SoldAsSeen.Combat;

/// <summary>
/// The siren con. A driver has nerve; the siren wears it down while they still believe
/// you are police. Belief fades the longer they hear it, and faster once you open fire.
/// Engine-free, like <see cref="DamageModel"/>.
/// </summary>
public sealed class Bluff
{
    public const float Range = 85f;
    private const float NerveDrainPerSecond = 0.22f;
    private const float NerveRecoveryPerSecond = 0.06f;
    private const float NerveRecoveryWhenBroken = 0.03f; // about 20 seconds of running
    private const float BeliefFadePerSecond = 0.045f;
    private const float BeliefLostPerHit = 0.012f;

    /// <summary>1 = steady, 0 = running for the hills.</summary>
    public float Nerve { get; private set; } = 1;

    /// <summary>1 = thinks you are a cop, 0 = knows you bought it at auction.</summary>
    public float Belief { get; private set; } = 1;

    public bool Broken { get; private set; }

    /// <param name="hullFraction">Hurt drivers scare more easily.</param>
    public void Update(float dt, bool sirenOn, float distance, float hullFraction)
    {
        if (sirenOn && distance < Range)
        {
            float closeness = 1 - 0.6f * distance / Range;
            float fear = 1 + 1.5f * (1 - hullFraction);
            Nerve -= NerveDrainPerSecond * closeness * fear * Belief * dt;
            Belief = Math.Max(0, Belief - BeliefFadePerSecond * dt);
        }
        else
        {
            Nerve += (Broken ? NerveRecoveryWhenBroken : NerveRecoveryPerSecond) * dt;
        }
        Nerve = Math.Clamp(Nerve, 0, 1);

        if (Nerve <= 0) Broken = true;
        else if (Nerve > 0.6f) Broken = false;
    }

    /// <summary>Police do not usually machine-gun people. Usually.</summary>
    public void ShotByPlayer() => Belief = Math.Max(0, Belief - BeliefLostPerHit);
}
