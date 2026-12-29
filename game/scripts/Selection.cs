namespace ZonaCero.Game;

public enum SelectionKind { None, Cell, Building, Colonist }

/// <summary>What the player is looking at. Id = cell index, building id or colonist id.</summary>
public readonly record struct Selection(SelectionKind Kind, int Id)
{
    public static Selection None => new(SelectionKind.None, -1);
}
