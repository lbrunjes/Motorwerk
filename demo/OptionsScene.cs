using Motorwerk;

namespace Demo;

/// <summary>Game options, saved to game.settings.json as they change: shows off the slider, dropdown and checkbox.</summary>
sealed class OptionsScene : Scene
{
    static readonly int[] RoundLengths = [20, 30, 45, 60];

    public override void Enter(Engine engine)
    {
        Background = Color.Hex("#14213d");
        var center = engine.ScreenSize.X / 2;
        var settings = engine.Settings;
        World.Create(new Transform(new(center - engine.Renderer.MeasureText("Options", 48).X / 2, 60)), new Label("Options", Color.Gold, 48));

        void Row(string label, float y, object control)
        {
            World.Create(new Transform(new(center - 330, y + 12)), new Label(label, Color.Gray, 20));
            World.Create(new Transform(new(center - 80, y)), control);
        }

        void Save<T>(string key, T value)
        {
            settings.Set(key, value);
            settings.Save();
        }

        Row("Volume", 170, new Slider(MathF.Round(settings.Get("volume", 1f) * 100), new(400, 48), 0, 100, 5, "Volume", (e, v) =>
        {
            e.Audio.Volume = v / 100;
            Save("volume", v / 100);
        }));

        var seconds = settings.Get("roundSeconds", 30f);
        var nearest = Array.IndexOf(RoundLengths, RoundLengths.MinBy(s => Math.Abs(s - seconds)));
        Row("Round length", 240, new Dropdown([.. RoundLengths.Select(s => $"{s} seconds")], new(400, 48), nearest,
            (_, i) => Save("roundSeconds", (float)RoundLengths[i])));

        Row("Coin bonus", 310, new Slider(settings.Get("coinBonus", 1f), new(400, 48), 0, 5, 0.5f, "Seconds per coin",
            (_, v) => Save("coinBonus", v)));

        Row("Maze", 380, new Checkbox("Trees in the maze", new(400, 48), settings.Get("trees", true), (_, on) => Save("trees", on)));

        World.Create(new Transform(new(center - 120, 600)), new Button("Done", new(240, 52), e => e.Scenes.Switch("title")));
        World.Res<UiState>().Focused = World.Query<Slider>().First().Entity;

        Updates.Add((w, f) =>
        {
            if (!w.Res<UiState>().ListOpen && f.Engine.Actions.PressedByAnyone("back")) f.Engine.Scenes.Switch("title");
        });
    }
}
