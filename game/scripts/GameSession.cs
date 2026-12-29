using Godot;
using ZonaCero.Game.Audio;
using ZonaCero.Game.Platform;
using ZonaCero.Game.Ui;
using ZonaCero.Game.World;
using ZonaCero.Sim;
using ZonaCero.Sim.Saving;

namespace ZonaCero.Game;

/// <summary>A game in progress: advances the simulation, keeps the 3D world and the interface, and saves.</summary>
public sealed partial class GameSession : Node3D
{
    private const double AutosaveSeconds = 30;
    /// <summary>Ticks per frame at most. After a hitch the game slows down instead of jumping forward.</summary>
    private const int MaxTicksPerFrame = 12;

    private SaveStore _store = null!;
    private IPlatformService _platform = null!;
    private int _slot;
    private int _speed = 1, _speedBeforePause = 1;
    private double _pendingTime, _sinceAutosave;
    private Task _saving = Task.CompletedTask;
    private string? _saveError;
    private GeigerAudio _geiger = null!;

    public Simulation Sim { get; private set; } = null!;
    public Settings Settings { get; private set; } = null!;
    public TerrainView Terrain { get; private set; } = null!;
    public PropsView Props { get; private set; } = null!;
    public BuildingsView BuildingsView { get; private set; } = null!;
    public ColonistsView ColonistsView { get; private set; } = null!;
    public CameraRig CameraRig { get; private set; } = null!;
    public ToolController Tools { get; private set; } = null!;
    public Hud Hud { get; private set; } = null!;
    public Selection Selection { get; private set; } = Selection.None;

    /// <summary>0 = paused, 1, 2 or 4.</summary>
    public int Speed => _speed;
    /// <summary>True while a menu or the store overlay covers the game.</summary>
    public bool Interrupted { get; set; }
    public bool Paused => _speed == 0 || Interrupted || Sim.State.GameOver;

    public event Action? ExitRequested;

    public void Setup(Simulation sim, int slot, SaveStore store, IPlatformService platform, Settings settings)
    {
        (Sim, _slot, _store, _platform, Settings) = (sim, slot, store, platform, settings);
        var state = sim.State;

        Terrain = Add(new TerrainView());
        Terrain.Setup(state);
        Props = Add(new PropsView());
        Props.Setup(state);
        BuildingsView = Add(new BuildingsView());
        BuildingsView.Setup(state);
        ColonistsView = Add(new ColonistsView());
        ColonistsView.Setup(state);
        CameraRig = Add(new CameraRig());
        CameraRig.Setup(Space.ToWorld(state.Sector.StartX, state.Sector.StartY + 1), new Vector2(state.Grid.Width, state.Grid.Height) * Space.Cell);
        var scenery = Add(new Scenery { Focus = CameraRig });
        scenery.Setup(state);
        Tools = Add(new ToolController());
        Tools.Setup(this);
        _geiger = Add(new GeigerAudio());
        Hud = Add(new Hud());
        Hud.Setup(this);

        _platform.OverlayToggled += OnOverlayToggled;
    }

    public override void _ExitTree() => _platform.OverlayToggled -= OnOverlayToggled;

    public override void _Process(double delta)
    {
        if (!Paused)
        {
            _pendingTime += delta * _speed;
            for (var i = 0; _pendingTime >= Sim.TickSeconds; i++)
            {
                if (i >= MaxTicksPerFrame) { _pendingTime = 0; break; }
                _pendingTime -= Sim.TickSeconds;
                Sim.Tick();
            }
        }
        foreach (var e in Sim.DrainEvents()) Handle(e);
        UpdateGeiger();
        UpdateSaving(delta);
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (Interrupted) return;
        if (Is(InputActions.Pause)) TogglePause();
        else if (Is(InputActions.Speed1)) SetSpeed(1);
        else if (Is(InputActions.Speed2)) SetSpeed(2);
        else if (Is(InputActions.Speed4)) SetSpeed(4);
        else if (Is(InputActions.ToolMeasure)) Tools.Use(Tool.Measure);
        else if (Is(InputActions.ToolClean)) Tools.Use(Tool.Clean);
        else if (Is(InputActions.ToolMark)) Tools.Use(Tool.Mark);
        else if (Is(InputActions.ToolDemolish)) Tools.Use(Tool.Demolish);
        else if (Is(InputActions.ToolBuild)) Hud.ToggleBuildMenu();
        else if (Is(InputActions.HeatMap)) ToggleHeatMap();
        else if (Is(InputActions.Colony)) Hud.ToggleColony();
        else if (Is(InputActions.Save)) Save(manual: true);
        else if (Is(InputActions.Cancel)) Cancel();
        else return;
        GetViewport().SetInputAsHandled();

        bool Is(string action) => @event.IsActionPressed(action);
    }

    public void SetSpeed(int speed)
    {
        _speed = speed;
        if (speed > 0) _speedBeforePause = speed;
    }

