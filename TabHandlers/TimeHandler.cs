using DTASLOI.Core;

namespace DTASLOI.TabHandlers;

public class TimeHandler : TabHandlerBase
{
    private void Start()
    {
        TabUtils.AddButton(transform, "morning", () => SetTime(1));
        TabUtils.AddButton(transform, "day", () => SetTime(3));
        TabUtils.AddButton(transform, "evening", () => SetTime(7));
        TabUtils.AddButton(transform, "night", () => SetTime(0));
        TabUtils.AddButton(transform, "startRain", () => SetWeather(BetterDayNightManager.WeatherType.Raining));
        TabUtils.AddButton(transform, "stopRain", () => SetWeather(BetterDayNightManager.WeatherType.None));
    }

    private static void SetTime(int time) => BetterDayNightManager.instance?.SetTimeOfDay(time, true);

    private static void SetWeather(BetterDayNightManager.WeatherType weather)
    {
        BetterDayNightManager manager = BetterDayNightManager.instance;
        if (manager == null)
            return;

        for (int i = 0; i < manager.weatherCycle.Length; i++)
            manager.weatherCycle[i] = weather;
    }
}
