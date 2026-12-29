namespace ZonaCero.Game.Platform;

/// <summary>For playing without a store. It does nothing on purpose.</summary>
public sealed class NullPlatformService : IPlatformService
{
    public string Name => "none";
    public bool IsAvailable => false;

    public event Action<bool>? OverlayToggled { add { } remove { } }

    public void Update() { }
    public void UnlockAchievement(string id) { }
    public void SetStat(string id, int value) { }
    public void Dispose() { }
}
