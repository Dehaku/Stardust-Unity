/// <summary>Build mode's part catalog (BuildCatalog) took the place of the text palette: the pointer over it keeps the wheel from zooming.</summary>
public partial class GameHud
{
    /// <summary>The pointer is over the build catalog, so the wheel scrolls it and the orbit camera must not zoom.</summary>
    public static bool PointerOverPalette => BuildCatalog.PointerOver;

    partial void UpdatePalettePages(PlayerState state) { }
}
