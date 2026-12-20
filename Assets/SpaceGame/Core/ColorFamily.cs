namespace SpaceGame.Core
{
    /// <summary>
    /// The color names the game understands. A family owns a whole range of hues, so every shade of
    /// "blue" (light, dark, pale, saturated) is <see cref="Blue"/>. The ranges are in <see cref="ColorRanges"/>.
    /// </summary>
    public enum ColorFamily
    {
        /// <summary>No clear color: white, grey, very pale, or too few colored pixels.</summary>
        None,
        Red,
        Orange,
        Yellow,
        Green,
        Blue,
        Purple,
        Pink,
        /// <summary>Dark ink without color: black pen or pencil.</summary>
        Black
    }
}
