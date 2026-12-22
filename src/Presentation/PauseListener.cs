using System;
using Godot;

namespace SoldAsSeen.Presentation;

/// <summary>Exists only while paused, waiting for the key that resumes.</summary>
public partial class PauseListener : Node
{
    private readonly Action _resume = () => { };

    public PauseListener() { }
    public PauseListener(Action resume) => _resume = resume;

    public override void _Ready() => ProcessMode = ProcessModeEnum.Always;

    public override void _UnhandledInput(InputEvent e)
    {
        if (!e.IsActionPressed("pause")) return;
        GetViewport().SetInputAsHandled();
        _resume();
        QueueFree();
    }
}
