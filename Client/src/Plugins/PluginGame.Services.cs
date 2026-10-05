namespace LibreKO.Plugins;

public sealed partial class PluginGame
{
    internal void Raise(GameFeed feed)
    {
        switch (feed)
        {
            case GameFeed.Character: RaiseCharacter(); break;
            case GameFeed.War: RaiseWar(); break;
        }
    }
}
