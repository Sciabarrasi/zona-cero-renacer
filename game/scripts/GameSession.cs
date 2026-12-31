using Godot;
using ZonaCero.Game.Audio;
using ZonaCero.Game.Platform;
using ZonaCero.Game.Ui;
using ZonaCero.Game.World;
using ZonaCero.Sim;
using ZonaCero.Sim.Colony;
using ZonaCero.Sim.Config;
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
    private AmbientAudio _ambient = null!;
    private PadFlight _people = null!, _supplies = null!;
    /// <summary>Announcements that wait for the previous one to be closed, and for the moment from which they are due.</summary>
    private readonly Queue<(double From, Action Show)> _announcements = [];

    public Simulation Sim { get; private set; } = null!;
    public Settings Settings { get; private set; } = null!;
    public TerrainView Terrain { get; private set; } = null!;
    public PropsView Props { get; private set; } = null!;
    public BuildingsView BuildingsView { get; private set; } = null!;
    public FurnitureView FurnitureView { get; private set; } = null!;
    public CablesView CablesView { get; private set; } = null!;
    public ColonistsView ColonistsView { get; private set; } = null!;
    public CameraRig CameraRig { get; private set; } = null!;
    public ToolController Tools { get; private set; } = null!;
    public Hud Hud { get; private set; } = null!;
    public Selection Selection { get; private set; } = Selection.None;
    /// <summary>The arrival of the expedition, while it is being shown.</summary>
    public ArrivalCinematic? Intro { get; private set; }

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
        Text.HourSeconds = state.Config.Balance.HourSeconds;

        Terrain = Add(new TerrainView());
        Terrain.Setup(state);
        Add(new WaterView()).Setup(state.Grid);
        Props = Add(new PropsView());
        Props.Setup(state);
        BuildingsView = Add(new BuildingsView());
        BuildingsView.Setup(state);
        FurnitureView = Add(new FurnitureView());
        FurnitureView.Setup(state);
        CablesView = Add(new CablesView());
        CablesView.Setup(state);
        ColonistsView = Add(new ColonistsView());
        ColonistsView.Setup(state);
        CameraRig = Add(new CameraRig());
        CameraRig.Setup(Space.ToWorld(state.Sector.StartX, state.Sector.StartY + 3), new Vector2(state.Grid.Width, state.Grid.Height) * Space.Cell);
        var scenery = Add(new Scenery { Focus = CameraRig });
        scenery.Setup(state);
        Add(new RaidView()).Setup(state);
        Add(new SiteView()).Setup(state);
        Add(new AlarmView()).Setup(state);
        _people = Add(new PadFlight(supplies: false));
        _people.Setup(this);
        _supplies = Add(new PadFlight(supplies: true));
        _supplies.Setup(this);
        Tools = Add(new ToolController());
        Tools.Setup(this);
        _ambient = Add(new AmbientAudio());
        Hud = Add(new Hud());
        Hud.Setup(this);

        _platform.OverlayToggled += OnOverlayToggled;
        if (state.IntroPending) StartIntro();
    }

    private void StartIntro()
    {
        Interrupted = true;
        Hud.Visible = false;
        Intro = Add(new ArrivalCinematic());
        Intro.Setup(this);
        Intro.Finished += () =>
        {
            Intro = null;
            Interrupted = false;
            Hud.Visible = true;
            Sim.FinishIntro();
            // The first thing to do is in view, with its button.
            if (Sim.State.Buildings.Find(b => b.Def.Crate && !b.Opened) is { } crate) Select(new(SelectionKind.Building, crate.Id));
        };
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
        // Twice as fast at most: any faster, arms would be a blur.
        ColonistsView.Pace = Paused ? 0 : Math.Min(_speed, 2);
        var events = Sim.DrainEvents();
        foreach (var e in events) Handle(e);
        Recognise(events.Where(e => e.Type == SimEventType.MilestoneReached).ToList());
        if (!Interrupted && _announcements.TryPeek(out var next) && next.From <= Sim.State.Seconds) _announcements.Dequeue().Show();
        _ambient.Wind = (float)Sim.State.Wind.Speed;
        _ambient.Rain = Sim.State.Rain.Active;
        _ambient.Rotor = Math.Max(Intro?.Loudness ?? 0, Math.Max(_people.Loudness, _supplies.Loudness));
        UpdateSaving(delta);
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (Interrupted) return;
        if (Is(InputActions.Pause)) TogglePause();
        else if (Is(InputActions.Slower)) ChangeSpeed(-1);
        else if (Is(InputActions.Faster)) ChangeSpeed(1);
        else if (Is(InputActions.AlarmNone)) GiveAlarm(AlarmLevel.None);
        else if (Is(InputActions.AlarmYellow)) GiveAlarm(AlarmLevel.Yellow);
        else if (Is(InputActions.AlarmOrange)) GiveAlarm(AlarmLevel.Orange);
        else if (Is(InputActions.AlarmRed)) GiveAlarm(AlarmLevel.Red);
        else if (Is(InputActions.ToolMeasure)) Tools.Use(Tool.Measure);
        else if (Is(InputActions.ToolClean)) Tools.Use(Tool.Clean);
        else if (Is(InputActions.ToolDemolish)) Tools.Use(Tool.Demolish);
        else if (Is(InputActions.ToolCable)) Tools.Use(Tool.Cable);
        else if (Is(InputActions.Furnish)) ToggleFurnishing();
        else if (Is(InputActions.Turn)) Tools.Turn();
        else if (Is(InputActions.Rotate)) Tools.Rotate();
        else if (Is(InputActions.Objectives)) Hud.ToggleObjectives();
        else if (Is(InputActions.ToolBuild)) Hud.ToggleBuildMenu();
        else if (Is(InputActions.State)) Hud.ToggleState();
        else if (Is(InputActions.HeatMap)) ToggleHeatMap();
        else if (Is(InputActions.Roofs)) ToggleRoofs();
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

    /// <summary>One step up or down among 1, 2 and 4.</summary>
    private void ChangeSpeed(int by)
    {
        int[] speeds = [1, 2, 4];
        SetSpeed(_speed == 0 ? _speedBeforePause : speeds[Math.Clamp(Array.IndexOf(speeds, _speed) + by, 0, speeds.Length - 1)]);
    }

    /// <summary>Everybody to shelter. The key or button of the current alarm lifts it.</summary>
    public void GiveAlarm(AlarmLevel level)
    {
        if (!Sim.SetAlarm(level == Sim.State.Alarm ? AlarmLevel.None : level).Ok) Hud.Toast(Text.T("ALARM_NOT_YET"), "shield");
        Hud.RefreshNow();
    }

    // ---- Tutorial ----

    /// <summary>Puts in front of the player what the current step needs: the crate, the place and the tool, or the building.</summary>
    public void ShowStep()
    {
        if (ObjectiveSystem.Active(Sim.State).FirstOrDefault() is not { Track: ObjectiveTrack.Tutorial } step) return;
        switch (step.Condition)
        {
            case ObjectiveCondition.CrateOpened when Sim.State.Buildings.Find(b => b.Def.Crate) is { } crate:
                Tools.Use(Tool.Select);
                Select(new(SelectionKind.Building, crate.Id));
                CameraRig.Focus(BuildingsView.Center(crate), 24);
                break;
            case ObjectiveCondition.SiteMeasured or ObjectiveCondition.SiteCleaned:
                Tools.Use(step.Condition == ObjectiveCondition.SiteMeasured ? Tool.Measure : Tool.Clean);
                CameraRig.Focus(SiteView.Center(Sim.State.Sector), 62);
                break;
            default:
                Hud.ShowBuilding(Sim.State.Config.Building(step.Subject ?? "solar_panel"));
                CameraRig.Focus(SiteView.Center(Sim.State.Sector), 62);
                break;
        }
    }

    public void SkipTutorial()
    {
        Sim.SkipTutorial();
        Hud.Toast(Text.T("TUTORIAL_SKIPPED"), "info");
        Hud.RefreshNow();
    }

    public void TogglePause() => _speed = _speed == 0 ? _speedBeforePause : 0;

    public void ToggleHeatMap() => Terrain.HeatMap = !Terrain.HeatMap;

    /// <summary>Opens the buildings from above to see what the colonists are doing inside.</summary>
    public void ToggleRoofs()
    {
        BuildingsView.RoofsHidden = !BuildingsView.RoofsHidden;
        ColonistsView.ShowIndoors = FurnitureView.RoofsHidden = BuildingsView.RoofsHidden;
        FurnitureView.RefreshNow();
    }

    /// <summary>Opens a building from above, comes closer to it and lets its inside be changed.</summary>
    public void Furnish(int buildingId)
    {
        if (Sim.State.BuildingById(buildingId) is not { Def.Interior: true, Completed: true } b) return;
        Select(new(SelectionKind.Building, b.Id));
        Tools.Furnish(b.Id);
        CameraRig.Focus(BuildingsView.Center(b), 13 + 1.6f * Math.Max(b.Width, b.Height));
    }

    private void ToggleFurnishing()
    {
        if (Tools.Current == Tool.Furnish) Tools.Use(Tool.Select);
        else if (Selection.Kind == SelectionKind.Building) Furnish(Selection.Id);
    }

    /// <summary>Building whose inside is on view, or -1.</summary>
    public void ShowInside(int buildingId)
    {
        BuildingsView.EditedId = FurnitureView.EditedId = ColonistsView.EditedId = buildingId;
        FurnitureView.RefreshNow();
    }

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
        Props.RefreshAround(cell);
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

    private void Cancel()
    {
        if (Hud.CloseTopPanel()) return;
        if (Tools.Current != Tool.Select) Tools.StepBack();
        else if (Selection.Kind != SelectionKind.None) Select(Selection.None);
        else Hud.OpenPauseMenu();
    }

    private void OnOverlayToggled(bool open)
    {
        if (open && Intro is not null) Intro.ProcessMode = ProcessModeEnum.Disabled;
        else if (Intro is not null) Intro.ProcessMode = ProcessModeEnum.Inherit;
        else if (open && !Interrupted) Hud.OpenPauseMenu();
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
                Hud.Toast(Text.T("EVENT_ArrivalAnnounced", Text.Whole(e.Amount)), "helicopter");
                break;
            case SimEventType.ColonistsArrived:
                Hud.Toast(Text.T("EVENT_ColonistsArrived", Text.Whole(e.Amount)), "people");
                _platform.SetStat("colonists", Sim.State.Colonists.Count);
                break;
            case SimEventType.ColonistDied:
                Hud.Toast(Text.T("EVENT_ColonistDied", e.Text, Text.T("CAUSE_" + e.Detail)), "alert");
                break;
            case SimEventType.ColonistFellIll:
                Hud.Toast(Text.T("EVENT_ColonistFellIll", e.Text, Text.T("ILLNESS_" + e.Detail)), "alert");
                break;
            case SimEventType.ArrivalCancelled:
                Hud.Toast(Text.T("EVENT_ArrivalCancelled"), "alert");
                break;
            case SimEventType.RaidSpotted:
                Hud.Toast(Text.T("EVENT_RaidSpotted", Text.Whole(e.Amount)) + Advice(AlarmLevel.Orange), "alert");
                break;
            case SimEventType.RaidRepelled:
                Hud.Toast(Text.T("EVENT_RaidRepelled"), "shield");
                break;
            case SimEventType.RaidStole:
                Hud.Toast(Text.T("EVENT_RaidStole", Text.Whole(e.Amount)), "alert");
                break;
            case SimEventType.MineExhausted:
                Hud.Toast(Text.T("EVENT_MineExhausted"), "pick");
                break;
            case SimEventType.DumpFound:
                Hud.Toast(Text.T("EVENT_DumpFound"), "drum");
                break;
            case SimEventType.DrumUnearthed:
                Terrain.RefreshNow();
                break;
            case SimEventType.CrateOpened:
                Hud.Toast(Text.T("EVENT_CrateOpened"), "crate");
                break;
            case SimEventType.ColonistTreated:
                Hud.Toast(Text.T("EVENT_ColonistTreated", e.Text), "medicine");
                break;
            case SimEventType.RainAnnounced:
                Hud.Toast(Text.T("EVENT_RainAnnounced", Text.Whole(e.Amount)) + Advice(AlarmLevel.Yellow), "alert");
                break;
            case SimEventType.RainStarted or SimEventType.RainEnded:
                Hud.Toast(Text.T("EVENT_" + e.Type), "rain");
                break;
            case SimEventType.TutorialStepDone:
                Hud.Toast(Text.T("TUTORIAL_STEP_DONE", Text.T("OBJECTIVE_" + e.Text)), "check");
                Hud.RefreshNow();
                break;
            case SimEventType.MissionsOpened:
                _announcements.Enqueue((0, Hud.AnnounceMissions));
                break;
            case SimEventType.AlarmReady:
                _announcements.Enqueue((0, Hud.AnnounceAlarm));
                break;
            case SimEventType.AlarmGiven:
                _ambient.Sound(Enum.Parse<AlarmLevel>(e.Text));
                break;
            case SimEventType.AlarmLifted:
                _ambient.Sound(AlarmLevel.None);
                Hud.Toast(Text.T("EVENT_AlarmLifted"), "check");
                break;
            case SimEventType.ObjectiveCompleted:
                Hud.Toast(Text.T("OBJECTIVE_DONE", Text.T("OBJECTIVE_" + e.Text)), "check");
                _platform.UnlockAchievement(e.Text);
                break;
            case SimEventType.SuppliesAnnounced:
                Hud.Toast(Text.T("EVENT_SuppliesAnnounced", Text.Whole(e.Amount)), "helicopter");
                break;
            case SimEventType.SuppliesArrived:
                Hud.Toast(Text.T("EVENT_SuppliesArrived"), "crate");
                break;
            case SimEventType.SuppliesCancelled:
                Hud.Toast(Text.T("EVENT_SuppliesCancelled", Text.Whole(e.Amount)), "alert");
                break;
            case SimEventType.BlueprintObtained:
                Hud.Toast(Text.T("EVENT_BlueprintObtained", Text.BuildingName(e.Text)), "blueprint");
                break;
            case SimEventType.GameLost:
                Hud.ShowGameOver();
                break;
        }
    }

    /// <summary>Closes the announcement in view and those that wait behind it.</summary>
    public void DismissAnnouncements()
    {
        _announcements.Clear();
        Hud.CloseModal();
    }

    /// <summary>The first time, what the points are for; after that, a notice for each milestone unless they come all together.</summary>
    private void Recognise(List<SimEvent> reached)
    {
        if (reached.Count == 0) return;
        foreach (var e in reached) _platform.UnlockAchievement("milestone_" + e.Text);
        var points = (int)reached.Sum(e => e.Amount);
        // A few seconds later: the base has just been finished, and that has its own announcement.
        if (Sim.State.CompletedMilestones.Count == reached.Count) _announcements.Enqueue((Sim.State.Seconds + 12, () => Hud.AnnounceState(reached.Count)));
        else if (reached.Count > 2) Hud.Toast(Text.T("EVENT_Milestones", reached.Count, points), "medal");
        else foreach (var e in reached) Hud.Toast(Text.T("EVENT_Milestone", Text.T("MILESTONE_" + e.Text), Text.Whole(e.Amount)), "medal");
    }

    /// <summary>What to press, for whoever has the alarm.</summary>
    private string Advice(AlarmLevel level) =>
        AlarmSystem.Available(Sim.State) && Sim.State.Alarm < level ? " " + Text.T("ALARM_ADVICE", AlarmBar.KeyOf(level)) : "";

    private T Add<T>(T node) where T : Node
    {
        AddChild(node);
        return node;
    }
}
