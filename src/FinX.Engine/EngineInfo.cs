namespace FinX.Engine;

public static class EngineInfo
{
    public static Version Version => typeof(EngineInfo).Assembly.GetName().Version!;
}
