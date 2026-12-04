using Motorwerk;

namespace Demo;

sealed class TitleScene : Scene
{
    public override void Enter(Engine engine)
    {
        Background = Color.Hex("#14213d");
        var center = engine.ScreenSize.X / 2;
        var best = engine.Saves.Load<HighScore>("highscore");

        void Centered(string text, float y, Color color, float size) =>
            World.Create(new Transform(new(center - engine.Renderer.MeasureText(text, size).X / 2, y)), new Label(text, color, size));

        Centered("MOTORWERK DEMO", 120, Color.Gold, 56);
        Centered(best is null ? "No high score yet" : $"High score: {best.Score} by {best.Name}", 200, Color.White, 22);
        Centered("Up to 8 players! Plug in controllers, then set names and controls.", 620, Color.Gray, 18);

        var play = World.Create(new Transform(new(center - 160, 280)), new Button("Play", new(320, 52), e => e.Scenes.Switch("play")));
        World.Create(new Transform(new(center - 160, 350)), new Button("Players & Controls", new(320, 52), e => e.Scenes.Switch("players")));
        World.Create(new Transform(new(center - 160, 420)), new Button("Options", new(320, 52), e => e.Scenes.Switch("options")));
        World.Create(new Transform(new(center - 160, 490)), new Button("Quit", new(320, 52), e => e.Quit()));
        World.Res<UiState>().Focused = play;

        Updates.Add((w, f) => { if (f.Engine.Actions.PressedByAnyone("back")) f.Engine.Quit(); });
    }
}
