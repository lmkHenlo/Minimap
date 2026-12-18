namespace Minimap
{
    /// <summary>
    /// Read by in-game config editors that follow BepInEx.ConfigurationManager's convention (matched by class and field
    /// name, so no reference is needed). Only the field Minimap uses is declared; editors that don't know it ignore it.
    /// </summary>
#pragma warning disable 0649
    internal sealed class ConfigurationManagerAttributes
    {
        /// <summary>Position within the section: higher is listed first.</summary>
        public int? Order;
    }
#pragma warning restore 0649
}