    public void TogglePause() => _speed = _speed == 0 ? _speedBeforePause : 0;

    public void ToggleHeatMap() => Terrain.HeatMap = !Terrain.HeatMap;

    public void Select(Selection selection)
    {
        Selection = selection;
        ColonistsView.SelectedId = selection.Kind == SelectionKind.Colonist ? selection.Id : -1;
        Hud.RefreshNow();
    }

    /// <summary>Colonist first, then building, then ground: from the smallest to the largest.</summary>
    public void SelectAt(Vector2I cell, Vector3 point)
    {
        var index = Sim.State.Grid.Index(cell.X, cell.Y);
        if (ColonistsView.At(point) is { } colonist) Select(new(SelectionKind.Colonist, colonist.Id));
        else if (Sim.State.BuildingAt(index) is { } building) Select(new(SelectionKind.Building, building.Id));
        else Select(new(SelectionKind.Cell, index));
    }

    /// <summary>Shows the effect of an order at once, without waiting for the next refresh.</summary>
    public void OnTerrainTouched(Vector2I cell)
    {
        Terrain.RefreshNow();
        Props.Refresh();
        Hud.RefreshNow();
    }

    public void Exit()
    {
        SaveAndWait();
        ExitRequested?.Invoke();
    }

    /// <summary>For when the game is closing and there will be no more frames.</summary>
    public void SaveAndWait()
    {
        if (Sim.State.GameOver) return;
        Save(manual: false);
        try { _saving.Wait(5000); }
        catch (AggregateException e) { GD.PushError("Could not save: " + e.InnerException?.Message); }
    }

    /// <summary>The state is copied here, which is quick; converting and writing it happens on another thread.</summary>
    public void Save(bool manual)
    {
        if (Sim.State.GameOver) return;
        _sinceAutosave = 0;
        var data = SaveData.Capture(Sim.State, DateTime.UtcNow);
        var (store, slot) = (_store, _slot);
        // One after another: an older copy must never overwrite a newer one.
        _saving = _saving.ContinueWith(_ =>
        {
            try
            {
                store.Write(slot, data);
                _saveError = null;
            }
            catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException)
            {
                _saveError = e.Message;
            }
        }, TaskScheduler.Default);
        if (manual) Hud.Toast(Text.T("SAVED"), "save");
    }

    private void UpdateSaving(double delta)
    {
        if (_saveError is { } error)
        {
            _saveError = null;
            Hud.Toast(Text.T("SAVE_FAILED", error), "alert");
        }
        if (Paused) return;
        _sinceAutosave += delta;
        if (_sinceAutosave >= AutosaveSeconds && _saving.IsCompleted) Save(manual: false);
    }

    private void UpdateGeiger()
    {
        _geiger.Dose = !Interrupted && !Sim.State.GameOver && Tools.Hovered is { } cell
            ? Sim.State.Grid.Dose[Sim.State.Grid.Index(cell.X, cell.Y)]
            : null;
    }

    private void Cancel()
    {
        if (Hud.CloseTopPanel()) return;
        if (Tools.Current != Tool.Select) Tools.Use(Tool.Select);
        else if (Selection.Kind != SelectionKind.None) Select(Selection.None);
        else Hud.OpenPauseMenu();
    }

    private void OnOverlayToggled(bool open)
    {
        if (open && !Interrupted) Hud.OpenPauseMenu();
    }

    private void Handle(SimEvent e)
    {
        switch (e.Type)
        {
            case SimEventType.CellReclaimed:
                Terrain.RefreshNow();
                break;
            case SimEventType.BuildingCompleted:
                if (!Sim.State.Config.Building(e.Text).DragPlace)
                    Hud.Toast(Text.T("EVENT_BuildingCompleted", Text.BuildingName(e.Text)), "build");
                break;
            case SimEventType.ArrivalAnnounced:
                Hud.Toast(Text.T("EVENT_ArrivalAnnounced", Text.Whole(e.Amount)), "people");
                break;
            case SimEventType.ColonistsArrived:
                Hud.Toast(Text.T("EVENT_ColonistsArrived", Text.Whole(e.Amount)), "people");
                _platform.SetStat("colonists", Sim.State.Colonists.Count);
                break;
            case SimEventType.ColonistDied:
                Hud.Toast(Text.T("EVENT_ColonistDied", e.Text, Text.T("CAUSE_" + e.Detail)), "alert");
                break;
            case SimEventType.ObjectiveCompleted:
                Hud.Toast(Text.T("OBJECTIVE_DONE", Text.T("OBJECTIVE_" + e.Text)), "check");
                _platform.UnlockAchievement(e.Text);
                break;
            case SimEventType.GameLost:
                Hud.ShowGameOver();
                break;
        }
    }

    private T Add<T>(T node) where T : Node
    {
        AddChild(node);
        return node;
    }
}
