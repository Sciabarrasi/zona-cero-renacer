namespace ZonaCero.Game.Platform;

/// <summary>
/// The only door to the store the game runs on. The rest of the game does not know whether Steam exists.
/// Cloud saves need no method here: Steam Auto-Cloud syncs the saves folder from the outside.
/// </summary>
public interface IPlatformService : IDisposable
{
    string Name { get; }

    /// <summary>False when the store is not there: every call is then ignored.</summary>
    bool IsAvailable { get; }

    /// <summary>True when its overlay opens and false when it closes. The game pauses meanwhile.</summary>
    event Action<bool>? OverlayToggled;

    /// <summary>Call once per frame.</summary>
    void Update();

    void UnlockAchievement(string id);

    void SetStat(string id, int value);
}
